using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

class DiscordCompletionTests : ITaskBrain, IAgentActions, IAgentVerifier {
 const string owner="123456789012345678";
 DiscordDelivery live;
 int attempts,modelCalls;
 string mode,body;
 TaskCompletionSource<bool> gate;
 public Task<string> Text(string instruction,string data,CancellationToken ct){
  modelCalls++;
  return Task.FromResult(instruction.StartsWith("只輸出 JSON")?
   "{\"steps\":[{\"kind\":\"analyze\",\"argument\":\"private\",\"path\":\"\"}]}":
   "{\"decision\":\"execute\",\"question\":\"\"}");
 }
 public async Task<string> Execute(AgentTask task,AgentStep step,string context,CancellationToken ct){
  await gate.Task;
  ct.ThrowIfCancellationRequested();
  if(mode=="failure")throw new IOException("fixture failure");
  step.EvidenceKind="model_answer";
  return "private result";
 }
 public Task Verify(AgentTask task,AgentStep step,CancellationToken ct){return Task.FromResult(true);}
 Task FakeSend(string text){
  Interlocked.Increment(ref attempts);body=text;
  if(mode=="send-error")throw new IOException("fake-secret-never-log");
  return Task.FromResult(true);
 }
 static void Check(bool value,string label){
  if(!value)throw new Exception(label);
  Console.WriteLine("PASS "+label);
 }
 static ToolCall Call(string name){return new ToolCall{Name=name,Arguments="{}"};}
 async Task Run(string path){
  SecureFiles.Home=path;Storage.Root=Path.Combine(path,"Data");Directory.CreateDirectory(Storage.Root);
  var settings=new Settings{AutoStartModel=false};Storage.SaveSettings(settings);
  int baseline=0;
  using(var service=new ChatTaskService(settings,(r,t)=>Task.FromResult(true),()=>this,b=>this)){
   foreach(string scenario in new[]{"unchecked","success","failure","stop","changed","revoked","offline","new-session","send-error"}){
    mode=scenario;attempts=modelCalls=0;body=null;gate=new TaskCompletionSource<bool>();
    var c=new Conversation();var ct=CancellationToken.None;
    var plan=await service.Execute(Call("create_task"),c,new Message{Role="user",Text="private goal"},ct);
    c.Messages.Add(SundayRuntime.OutcomeMessage(plan,null));
    string id=c.PendingTaskId;
    var original=live=new DiscordDelivery(Guid.NewGuid(),owner,FakeSend);
    var notice=mode=="unchecked"?null:new DiscordCompletion(id,()=>live);
    var user=new Message{Role="user",Text="執行計畫",Completion=notice};
    await service.Execute(Call("continue_task"),c,user,ct);
    string run=service.ActiveRun(id);
    if(run==null||attempts!=0||user.Completion!=null)throw new Exception("submission");
    if(mode=="changed")live=new DiscordDelivery(original.Session,"222222222222222222",FakeSend);
    if(mode=="revoked"||mode=="offline")live=null;
    if(mode=="new-session")live=new DiscordDelivery(Guid.NewGuid(),owner,FakeSend);
    if(mode=="stop")service.Stop(id);
    var done=service.Wait(id);gate.SetResult(true);await done;
    string status=AutonomousTasks.Read(id).Status;
    int expected=mode=="success"||mode=="send-error"?1:0;
    if(mode=="unchecked")baseline=modelCalls;
    Check(status==(mode=="failure"?"未完成":mode=="stop"?"已停止":"完成")&&attempts==expected&&
     (expected==0||(body==run+" 已完成"&&modelCalls==baseline)),mode);
    if(notice!=null&&status=="完成"){
     live=new DiscordDelivery(original.Session,owner,FakeSend);
     await Task.WhenAll(Enumerable.Range(0,8).Select(i=>notice.FinishAsync(id,run,status)));
     Check(attempts==expected,mode+" duplicate after reconnect");
    }
   }
  }
  var audit=String.Join("",Directory.GetFiles(Path.Combine(Storage.Root,"Audit"),"*.jsonl").Select(File.ReadAllText));
  Check(audit.Contains("discord-completion")&&!audit.Contains("fake-secret-never-log"),"local failure audit redacted");
 }
 static int Main(string[] args){
  try{new DiscordCompletionTests().Run(args[0]).GetAwaiter().GetResult();return 0;}
  catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
