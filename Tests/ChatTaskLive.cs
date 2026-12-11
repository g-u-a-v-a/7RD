using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using WhaleDesk;
class ChatTaskLive {
 static Func<ActionReview,CancellationToken,Task<bool>> yes=(r,t)=>Task.FromResult(true);
 class Guard:IAgentActions,IAgentVerifier {
  readonly AgentActions inner;readonly string folder;public Guard(ITaskBrain b,Settings s,string f){inner=new AgentActions(b,yes,s);folder=f;}
  public Task<string> Execute(AgentTask t,AgentStep s,string context,CancellationToken ct){if(t.Folder!=folder||t.SelectedNames==null||t.SelectedNames.Count!=1||t.SelectedNames[0]!="note.txt"||!new[]{"select_files","read_selected","analyze","write_report"}.Contains(s.Kind)||(s.Kind=="write_report"&&s.Path!="summary.md"))throw new IOException("Live fixture refuses a task outside its synthetic scope");return inner.Execute(t,s,context,ct);}
  public Task Verify(AgentTask t,AgentStep s,CancellationToken ct){return inner.Verify(t,s,ct);}
 }
 class Tools:ISundayTools {
  readonly LocalSundayTools inner;public Tools(LocalTools t,ChatTaskService service){inner=new LocalSundayTools(t,service);}
  public object[] Offered(string text,bool pending){return inner.Offered(text,pending);}
  public Task<ToolOutcome> Execute(ToolCall call,Conversation c,Message m,OperationHelp h,CancellationToken ct){if(!ChatTaskService.Handles(call.Name))throw new IOException("Live test only permits the new chat task tools, got "+call.Name);return inner.Execute(call,c,m,h,ct);}
  public Task Verify(ToolOutcome o,CancellationToken t){return inner.Verify(o,t);}
 }
 static async Task Run(string root){SecureFiles.Home=Path.Combine(root,"App");Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);string folder=Path.Combine(root,"Input");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"note.txt"),"Sunday 測試筆記：專案代號「晨光」。本週完成聊天任務與圖片預覽。待辦事項：下週由使用者試用。驗收數字：3 件完成、1 件待辦。這是合成測試資料。");var settings=new Settings{AutoStartModel=false,Model="qwen3.5-9b-q4",SearchFolders=new List<string>(),ExtraApps=new List<string>()};Storage.SaveSettings(settings);
  using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(7)))using(var tools=new LocalTools(settings))using(var tasks=new ChatTaskService(settings,yes,()=>new LocalTaskBrain(settings),b=>new Guard(b,settings,folder))){
   var c=new Conversation{TaskOptions=new ChatTaskOptions{Folder=folder,SelectedNames=new List<string>{"note.txt"}}};var runtime=new SundayRuntime(new LocalSundayModel(new LocalClient()),new Tools(tools,tasks),new LocalSundayRunStore());
   Console.WriteLine("Local Qwen: create a task through normal chat routing");var result=await runtime.Run(settings,c,new Message{Role="user",Text="建立一個多步驟任務：讀取我在任務設定選定的 note.txt，摘要專案名稱、完成項目與待辦，將報告存成 summary.md。請先產生計畫預覽，等待我確認後執行。"},null,timeout.Token);
   if(result.State!="needs_input"||String.IsNullOrEmpty(c.PendingTaskId))throw new IOException("No task preview: "+String.Join("\n",c.Messages.Select(m=>m.Text)));var task=ChatTaskService.Bound(c);Console.WriteLine("PASS: real Qwen routes chat to a nonexecuting task preview");Console.WriteLine(String.Join("\n",task.Steps.Select(s=>s.Kind+" "+s.Argument+" "+s.Path)));
   if(!task.Steps.Any(s=>s.Kind=="read_selected")||!task.Steps.Any(s=>s.Kind=="write_report"))throw new IOException("Missing bounded file workflow");
   result=await runtime.Run(settings,c,new Message{Role="user",Text="執行計畫"},null,timeout.Token);if(result.State!="submitted")throw new IOException("Chat did not submit its plan: "+String.Join("\n",c.Messages.Select(m=>m.Text)));Console.WriteLine("PASS: actual model selects continuation and submits background work");
   tasks.Changed+=(t,done)=>Console.WriteLine(t.Status+" "+String.Join(",",t.Steps.Select(s=>s.Status)));var wait=tasks.Wait(task.Id);if(await Task.WhenAny(wait,Task.Delay(TimeSpan.FromMinutes(5),timeout.Token))!=wait){tasks.Stop(task.Id);throw new TimeoutException();}await wait;task=AutonomousTasks.Read(task.Id);if(task.Status!="完成"||task.Steps.Any(s=>!s.Verified))throw new IOException("Background task unfinished: "+task.Question);
   string report=new WorkService().ReadProject("summary.md");if(!report.Contains("晨光")||!report.Contains("待辦"))throw new IOException("Report does not reflect selected input");var previews=TaskResults.Files(task,tools);if(!previews.Any(p=>p.Kind=="報告"&&File.Exists(p.Path())))throw new IOException("Report preview unavailable");Console.WriteLine("PASS: actual Qwen reads the selected local document and writes a verified report");
   var status=await runtime.Run(settings,c,new Message{Role="user",Text="查看目前任務進度"},null,timeout.Token);if(!c.Messages.Last().Text.Contains("完成"))throw new IOException("Chat status was not derived from persisted task");Console.WriteLine("PASS: actual chat queries persisted completion and offers a verified report preview");SecureFiles.Save(Path.Combine(root,"live-verification.json"),new{task=task.Id,run=task.RuntimeTaskId,model=settings.Model,report_hash=SecureFiles.HashText(report),step_kinds=task.Steps.Select(s=>s.Kind),verified=true});
  }
 }
 static int Main(string[] args){try{Run(args[0]).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine("FAIL: "+e);return 1;}}
}
