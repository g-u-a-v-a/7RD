using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using WhaleDesk;

class ProtocolTests {
 static List<string> results=new List<string>();
 static void Main(string[] args){try{Run().GetAwaiter().GetResult();}catch(Exception e){results.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],results,Encoding.UTF8);}
 static void Assert(bool yes,string message){if(!yes)throw new Exception(message);results.Add("PASS: "+message);}
 sealed class Server:IDisposable {
  TcpListener listener;public string Endpoint,Payload;public Task Work;
  public Server(string body,int status=200,bool pause=false){listener=new TcpListener(IPAddress.Loopback,0);listener.Start();Endpoint="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
   Work=Task.Run(async()=>{try{using(var connection=await listener.AcceptTcpClientAsync())using(var stream=connection.GetStream()){
    var request=new MemoryStream();int length=0;bool headers=false;byte[] b=new byte[1];
    while(await stream.ReadAsync(b,0,1)>0){request.WriteByte(b[0]);string text=Encoding.UTF8.GetString(request.ToArray());if(!headers&&text.EndsWith("\r\n\r\n")){headers=true;foreach(var line in text.Split(new[]{"\r\n"},StringSplitOptions.None))if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=Int32.Parse(line.Substring(15).Trim());break;}}
    if(length>0){var payload=new byte[length];int n=0;while(n<length){int got=await stream.ReadAsync(payload,n,length-n);if(got==0)break;n+=got;}Payload=Encoding.UTF8.GetString(payload);}
    byte[] content=Encoding.UTF8.GetBytes(body);string header="HTTP/1.1 "+status+" Test\r\nContent-Type: text/event-stream; charset=utf-8\r\nConnection: close\r\n"+(pause?"":"Content-Length: "+content.Length+"\r\n")+"\r\n";byte[] h=Encoding.ASCII.GetBytes(header);await stream.WriteAsync(h,0,h.Length);await stream.WriteAsync(content,0,content.Length);await stream.FlushAsync();if(pause)await Task.Delay(1000);
   }}catch(IOException){}catch(ObjectDisposedException){}});
  }
  public void Dispose(){listener.Stop();}
 }
 static Conversation Prompt(){var c=new Conversation();c.Messages.Add(new Message{Role="user",Text="測試"});return c;}
 static string Chunk(string text){return "data: {\"choices\":[{\"delta\":{\"content\":\""+text+"\"},\"finish_reason\":null}]}\n\n";}
 static string ToolChunk(string name,string args){return "data: "+Storage.Json().Serialize(new{choices=new[]{new{delta=new{tool_calls=new[]{new{index=0,function=new{name=name,arguments=args}}}}}}})+"\n\n";}
 static async Task Run(){var client=new LocalClient();
  using(var s=new Server("{\"data\":[{\"id\":\"local-model\"}]}")){var models=await client.Models(s.Endpoint);Assert(models.Count==1&&models[0]=="local-model","model list JSON interoperability");await s.Work;}
  string chunks="data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"hidden\"}}]}\n\n"+Chunk("你好，")+Chunk("小鯨伴！")+"data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
  using(var s=new Server(chunks)){string answer="";bool thinking=false;string finish=await client.Reply(new Settings{Endpoint=s.Endpoint},Prompt(),(kind,text)=>{if(kind=="thinking")thinking=true;else answer+=text;},CancellationToken.None);Assert(answer=="你好，小鯨伴！"&&thinking&&finish=="stop","UTF-8 streamed answer; reasoning excluded from answer");await s.Work;}
  using(var s=new Server(Chunk("已收到"))){bool failed=false;string partial="";try{await client.Reply(new Settings{Endpoint=s.Endpoint},Prompt(),(kind,text)=>partial+=text,CancellationToken.None);}catch(IOException){failed=true;}Assert(failed&&partial=="已收到","truncated stream detected with partial answer retained");await s.Work;}
  using(var s=new Server("bad request",400)){bool failed=false;try{await client.Reply(new Settings{Endpoint=s.Endpoint},Prompt(),(k,t)=>{},CancellationToken.None);}catch(Exception e){failed=e.Message.Contains("400");}Assert(failed,"HTTP error surfaced");await s.Work;}
  var unused=new TcpListener(IPAddress.Loopback,0);unused.Start();string offline="http://127.0.0.1:"+((IPEndPoint)unused.LocalEndpoint).Port;unused.Stop();
  using(var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15))){bool clear=false;try{await client.Reply(new Settings{Endpoint=offline},Prompt(),(k,t)=>{},limit.Token);}catch(IOException e){clear=e.Message.Contains("LM Studio")&&e.Message.Contains(offline)&&e.Message.Contains("重新連線")&&e.InnerException is System.Net.Http.HttpRequestException;}Assert(clear&&!limit.IsCancellationRequested,"refused connection gives actionable LM Studio error before deadline (local socket regression)");}
  using(var s=new Server(Chunk("開始"),200,true))using(var cancel=new CancellationTokenSource()){bool failed=false;try{await client.Reply(new Settings{Endpoint=s.Endpoint},Prompt(),(k,t)=>cancel.Cancel(),cancel.Token);}catch(Exception){failed=cancel.IsCancellationRequested;}Assert(failed,"cancel interrupts active stream");await s.Work;}
  string tool=ToolChunk("search_files","{\"query\":\"測")+ToolChunk(null,"試\",\"scope\":\"all\"}");
  string ended="data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"tool_calls\"}]}\n\ndata: [DONE]\n\n";
  using(var s=new Server(tool+ended)){var reply=await client.ReplyWithTools(new Settings{Endpoint=s.Endpoint},Prompt(),ToolDefinitions.All(),(k,t)=>{},CancellationToken.None);Assert(reply.Calls.Count==1&&reply.Calls[0].Name=="search_files"&&(string)LocalTools.Validate(reply.Calls[0])["query"]=="測試","fragmented tool arguments reassembled and validated");await s.Work;}
  using(var s=new Server(ToolChunk("open_app","{\"name\":\"絕區零\"}")+ended)){
   var c=new Conversation();var user=new Message{Role="user",Text="幫我開啟絕區零"};c.Messages.Add(user);
   var call=new ToolCall{Id="wrong",Name="check_launch",Arguments="{}"};
   var settings=new Settings{Endpoint=s.Endpoint,AutoStartModel=false};
   using(var local=new LocalTools(settings)){
    var broker=new LocalSundayTools(local);
    var outcome=await broker.Execute(call,c,user,null,CancellationToken.None);
    var reply=await client.ReplyAfterTool(settings,c,call,outcome,ToolDefinitions.ForRequest(user.Text),(k,t)=>{},CancellationToken.None);
    await s.Work;
    Assert(s.Payload.Contains(user.Text)&&s.Payload.Contains("\"tool_call_id\":\"wrong\"")&&s.Payload.Contains(outcome.Text)&&s.Payload.Contains("\"tool_choice\":\"required\""),"correction sends original user request and linked tool feedback to the model");
    Assert(reply.Calls.Count==1&&reply.Calls[0].Name=="open_app"&&(string)LocalTools.Validate(reply.Calls[0])["name"]=="絕區零","mock server returns corrected game launch without executing it");
   }
  }
  foreach(var bad in new[]{tool,tool+ended.Replace("tool_calls\"}","length\"}"),ToolChunk("run_shell","{\"command\":\"echo unsafe\"}")+ended,ToolChunk("open_app","{\"name\":\"記事本\",\"path\":\"C:/anything.exe\"}")+ended}){
   using(var s=new Server(bad)){bool rejected=false;try{await client.ReplyWithTools(new Settings{Endpoint=s.Endpoint},Prompt(),ToolDefinitions.All(),(k,t)=>{},CancellationToken.None);}catch(IOException){rejected=true;}Assert(rejected,"invalid, incomplete or out-of-scope tool request rejected");await s.Work;}
  }
 }
}
