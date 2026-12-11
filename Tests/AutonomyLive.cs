using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using WhaleDesk;
class AutonomyLive {
 class Guarded:IAgentActions,IAgentVerifier {
  readonly Settings settings;readonly AgentActions inner;readonly string probe;public Guarded(ITaskBrain brain,Settings s,string path){settings=s;inner=new AgentActions(brain,(r,t)=>Task.FromResult(false),s);probe=path;}
  public async Task<string> Execute(AgentTask t,AgentStep s,string c,CancellationToken token){if(s.Kind!="open_app"||!(s.Argument=="第三階段驗收工具"||s.Argument=="AutonomyProbe"))throw new IOException("Test permits only the synthetic app name or its stored canonical name");using(var tools=new LocalTools(settings)){await tools.RefreshApps();var targets=tools.FindApps(s.Argument);if(targets.Any(a=>a.Path!=probe)||targets.Count>1)throw new IOException("Fixture refuses unrelated application");}if(s.LocalResult!=null&&s.LocalResult.Help!=null&&s.LocalResult.Help.Stage=="confirm"&&s.LocalResult.Help.TargetPath!=probe)throw new IOException("Unexpected target");if(!String.IsNullOrEmpty(t.UserReply)&&t.UserReply!=probe&&t.UserReply!="確認")throw new IOException("Unexpected test input");return await inner.Execute(t,s,c,token);}
  public Task Verify(AgentTask t,AgentStep s,CancellationToken token){if(s.LocalResult!=null&&s.LocalResult.LaunchEvidence!=null&&s.LocalResult.LaunchEvidence.TargetPath!=probe)throw new IOException("Unexpected launch evidence");return inner.Verify(t,s,token);}
 }
 static async Task Run(string root,string probe){SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);var settings=new Settings{Model="qwen3.5-9b-q4",AutoStartModel=false,ExtraApps=new List<string>(),SearchFolders=new List<string>()};Storage.SaveSettings(settings);
  var brain=new LocalTaskBrain(settings);var engine=new AutonomousTasks(brain,new Guarded(brain,settings,probe));using(var limit=new CancellationTokenSource(TimeSpan.FromMinutes(7))){var token=limit.Token;
   Console.WriteLine("Generating real Qwen plan");var task=await engine.Plan("開啟第三階段驗收工具。只需要一個 open_app 步驟，argument 為第三階段驗收工具，先查程式清單；找不到時我會補充位置。","",false,false,settings.Model,token);
   if(task.Steps.Count!=1||task.Steps[0].Kind!="open_app"||task.Steps[0].Argument!="第三階段驗收工具")throw new IOException("Model did not produce the bounded test plan");
   Func<ActionReview,CancellationToken,Task<bool>> review=(r,t)=>Task.FromResult(r.Title=="執行多步驟任務");
   Action progress=()=>Console.WriteLine(task.Status+" / "+String.Join(",",task.Steps.Select(s=>s.Status)));
   await engine.Run(task,review,progress,token);if(task.Status!="等待補充"||String.IsNullOrWhiteSpace(task.Question))throw new IOException("Did not request a location: "+task.Question);
   string firstRun=task.RuntimeTaskId;Console.WriteLine("PASS: actual local model requests missing app location");
   task=SecureFiles.Load<AgentTask>(AutonomousTasks.RecordPath(task.Id));task.UserReply=probe;await engine.Run(task,review,progress,token);
   if(task.Status!="等待補充"||task.Steps[0].LocalResult.Help.Stage!="confirm"||AppAliasStore.Read().Count!=0)throw new IOException("Candidate not previewed or alias saved too early");Console.WriteLine("PASS: restart-safe location reply creates candidate without learning prematurely");
   task=SecureFiles.Load<AgentTask>(AutonomousTasks.RecordPath(task.Id));task.UserReply="確認";await engine.Run(task,review,progress,token);
   if(task.Status!="完成"||!task.Steps[0].Verified||task.Steps[0].LocalResult.LaunchEvidence.State!="window_observed"||!AppAliasStore.Read().Any(a=>a.Alias=="第三階段驗收工具"&&a.Path==probe))throw new IOException("Confirmed launch was not verified and learned: "+task.Question);
   Console.WriteLine("PASS: real Qwen -> continuation -> exact Windows process/window -> persisted alias");
   settings=Storage.LoadSettings();var restarted=new LocalTaskBrain(settings);var nextEngine=new AutonomousTasks(restarted,new Guarded(restarted,settings,probe));var next=await nextEngine.Plan("開啟第三階段驗收工具。只需要一個 open_app 步驟，argument 為第三階段驗收工具。","",false,false,settings.Model,token);await nextEngine.Run(next,review,()=>{},token);
   if(next.Status!="完成"||next.Steps.Count!=1||!next.Steps[0].Verified)throw new IOException("Persisted alias did not work on a new service instance");
   SecureFiles.Save(Path.Combine(root,"live-verification.json"),new{firstTask=task.Id,firstRun=firstRun,completedRun=task.RuntimeTaskId,restartedTask=next.Id,restartedRun=next.RuntimeTaskId,model=settings.Model,verified=true,alias=AppAliasStore.Read().Single(),evidence=next.Steps[0].LocalResult.LaunchEvidence});Console.WriteLine("PASS: new service reload finds the alias and verifies a new launch");
  }
 }
 static int Main(string[] args){try{Run(args[0],args[1]).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine("FAIL: "+e);return 1;}}
}
