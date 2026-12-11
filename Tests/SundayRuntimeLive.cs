using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

class SundayRuntimeLive {
 static async Task Run(string root,string mode){
  SecureFiles.Home=Path.GetFullPath(root);Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);
  string probe=Path.Combine(root,"SundayCoreProbe.exe");
  var settings=new Settings{Model="qwen3.5-9b-q4",AutoStartModel=false,SearchFolders=new List<string>(),ExtraApps=new List<string>{probe}};Storage.SaveSettings(settings);
  using(var tools=new LocalTools(settings))using(var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(4))){
   await tools.RefreshApps();var app=tools.FindApps("SundayCoreProbe").Single();
   if(mode=="native"){
    var result=tools.Launch(app.Id);await tools.VerifyLaunch(result,cancel.Token);
    SecureFiles.Save(Path.Combine(root,"native-result.json"),result);
    if(result.LaunchEvidence==null||result.LaunchEvidence.State!="window_observed")throw new Exception("Native delayed window not verified: "+result.Text);
    Console.WriteLine("PASS: delayed real Windows process verified with matching PID and start time");return;
   }
   var runtime=new SundayRuntime(new LocalSundayModel(new LocalClient()),new RestrictedTools(tools,probe),new LocalSundayRunStore());var chat=new Conversation();
   var run=await runtime.Run(settings,chat,new Message{Role="user",Text="開啟SundayCoreProbe"},e=>{if(e.Kind=="state")Console.WriteLine(e.Run.State+": "+e.Text);},cancel.Token);
   var evidence=chat.Messages.LastOrDefault(x=>x.LaunchEvidence!=null);
   if(run.State!="completed"||evidence==null||evidence.LaunchEvidence.State!="window_observed"||evidence.LaunchEvidence.TargetPath!=probe)throw new Exception("Live run did not verify probe: "+run.Notice);
   SecureFiles.Save(Path.Combine(root,"live-result.json"),new{run=run.Id,model=run.Model,state=run.State,steps=run.Steps,events=run.Events,evidence=evidence.LaunchEvidence});
   Console.WriteLine("PASS: real Qwen -> Sunday core -> scoped local tool -> verified fixture window");
  }
 }
 // A test-only guard makes this live model test incapable of launching a real user app.
 class RestrictedTools:ISundayTools {
  readonly LocalSundayTools adapter;readonly LocalTools tools;readonly string expected;
  public RestrictedTools(LocalTools tools,string expected){this.tools=tools;this.expected=expected;adapter=new LocalSundayTools(tools);}
  public object[] Offered(string text,bool pending){return adapter.Offered(text,pending);}
  public Task Verify(ToolOutcome result,CancellationToken token){return adapter.Verify(result,token);}
  public Task<ToolOutcome> Execute(ToolCall call,Conversation c,Message user,OperationHelp help,CancellationToken token){
   if(call.Name!="open_app"&&call.Name!="list_apps")throw new Exception("Live fixture rejects non-app tool");
   var args=LocalTools.Validate(call);if(call.Name=="open_app"){var found=tools.FindApps((string)args["name"]);if(found.Count!=1||found[0].Path!=expected)throw new Exception("Live fixture rejects unrelated target");}
   return adapter.Execute(call,c,user,help,token);
  }
 }
 static int Main(string[] args){try{Run(args[0],args[1]).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine("FAIL: "+e);return 1;}}
}
