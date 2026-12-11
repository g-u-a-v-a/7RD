using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace WhaleDesk {
 public class SundayTaskFile {public string Name{get;set;}public string Text{get;set;}public string Hash{get;set;}}
 public class SundayTaskRequest {
  public string Question{get;set;}public string Draft{get;set;}public string Model{get;set;}public bool Develop{get;set;}public List<SundayTaskFile> Files{get;set;}
  public SundayTaskRequest(){Files=new List<SundayTaskFile>();}
  public SundayTaskRequest Snapshot(){if(Files==null||Files.Any(f=>f==null))throw new IOException("附件清單無效。");return new SundayTaskRequest{Question=Question,Draft=Draft,Model=Model,Develop=Develop,Files=Files.Select(f=>new SundayTaskFile{Name=f.Name,Text=f.Text,Hash=f.Hash}).ToList()};}
 }
 public class SundayTaskProgress {public string State{get;set;}public string Text{get;set;}public string ProviderTaskId{get;set;}}
 public class SundayTaskResult {public string ProviderTaskId{get;set;}public string Status{get;set;}public string Answer{get;set;}public List<WorkArtifact> Files{get;set;}public string Evidence{get;set;}}
 public interface ISundayTaskExecutor {
  string Engine{get;}
  void Validate(SundayTaskRequest request);
  Task<SundayTaskResult> Execute(string runtimeId,SundayTaskRequest request,Action<SundayTaskProgress> progress,CancellationToken token);
  Task Verify(SundayTaskResult result,CancellationToken token);
 }
 public class SundayDelegatedTask {public SundayRun Run{get;set;}public SundayTaskResult Result{get;set;}}
 public sealed class SundayTaskEngine {
  readonly ISundayRunStore store;int active;
  public SundayTaskEngine(ISundayRunStore store){this.store=store;}
  public async Task<SundayDelegatedTask> Run(ISundayTaskExecutor executor,SundayTaskRequest input,Action<SundayRuntimeEvent> notify,CancellationToken token){
   if(executor==null||input==null)throw new ArgumentNullException();
   var request=input.Snapshot();executor.Validate(request);
   if(Interlocked.CompareExchange(ref active,1,0)!=0)throw new IOException("上一個委派任務尚未結束。");
   var run=new SundayRun{Engine=executor.Engine,Model=request.Model};var result=new SundayDelegatedTask{Run=run};object gate=new object();
   Action<string,string,string> state=(value,notice,evidence)=>{lock(gate){run.State=value;run.Notice=notice;run.UpdatedUtc=DateTime.UtcNow;run.Events.Add(new SundayRunEvent{Sequence=run.Events.Count+1,AtUtc=run.UpdatedUtc,State=value,Evidence=evidence});store.SaveRun(run);}if(notify!=null)notify(new SundayRuntimeEvent{Kind="state",Text=notice,Run=run});};
   try{
    token.ThrowIfCancellationRequested();state("queued","正在準備委派任務",null);
    result.Result=await executor.Execute(run.Id,request,p=>{
     if(!String.IsNullOrEmpty(p.ProviderTaskId)){Guid id;if(!Guid.TryParseExact(p.ProviderTaskId,"N",out id))throw new IOException("執行引擎回傳無效任務識別碼。");lock(gate){run.ExecutorTaskId=p.ProviderTaskId;store.SaveRun(run);}}
     if(new[]{"awaiting_review","connecting","executing"}.Contains(p.State)){if(p.State=="executing"){run.ModelAttempted=true;run.Steps=1;}state(p.State,p.Text,null);}
     else if(p.State=="text"&&notify!=null)notify(new SundayRuntimeEvent{Kind="text",Text=p.Text,Run=run});
    },token);
    token.ThrowIfCancellationRequested();
    if(result.Result==null||result.Result.ProviderTaskId!=run.ExecutorTaskId)throw new IOException("執行引擎的任務結果與委派紀錄不符。");
    run.ModelComplete=result.Result.Status=="completed";
    if(!run.ModelComplete){state(result.Result.Status=="cancelled"?"cancelled":"failed","Codex 未完整完成任務，已保存可取得的結果。",null);}
    else {state("verifying","正在核對任務結果與附件完整性",null);await executor.Verify(result.Result,token);token.ThrowIfCancellationRequested();run.ResultVerified=true;state("completed","委派結果與檔案完整性已核對；實際測試及限制請查看回答。",result.Result.Evidence);}
   }catch(Exception e){state(token.IsCancellationRequested||e is OperationCanceledException?"cancelled":"failed",token.IsCancellationRequested||e is OperationCanceledException?"委派任務已停止；已保存紀錄，不會自動重新送出。":"委派未完成："+e.Message,null);}
   finally{try{run.Incomplete=run.State!="completed";store.SaveRun(run);}finally{Interlocked.Exchange(ref active,0);}}
   return result;
  }
 }
 public sealed class CodexTaskExecutor:ISundayTaskExecutor {
  readonly Func<CancellationToken,Task<ICodexConnection>> connect;readonly Func<ActionReview,CancellationToken,Task<bool>> review;
  public string Engine{get{return "codex";}}
  public CodexTaskExecutor(Func<ActionReview,CancellationToken,Task<bool>> review,Func<CancellationToken,Task<ICodexConnection>> connect=null){this.review=review;this.connect=connect??Connect;}
  static async Task<ICodexConnection> Connect(CancellationToken token){var c=new CodexConnection();try{await c.Start(token);return c;}catch{c.Dispose();throw;}}
  static List<CodexFile> Files(SundayTaskRequest r){return r.Files.Select(f=>new CodexFile{Name=f.Name,Text=f.Text,Hash=f.Hash}).ToList();}
  public static SundayTaskRequest Request(string question,string draft,List<CodexFile> files,string model,bool develop){return new SundayTaskRequest{Question=question,Draft=draft,Model=model,Develop=develop,Files=files.Select(f=>new SundayTaskFile{Name=f.Name,Text=f.Text,Hash=f.Hash}).ToList()};}
  public void Validate(SundayTaskRequest request){CodexTasks.ValidateInput(request.Question,request.Draft,Files(request));if(String.IsNullOrWhiteSpace(request.Model)||request.Model.Length>100)throw new IOException("請先連線並選擇可用的 Codex 模型。");}
  public async Task<SundayTaskResult> Execute(string runtimeId,SundayTaskRequest request,Action<SundayTaskProgress> progress,CancellationToken token){
   Validate(request);SafetyPolicy.Demand("cloud",ActionOrigin.UserInterface);if(request.Develop)SafetyPolicy.Demand("script",ActionOrigin.UserInterface);
   progress(new SundayTaskProgress{State="connecting",Text="正在連接可選的 Codex 執行引擎"});
   using(var connection=await connect(token)){
    var task=await new CodexTasks().Run(connection,request.Question,request.Draft,Files(request),request.Model,request.Develop,async(r,t)=>{progress(new SundayTaskProgress{State="awaiting_review",Text="等待核對本次送出的內容與附件"});return review!=null&&await review(r,t);},text=>progress(new SundayTaskProgress{State="text",Text=text}),token,(id)=>progress(new SundayTaskProgress{State="executing",Text="Codex 正在處理本次任務",ProviderTaskId=id}),runtimeId);
    return new SundayTaskResult{ProviderTaskId=task.Id,Status=task.Status=="完成"?"completed":task.Status=="已停止"?"cancelled":"failed",Answer=task.Answer,Files=task.Files};
   }
  }
  public Task Verify(SundayTaskResult result,CancellationToken token){
   token.ThrowIfCancellationRequested();string dir=CodexTasks.DirectoryFor(result.ProviderTaskId);var saved=SecureFiles.Load<CodexTaskRecord>(Path.Combine(dir,"record.json"),1024*1024);
   if(saved.Id!=result.ProviderTaskId||saved.Status!="完成"||String.IsNullOrEmpty(saved.TurnId)||String.IsNullOrEmpty(saved.ThreadId)||saved.Answer!=result.Answer)throw new IOException("Codex 完成紀錄與回傳結果不符。");
   if(result.Files==null||saved.Files==null||result.Files.Count!=saved.Files.Count)throw new IOException("Codex 結果檔案清單不符。");
   foreach(var file in result.Files){token.ThrowIfCancellationRequested();if(!saved.Files.Any(f=>f.Name==file.Name&&f.Sha256==file.Sha256&&f.Bytes==file.Bytes))throw new IOException("Codex 檔案證據不符。");CodexTasks.ReadResult(saved,file);}
   if(String.IsNullOrWhiteSpace(result.Answer))throw new IOException("Codex 雖回報結束，但沒有最終回答，結果仍需核對。");
   result.Evidence="codex_result_verified";return Task.FromResult(0);
  }
 }
}
