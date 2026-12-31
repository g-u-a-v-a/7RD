using System;using System.IO;using System.Linq;using System.Text.RegularExpressions;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;
namespace WhaleDesk {
 public class ChatTaskOptions {public string Folder{get;set;}public List<string> SelectedNames{get;set;}public bool Web{get;set;}public bool Scripts{get;set;}public bool Codex{get;set;}public string CodexModel{get;set;}}
 internal enum TaskOutcome { Incomplete, Completed, Blocked, Failed, NeedsDecision }
 public sealed class ChatTaskService:IDisposable {
  class Job {public DiscordCompletion Completion;public readonly string Run=Guid.NewGuid().ToString("N");public AgentTask Task;public CancellationTokenSource Stop;public TaskCompletionSource<bool> Done=new TaskCompletionSource<bool>();}
  readonly Settings settings;readonly Func<ActionReview,CancellationToken,Task<bool>> reviewer;readonly Func<ITaskBrain> brains;readonly Func<ITaskBrain,IAgentActions> actions;
  readonly object sync=new object();readonly Queue<Job> queue=new Queue<Job>();readonly Dictionary<string,Job> jobs=new Dictionary<string,Job>();bool pumping,disposed;
  internal event Action<string,string,TaskOutcome> DesktopOutcome;
  public event Action<AgentTask,bool> Changed;public string Error{get;private set;}
  public ChatTaskService(Settings s,Func<ActionReview,CancellationToken,Task<bool>> review,Func<ITaskBrain> brain=null,Func<ITaskBrain,IAgentActions> action=null){settings=s;reviewer=review;brains=brain??(()=>new LocalTaskBrain(s));actions=action??(b=>new AgentActions(b,review,s));}
  AutonomousTasks Engine(){var b=brains();return new AutonomousTasks(b,actions(b));}
  public bool IsRunning(string id){lock(sync)return id!=null&&jobs.ContainsKey(id);}public int Count{get{lock(sync)return jobs.Count;}}
  public static void Validate(ToolCall call){if(call==null||!Handles(call.Name)||String.IsNullOrWhiteSpace(call.Arguments)||call.Arguments.Length>1000)throw new IOException("無效任務工具。");var args=SecureFiles.Json().Deserialize<Dictionary<string,object>>(call.Arguments);if(args==null||args.Count!=0)throw new IOException("任務工具不接受模型指定的權限、路徑或任務識別碼。");}
  public static bool Handles(string name){return new[]{"create_task","continue_task","replan_task","task_status","stop_task"}.Contains(name);}
  public static object[] Definitions(){return new[]{Definition("create_task","Plan a user-requested multi-step job using the exact user message and user-selected task scope. Produces a preview only; never runs the plan."),Definition("continue_task","Continue only the active task bound to this conversation, using the exact user reply. Queues approved work or supplies missing information; no guessed IDs or paths."),Definition("replan_task","Replan unfinished steps of the conversation's active task from the user's correction. Keeps completed evidence; preview only."),Definition("task_status","Read the current conversation task's actual progress and results."),Definition("stop_task","Stop the active task of this conversation when the user explicitly asks to stop it.")};}
  static object Definition(string n,string d){return new{type="function",function=new{name=n,description=d,parameters=new{type="object",properties=new Dictionary<string,object>(),required=new string[0],additionalProperties=false}}};}
  public static AgentTask Bound(Conversation conversation){if(String.IsNullOrEmpty(conversation.PendingTaskId))throw new IOException("這個對話尚未選擇任務。");var task=AutonomousTasks.Read(conversation.PendingTaskId);if(task.ConversationId!=conversation.Id||!conversation.Messages.Any(m=>m.Source=="tool"&&m.AutonomousTaskId==task.Id))throw new IOException("任務與目前對話不符，未接續其他對話的工作。");return task;}
  public static string Context(Conversation c){try{if(String.IsNullOrEmpty(c.PendingTaskId))return "";var task=Bound(c);return SecureFiles.Json().Serialize(new{id=task.Id,goal=task.Goal,status=task.Status,question=SecureFiles.Clip(task.Question,600),steps=task.Steps.Select(s=>new{kind=s.Kind,status=s.Status})});}catch{return "目前任務連結無法核對，請到任務清單檢查。";}}
  public async Task<ToolOutcome> Execute(ToolCall call,Conversation c,Message user,CancellationToken token){
   Validate(call);if(!settings.LocalToolsEnabled)throw new IOException("本機工具已停用。");token.ThrowIfCancellationRequested();
   if(call.Name=="create_task"){
    var opt=SecureFiles.Json().Deserialize<ChatTaskOptions>(SecureFiles.Json().Serialize(c.TaskOptions??new ChatTaskOptions()));
    if(String.IsNullOrEmpty(opt.Folder)&&Regex.IsMatch(user.Text,"下載")){string downloads=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");if(settings.SearchFolders.Any(f=>String.Equals(f,downloads,StringComparison.OrdinalIgnoreCase)))opt.Folder=downloads;}
    if(!String.IsNullOrEmpty(opt.Folder))FileOrganizer.CheckedRoot(opt.Folder);
    var task=await Engine().Plan(user.Text,opt.Folder,opt.Web,opt.Scripts,settings.Model,token,opt.Codex,opt.CodexModel,opt.SelectedNames);task.ConversationId=c.Id;SecureFiles.Save(AutonomousTasks.RecordPath(task.Id),task);c.PendingTaskId=task.Id;return Outcome(task,"計畫已產生，尚未執行。請查看任務卡片，確認後回覆「執行計畫」。","needs_input");
   }
   var current=Bound(c);
   if(call.Name=="task_status")return Outcome(current,"目前任務狀態："+current.Status+(IsRunning(current.Id)?"（背景處理中）":""),"completed");
   if(call.Name=="stop_task"){if(!Regex.IsMatch(user.Text,"停止|取消|先不要|暫停|別做"))throw new IOException("需要你明確要求停止任務。");Stop(current.Id);return Outcome(AutonomousTasks.Read(current.Id),"已發出停止要求；完成的步驟與結果會保留。","submitted");}
   if(IsRunning(current.Id))return Outcome(current,"這個任務已在佇列或執行中，沒有重複送出。","submitted");
   if(call.Name=="replan_task"){var next=await Engine().Replan(current,user.Text,token);return Outcome(next,"剩餘步驟已重新規劃，請核對後回覆「執行計畫」。","needs_input");}
   if(current.Status=="完成")return Outcome(current,"這個任務已完成，沒有重新執行。","completed");
   string reply=user.Text.Trim();bool suppliedLocation=false;
   if(String.IsNullOrEmpty(current.Folder)&&current.Steps.Any(s=>new[]{"organize","select_files","organize_selected"}.Contains(s.Kind))){string path=reply.Trim('"');if(Directory.Exists(path)){current.Folder=FileOrganizer.CheckedRoot(path);suppliedLocation=true;}else if(File.Exists(path)){if(current.Steps.Any(s=>s.Kind=="organize"))throw new IOException("目前計畫整理整個資料夾；若只處理這個檔案，請先要求重排為『只整理指定檔案』。");current.Folder=FileOrganizer.CheckedRoot(Path.GetDirectoryName(Path.GetFullPath(path)));current.SelectedNames=new List<string>{Path.GetFileName(path)};suppliedLocation=true;}if(suppliedLocation){AutonomousTasks.Validate(current);SecureFiles.Save(AutonomousTasks.RecordPath(current.Id),current);}}
   if(current.Status=="待核准"&&!Regex.IsMatch(reply,"^(?:執行計畫|確認執行|開始執行|執行任務|繼續任務|繼續|確認)[。！! ]*$"))return Outcome(current,suppliedLocation?"已更新任務位置，尚未執行。請查看計畫後回覆「執行計畫」。":"請先查看計畫；要執行時回覆「執行計畫」，修改則說明要調整的內容。","needs_input");
   current.UserReply=reply;
   var completion=Interlocked.Exchange(ref user.Completion,null);
   Enqueue(current,completion);return Outcome(current,"任務已排入背景佇列。你可收起聊天，稍後回來查看進度或補充資訊。","submitted");
  }
  public static ToolOutcome Outcome(AgentTask t,string text,string state){return new ToolOutcome{Success=true,AutonomousTaskId=t.Id,AutonomousState=state,Text=text+"\n"+t.Goal+"\n"+(t.Question??"")};}
  public void Enqueue(AgentTask task){Enqueue(task,null);}
  void Enqueue(AgentTask task,DiscordCompletion completion){lock(sync){if(disposed)throw new ObjectDisposedException("ChatTaskService");if(jobs.ContainsKey(task.Id))throw new IOException("任務已在執行中。");if(jobs.Count>=8)throw new IOException("背景佇列已達8個，請先完成或停止部分任務。");AutonomousTasks.Validate(task);AutonomousTasks.RequireCurrent(task);if(task.Status=="完成")throw new IOException("已完成任務不重跑。");var snapshot=SecureFiles.Json().Deserialize<AgentTask>(SecureFiles.Json().Serialize(task));snapshot.Status="排隊中";SecureFiles.Save(AutonomousTasks.RecordPath(snapshot.Id),snapshot);var job=new Job{Completion=completion,Task=snapshot,Stop=CancellationTokenSource.CreateLinkedTokenSource(SafetyPolicy.StopToken)};jobs.Add(task.Id,job);queue.Enqueue(job);BackgroundInference.Interrupt();task.Status="排隊中";if(!pumping){pumping=true;Pump();}}}
  async void Pump(){await Task.Yield();while(true){Job job;lock(sync){if(queue.Count==0){pumping=false;return;}job=queue.Dequeue();}
   var outcome=TaskOutcome.Incomplete;
   try{job.Stop.Token.ThrowIfCancellationRequested();Notify(job.Task,false);outcome=await Engine().RunWithOutcome(job.Task,reviewer,()=>Notify(job.Task,false),job.Stop.Token);
    if(job.Completion!=null&&!job.Stop.IsCancellationRequested)job.Completion.Finish(job.Task.Id,job.Run,job.Task.Status);
   }catch(Exception e){
    if(!(e is OperationCanceledException))outcome=TaskOutcome.Failed;
    Error=e.Message;try{var latest=AutonomousTasks.Read(job.Task.Id);if(latest.Status=="排隊中"){latest.Status=job.Stop.IsCancellationRequested?"已停止":"未完成";latest.Question=e.Message;SecureFiles.Save(AutonomousTasks.RecordPath(latest.Id),latest);}job.Task=latest;}catch(Exception io){Error=io.Message;}}finally{
    var notify=DesktopOutcome;
    if(job.Completion==null&&!job.Stop.IsCancellationRequested&&notify!=null){
     try{notify(job.Task.Id,job.Task.ConversationId,outcome);}
     catch(Exception e){Error="任務通知未顯示："+e.Message;}
    }
    lock(sync){jobs.Remove(job.Task.Id);}job.Stop.Dispose();Notify(job.Task,true);job.Done.TrySetResult(true);}}}
  void Notify(AgentTask task,bool terminal){try{if(Changed!=null)Changed(SecureFiles.Json().Deserialize<AgentTask>(SecureFiles.Json().Serialize(task)),terminal);}catch(Exception e){Error="任務通知未顯示："+e.Message;}}
  public string ActiveRun(string id){
   lock(sync){Job job;return jobs.TryGetValue(id,out job)?job.Run:null;}
  }
  public bool StopRun(string run){
   lock(sync){
    var job=jobs.Values.FirstOrDefault(j=>j.Run==run);
    if(disposed||job==null||job.Stop.IsCancellationRequested)return false;
    job.Stop.Cancel();
    return true;
   }
  }
  public string[] ActiveIds(){lock(sync){return jobs.Keys.ToArray();}}
  public Task Wait(string id){lock(sync){Job j;return jobs.TryGetValue(id,out j)?j.Done.Task:Task.FromResult(true);}}
  public void Stop(string id){lock(sync){Job j;if(jobs.TryGetValue(id,out j)){j.Stop.Cancel();return;}}var t=AutonomousTasks.Read(id);if(t.Status!="完成"){t.Status="已停止";t.Question="已停止；沒有執行新操作。";SecureFiles.Save(AutonomousTasks.RecordPath(id),t);Notify(t,true);}}
  public static int Recover(){int count=0;foreach(var t in AutonomousTasks.History()){if(new[]{"排隊中","執行中"}.Contains(t.Status)){t.Status="中斷，需確認後繼續";t.Question="上次工作階段中斷。請核對已完成結果，再決定是否繼續；未自動重做。";SecureFiles.Save(AutonomousTasks.RecordPath(t.Id),t);count++;}}return count;}
  public void Dispose(){lock(sync){disposed=true;foreach(var job in jobs.Values)job.Stop.Cancel();}}
 }
}
