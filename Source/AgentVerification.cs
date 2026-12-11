using System;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using System.Collections.Generic;
namespace WhaleDesk {
 public partial class AgentActions {
  async Task<string> LocalAction(AgentTask task,AgentStep step,CancellationToken token){
   using(var tools=new LocalTools(settings)){
    await tools.RefreshApps();token.ThrowIfCancellationRequested();
    ToolOutcome outcome;
    if(step.LocalResult!=null&&step.LocalResult.LaunchEvidence!=null){outcome=LaunchFlow.RecheckOutcome(step.LocalResult);}
    else if(step.LocalResult!=null&&step.LocalResult.Help!=null){
     if(String.IsNullOrWhiteSpace(task.UserReply))throw new IOException("請先補充名稱或位置。");
     outcome=await tools.ResolveHelp(step.LocalResult.Help,new Message{Role="user",Text=task.UserReply},token);
    }else{var call=new ToolCall{Name=step.Kind,Arguments=SecureFiles.Json().Serialize(step.Kind=="open_app"?new Dictionary<string,string>{{"name",step.Argument}}:new Dictionary<string,string>{{"query",step.Argument},{"scope","all"}})};outcome=await tools.Execute(call,token);if(outcome.Help!=null&&!String.IsNullOrWhiteSpace(task.UserReply))outcome=await tools.ResolveHelp(outcome.Help,new Message{Role="user",Text=task.UserReply},token);}
    step.LocalResult=outcome;if(outcome.LaunchEvidence!=null){SecureFiles.Save(AutonomousTasks.RecordPath(task.Id),task);await tools.VerifyLaunch(outcome,token);}step.EvidenceKind=step.Kind=="open_app"?"window_observed":"file_matches";
    if(!outcome.Success&&outcome.Help==null)throw new IOException(outcome.Text);
    return outcome.Text;
   }
  }
  async Task<string> Delegate(AgentTask task,AgentStep step,CancellationToken token){
   if(!task.AllowCodex||String.IsNullOrWhiteSpace(task.CodexModel))throw new IOException("此任務沒有啟用 Codex。");
   // Only the explicitly previewed subtask is sent. Prior results and local memory are not attached.
   var request=CodexTaskExecutor.Request(step.Argument,"",new List<CodexFile>(),task.CodexModel,step.Kind=="codex_develop");
   var delegated=await new SundayTaskEngine(new LocalSundayRunStore()).Run(new CodexTaskExecutor(reviewer),request,e=>{step.EvidenceId=e.Run.Id;},token);
   step.EvidenceId=delegated.Run.Id;step.EvidenceKind="codex_result_verified";
   if(delegated.Run.State!="completed"||!delegated.Run.ResultVerified)throw new IOException(delegated.Run.Notice);
   return delegated.Result.Answer+"\n\nCodex 核心任務："+delegated.Run.Id+"\n結果保留在 Codex 協作紀錄，尚未匯入原專案。";
  }
  public async Task Verify(AgentTask task,AgentStep step,CancellationToken token){
   token.ThrowIfCancellationRequested();if(String.IsNullOrWhiteSpace(step.Result))throw new IOException("工具沒有留下可核對的結果。");
   switch(step.EvidenceKind){
    case "selected_files":case "selected_text":await Task.Run(()=>TaskFileSelection.Verify(step.SelectedFiles,task.Folder),token);return;
    case "model_answer":case "knowledge_hits":
     // These verify production of an answer/source match, not factual correctness.
     if(step.Kind!="analyze"&&step.Kind!="knowledge")throw new IOException("步驟與證據類型不符。");return;
    case "web_sources":if((step.Kind!="research"&&step.Kind!="read_page")||String.IsNullOrWhiteSpace(step.EvidenceHash))throw new IOException("缺少來源證據。");return;
    case "project_file":
     if(step.Kind!="write_report"||SecureFiles.HashText(work.ReadProject(step.Path))!=step.EvidenceHash)throw new IOException("報告內容與本次寫入結果不符；未重新覆寫。");return;
    case "python_run":
     var python=work.List().SingleOrDefault(x=>x.Id==step.EvidenceId);if(step.Kind!="python"||python==null||python.ExitCode!=0||!String.IsNullOrEmpty(python.StopReason))throw new IOException("Python 沒有正常結束的紀錄。");foreach(var file in python.Artifacts){token.ThrowIfCancellationRequested();work.Artifact(python,file);}return;
    case "empty_folder":if(step.Kind!="organize"||FileOrganizer.Preview(task.Folder,"類型",token).Items.Count>0)throw new IOException("資料夾內容已改變，請重新預覽。");return;
    case "organized_files":
     var plan=FileOrganizer.History().SingleOrDefault(x=>x.Id==step.EvidenceId);if((step.Kind!="organize"&&step.Kind!="organize_selected")||plan==null||plan.Status!="完成"||plan.Root!=FileOrganizer.CheckedRoot(task.Folder))throw new IOException("整理紀錄未完成或來源不同。");
     foreach(var item in plan.Items){token.ThrowIfCancellationRequested();if(File.Exists(SecureFiles.Inside(plan.Root,item.Source))||SecureFiles.HashFile(SecureFiles.Inside(plan.Root,item.Destination))!=item.Hash)throw new IOException("整理後檔案已變更，請查看整理紀錄。");}return;
    case "window_observed":
     if(step.Kind!="open_app"||step.LocalResult==null||step.LocalResult.LaunchEvidence==null)throw new IOException("沒有程式啟動證據。");
     using(var tools=new LocalTools(settings)){await tools.RefreshApps();await tools.VerifyLaunch(step.LocalResult,token);step.Result=step.LocalResult.Text;}
     if(!LaunchFlow.Observed(step.LocalResult.LaunchEvidence))throw new IOException("Windows 已接受啟動請求，但未觀察到目標視窗。請先核對畫面，不會自動重開。");return;
    case "file_matches":
     if(step.Kind!="search_files"||step.LocalResult==null||step.LocalResult.Files==null||step.LocalResult.Files.Count==0)throw new IOException("沒有可核對的檔案結果。");
     using(var tools=new LocalTools(settings))foreach(var hit in step.LocalResult.Files){token.ThrowIfCancellationRequested();if(!tools.CanAccess(hit.Path)||!File.Exists(hit.Path))throw new IOException("搜尋結果已變更或不在允許範圍。");}return;
    case "codex_result_verified":
     if(!step.Kind.StartsWith("codex_"))throw new IOException("委派證據類型不符。");var run=LocalSundayRunStore.Read(step.EvidenceId);LocalSundayRunStore.RequireVerifiedExecutor(run.Id,run.ExecutorTaskId);
     var saved=SecureFiles.Load<CodexTaskRecord>(Path.Combine(CodexTasks.DirectoryFor(run.ExecutorTaskId),"record.json"),1024*1024);
     await new CodexTaskExecutor(reviewer).Verify(new SundayTaskResult{ProviderTaskId=saved.Id,Status="completed",Answer=saved.Answer,Files=saved.Files},token);return;
    default:throw new IOException("此步驟缺少可驗證的執行證據；不會記為成功。");
   }
  }
 }
}
