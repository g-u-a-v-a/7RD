using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using WhaleDesk;
class FakeCodex:ICodexConnection {
 public event Action<string,object> Notification;public List<string> Methods=new List<string>();public Dictionary<string,object> Start;public bool Disposed,Hang,WrongProfile,Unauthenticated,NotReady,Failed;public string Stage;
 static object J(object x){return SecureFiles.Json().DeserializeObject(SecureFiles.Json().Serialize(x));}
 void Emit(string name,object p){var h=Notification;if(h!=null)h(name,J(p));}
 public Task<object> Call(string method,object p,CancellationToken t,int seconds=40){t.ThrowIfCancellationRequested();Methods.Add(method);object r=new{};
  if(method=="account/read")r=new{account=Unauthenticated?null:new{type="chatgpt",planType="plus"}};
  if(method=="model/list"){
   if(CodexJson.Text(J(p),"cursor")=="next")r=new{data=new[]{new{model="global",isDefault=true}}};
   else r=new{data=new[]{new{model=" "},new{model="first"}},nextCursor="next"};
  }
  if(method=="windowsSandbox/readiness")r=new{status=NotReady?"notConfigured":"ready"};
  if(method=="thread/start"){Start=CodexJson.Map(J(p));Stage=CodexJson.Text(Start,"cwd");r=new{thread=new{id="thread-test"},activePermissionProfile=new{id=WrongProfile?":danger-full-access":CodexJson.Text(Start,"permissions")},approvalPolicy="never",modelProvider="openai",cwd=Stage,runtimeWorkspaceRoots=new[]{Stage}};}
  if(method=="turn/start"){r=new{turn=new{id="turn-test"}};if(!Hang){if(CodexJson.Text(Start,"permissions")=="sunday-work")File.WriteAllText(Path.Combine(Stage,"answer.py"),"print(42)");Emit("item/agentMessage/delta",new{threadId="unrelated",itemId="x",delta="IGNORE"});Emit("item/completed",new{threadId="thread-test",turnId="turn-test",item=new{type="agentMessage",id="answer",text="已完成測試"}});Emit("thread/tokenUsage/updated",new{threadId="thread-test",tokenUsage=new{total=new{totalTokens=123}}});Emit("turn/completed",new{threadId="thread-test",turn=new{id="turn-test",status=Failed?"failed":"completed",error=new{message="fixture failure"}}});}}
  return Task.FromResult(J(r));
 }
 public void Dispose(){Disposed=true;}
}
class CodexTests {
 static List<string> log=new List<string>();static void Check(bool x,string m){if(!x)throw new Exception(m);log.Add("PASS: "+m);}static void Denied(Action f,string m){bool bad=false;try{f();}catch{bad=true;}Check(bad,m);}
 static Func<ActionReview,CancellationToken,Task<bool>> Yes=(r,t)=>Task.FromResult(true);
 static void ModelDenied(Action select,string message){
  try{select();}catch(IOException ex){Check(ex.Message.Length>0,message);return;}
  throw new Exception(message);
 }
 static async Task ModelSelection(){
  var choices=await CodexModelPolicy.ListModels(new FakeCodex(),CancellationToken.None);
  string global=CodexModelPolicy.ReadModel(new[]{"# model = 'ignored'","model = \"global\" # default","[profiles.test]","model='nested'"});
  Check(choices.Count==2&&global=="global"&&CodexModelPolicy.Select(choices,null,global).Id=="global","First load uses global model across pages, ignoring blank IDs");
  Check(CodexModelPolicy.ReadModel(new[]{"[profiles.test]","model='nested'"})==null&&CodexModelPolicy.Select(choices,null,null).Id=="global","No global setting uses server default, not profile");
  Check(CodexModelPolicy.Select(choices,"first",global)==choices[0],"Valid explicit selection overrides global");
  var refreshed=await CodexModelPolicy.ListModels(new FakeCodex(),CancellationToken.None);
  refreshed.Reverse();
  Check(CodexModelPolicy.Select(refreshed,"first",global)==refreshed[1],"Reconnect rebinds by ID after reorder");
  ModelDenied(()=>CodexModelPolicy.Select(choices,"missing",global),"Missing selection never switches to global");
  ModelDenied(()=>CodexModelPolicy.Select(choices,null,"missing"),"Missing global never switches to first");
  ModelDenied(()=>CodexModelPolicy.Select(new List<CodexChoice>(),null,null),"Empty catalog blocks selection");
  // Synthetic regression baseline only: a pinned comparison must never substitute a different model.
  choices.Add(new CodexChoice{Id="baseline"});
  Check(CodexModelPolicy.Select(choices,null,global).Id==global&&CodexModelPolicy.Select(choices,"baseline",global).Id=="baseline","Baseline requires an explicit pin");
  ModelDenied(()=>CodexModelPolicy.Select(refreshed,"baseline",global),"Unavailable regression baseline blocks comparison");
  Check(CodexModelPolicy.Select(choices.Take(1).ToList(),null,null).Id=="first","No preferences or default uses first valid model");
 }
 static async Task<bool> Fails(Func<Task> f){try{await f();return false;}catch{return true;}}
 static async Task Run(){SecureFiles.Home=Path.Combine(Path.GetTempPath(),"SundayCodexTests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(SecureFiles.Home);var service=new CodexTasks();var nofiles=new List<CodexFile>();
  await ModelSelection();
  var file=new CodexFile{Name="math.py",Text="print(1)",Hash=SecureFiles.HashText("print(1)")};CodexTasks.ValidateInput("分析","",new[]{file});Check(true,"Bounded source input accepted");
  Denied(()=>CodexTasks.ValidateInput("","",nofiles),"Empty requests rejected");Denied(()=>CodexTasks.ValidateInput("x","",new[]{file,file}),"Duplicate file names rejected");Denied(()=>CodexTasks.ValidateInput("x","",new[]{new CodexFile{Name="../secret.py",Text="",Hash=SecureFiles.HashText("")}}),"Input path traversal rejected");
  Denied(()=>CodexTasks.ValidateInput("x","",new[]{new CodexFile{Name="x.py",Text="changed",Hash=file.Hash}}),"Changed input hashes rejected");Denied(()=>CodexTasks.CheckSecrets("api_key = \"ABCDEFGHIJKLMNOPQRST\""),"API credential assignment blocked");Denied(()=>CodexTasks.CheckSecrets("Bearer ABCDEFGHIJKLMNOPQRSTUVWXYZ"),"Bearer credentials blocked");Denied(()=>CodexTasks.CheckSecrets("-----BEGIN PRIVATE KEY-----"),"Private keys blocked");
  CodexTasks.CheckSecrets("請解釋 OAuth 登入，不含任何憑證。");Check(true,"Ordinary authentication discussion allowed");Denied(()=>CodexTasks.DirectoryFor("../../Data"),"Task identifiers cannot traverse directories");
  var rejected=new FakeCodex();Check(await Fails(async()=>{await service.Run(rejected,"測試","",nofiles,"fixture",true,(r,t)=>Task.FromResult(false),null,CancellationToken.None);})&&rejected.Methods.Count==0,"Rejected review makes no account or inference call");
  var unauth=new FakeCodex{Unauthenticated=true};Check(await Fails(async()=>{await service.Run(unauth,"測試","",nofiles,"fixture",false,Yes,null,CancellationToken.None);})&&!unauth.Methods.Contains("thread/start"),"Missing ChatGPT login cannot start inference");
  var unsupported=new FakeCodex{NotReady=true};Check(await Fails(async()=>{await service.Run(unsupported,"測試","",nofiles,"fixture",true,Yes,null,CancellationToken.None);})&&!unsupported.Methods.Contains("thread/start"),"Unavailable sandbox cannot fall back to unrestricted execution");
  var wrong=new FakeCodex{WrongProfile=true};Check(await Fails(async()=>{await service.Run(wrong,"測試","",nofiles,"fixture",true,Yes,null,CancellationToken.None);})&&wrong.Disposed&&!wrong.Methods.Contains("turn/start"),"Unexpected permissions stop before inference");
  var advice=new FakeCodex();var a=await service.Run(advice,"分析","背景",new List<CodexFile>{file},"fixture",false,Yes,null,CancellationToken.None);Check(a.Status=="完成"&&a.Answer=="已完成測試"&&!a.Answer.Contains("IGNORE"),"Completed messages accepted; unrelated thread events ignored");Check(CodexJson.Array(advice.Start["environments"]).Length==0&&CodexJson.Get(advice.Start["config"],"features.shell_tool").Equals(false),"Advice explicitly disables environments and shell tools");Check(a.Usage.Contains("123"),"Token usage retained without estimating money");
  var dev=new FakeCodex();var d=await service.Run(dev,"開發","",new List<CodexFile>{file},"fixture",true,Yes,null,CancellationToken.None);Check(d.Files.Any(x=>x.Name=="answer.py")&&File.Exists(Path.Combine(dev.Stage,"math.py")),"Development uses source copies and collects text results");Check(CodexTasks.ReadResult(d,d.Files.Single(x=>x.Name=="answer.py"))=="print(42)","Results verified before import");File.WriteAllText(Path.Combine(dev.Stage,"answer.py"),"changed");Denied(()=>CodexTasks.ReadResult(d,d.Files.Single(x=>x.Name=="answer.py")),"Changed outputs rejected");Check(CodexTasks.List().Any(x=>x.Id==d.Id&&x.Answer=="已完成測試"),"Task history persisted after final answer");
  var failed=new FakeCodex{Failed=true};var f=await service.Run(failed,"測試","",nofiles,"fixture",false,Yes,null,CancellationToken.None);Check(f.Status=="未完成"&&f.Answer.Contains("fixture failure"),"Failed turn is not reported completed");
  var hang=new FakeCodex{Hang=true};using(var stop=new CancellationTokenSource(100)){Check(await Fails(async()=>{await service.Run(hang,"測試","",nofiles,"fixture",true,Yes,null,stop.Token);})&&hang.Disposed,"Cancellation disposes agent and its process tree");}
  SafetyPolicy.Save(new SafetySettings{ReadOnly=true});var ro=new FakeCodex();Check(await Fails(async()=>{await service.Run(ro,"測試","",nofiles,"fixture",false,Yes,null,CancellationToken.None);})&&ro.Methods.Count==0,"Sunday read-only blocks cloud sends");SafetyPolicy.Save(new SafetySettings{ScriptsEnabled=false});var disabled=new FakeCodex();Check(await Fails(async()=>{await service.Run(disabled,"測試","",nofiles,"fixture",true,Yes,null,CancellationToken.None);})&&disabled.Methods.Count==0,"Disabled scripts also block Codex development");
  Denied(()=>SafetyPolicy.Demand("cloud",ActionOrigin.LocalModel),"Local model cannot silently forward private context");Denied(()=>SafetyPolicy.Demand("write",ActionOrigin.ExternalAdvisor),"External advice does not grant broker write permission");
  string deny=SecureFiles.Json().Serialize(CodexConnection.DenyRequest(7,"item/commandExecution/requestApproval"));Check(deny.Contains("decline")&&!deny.Contains("accept"),"Agent escalation requests fail closed");string config=CodexConnection.Configuration();Check(config.Contains("keyring")&&config.Contains("sandbox = \"mxc\"")&&!config.Contains("danger-full-access")&&config.Contains("apps = false")&&config.Contains("plugins = false"),"Official credential storage and restricted configuration pinned");
 }
 static int Main(string[] args){try{Run().GetAwaiter().GetResult();}catch(Exception e){log.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],log);Console.WriteLine(String.Join("\n",log));return Environment.ExitCode;}
}
