using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

class LocalTimeTests {
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS "+name);
 }
 static bool Fresh(string result,DateTimeOffset start){
  for(var t=start;t<=DateTimeOffset.Now.AddSeconds(1);t=t.AddSeconds(1))
   if(result==LocalTimeTool.Format(t))return true;
  return false;
 }
 static async Task Run(){
  SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");
  Directory.CreateDirectory(Storage.Root);
  Check(LocalTimeTool.Format(new DateTimeOffset(2024,2,29,23,59,59,TimeSpan.FromHours(8)))=="本機時間：2024-02-29（星期四）23:59:59 UTC+08:00","leap day and offset");
  Check(LocalTimeTool.Format(new DateTimeOffset(2025,1,1,0,0,0,TimeSpan.FromHours(-3.5)))=="本機時間：2025-01-01（星期三）00:00:00 UTC-03:30","midnight");
  foreach(var q in new[]{"現在幾點？","今天星期幾","請問今天幾月幾號？","請幫我查一下系統時間","現在的日期和時間","今天幾號","!時間","!日期","！時間","!time","what time is it?"})
   Check(LocalTimeTool.Matches(q)&&DiscordBot.Control(q),q);
  foreach(var q in new[]{"明天幾點開會","東京現在幾點","現在幾點，幫我開遊戲","!time extra","時間管理","幫我改系統時間","!記住 今天星期幾","日期格式","!清除","今天幾點要上班"})
   Check(!LocalTimeTool.Matches(q),"reject "+q);

  var client=new LocalClient();
  var bot=new DiscordBot();
  var settings=new Settings{Endpoint="invalid",AutoStartModel=false};
  var runtime=new SundayRuntime(new LocalSundayModel(client),new LocalSundayTools(null),new LocalSundayRunStore(),
   (m,id)=>{throw new Exception("unexpected memory observation");});
  foreach(bool enabled in new[]{false,true}){
   settings.LocalToolsEnabled=enabled;
   var c=new Conversation();
   c.Messages.Add(new Message{Role="assistant",Text="現在是 1910 年"});
   var start=DateTimeOffset.Now;
   var run=await runtime.Run(settings,c,new Message{Role="user",Text="現在幾點？"},null,CancellationToken.None);
   Check(run.State=="completed"&&!run.ModelAttempted&&run.Events.Any(e=>e.Tool==LocalTimeTool.Name)&&Fresh(c.Messages.Last().Text,start),"desktop offline "+enabled);
  }
  foreach(var q in new[]{"！ 時間","!日期","請問現在幾點了？"}){
   var start=DateTimeOffset.Now;
   Check(Fresh(await bot.Answer(settings,q,CancellationToken.None),start),"DM offline "+q);
  }
  try{await bot.Answer(settings,"!時間",new CancellationToken(true));throw new Exception("cancellation missed");}
  catch(OperationCanceledException){Check(true,"cancelled DM");}
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
  try{
   settings.Endpoint="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
   foreach(bool enabled in new[]{false,true}){
    var c=new Conversation();c.Messages.Add(new Message{Role="user",Text="簡單打招呼"});
    var server=DiarySummaryTests.Serve(listener,"data: {\"choices\":[{\"delta\":{\"content\":\"嗨\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n");
    string output="";
    await client.ReplyWithTools(settings,c,enabled?ToolDefinitions.ForRequest("簡單打招呼",false):null,(k,v)=>output+=v,CancellationToken.None);
    var req=Storage.Json().Deserialize<Dictionary<string,object>>((await server).Split('\n')[1]);
    Check((string)req["reasoning_effort"]=="none"&&(bool)req["stream"]&&output=="嗨"&&
      (int)req["max_tokens"]==(enabled?3072:4096)&&req.ContainsKey("tools")==enabled,"Qwen stream and budget "+enabled);
   }
  }finally{listener.Stop();}
 }
 static async Task Preview(){
  SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");
  Directory.CreateDirectory(Storage.Root);
  var settings=new Settings{Endpoint="invalid",AutoStartModel=false};
  var runtime=new SundayRuntime(new LocalSundayModel(new LocalClient()),new LocalSundayTools(null),new LocalSundayRunStore());
  var dm=new DiscordBot();
  foreach(var q in new[]{"現在幾點？","今天星期幾？","!時間"}){
   var chat=new Conversation();
   var run=await runtime.Run(settings,chat,new Message{Role="user",Text=q},null,CancellationToken.None);
   Check(!run.ModelAttempted&&run.State=="completed","offline");
   Console.WriteLine(q+"\n桌面  "+chat.Messages.Last().Text+"\n模擬私訊  "+await dm.Answer(settings,q,CancellationToken.None));
  }
 }
 static void Main(string[] args){(args.Contains("--preview")?Preview():Run()).GetAwaiter().GetResult();}
}