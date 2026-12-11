using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using WhaleDesk;

class EngineConnection:ICodexConnection {
 public event Action<string,object> Notification;public List<string> Calls=new List<string>();public string Stage,Prompt;public bool Hang,Failed,ForeignTurn,EmptyAnswer,MissingTurn,Disconnected,Disposed,LoggedOut;public Action OnStart;
 static object Json(object value){return SecureFiles.Json().DeserializeObject(SecureFiles.Json().Serialize(value));}
 void Emit(string method,object value){var handler=Notification;if(handler!=null)handler(method,Json(value));}
 public Task<object> Call(string method,object value,CancellationToken token,int seconds=40){
  token.ThrowIfCancellationRequested();Calls.Add(method);object response=new{};
  if(method=="account/read")response=new{account=LoggedOut?null:new{type="chatgpt"}};
  if(method=="windowsSandbox/readiness")response=new{status="ready"};
  if(method=="thread/start"){var p=Json(value);Stage=CodexJson.Text(p,"cwd");response=new{thread=new{id="thread-engine"},activePermissionProfile=new{id=CodexJson.Text(p,"permissions")},approvalPolicy="never",modelProvider="openai",cwd=Stage,runtimeWorkspaceRoots=new[]{Stage}};}
  if(method=="turn/start"){
   Prompt=SecureFiles.Json().Serialize(value);response=new{turn=new{id=MissingTurn?"":"turn-engine"}};if(OnStart!=null)OnStart();
   if(Disconnected)Emit("sunday/disconnected",new{});
   else if(!Hang){
    if(ForeignTurn){Emit("item/completed",new{threadId="thread-engine",turnId="old-turn",item=new{type="agentMessage",id="foreign",text="FORGED_SUCCESS"}});Emit("turn/completed",new{threadId="thread-engine",turn=new{id="old-turn",status="completed"}});}
    if(!EmptyAnswer)Emit("item/completed",new{threadId="thread-engine",turnId="turn-engine",item=new{type="agentMessage",id="answer",text="已完成附件分析；fixture 測試結果。"}});
    File.WriteAllText(Path.Combine(Stage,"result.txt"),"verified output");
    Emit("turn/completed",new{threadId="thread-engine",turn=new{id="turn-engine",status=Failed?"failed":"completed",error=new{message="fixture failure"}}});
   }
  }
  return Task.FromResult(Json(response));
 }
 public void Dispose(){Disposed=true;}
}
class EngineStore:ISundayRunStore {
 public List<SundayRun> Runs=new List<SundayRun>();public Action<SundayRun> Hook;readonly LocalSundayRunStore disk=new LocalSundayRunStore();
 public void SaveConversation(Conversation conversation){disk.SaveConversation(conversation);}
 public void SaveRun(SundayRun run){if(Hook!=null)Hook(run);disk.SaveRun(run);Runs.Add(SecureFiles.Json().Deserialize<SundayRun>(SecureFiles.Json().Serialize(run)));}
}
class SundayTaskEngineTests {
 static List<string> report=new List<string>();static void Check(bool ok,string name){if(!ok)throw new Exception(name);report.Add("PASS: "+name);}
 static Func<ActionReview,CancellationToken,Task<bool>> Approve=(r,t)=>Task.FromResult(true);
 static SundayTaskRequest Request(){return new SundayTaskRequest{Question="測試委派",Draft="只使用測試資料",Model="fixture",Files=new List<SundayTaskFile>()};}
 static CodexTaskExecutor Provider(EngineConnection connection,Func<ActionReview,CancellationToken,Task<bool>> review=null){return new CodexTaskExecutor(review??Approve,t=>Task.FromResult<ICodexConnection>(connection));}
 static async Task Run(string root){
  SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);
  var connection=new EngineConnection();var store=new EngineStore();var engine=new SundayTaskEngine(store);var result=await engine.Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="completed"&&result.Run.ResultVerified&&result.Run.Engine=="codex","delegation uses shared runtime state and verifies completion");
  Check(store.Runs.Any(r=>r.State=="awaiting_review")&&store.Runs.Any(r=>r.State=="executing")&&store.Runs.Any(r=>r.State=="verifying"),"approval, execution and verification are distinct recorded states");
  var record=SecureFiles.Load<CodexTaskRecord>(Path.Combine(CodexTasks.DirectoryFor(result.Result.ProviderTaskId),"record.json"));
  Check(record.RuntimeTaskId==result.Run.Id&&record.TurnId=="turn-engine"&&record.ThreadId=="thread-engine","native task and core task link bidirectionally with exact turn evidence");
  Check(connection.Disposed&&result.Result.Files.Any(f=>f.Name=="result.txt"),"executor process ends before stable files are verified");
  Check(!Directory.Exists(SecureFiles.Area("Workspace/Projects")),"verified output is not automatically imported into user project");
  LocalSundayRunStore.RequireVerifiedExecutor(result.Run.Id,result.Run.ExecutorTaskId);Check(true,"verified core result permits separately reviewed import");bool wrongImport=false;try{LocalSundayRunStore.RequireVerifiedExecutor(result.Run.Id,Guid.NewGuid().ToString("N"));}catch(IOException){wrongImport=true;}Check(wrongImport,"import cannot pair a verified core record with another provider task");
  connection=new EngineConnection();result=await engine.Run(Provider(connection,(r,t)=>Task.FromResult(false)),Request(),null,CancellationToken.None);
  Check(result.Run.State=="cancelled"&&connection.Calls.Count==0&&connection.Disposed,"declined content preview sends no account or inference request and disposes connection");
  var original=Request();original.Files.Add(new SundayTaskFile{Name="original.txt",Text="APPROVED",Hash=SecureFiles.HashText("APPROVED")});connection=new EngineConnection();
  result=await engine.Run(Provider(connection,(r,t)=>{original.Question="MUTATED";original.Files[0].Text="SECRET_MUTATION";return Task.FromResult(true);}),original,null,CancellationToken.None);
  Check(!connection.Prompt.Contains("MUTATED")&&!connection.Prompt.Contains("SECRET_MUTATION")&&connection.Prompt.Contains("APPROVED"),"request and attachments are snapshotted before preview; caller mutation cannot alter transmitted content");
  connection=new EngineConnection{ForeignTurn=true,Failed=true};result=await engine.Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="failed"&&!result.Run.ResultVerified&&!result.Result.Answer.Contains("FORGED_SUCCESS"),"same-thread foreign turn cannot inject output or complete current task");
  connection=new EngineConnection{MissingTurn=true};result=await engine.Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="failed"&&connection.Disposed,"missing turn identity fails closed even with completion events");
  connection=new EngineConnection{EmptyAnswer=true};result=await engine.Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="failed"&&!result.Run.ResultVerified,"completed event without final answer is not accepted as a complete task");
  connection=new EngineConnection{Disconnected=true};result=await engine.Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="failed"&&connection.Disposed&&!result.Run.ResultVerified,"connection loss preserves failed state rather than completion");
  connection=new EngineConnection{LoggedOut=true};result=await engine.Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="failed"&&!connection.Calls.Contains("turn/start"),"missing login fails without silent local execution or inference");
  connection=new EngineConnection{Hang=true};using(var stop=new CancellationTokenSource(150)){result=await engine.Run(Provider(connection),Request(),null,stop.Token);}
  Check(result.Run.State=="cancelled"&&connection.Calls.Contains("turn/interrupt")&&connection.Disposed,"stop requests exact-turn interruption before disposing engine");
  Check(connection.Calls.Count(x=>x=="turn/start")==1,"cancelled delegation never auto-retries or starts a second turn");
  var tamper=new EngineStore{Hook=r=>{if(r.State=="verifying")File.WriteAllText(Path.Combine(CodexTasks.DirectoryFor(r.ExecutorTaskId),"stage","result.txt"),"tampered");}};connection=new EngineConnection();result=await new SundayTaskEngine(tamper).Run(Provider(connection),Request(),null,CancellationToken.None);
  Check(result.Run.State=="failed"&&!result.Run.ResultVerified,"modified result file fails independent core verification");
  bool failedImport=false;try{LocalSundayRunStore.RequireVerifiedExecutor(result.Run.Id,result.Run.ExecutorTaskId);}catch(IOException){failedImport=true;}Check(failedImport,"failed core verification also blocks later UI import");
  bool connected=false;var offline=new CodexTaskExecutor(Approve,t=>{connected=true;throw new IOException("offline fixture");});result=await engine.Run(offline,Request(),null,CancellationToken.None);
  Check(connected&&result.Run.State=="failed","optional executor outage is a recorded failure, without altering local settings");
  connected=false;var secret=Request();secret.Question="api_key = \"ABCDEFGHIJKLMNOPQRST\"";bool rejected=false;try{await engine.Run(offline,secret,null,CancellationToken.None);}catch(IOException){rejected=true;}
  Check(rejected&&!connected,"suspected credentials are blocked before opening the optional engine");
  SafetyPolicy.Save(new SafetySettings{ReadOnly=true});connected=false;result=await engine.Run(offline,Request(),null,CancellationToken.None);
  Check(!connected&&result.Run.State=="failed","read-only policy prevents cloud connection at the provider boundary");SafetyPolicy.Save(new SafetySettings());
  store=new EngineStore{Hook=r=>{if(r.State=="queued")throw new IOException("disk full");}};connected=false;try{await new SundayTaskEngine(store).Run(offline,Request(),null,CancellationToken.None);}catch(IOException){}
  Check(!connected,"failure to journal before delegation prevents cloud work");
  var gate=new TaskCompletionSource<ICodexConnection>();connection=new EngineConnection();var slow=new CodexTaskExecutor(Approve,t=>gate.Task);engine=new SundayTaskEngine(new EngineStore());var first=engine.Run(slow,Request(),null,CancellationToken.None);bool parallel=false;
  try{await engine.Run(slow,Request(),null,CancellationToken.None);}catch(IOException){parallel=true;}gate.SetResult(connection);await first;Check(parallel,"same coordinator rejects overlapping submissions");
  var interrupted=new SundayRun{Engine="codex",State="awaiting_review"};new LocalSundayRunStore().SaveRun(interrupted);new LocalSundayRunStore().RecoverInterrupted();
  Check(SecureFiles.Load<SundayRun>(Path.Combine(LocalSundayRunStore.Folder,interrupted.Id+".json")).State=="interrupted","restart marks unfinished cloud preview interrupted without resubmission");
 }
 static int Main(string[] args){try{Run(Path.GetFullPath(args[0])).GetAwaiter().GetResult();}catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[1],report);Console.WriteLine(String.Join("\n",report));return Environment.ExitCode;}
}
