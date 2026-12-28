using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

class SundayRuntimeTests {
 static readonly List<string> report=new List<string>();
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);report.Add("PASS: "+name);}
 static ModelReply Call(string name="open_app"){return new ModelReply{Finish="tool_calls",Calls=new List<ToolCall>{new ToolCall{Name=name,Arguments=name=="open_app"?"{\"name\":\"Probe\"}":"{}"}}};}
 static ToolOutcome Launched(string state="requested"){return new ToolOutcome{Success=true,Text="Windows accepted fixture",LaunchedAppId="fixture",LaunchProcessId=123,LaunchEvidence=new LaunchEvidence{State=state}};}
 static Message User(string text="開啟Probe"){return new Message{Role="user",Text=text};}
 class Model:ISundayModel {
  public ToolOutcome Followup;public object[] Offered;public int Calls;public Func<Task<ModelReply>> Next=()=>Task.FromResult(Call());public Action Before;public string Text;public bool Split;public int Questions;
  async Task<ModelReply> Reply(Action<string,string> delta){Calls++;if(Before!=null)Before();if(Split){foreach(char ch in Text)delta("text",ch.ToString());}else if(Text!=null)delta("text",Text);return await Next();}
  public Task<ModelReply> Plan(Settings s,Conversation c,object[] t,Action<string,string> d,CancellationToken ct){return Reply(d);}
  public Task<ModelReply> Continue(Settings s,Conversation c,ToolCall call,ToolOutcome o,object[] t,Action<string,string> d,CancellationToken ct){Followup=o;Offered=t;return Reply(d);}
  public Task<ModelReply> Ground(Settings s,ToolOutcome o,Action<string,string> d,CancellationToken ct){return Reply(d);}
  public Task<string> Ask(Settings s,ToolOutcome o,CancellationToken ct){Questions++;return Task.FromResult("請提供位置或確認候選程式。");}
 }
 class Broker:ISundayTools {
  public int Executions,Verifications;public OperationHelp Pending;public Func<ToolOutcome> Result=()=>Launched();public Func<ToolOutcome,CancellationToken,Task> VerifyResult=(r,t)=>{r.LaunchEvidence.State="window_observed";return Task.FromResult(0);};
  public object[] Offered(string text,bool pending){return ToolDefinitions.ForRequest(text,pending).Concat(new[]{LaunchFlow.Definition()}).ToArray();}
  public Task<ToolOutcome> Execute(ToolCall call,Conversation c,Message user,OperationHelp pending,CancellationToken ct){if(call.Name=="check_launch")return Task.FromResult(LaunchFlow.Recheck(c));Executions++;Pending=pending;return Task.FromResult(Result());}
  public Task Verify(ToolOutcome result,CancellationToken ct){Verifications++;return VerifyResult(result,ct);}
 }
 class Store:ISundayRunStore {
  public bool FailBeforeExecute;public List<SundayRun> Saved=new List<SundayRun>();
  public void SaveConversation(Conversation c){}
  public void SaveRun(SundayRun r){if(FailBeforeExecute&&r.State=="executing")throw new IOException("fixture disk unavailable");Saved.Add(Storage.Json().Deserialize<SundayRun>(Storage.Json().Serialize(r)));}
 }
 static Settings settings=new Settings{AutoStartModel=false,SearchFolders=new List<string>(),ExtraApps=new List<string>()};
 static async Task Echo(string raw,string expected,string label){
  var model=new Model{Text=raw,Split=true,Next=()=>Task.FromResult(new ModelReply{Finish="stop"})};
  var c=new Conversation();
  string visible="";
  var run=await new SundayRuntime(model,new Broker(),new Store()).Run(settings,c,User("測試"),e=>{
   if(e.Kind=="text")visible+=e.Text;
  },CancellationToken.None);
  Check(run.State=="completed"&&visible==expected&&c.Messages.Last().Text==expected,label);
 }
 static async Task EchoChecks(){
  var follow=new Model{Split=true,Text=""};
  follow.Before=()=>{if(follow.Calls==2)follow.Text=@"找到候選。{""success"":true,""text"":""fixture"",""apps"":[],""files"":[]}";};
  follow.Next=()=>Task.FromResult(follow.Calls==1?Call("list_apps"):new ModelReply{Finish="stop"});
  var broker=new Broker{Result=()=>new ToolOutcome{Success=true,Text="fixture"}};
  string visible="";
  await new SundayRuntime(follow,broker,new Store()).Run(settings,new Conversation(),User("列出程式"),e=>{
   if(e.Kind=="text")visible+=e.Text;
  },CancellationToken.None);
  Check(visible=="找到候選。","exact tool continuation payload stays internal");
  const string json="{\"files\":[],\"apps\":[]}",tag="可核對的候選資料：";
  await Echo("測試完成。"+tag+json,"測試完成。","split internal echo absent from stream and history");
  await Echo("完成。"+tag,"完成。","truncated header leaves no dangling label");
  await Echo("完成。"+tag+"```json\n"+json+"\n```","完成。","tagged fenced candidates removed");
  await Echo("完成， "+tag+json+"。","完成。","no dangling separator");
  await Echo("前。"+tag+"{\"apps\":[{\"Name\":\"}\\\"{\"}],\"files\":null}。後。","前。後。","nested candidates preserve following prose");
  await Echo("完成。\n"+tag+"{\"files\":[{\"Path\":\"合成","完成。","clipped candidate list");
  string code="JSON 範例：\n```json\n"+json+"\n```";
  await Echo(code,code,"ordinary JSON code preserved");
  await Echo(tag+"{\"example\":1}",tag+"{\"example\":1}","marker alone does not remove unrelated JSON");
  var c=new Conversation();
  c.Messages.Add(User("合成輸入"));
  var tool=SundayRuntime.OutcomeMessage(new ToolOutcome{Text="合成結果"},"fixture");
  c.Messages.Add(tool);c.Messages.Add(User("測試"));
  Check(!Storage.Json().Serialize(ContextBuilder.Build(c,settings)).Contains(tag),"empty candidates omitted from model history");
  tool.Apps.Add(new AppEntry{Name="合成程式"});
  Check(Storage.Json().Serialize(ContextBuilder.Build(c,settings)).Contains(tag),"nonempty candidates remain available to model");
 }
 static async Task LaunchChecks(string root){
  var c=new Conversation();var broker=new Broker();var model=new Model();
  model.Next=()=>Task.FromResult(model.Calls==1?Call("check_launch"):Call());
  var runtime=new SundayRuntime(model,broker,new Store());
  var run=await runtime.Run(settings,c,User("幫我開啟Probe"),null,CancellationToken.None);
  Check(model.Followup!=null&&!model.Followup.Success&&model.Followup.Text.Contains("open_app")&&model.Followup.LaunchEvidence==null,"missing launch returns corrective tool feedback without evidence");
  Check(model.Offered.Length==1&&Storage.Json().Serialize(model.Offered).Contains("open_app")&&run.State=="completed"&&run.Steps==2&&broker.Executions==1&&broker.Verifications==1,"model corrects check_launch to one verified open_app in the same turn");
  Check(c.Messages.Count==2&&c.Messages.Last().LaunchEvidence!=null,"internal correction stays out of chat");
  var original=c.Messages.Last().LaunchEvidence;original.TargetPath=Path.Combine(root,"Probe.exe");original.ProcessId=123;
  model.Next=()=>Task.FromResult(Call("check_launch"));
  var check=await runtime.Run(settings,c,User("開好了嗎"),null,CancellationToken.None);
  Check(check.State=="completed"&&check.ContinuesRunId==run.Id&&broker.Executions==1&&broker.Verifications==2&&c.Messages.Last().LaunchEvidence.ProcessId==123,"bound recheck verifies the original process without another launch");
  foreach(string question in new[]{"開好了嗎","啟動了嗎"}){
   model=new Model();model.Next=()=>Task.FromResult(model.Calls==1?Call("check_launch"):new ModelReply{Finish="stop"});
   model.Before=()=>{if(model.Calls==2)model.Text="目前沒有啟動紀錄，無法核對。";};
   var status=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(question),null,CancellationToken.None);
   Check(status.State=="completed"&&model.Calls==2&&model.Offered==null&&broker.Executions==1,"unbound status question can only receive a text response: "+question);
  }
 }
 static async Task Run(string root){
  SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);await EchoChecks();await LaunchChecks(root);
  var model=new Model();var broker=new Broker();var store=new Store();var c=new Conversation();
  var runtime=new SundayRuntime(model,broker,store);var run=await runtime.Run(settings,c,User(),null,CancellationToken.None);
  Check(run.State=="completed"&&broker.Executions==1&&broker.Verifications==1&&model.Calls==1,"headless core completes model -> tool -> verification without WPF or Codex");
  Check(store.Saved.Any(x=>x.State=="executing")&&store.Saved.Any(x=>x.State=="verifying")&&c.Messages.Last().LaunchEvidence.State=="window_observed","separate executing and verifying transitions preserve structured evidence");
  broker=new Broker{VerifyResult=(r,t)=>Task.FromResult(0)};runtime=new SundayRuntime(new Model(),broker,new Store());run=await runtime.Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="unverified"&&broker.Executions==1,"accepted request without a window is never marked completed");
  broker=new Broker{Result=()=>Launched("exited"),VerifyResult=(r,t)=>Task.FromResult(0)};run=await new SundayRuntime(new Model(),broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="unverified","quick exit or launcher hand-off remains unverified instead of assumed success");
  broker=new Broker{Result=()=>new ToolOutcome{Success=true,Text="done"}};run=await new SundayRuntime(new Model(),broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="failed"&&run.Notice.Contains("證據"),"launch provider cannot claim completion without structured evidence");
  model=new Model{Text="已開啟Probe",Next=()=>Task.FromResult(new ModelReply{Finish="stop"})};broker=new Broker();c=new Conversation();run=await new SundayRuntime(model,broker,new Store()).Run(settings,c,User(),null,CancellationToken.None);
  Check(run.State=="failed"&&broker.Executions==0&&c.Messages.Last().Source=="tool"&&!c.Messages.Any(x=>x.Text=="已開啟Probe"),"core rejects prose-only action claims independently of model provider");
  model=new Model{Next=()=>{throw new IOException("model offline");}};broker=new Broker();run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="failed"&&broker.Executions==0,"model outage never triggers direct tool fallback");
  model=new Model{Next=()=>Task.FromResult(Call("write_workspace_file"))};broker=new Broker();run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="failed"&&broker.Executions==0,"tool outside this request's offered capabilities is rejected by core");
  model=new Model{Next=()=>{var r=Call();r.Finish="length";return Task.FromResult(r);}};broker=new Broker();run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="failed"&&broker.Executions==0,"truncated plan cannot execute an action");
  model=new Model{Next=()=>{var r=Call();r.Calls.Add(r.Calls[0]);return Task.FromResult(r);}};broker=new Broker();run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="failed"&&broker.Executions==0,"multiple calls cannot bypass single-step execution contract");
  model=new Model{Next=()=>Task.FromResult(Call("list_apps"))};broker=new Broker{Result=()=>new ToolOutcome{Success=true,Text="candidates"}};run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="incomplete"&&broker.Executions==3&&model.Calls==3,"repeated queries stop at three steps and do not claim task completion");
  int queries=0;model=new Model();model.Next=()=>{queries++;if(queries==1)return Task.FromResult(Call("list_apps"));model.Text="候選程式如下";return Task.FromResult(new ModelReply{Finish="stop"});};model.Before=()=>{if(queries==1)model.Text="候選程式如下";};broker=new Broker{Result=()=>new ToolOutcome{Success=true,Text="candidates"}};run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User("列出程式"),null,CancellationToken.None);
  Check(run.State=="completed"&&broker.Executions==1,"listing-only request can complete after returning candidates without launching");
  model=new Model();broker=new Broker{Result=()=>new ToolOutcome{Help=new OperationHelp{Kind="app",Query="Probe"},Text="找不到程式"}};c=new Conversation();runtime=new SundayRuntime(model,broker,new LocalSundayRunStore());run=await runtime.Run(settings,c,User(),null,CancellationToken.None);string parent=run.Id;
  Check(run.State=="needs_input"&&model.Questions==1&&c.Messages.Last().Help!=null,"missing target enters structured help and asks model to explain");
  model.Next=()=>Task.FromResult(Call("resolve_help"));broker.Result=()=>new ToolOutcome{Success=true,Help=new OperationHelp{Kind="app",Query="Probe",Stage="confirm"},Text="請確認位置"};run=await runtime.Run(settings,c,User(@"C:\Probe.exe"),null,CancellationToken.None);
  Check(run.State=="needs_input"&&run.ContinuesRunId==parent&&broker.Pending.Query=="Probe","follow-up runs retain explicit link to previous help without treating preview as completion");
  broker.Result=()=>Launched();run=await runtime.Run(settings,c,User("確認"),null,CancellationToken.None);
  Check(run.State=="completed"&&c.Messages.Last().RuntimeTaskId==run.Id,"confirmed continuation uses the same execution and verification flow");
  var reloaded=Storage.LoadChats().Single(x=>x.Id==c.Id);Check(reloaded.Messages.Last().LaunchEvidence.State=="window_observed"&&reloaded.Messages.Last().RuntimeTaskId==run.Id,"new task identity and evidence survive existing chat storage format");
  model.Next=()=>Task.FromResult(Call("open_app"));broker.Pending=new OperationHelp();await runtime.Run(settings,new Conversation(),User(),null,CancellationToken.None);Check(broker.Pending==null,"new conversation does not inherit pending confirmation");
  using(var cancel=new CancellationTokenSource()){
   model=new Model{Before=()=>cancel.Cancel()};broker=new Broker();run=await new SundayRuntime(model,broker,new Store()).Run(settings,new Conversation(),User(),null,cancel.Token);
   Check(run.State=="cancelled"&&broker.Executions==0,"stop during model planning prevents tool execution");
  }
  using(var cancel=new CancellationTokenSource()){
   broker=new Broker{VerifyResult=(r,t)=>{cancel.Cancel();t.ThrowIfCancellationRequested();return Task.FromResult(0);}};c=new Conversation();
   run=await new SundayRuntime(new Model(),broker,new LocalSundayRunStore()).Run(settings,c,User(),null,cancel.Token);
   var saved=Storage.LoadChats().Single(x=>x.Id==c.Id);
   Check(run.State=="cancelled"&&broker.Executions==1&&saved.Messages.Any(x=>x.LaunchEvidence!=null&&x.LaunchEvidence.State=="requested")&&saved.Messages.Last().RuntimeTaskId==run.Id,"stop during verification preserves actual launch evidence and never repeats action");
  }
  broker=new Broker();run=await new SundayRuntime(new Model(),broker,new Store{FailBeforeExecute=true}).Run(settings,new Conversation(),User(),null,CancellationToken.None);
  Check(run.State=="failed"&&broker.Executions==0,"journal failure before action blocks execution");
  var gate=new TaskCompletionSource<ModelReply>();model=new Model{Next=()=>gate.Task};broker=new Broker();runtime=new SundayRuntime(model,broker,new Store());var first=runtime.Run(settings,new Conversation(),User(),null,CancellationToken.None);bool blocked=false;
  try{await runtime.Run(settings,new Conversation(),User(),null,CancellationToken.None);}catch(InvalidOperationException){blocked=true;}gate.SetResult(Call());await first;
  Check(blocked&&broker.Executions==1,"concurrent request cannot race or duplicate execution in one runtime");
  var disk=new LocalSundayRunStore();var interrupted=new SundayRun{State="executing",ConversationId=Guid.NewGuid().ToString("N")};disk.SaveRun(interrupted);var waiting=new SundayRun{State="needs_input"};disk.SaveRun(waiting);
  Check(disk.RecoverInterrupted()==1&&disk.RecoverInterrupted()==0,"restart marks interrupted task once without replaying operations");
  Check(SecureFiles.Load<SundayRun>(Path.Combine(LocalSundayRunStore.Folder,waiting.Id+".json")).State=="needs_input","restart preserves waiting-for-user state");
  Check(!typeof(SundayRuntime).GetFields(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Any(f=>f.FieldType.FullName.StartsWith("System.Windows")),"core owns no WPF objects");
 }
 static int Main(string[] args){try{Run(Path.GetFullPath(args[0])).GetAwaiter().GetResult();}catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[1],report);foreach(string line in report)Console.WriteLine(line);return Environment.ExitCode;}
}
