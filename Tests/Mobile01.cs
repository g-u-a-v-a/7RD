using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal sealed class Mobile01:IMobileChat,ISundayModel,ISundayTools,ISundayRunStore {
  readonly DesktopSessions sessions=new DesktopSessions();
  readonly Conversation main,side=new Conversation(),twin=new Conversation(),hidden=new Conversation(),plain=new Conversation{Title="首句秘密"};
  readonly SundayRuntime runtime;
  readonly Settings settings=(Settings)FormatterServices.GetUninitializedObject(typeof(Settings));
  int calls;
  volatile bool offline;
  void RequireOnline(){
   if(offline)throw new MobileError(503,"offline");
  }
  Mobile01(){
   main=sessions.Main;
   sessions.Chats.Insert(0,side);
   sessions.Chats.AddRange(new[]{twin,hidden,plain});
   sessions.Rename(side,"合成副室");
   sessions.Rename(twin,"合成副室");
   sessions.Archive(hidden,true);
   for(int i=1;i<=53;i++)twin.Messages.Add(new Message{Role=i%2==0?"assistant":"user",Text="航程 "+i});
   const string secret=@"C:\fixture\secret.txt";
   twin.Messages.AddRange(new[]{
    new Message{Role="user",Text=secret,ImageId=secret},
    new Message{Role="assistant",Text=secret,TaskId=secret},
    new Message{Role="assistant",Text=secret,Files=new List<FileHit>()},
    new Message{Role="assistant",Text=secret,Source="tool"},
    new Message{Role="assistant",Text=secret,Source="discord"},
    new Message{Role="system",Text=secret}
   });
   settings.Model="合成測試 · 無模型";
   settings.LocalToolsEnabled=true;
   runtime=new SundayRuntime(this,this,this);
  }
  public Task<object> Status(){RequireOnline();return Task.FromResult<object>(new{online=true,ready=true,busy=false,model=settings.Model});}
  public Task<object> Rooms(){
   RequireOnline();
   return Task.FromResult(new MobileView(sessions,false).List());
  }
  public Task<object> History(string room,string cursor){
   RequireOnline();
   return Task.FromResult(new MobileView(sessions,false).History(room,cursor));
  }
  public Task<string> Send(string room,string text,CancellationToken stop){
   RequireOnline();
   var target=new MobileView(sessions,false).Find(room);
   return MobileTurn.Run(runtime,settings,target,text,stop);
  }
  public async Task<ModelReply> Plan(Settings s,Conversation c,object[] tools,Action<string,string> delta,CancellationToken ct){
   if(tools!=null)throw new Exception();
   Interlocked.Increment(ref calls);
   await Task.Delay(80,ct);
   delta("text","合成回覆 · "+(c.IsMain?"主室":"副室")+" · "+c.Messages.Last().Text);
   return new ModelReply{Finish="stop"};
  }
  public Task<ModelReply> Continue(Settings s,Conversation c,ToolCall a,ToolOutcome o,object[] t,Action<string,string>d,CancellationToken ct){throw new Exception();}
  public Task<ModelReply> Ground(Settings s,ToolOutcome o,Action<string,string>d,CancellationToken ct){throw new Exception();}
  public Task<string> Ask(Settings s,ToolOutcome o,CancellationToken ct){throw new Exception();}
  public object[] Offered(string text,bool pending){throw new Exception();}
  public Task<ToolOutcome> Execute(ToolCall a,Conversation c,Message m,OperationHelp p,CancellationToken ct){throw new Exception();}
  public Task Verify(ToolOutcome o,CancellationToken ct){throw new Exception();}
  public void SaveConversation(Conversation c){}
  public void SaveRun(SundayRun r){}

  static int count;
  static void Check(bool ok,string label){
   if(!ok)throw new Exception(label);
   Console.WriteLine("PASS "+label);count++;
  }
  static object Field(object obj,string name){
   return obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(obj);
  }
  static readonly JavaScriptSerializer json=new JavaScriptSerializer();
  static string token;
  static HttpClient http;
  static async Task<string> Request(string path,int expected,string body=null,string key=null,bool foreign=false){
   using(var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,path)){
    if(body!=null)req.Content=new StringContent(body,Encoding.UTF8,"application/json");
    if(token!=null)req.Headers.Add("Authorization","Bearer "+token);
    if(key!=null)req.Headers.Add("Idempotency-Key",key);
    if(foreign)req.Headers.Add("Origin","https://invalid.invalid");
    using(var response=await http.SendAsync(req)){
     if((int)response.StatusCode!=expected||!response.Headers.CacheControl.NoStore||response.Headers.Contains("Access-Control-Allow-Origin"))
      throw new Exception(path+" status "+(int)response.StatusCode+" expected "+expected);
     var value=await response.Content.ReadAsStringAsync();
     if(expected>=400&&!System.Text.RegularExpressions.Regex.IsMatch(value,"^\\{\"error\":\"[a-z_]+\"\\}$"))throw new Exception("error format");
     return value;
    }
   }
  }
  static Task<string> Page(string room,string cursor="",int status=200){
   return Request("/api/history",status,json.Serialize(new{room,cursor}));
  }
  async Task CheckPages(string rooms){
   Check(rooms.IndexOf(main.Id)<rooms.IndexOf(side.Id)&&rooms.IndexOf(side.Id)<rooms.IndexOf(twin.Id),"desktop order and pinned main");
   Check(new[]{side,twin}.All(c=>rooms.Contains("合成副室 · "+c.Id.Substring(0,8))),"duplicate labels");
   Check(!rooms.Contains(hidden.Id)&&!rooms.Contains(plain.Title)&&rooms.Contains("副室 "+plain.Id.Substring(0,8)),"archive and first line hidden");
   Check(await Page(main.Id)=="{\"messages\":[],\"next\":null}","empty page");
   plain.Messages.Add(new Message{Role="assistant",Text=@"結果 C:\fixture\secret.txt"});
   Check(!(await Page(plain.Id)).Contains("secret"),"local path in text withheld");
   plain.Messages.Clear();
   string first=await Page(twin.Id);
   Check(!first.Contains("secret")&&new[]{"image","task","attachment","tool"}.All(k=>first.Contains("\""+k+"\"")),"safe placeholders and source filtering");
   string cursor="";
   var texts=new List<string>();
   foreach(int size in new[]{24,24,9}){
    string data=await Page(twin.Id,cursor);
    var page=json.Deserialize<Dictionary<string,object>>(data);
    var items=(System.Collections.ArrayList)page["messages"];
    Check(items.Count==size,"page size "+size);
    texts.InsertRange(0,items.Cast<Dictionary<string,object>>().Where(m=>m["kind"].Equals("text")).Select(m=>(string)m["text"]));
    cursor=(string)page["next"];
    if(texts.Count==20){
     twin.Messages.Add(new Message{Role="user",Text="新訊息"});
     string error=await Page(hidden.Id,"",404);
     Check(error==await Page(Guid.NewGuid().ToString("N"),"",404)&&error==await Page("../","",404)&&
      error==await Page(twin.Id,"99999.bad",404)&&error==await Page(twin.Id,cursor+"x",404)&&
      error==await Page(side.Id,cursor,404),"identical unavailable errors");
     Check(await Page(twin.Id,cursor)==await Page(twin.Id,cursor),"stable cursor");
    }
   }
   Check(cursor==null&&texts.SequenceEqual(Enumerable.Range(1,53).Select(i=>"航程 "+i)),"no gaps or duplicates under append");
   string oldCursor=(string)json.Deserialize<Dictionary<string,object>>(first)["next"];
   plain.Messages.AddRange(twin.Messages.Take(53));
   Check((await Page(plain.Id,oldCursor,404))=="{\"error\":\"room\"}","same anchor cannot cross rooms");
   plain.Messages.Clear();
   plain.Messages.AddRange(twin.Messages.Take(MobileView.PageSize));
   Check(json.Deserialize<Dictionary<string,object>>(await Page(plain.Id))["next"]==null,"exact page boundary");
   plain.Messages.Clear();
   twin.Messages[53+4-MobileView.PageSize].Id=Guid.NewGuid().ToString("N");
   await Page(twin.Id,oldCursor,404);
   Check(true,"changed anchor rejected");
   bool blocked=false;
   try{new MobileView(sessions,true);}catch(MobileError e){blocked=e.Status==409;}
   Check(blocked,"private window blocks projection");
   await Request("/api/history",400,"{\"room\":\"x\"}");
   Check(true,"required cursor");
   foreach(var enter in new Func<IDisposable>[] {()=>ChannelScope.PrivateQuestion(),()=>ChannelScope.DirectMessage()}){
    using(enter()){
     bool denied=false;
     try{await History(main.Id,"");}catch(InvalidOperationException){denied=true;}
     Check(denied,"restricted scope denied");
    }
   }
  }
  static async Task Test(){
   var chat=new Mobile01();
   DateTime now=DateTime.UtcNow;
   for(int stage=0;stage<4;stage++){
    string code;
    var api=new MobileApi(chat,out code,()=>now);
    using(var server=new MobileHttp(api,0))
    using(http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new Uri(server.Origin),Timeout=TimeSpan.FromSeconds(10)}){
     string pair=json.Serialize(new{code});
     if(stage==0){
      now=now.AddMinutes(2);
      await Request("/api/pair",401,pair);
      Check(true,"expired code");
      continue;
     }
     if(stage==1){
      for(int i=0;i<5;i++)await Request("/api/pair",401,"{\"code\":\"wrong\"}");
      await Request("/api/pair",401,pair);
      Check(true,"attempt limit");
      continue;
     }
     if(stage==3){
      await Request("/api/status",401);
      Check(true,"old credential rejected after restart");
      token=json.Deserialize<Dictionary<string,string>>(await Request("/api/pair",200,pair))["token"];
      await Request("/api/status",200);
      Check(true,"replacement credential accepted");
      now=now.AddDays(30);
      await Request("/api/status",401);
      Check(true,"token expiry");
      continue;
     }
     var endpoint=(IPEndPoint)((TcpListener)Field(server,"listener")).LocalEndpoint;
     Check(endpoint.Address.Equals(IPAddress.Loopback)&&endpoint.Port>0,"loopback only");
     foreach(string path in new[]{"/api/status","/api/rooms","/api/messages"})
      await Request(path,401,path.EndsWith("messages")?"{}":null);
     await Request("/api/history",401,"{}");
     Check(true,"all protected routes require bearer");
     await Request("/api/pair",403,pair,null,true);
     Check(true,"foreign origin blocked");
     var credentials=await Request("/api/pair",200,pair);
     token=json.Deserialize<Dictionary<string,string>>(credentials)["token"];
     Check(Convert.FromBase64String(token).Length==32,"pair and exchange");
     string valid=token;
     token=(token[0]=='A'?"B":"A")+token.Substring(1);
     await Request("/api/status",401);
     token=valid;
     Check(true,"wrong bearer rejected");
     using(var sha=System.Security.Cryptography.SHA256.Create())
      Check(sha.ComputeHash(Encoding.UTF8.GetBytes(token)).SequenceEqual((byte[])Field(api,"tokenHash"))&&
       !api.GetType().GetFields(BindingFlags.Instance|BindingFlags.NonPublic).Any(f=>f.FieldType==typeof(string)),"server hash only");
     await Request("/api/pair",401,pair);
     Check(true,"single use");
     Check((await Request("/api/status",200)).Contains(chat.settings.Model),"status");
     var rooms=await Request("/api/rooms",200);
     Check(rooms.Contains(chat.side.Id)&&!rooms.Contains("Messages"),"metadata");
     await chat.CheckPages(rooms);
     chat.offline=true;
     await Page(chat.main.Id,"",503);
     await Request("/api/status",503);
     chat.offline=false;
     Check(true,"preview outage");
     string key=Guid.NewGuid().ToString("N"),body=json.Serialize(new{room=chat.side.Id,text="你好"});
     var replies=await Task.WhenAll(Request("/api/messages",200,body,key),Request("/api/messages",200,body,key));
     Check(replies[0].Contains("合成回覆 · 副室 · 你好")&&chat.main.Messages.Count==0&&chat.side.Messages.Count==2,"runtime round trip and isolation");
     Check((await Page(chat.side.Id)).Contains("你好")&&!(await Page(chat.twin.Id)).Contains("你好")&&!(await Page(chat.main.Id)).Contains("你好"),"device token reads only requested room");
     Check(replies[0]==replies[1]&&await Request("/api/messages",200,body,key)==replies[0]&&chat.calls==1,"concurrent and later retries");
     await Request("/api/messages",409,body.Replace("你好","不同"),key);
     Check(true,"conflicting key");
     await Request("/api/messages",404,body.Replace(chat.side.Id,Guid.NewGuid().ToString("N")),Guid.NewGuid().ToString("N"));
     Check(true,"unknown room");
     await Request("/api/messages",400,body);
     Check(true,"missing key");
     foreach(var bad in new[]{"{","[]","{}","{text:1}",body.Replace("你好",new string('a',1001)),body.Replace("{","{\"text\":\"x\","),body+"{}"})
      await Request("/api/messages",400,bad,key);
     Check(true,"malformed, duplicate and long input");
     await Request("/api/messages",413,new string('a',8193),key);
     Check(true,"body limit");
     await Request("/api/status?x=y",400);
     Check(true,"queries blocked");
     foreach(var path in new[]{"/","/app.css","/app.js","/icon.svg"})await Request(path,200);
     var manifest=json.Deserialize<Dictionary<string,object>>(await Request("/manifest.webmanifest",200));
     Check((string)manifest["display"]=="fullscreen"&&(string)manifest["start_url"]=="/","manifest and embedded assets");
     var sw=await Request("/sw.js",200);
     Check(sw.Contains("cache.addAll(shell)")&&sw.Contains("!shell.includes(url.pathname)")&&sw.Contains("r.headers.has('Authorization')")&&!sw.Contains("/api")&&!sw.Contains("cache.put"),"static cache allowlist");
     using(ChannelScope.PrivateQuestion()){
      bool denied=false;
      try{await chat.Send(chat.main.Id,"測試",CancellationToken.None);}
      catch(InvalidOperationException){denied=true;}
      Check(denied&&chat.main.Messages.Count==0,"private context blocked");
     }
    }
   }
  }
  static void Main(string[] args){
   SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
   Storage.Root=Path.Combine(SecureFiles.Home,"fixture");
   Directory.CreateDirectory(Storage.Root);
   if(args.Single()=="preview"){
    string code;
    var chat=new Mobile01();
    using(var server=new MobileHttp(new MobileApi(chat,out code),0)){
     Console.WriteLine("SYNTHETIC ONLY  "+server.Origin+"  code "+code+"  (120s)  Enter to stop");
     Console.WriteLine("Type offline or online then Enter. Empty line stops preview.");
     string command;
     while(!String.IsNullOrEmpty(command=Console.ReadLine())){
      if(command=="offline"||command=="online")chat.offline=command=="offline";
      Console.WriteLine(chat.offline?"offline (503)":"online");
     }
    }
   }else{
    try{Test().GetAwaiter().GetResult();}
    catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);Environment.ExitCode=1;return;}
    Console.WriteLine(count+" passed");
   }
  }
 }
}
