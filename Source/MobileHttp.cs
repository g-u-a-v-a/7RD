using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 // One bounded HTTP/1.1 request per socket. No HTTP.sys wildcard registration or URL ACL.
 internal sealed class MobileHttp:IDisposable {
  readonly TcpListener listener;
  readonly SemaphoreSlim slots=new SemaphoreSlim(12);
  volatile MobileApi api;
  internal MobileApi Session {get{return api;}}
  internal void Reset(MobileApi next){
   api.Dispose();
   api=next;
  }
  readonly string serveHost;
  readonly string host;
  internal string Origin {get{return "http://"+host;}}
  static readonly Dictionary<string,string> assets=new Dictionary<string,string>{
   {"/","text/html; charset=utf-8"},{"/app.js","application/javascript"},
   {"/sw.js","application/javascript"},{"/app.css","text/css"},
   {"/manifest.webmanifest","application/manifest+json"},{"/icon.svg","image/svg+xml"},
   {"/icon-180.png","image/png"},{"/icon-192.png","image/png"},{"/icon-512.png","image/png"}
  };
  // Keep legacy URLs available to installed shells. Both names serve the same embedded bytes.
  static readonly Dictionary<string,string> iconAliases=new Dictionary<string,string>{
   {"/star-v2.svg","/icon.svg"},{"/star-v2-180.png","/icon-180.png"},
   {"/star-v2-192.png","/icon-192.png"},{"/star-v2-512.png","/icon-512.png"}
  };
  static MobileHttp(){
   foreach(var icon in iconAliases)assets.Add(icon.Key,assets[icon.Value]);
  }
  internal MobileHttp(MobileApi service,int port,string httpsHost=null){
   if(!String.IsNullOrEmpty(httpsHost)){
    const string label=@"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?";
    if(!Regex.IsMatch(httpsHost,@"\A"+label+@"\."+label+@"\.ts\.net\z"))throw new ArgumentException();
    serveHost=httpsHost;
   }
   api=service;
   listener=new TcpListener(IPAddress.Loopback,port){ExclusiveAddressUse=true};
   listener.Start(12);
   host=listener.LocalEndpoint.ToString();
   Task.Run((Func<Task>)Accept);
  }
  public void Dispose(){listener.Stop();api.Dispose();}
  async Task Accept(){
   while(true){
    TcpClient client;
    try{client=await listener.AcceptTcpClientAsync();}
    catch(ObjectDisposedException){return;}
    catch(InvalidOperationException){return;}
    catch(SocketException){return;}
    if(!slots.Wait(0)){client.Close();continue;}
    StartClient(client);
   }
  }
  void StartClient(TcpClient client){
   Task.Run(async delegate {
    using(client){
     try{
      client.SendTimeout=10000;
      var stream=client.GetStream();
      try{await Serve(stream);}
      catch(MobileError e){Json(stream,e.Status,new{error=e.Message});}
      catch(ArgumentException){Json(stream,400,new{error="invalid"});}
      catch(Exception){Json(stream,503,new{error="unavailable"});}
      // Let a client finish a rejected upload without resetting the error response.
      client.Client.Shutdown(SocketShutdown.Send);
      client.ReceiveTimeout=250;
      var drain=new byte[4096];
      for(int i=0;i<4&&stream.Read(drain,0,drain.Length)>0;i++){}
     }catch(Exception){ /* disconnect or timeout, never log request data */ }
     finally{slots.Release();}
    }
   });
  }
  static string Header(Dictionary<string,string> headers,string name){
   string value;
   return headers.TryGetValue(name,out value)?value:"";
  }
  async Task Serve(NetworkStream stream){
   string route,body="",path;
   var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   using(var timeout=new Timer(_=>stream.Dispose(),null,10000,Timeout.Infinite)){
    var reader=new BufferedStream(stream,4096);
    var buffer=new byte[8192];
    int length=0;
    while(true){
     if(length==buffer.Length)throw new MobileError(413,"size");
     int b=reader.ReadByte();
     if(b<0||b>126||(b<32&&b!=13&&b!=10))throw new MobileError(400,"header");
     buffer[length++]=(byte)b;
     if(length>=4&&b==10&&buffer[length-2]==13&&buffer[length-3]==10&&buffer[length-4]==13)break;
    }
    var lines=Encoding.ASCII.GetString(buffer,0,length-4).Split(new[]{"\r\n"},StringSplitOptions.None);
    var request=lines[0].Split(' ');
    if(request.Length!=3||request[2]!="HTTP/1.1"||(!assets.ContainsKey(request[1])&&!Regex.IsMatch(request[1],@"\A/[a-z./]*\z")))
     throw new MobileError(400,"request");
    path=request[1];route=request[0]+" "+path;
    for(int i=1;i<lines.Length;i++){
     int split=lines[i].IndexOf(':');
     if(split<=0||lines[i].IndexOfAny(new[]{'\r','\n'})>=0)throw new MobileError(400,"header");
     string name=lines[i].Substring(0,split);
     if(!Regex.IsMatch(name,@"\A[A-Za-z0-9-]+\z")||headers.ContainsKey(name))throw new MobileError(400,"header");
     headers.Add(name,lines[i].Substring(split+1).Trim());
    }
    string requested=Header(headers,"Host");
    bool proxy=serveHost!=null&&requested==serveHost;
    string expected=proxy?"https://"+serveHost:Origin;
    if((!proxy&&requested!=host)||(headers.ContainsKey("Origin")&&Header(headers,"Origin")!=expected)||
       (proxy&&request[0]=="POST"&&!headers.ContainsKey("Origin"))||
       (headers.ContainsKey("Sec-Fetch-Site")&&Header(headers,"Sec-Fetch-Site")!="none"&&Header(headers,"Sec-Fetch-Site")!="same-origin"))
     throw new MobileError(403,"origin");
    int size=0;
    if(headers.ContainsKey("Transfer-Encoding")||headers.ContainsKey("Content-Encoding")||
       (headers.ContainsKey("Content-Length")&&!int.TryParse(headers["Content-Length"],System.Globalization.NumberStyles.None,null,out size)))
     throw new MobileError(400,"length");
    if(size>buffer.Length)throw new MobileError(413,"size");
    if(request[0]=="POST"){
     if(size==0||!Regex.IsMatch(Header(headers,"Content-Type"),@"\Aapplication/json(; *charset=utf-8)?\z",RegexOptions.IgnoreCase))
      throw new MobileError(400,"json");
     for(int offset=0;offset<size;){
      int read=reader.Read(buffer,offset,size-offset);
      if(read==0)throw new MobileError(400,"length");
      offset+=read;
     }
     body=new UTF8Encoding(false,true).GetString(buffer,0,size);
    }else if(size!=0)throw new MobileError(400,"length");
   }
   if(route=="GET "+path&&assets.ContainsKey(path)){
    string original;
    if(iconAliases.TryGetValue(path,out original))path=original;
    using(var source=typeof(MobileHttp).Assembly.GetManifestResourceStream("Mobile."+(path=="/"?"index.html":path.Substring(1))))
    using(var data=new MemoryStream()){
     source.CopyTo(data);
     Write(stream,200,assets[path],data.ToArray());
    }
    return;
   }
   Json(stream,200,await api.Handle(route,Header(headers,"Authorization"),Header(headers,"Idempotency-Key"),body));
  }
  static void Json(Stream stream,int status,object value){
   Write(stream,status,"application/json; charset=utf-8",Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value)));
  }
  static void Write(Stream stream,int status,string mime,byte[] data){
   var header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+(status==200?" OK":" Error")+"\r\nContent-Type: "+mime+
    "\r\nContent-Length: "+data.Length+"\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff"+
    "\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'\r\n\r\n");
   stream.Write(header,0,header.Length);
   stream.Write(data,0,data.Length);
  }
 }
}
