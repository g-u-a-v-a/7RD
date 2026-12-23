using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using WhaleDesk;

class ChatSpeedProbe {
 static int Main(){
  SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");
  Directory.CreateDirectory(Storage.Root);
  var settings=new Settings();
  var client=new LocalClient();
  var prompts=new[]{"用一句話說明彩虹為什麼有不同顏色。","請用一句話簡介台灣的春天。","給我兩個整理書桌的小技巧，各用一句話。"};
  Console.WriteLine("tools,prompt,firstTextMs,totalMs,thinkingChars,answerChars,finish");
  foreach(bool tools in new[]{true,false}){
   for(int i=-1;i<prompts.Length;i++){
    string q=i<0?"你好，請簡短打招呼。":prompts[i];
    var c=new Conversation();
    c.Messages.Add(new Message{Role="user",Text=q});
    var offered=tools?ToolDefinitions.ForRequest(q,false).Concat(ChatTaskService.Definitions()).Concat(new[]{LaunchFlow.Definition()}).ToArray():null;
    long first=-1;int thinking=0,chars=0;
    var sw=Stopwatch.StartNew();
    using(var stop=new CancellationTokenSource(120000)){
     try{
      var reply=client.ReplyWithTools(settings,c,offered,(k,t)=>{
       if(k=="thinking")thinking+=t.Length;
       if(k=="text"&&t.Length>0){if(first<0)first=sw.ElapsedMilliseconds;chars+=t.Length;}
      },stop.Token).GetAwaiter().GetResult();
      Console.WriteLine("{0},{1},{2},{3},{4},{5},{6}",tools,i,first,sw.ElapsedMilliseconds,thinking,chars,reply.Finish);
      if(reply.Finish!="stop"||chars==0||reply.Calls.Count!=0)return 1;
     }catch(Exception ex){
      Console.WriteLine("{0},{1},{2},{3},{4},{5},{6}",tools,i,first,sw.ElapsedMilliseconds,thinking,chars,
       stop.IsCancellationRequested?"deadline":ex.GetType().Name);
      return 1;
     }
    }
   }
  }
  return 0;
 }
}