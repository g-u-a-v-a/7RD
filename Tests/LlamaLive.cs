using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;

namespace WhaleDesk {
 internal class LlamaLive {
  static CancellationToken token;
  static Process Child(){return (Process)typeof(LlamaServer).GetField("owned",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);}
  static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
  static int Main(string[] args){
   try{
    using(var stop=new CancellationTokenSource(TimeSpan.FromMinutes(8))){
     token=stop.Token;
     if(args.Length==1&&args[0]=="reuse"){
      new ModelStartup().Prepare(new Settings(),Console.WriteLine,token).GetAwaiter().GetResult();
      return Child()==null?0:1;
     }
     Run().GetAwaiter().GetResult();
    }
    return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
   finally{LlamaServer.StopOwned();}
  }
  static async Task<ToolCall> Ask(Settings s,string prompt,string image=null,bool tool=false){
   var c=new Conversation();
   c.Messages.Add(new Message{Role="user",Text=prompt,ImageId=image});
   int thinking=0;string answer="";var watch=Stopwatch.StartNew();
   var reply=await new LocalClient().ReplyWithTools(s,c,tool?ToolDefinitions.ForRequest(prompt).Where(x=>Storage.Json().Serialize(x).Contains("\"name\":\"open_app\"")).ToArray():null,
    (kind,text)=>{if(kind=="thinking")thinking+=text.Length;if(kind=="text")answer+=text;},token);
   Console.WriteLine("{0} {1}ms thinking={2} {3} {4}",s.Model,watch.ElapsedMilliseconds,thinking,reply.Finish,answer);
   if(tool){
    var call=reply.Calls.Single();
    Console.WriteLine(call.Name+" "+call.Arguments);
    Check(call.Name=="open_app"&&(string)LocalTools.Validate(call)["name"]=="SundayProbe"&&thinking>0,"open_app SundayProbe with reasoning");
    return call;
   }
   Check(thinking==0&&(image==null?answer.Contains("42"):answer.Contains("紅")&&answer.Contains("圓")&&answer.Contains("藍")&&answer.Contains("方")),"direct answer");
   return null;
  }
  static async Task Run(){
   string root=AppDomain.CurrentDomain.BaseDirectory;
   SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");
   var s=new Settings();
   s.ExtraApps.Add(Path.Combine(root,"SundayProbe.exe"));
   Storage.SaveSettings(s);
   var startup=new ModelStartup();
   var watch=Stopwatch.StartNew();
   await startup.Prepare(s,Console.WriteLine,token);
   var original=Child();
   Check(original!=null,"own isolated server "+watch.ElapsedMilliseconds+"ms");
   using(var peer=Process.Start(new ProcessStartInfo(Path.Combine(root,"Live.exe"),"reuse"){UseShellExecute=false,CreateNoWindow=true})){
    Check(peer.WaitForExit(15000)&&peer.ExitCode==0&&!original.HasExited,"external reuse and non-owner exit "+original.Id);
   }
   const string chat="請問六乘以七是多少？只回覆阿拉伯數字。";
   await Ask(s,chat);
   using(var b=new Bitmap(512,320))
   using(var g=Graphics.FromImage(b))
   using(var stream=new MemoryStream()){
    g.Clear(Color.White);g.FillEllipse(Brushes.Red,30,60,200,200);g.FillRectangle(Brushes.Blue,280,60,200,200);
    b.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
    await Ask(s,"請簡短說明左右兩邊的顏色和形狀。",VisionStore.Import(stream.ToArray(),"sample.png").Id);
   }
   var call=await Ask(s,"請打開 SundayProbe",null,true);
   var tools=new LocalTools(s);
   await tools.RefreshApps();
   Check(tools.FindApps("SundayProbe").Single().Path==s.ExtraApps.Single(),"isolated executable");
   var result=await tools.Execute(call,token);
   string marker=Path.Combine(root,"opened.txt");
   for(int i=0;i<50&&!File.Exists(marker);i++)await Task.Delay(100,token);
   Check(result.Success&&File.Exists(marker),"program launched pid="+File.ReadAllText(marker));
   string summary=await new LocalDiarySummarizer(s).LocalReply("六乘七","只回覆阿拉伯數字。",()=>{},token,true);
   Check(summary.Contains("42"),"non-streaming guarded reply");
   var facts=await new LocalMemoryExtractor().Extract(s,"我的顯卡是 AMD RX 7650 GRE",token);
   Check(facts.Count==1&&facts[0].Key=="gpu","memory extraction on synthetic input");
   watch.Restart();original.Kill();original.WaitForExit();
   await Ask(s,chat);
   Check(Child()!=original,"recovered pid="+Child().Id+" in "+watch.ElapsedMilliseconds+"ms");
   var second=Child();second.Kill();second.WaitForExit();
   await LlamaServer.Ensure(s.Endpoint,true,token);
   var third=Child();third.Kill();third.WaitForExit();
   bool capped=false;
   try{await LlamaServer.Ensure(s.Endpoint,true,token);}catch(IOException e){capped=e.Message.Contains("上限");}
   Check(capped&&Child()==null,"restart limit after two recoveries");
   var port=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,new Uri(s.Endpoint).Port);
   port.Start();
   try{
    bool blocked=false;
    try{await startup.Prepare(s,Console.WriteLine,token);}catch(IOException e){blocked=e.Message.Contains("占用");}
    Check(blocked&&port.Server.IsBound&&Child()==null,"occupied port preserved");
   }finally{port.Stop();}
   var nine=new Settings{Model=ModelStartup.ExecutorIdentifier};
   Storage.SaveSettings(nine);
   nine=Storage.LoadSettings();
   Check(await startup.IsReady(nine,token),"9B loaded and verified");
   await startup.Prepare(nine,Console.WriteLine,token);
   await Ask(nine,chat);
   Storage.SaveSettings(s);
   s=Storage.LoadSettings();
   Check(s.Model==LlamaServer.Alias&&s.Endpoint==LlamaServer.Endpoint,"4B restored");
   await startup.Prepare(s,Console.WriteLine,token);
   await Ask(s,chat);
   using(var child=Process.GetProcessById(Child().Id)){
    LlamaServer.StopOwned();
    Check(child.WaitForExit(3000),"owned server stopped");
   }
  }
 }
}
