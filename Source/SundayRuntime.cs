using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 // Contracts belong to Sunday. Providers and UI shells can be replaced independently.
 public interface ISundayModel {
  Task<ModelReply> Plan(Settings settings,Conversation conversation,object[] tools,Action<string,string> delta,CancellationToken token);
  Task<ModelReply> Continue(Settings settings,Conversation conversation,ToolCall call,ToolOutcome outcome,object[] tools,Action<string,string> delta,CancellationToken token);
  Task<ModelReply> Ground(Settings settings,ToolOutcome outcome,Action<string,string> delta,CancellationToken token);
  Task<string> Ask(Settings settings,ToolOutcome outcome,CancellationToken token);
 }
 public interface ISundayTools {
  object[] Offered(string text,bool pending);
  Task<ToolOutcome> Execute(ToolCall call,Conversation conversation,Message user,OperationHelp pending,CancellationToken token);
  Task Verify(ToolOutcome outcome,CancellationToken token);
 }
 public interface ISundayRunStore {
  void SaveConversation(Conversation conversation);
  void SaveRun(SundayRun run);
 }
 public class SundayRunEvent {
  public int Sequence{get;set;}public DateTime AtUtc{get;set;}public string State{get;set;}public string Tool{get;set;}public string Evidence{get;set;}
 }
 public class SundayRun {
  public string ExecutorTaskId{get;set;}public bool ResultVerified{get;set;}
  public string Id{get;set;}public string ConversationId{get;set;}public string UserMessageId{get;set;}public string ContinuesRunId{get;set;}
  public string State{get;set;}public string Model{get;set;}public string Engine{get;set;}public string Notice{get;set;}
  public DateTime StartedUtc{get;set;}public DateTime UpdatedUtc{get;set;}public int Steps{get;set;}
  public bool ModelAttempted{get;set;}public bool ModelComplete{get;set;}public bool Incomplete{get;set;}
  public List<SundayRunEvent> Events{get;set;}
  public SundayRun(){Id=Guid.NewGuid().ToString("N");Engine="local";State="queued";StartedUtc=DateTime.UtcNow;Events=new List<SundayRunEvent>();}
 }
 public class SundayRuntimeEvent {
  public string Kind{get;set;}public string Text{get;set;}public SundayRun Run{get;set;}
 }
 public sealed class LocalSundayRunStore:ISundayRunStore {
  public static string Folder{get{return Path.Combine(Storage.Root,"RuntimeTasks");}}
  public static SundayRun Read(string id){Guid parsed;if(!Guid.TryParseExact(id,"N",out parsed))throw new IOException("任務識別碼無效。");var run=SecureFiles.Load<SundayRun>(Path.Combine(Folder,id+".json"),128*1024);if(run==null||run.Id!=id)throw new IOException("無法核對核心任務紀錄。");return run;}
  public static void RequireVerifiedExecutor(string id,string providerId){if(String.IsNullOrEmpty(id))return;var run=Read(id);if(run.Engine!="codex"||run.ExecutorTaskId!=providerId||run.State!="completed"||!run.ResultVerified)throw new IOException("這個委派結果尚未通過核心核對，請先查看任務紀錄；未匯入檔案。");}
  public void SaveConversation(Conversation conversation){SecureFiles.NoLinks(Storage.Root);Storage.Save(conversation);}
  public void SaveRun(SundayRun run){Guid id;if(!Guid.TryParseExact(run.Id,"N",out id))throw new IOException("任務識別碼無效。");string path=Path.Combine(Folder,run.Id+".json");SecureFiles.NoLinks(path);SecureFiles.Save(path,run);}
  public int RecoverInterrupted(){
   if(!Directory.Exists(Folder))return 0;SecureFiles.NoLinks(Folder);int count=0;
   foreach(string file in Directory.EnumerateFiles(Folder,"*.json")){
    var run=SecureFiles.Load<SundayRun>(file,128*1024);
    if(run==null||run.Id!=Path.GetFileNameWithoutExtension(file))throw new IOException("任務紀錄無法核對，原檔已保留。");
    if(new[]{"queued","planning","executing","verifying","awaiting_review","connecting"}.Contains(run.State)){
     run.State="interrupted";run.Incomplete=true;run.Notice="上次工作階段中斷；保留執行紀錄，未自動重做操作。";run.UpdatedUtc=DateTime.UtcNow;
     if(run.Events==null)run.Events=new List<SundayRunEvent>();run.Events.Add(new SundayRunEvent{Sequence=run.Events.Count+1,AtUtc=run.UpdatedUtc,State=run.State});SaveRun(run);count++;
    }
   }return count;
  }
 }
 // Keep a possible context echo out of streamed bubbles, even across token boundaries.
 internal sealed class CandidateEcho {
  const string Label="可核對的候選資料";
  static readonly System.Text.RegularExpressions.Regex Header=new System.Text.RegularExpressions.Regex(
   Label+@"\s*[:：]\s*(?<fence>```(?:json)?\s*)?(?=$|\{\s*""(?:files|apps)""\s*:\s*(?:\[|null))");
  string pending="";
  bool streamed;
  internal string ToolContext;
  public string Push(string chunk){
   string text=pending+chunk;
   int cut=text.IndexOf(Label,StringComparison.Ordinal);
   int brace=ToolContext==null?-1:text.IndexOf('{');
   if(brace>=0&&(cut<0||brace<cut))cut=brace;
   if(cut<0){
    cut=text.Length;
    for(int n=Math.Min(Label.Length-1,text.Length);n>0;n--)
     if(text.EndsWith(Label.Substring(0,n),StringComparison.Ordinal)){cut-=n;break;}
   }
   while(cut>0&&(Char.IsWhiteSpace(text[cut-1])||"、，,；;：:".Contains(text[cut-1])))cut--;
   streamed|=cut>0;
   pending=text.Substring(cut);
   return text.Substring(0,cut);
  }
  public string Finish(){
   // An unlabelled tool response must match the actual payload for this turn.
   if(ToolContext!=null)pending=pending.Replace(ToolContext,"");
   string tail=Clean(pending,streamed);
   pending="";
   return tail;
  }
  // ContextBuilder clips long lists. A truncated tagged object ends at EOF.
  static int End(string text,int start){
   int depth=0;bool quoted=false;
   for(int i=start;i<text.Length;i++){
    char c=text[i];
    if(quoted&&c=='\\'){i++;continue;}
    if(c=='"')quoted=!quoted;
    if(quoted)continue;
    if(c=='{')depth++;
    if(c=='}'&&--depth==0)return i+1;
   }
   return text.Length;
  }
  public static string Clean(string text,bool streamed=false){
   for(var match=Header.Match(text);match.Success;match=Header.Match(text,match.Index)){
    int end=End(text,match.Index+match.Length);
    if(match.Groups["fence"].Success){
     int close=text.IndexOf("```",end,StringComparison.Ordinal);
     if(close>=0&&String.IsNullOrWhiteSpace(text.Substring(end,close-end)))end=close+3;
    }
    if(end<text.Length&&"。，；、".Contains(text[end]))end++;
    text=text.Remove(match.Index,end-match.Index);
    if(String.IsNullOrWhiteSpace(text.Substring(match.Index))){
     string prefix=text.Substring(0,match.Index).TrimEnd();
     string sentence=prefix.TrimEnd('、','，',',','；',';','：',':').TrimEnd();
     return (streamed||sentence.Length>0)&&sentence!=prefix?sentence+"。":sentence;
    }
   }
   return text;
  }
 }
 public sealed class SundayRuntime {
  readonly ISundayModel model;readonly ISundayTools tools;readonly ISundayRunStore store;readonly Action<Message,string> observe;int running;
  public SundayRuntime(ISundayModel model,ISundayTools tools,ISundayRunStore store,Action<Message,string> observe=null){if(model==null||tools==null||store==null)throw new ArgumentNullException();this.model=model;this.tools=tools;this.store=store;this.observe=observe;}
  public Task<SundayRun> Run(Settings settings,Conversation conversation,Message user,Action<SundayRuntimeEvent> notify,CancellationToken token){
   return RunCore(settings,conversation,user,notify,token,true);
  }
  internal Task<SundayRun> RunText(Settings settings,Conversation conversation,Message user,CancellationToken token){
   return RunCore(settings,conversation,user,null,token,false);
  }
  async Task<SundayRun> RunCore(Settings settings,Conversation conversation,Message user,Action<SundayRuntimeEvent> notify,CancellationToken token,bool allowTools){
   if(settings==null||conversation==null||user==null||user.Role!="user"||String.IsNullOrWhiteSpace(user.Text)||user.Text.Length>1000)throw new ArgumentException("請提供 1 至 1,000 字的使用者訊息。");
   if(Interlocked.CompareExchange(ref running,1,0)!=0)throw new InvalidOperationException("Sunday 正在處理上一個任務。");
   bool vision=VisionStore.HasImage(user);var run=new SundayRun{Engine=vision?"vision":"local",ConversationId=conversation.Id,UserMessageId=user.Id,Model=settings.Model};string answer="";bool answerIncomplete=false;Message lastOutcome=null;
   Action<string,string> emit=(kind,text)=>{if(notify!=null)notify(new SundayRuntimeEvent{Kind=kind,Text=text,Run=run});};
   Action<string,string,string> state=(value,notice,tool)=>{run.State=value;run.Notice=notice;run.UpdatedUtc=DateTime.UtcNow;run.Events.Add(new SundayRunEvent{Sequence=run.Events.Count+1,AtUtc=run.UpdatedUtc,State=value,Tool=tool,Evidence=lastOutcome==null||lastOutcome.LaunchEvidence==null?null:lastOutcome.LaunchEvidence.State});store.SaveRun(run);emit("state",notice);};
   Action save=()=>{store.SaveConversation(conversation);emit("changed",null);};
   Func<ToolOutcome,Message> record=result=>{var message=OutcomeMessage(result,run.Id);conversation.Messages.Add(message);if(message.LaunchEvidence!=null)conversation.PendingLaunchMessageId=message.Id;lastOutcome=message;save();return message;};
   var echo=new CandidateEcho();
   Action<string> append=text=>{if(text.Length>0){answer+=text;emit("text",text);}};
   Action<string,string> delta=(kind,chunk)=>{if(kind=="text")append(echo.Push(chunk));else emit("activity",kind);};
   Action reset=()=>{echo=new CandidateEcho();answer="";emit("reset",null);};
   try {
    token.ThrowIfCancellationRequested();var previous=conversation.Messages.LastOrDefault();
    if(previous!=null&&previous.Source=="tool"&&previous.Help!=null)run.ContinuesRunId=previous.RuntimeTaskId;
    state("queued","正在準備任務",null);
    if(conversation.Messages.Any(m=>m.Id==user.Id))throw new IOException("這則訊息已處理，未重複執行。");
    if(!conversation.IsMain&&conversation.Messages.Count==0)conversation.Title=user.Text.Substring(0,Math.Min(user.Text.Length,18)).Replace('\n',' ');
    user.RuntimeTaskId=run.Id;conversation.Messages.Add(user);save();
    if(!vision&&LocalTimeTool.Matches(user.Text)){
     run.Engine="local";run.Steps=1;
     state("executing","正在查詢本機時間",LocalTimeTool.Name);
     token.ThrowIfCancellationRequested();
     delta("text",LocalTimeTool.Read());
     state("completed","已讀取本機系統時間",LocalTimeTool.Name);
     return run;
    }
    var pending=OperationHelp.Pending(conversation.Messages);if(pending==null&&!vision&&observe!=null)observe(user,conversation.Id);
    object[] offered=allowTools&&settings.LocalToolsEnabled&&!vision?tools.Offered(user.Text,pending!=null):null;
    state("planning","正在理解需求並規劃",null);run.ModelAttempted=true;
    var reply=await model.Plan(settings,conversation,offered,delta,token);run.ModelComplete=Complete(reply);token.ThrowIfCancellationRequested();
    if(!vision&&reply.Calls.Count==0&&ActionEvidence.NeedsTool(conversation))throw new MissingActionCallException();
    while(reply.Calls.Count>0){
     if(!run.ModelComplete||reply.Finish!="tool_calls"||reply.Calls.Count!=1)throw new IOException("模型尚未完成單一步驟的規劃，本次步驟沒有執行。");
     if(run.Steps>=3){reset();state("incomplete","已達本次三步上限；尚未完成，請縮小要求後再試。",null);run.Incomplete=true;break;}
     var call=reply.Calls[0];if(!IsOffered(offered,call.Name))throw new IOException("模型選了本次未提供的工具，未執行。");
     token.ThrowIfCancellationRequested();reset();state("executing",call.Name=="search_files"?"正在搜尋檔名":"正在執行模型選擇的工具",call.Name);
     var outcome=await tools.Execute(call,conversation,user,pending,token);if(outcome==null)throw new IOException("工具沒有回傳可核對的結果。");run.Steps++;
     if(call.Name=="check_launch"){
      if(!outcome.Success){
       // A status question must never become a launch. Retry only an explicit open request.
       var intent=QuickCommand.Parse(user.Text);
       bool openRequested=intent!=null&&intent.Name=="open_app"&&
        !System.Text.RegularExpressions.Regex.IsMatch(user.Text,@"[嗎呢沒][。！!\s]*$");
       var openTool=openRequested?offered.FirstOrDefault(d=>ToolName(d)=="open_app"):null;
       offered=openTool==null?null:new[]{openTool};
       if(run.Steps>=3){state("incomplete","沒有可核對的啟動紀錄，本次未啟動程式。",null);break;}
       state("planning","正在重新確認操作需求",null);
       echo.ToolContext=LocalClient.ToolContext(outcome);
       reply=await model.Continue(settings,conversation,call,outcome,offered,delta,token);run.ModelComplete=Complete(reply);token.ThrowIfCancellationRequested();
       if(offered!=null&&reply.Calls.Count==0)throw new MissingActionCallException();
       continue;
      }
      run.ContinuesRunId=LaunchFlow.Bound(conversation).RuntimeTaskId;
     }
     // Persist the actual operation before any cancellable follow-up/model explanation.
     var saved=record(outcome);
     if(!String.IsNullOrEmpty(outcome.AutonomousTaskId)){state(outcome.AutonomousState??"needs_input",outcome.Text,null);break;}
     if(call.Name=="open_app"&&outcome.Success&&outcome.Help==null&&outcome.LaunchEvidence==null)throw new IOException("程式工具沒有提供啟動證據，無法確認操作完成。");
     if(outcome.LaunchEvidence!=null){
      state("verifying","正在確認程式啟動結果",call.Name);
      try{await tools.Verify(outcome,token);}finally{CopyOutcome(saved,outcome);save();}
     }
     if(outcome.LaunchEvidence!=null&&outcome.LaunchEvidence.State=="user_cancelled"){state("cancelled",outcome.LaunchEvidence.Detail,null);break;}
     if(outcome.Help!=null||!outcome.Success){
      state("planning","正在判斷缺少的資訊",null);
      try{using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){limit.CancelAfter(TimeSpan.FromSeconds(75));string question=CandidateEcho.Clean(await model.Ask(settings,outcome,limit.Token));if(!String.IsNullOrWhiteSpace(question)&&!ActionEvidence.ClaimsExecution(question))outcome.Text+="\n\nSunday："+SecureFiles.Clip(question,600);}}
      catch(OperationCanceledException){if(token.IsCancellationRequested)throw;outcome.Text+="\n模型追問逾時，請依上面的工具結果補充資訊。";}
      catch(Exception){outcome.Text+="\n模型暫時無法整理追問，請依上面的工具結果補充資訊。";}
      CopyOutcome(saved,outcome);save();state(outcome.Help!=null?"needs_input":"failed",outcome.Help!=null?"等待你補充或確認位置 · 下次回覆也會先由模型判斷":"本次操作未完成，請查看工具結果",null);break;
     }
     if(outcome.LaunchEvidence!=null){bool observed=LaunchFlow.Observed(outcome.LaunchEvidence);state(observed?"completed":LaunchFlow.NeedsInput(outcome.LaunchEvidence)?"needs_input":"unverified",LaunchFlow.Notice(outcome.LaunchEvidence),null);break;}
     if(outcome.Knowledge!=null&&outcome.Knowledge.Count>0){state("planning","正在根據文件回答",null);reply=await model.Ground(settings,outcome,delta,token);run.ModelComplete=reply.Finish=="stop";break;}
     if(call.Name!="list_apps"&&call.Name!="search_files"){state("completed","模型已判斷，工具結果與紀錄已保存",null);break;}
     if(run.Steps==3){state("incomplete","已完成查詢，但已達本次三步上限；後續操作尚未執行。",null);run.Incomplete=true;break;}
     state("planning","正在核對工具結果並決定下一步",null);reset();offered=settings.LocalToolsEnabled?tools.Offered(user.Text,false):null;
     echo.ToolContext=LocalClient.ToolContext(outcome);
     reply=await model.Continue(settings,conversation,call,outcome,offered,delta,token);run.ModelComplete=Complete(reply);token.ThrowIfCancellationRequested();
    }
    append(echo.Finish());
    if(run.State=="planning"){
     if(!vision&&ActionEvidence.ClaimsExecution(answer)){reset();throw new MissingActionCallException();}
     if(reply.Finish=="length"){answerIncomplete=true;state("incomplete","已達單次輸出上限，可請我縮短回答或接著說。",null);}
     else if(!run.ModelComplete||answer.Length==0){answerIncomplete=true;state("incomplete","這次沒有產生完整回答，可縮短問題後再試。",null);}
     else if(lastOutcome!=null&&RequiresExecution(user.Text)){state("incomplete","目前只完成查詢；要求的後續操作尚未執行。",null);answerIncomplete=true;}
     else state("completed",vision?"圖片分析已儲存 · 本輪未操作電腦":"已儲存 · 完整紀錄留在本機",null);
    }
   }catch(Exception error){
    run.Incomplete=true;answerIncomplete=true;
    string failure=token.IsCancellationRequested?"已停止或等待逾時；已完成的操作與證據已保留，未自動重做。":"未完成："+error.Message;
    if(error is MissingActionCallException){reset();record(new ToolOutcome{Text=error.Message});}
    else record(new ToolOutcome{Text=failure});
    state(token.IsCancellationRequested?"cancelled":"failed",failure,null);
   }finally{
    try{run.Incomplete=run.Incomplete||answerIncomplete||run.State=="failed"||run.State=="cancelled"||run.State=="incomplete";
     answer+=echo.Finish();
     if(answer.Length>0)conversation.Messages.Add(new Message("assistant"){Source=vision?"vision":null,Text=answer,Incomplete=run.Incomplete,RuntimeTaskId=run.Id});
     store.SaveConversation(conversation);store.SaveRun(run);emit("changed",null);
    }finally{Interlocked.Exchange(ref running,0);}
   }return run;
  }
  static bool Complete(ModelReply reply){return reply!=null&&(reply.Finish=="stop"||reply.Finish=="tool_calls");}
  static bool RequiresExecution(string text){var intent=QuickCommand.Parse(text);return intent!=null&&new[]{"open_app","open_file","reveal_file"}.Contains(intent.Name);}
  static bool IsOffered(object[] definitions,string name){return definitions!=null&&definitions.Any(d=>ToolName(d)==name);}
  static string ToolName(object d){var map=Storage.Json().Deserialize<Dictionary<string,object>>(Storage.Json().Serialize(d));return (string)((Dictionary<string,object>)map["function"])["name"];}
  public static Message OutcomeMessage(ToolOutcome result,string runId){var m=new Message("assistant"){Source="tool",RuntimeTaskId=runId};CopyOutcome(m,result);return m;}
  static void CopyOutcome(Message message,ToolOutcome result){message.AutonomousTaskId=result.AutonomousTaskId;message.Text=result.Text;message.Help=result.Help;message.LaunchedAppId=result.LaunchedAppId;message.LaunchProcessId=result.LaunchProcessId;message.LaunchEvidence=result.LaunchEvidence;message.Files=result.Files;message.Apps=result.Apps;message.Knowledge=result.Knowledge;message.TaskId=result.TaskId;}
 }
}
