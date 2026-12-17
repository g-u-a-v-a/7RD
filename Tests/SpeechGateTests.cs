using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WhaleDesk;
using Lab=SpeechGatePreview;

class SpeechGateTests {
 const string marker="only-in-memory-9384",context="synthetic-source-1298";
 static DateTimeOffset time;
 static TimeSpan ticks;
 static Guid desktop;
 static SpeechGate gate;
 static string root;
 static void Check(bool ok){if(!ok)throw new Exception("assertion failed");}
 static void Reset(bool enabled=true,Func<string,bool> scan=null,Func<bool> available=null){
  if(gate!=null)gate.Dispose();
  if(SafetyPolicy.StopToken.IsCancellationRequested)SafetyPolicy.Resume();
  SecureFiles.Home=Path.Combine(root,Guid.NewGuid().ToString("N"));
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);
  time=new DateTimeOffset(2026,12,17,12,0,0,TimeSpan.FromHours(8));ticks=TimeSpan.Zero;
  desktop=Guid.NewGuid();
  gate=new SpeechGate(desktop,()=>time,()=>ticks,scan,available);
  if(enabled)gate.SetEnabled(true);
 }
 static void Advance(int seconds){ticks+=TimeSpan.FromSeconds(seconds);time=time.AddSeconds(seconds);gate.Recheck();}
 static bool Offer(string text=marker,string bg=context,int tokens=20,int age=0){
  var run=Lab.Run(time,age);return gate.Submit(run,run.Candidate,desktop,text,bg,tokens);
 }
 static SpeechDraft Queue(){Check(Offer());return gate.Pending;}
 static bool Click(SpeechDraft d){return gate.Approve(d,desktop);}
 static void Test(string code,Action test){
  Reset();
  try{test();Console.WriteLine("PASS "+code);}
  catch(Exception e){throw new Exception(code+" "+gate.Status,e);}
 }
 static void Timing(){
  Test("P01",()=>{
   Reset(false);Check(!gate.Enabled&&!Offer());
   File.WriteAllText(SafetyPolicy.FilePath,"{\"Version\":1}");
   Check(!gate.Enabled&&!Offer()&&gate.Pending==null);
  });
  Test("P02",()=>{
   var s=Lab.Ready(time);
   Check(!gate.Submit(s,s.Candidate,desktop,marker,context,20));
   var expired=s.Begin(time.AddSeconds(30),s.Candidate,s.Permit,Lab.Idle());
   Check(expired.Stage==ClockStage.Empty&&!gate.Submit(expired,s.Candidate,desktop,marker,context,20));
   var run=Lab.Run(time);Check(!gate.Submit(run,Guid.NewGuid(),desktop,marker,context,20));
   Check(gate.Simulations==0);
   gate.SetEnabled(false);Check(!gate.Submit(run,run.Candidate,desktop,marker,context,20));
   gate.SetEnabled(true);Check(!gate.Submit(run,run.Candidate,desktop,marker,context,20));
  });
  Test("P03",()=>{
   var run=Lab.Run(time);
   Check(gate.Submit(run,run.Candidate,desktop,marker,context,20));
   Check(gate.Reject(gate.Pending));
   Check(!gate.Submit(run,run.Candidate,desktop,marker,context,20)&&gate.Accounting.Reviews==1);
  });
  Test("P04",()=>{
   int wins=0;Parallel.For(0,10,i=>{if(Offer(marker+i))Interlocked.Increment(ref wins);});
   var view=gate.Pending;Check(wins==1&&gate.Notifications==1&&!Offer()&&gate.Pending==view);
  });
  Test("P05",()=>{
   Check(!Offer("",context,0)&&gate.Accounting.Attempts==1&&gate.Accounting.Reviews==0);
   Check(!Offer("secret")&&gate.Accounting.Actions==0&&gate.Accounting.Reviews==0);
  });
  Test("P06",()=>{
   var d=Queue();Advance(899);Check(gate.Pending==d);Advance(1);Check(!Click(d)&&gate.Pending==null);
   Advance(1);Check(gate.Notifications==1&&gate.Simulations==0);
  });
  Test("P07",()=>{Check(Offer(age:29));Check(gate.Pending.Deadline==time.AddMinutes(1));Advance(60);Check(gate.Pending==null);});
  Test("P08",()=>{time=time.AddHours(10).AddMinutes(55);var d=Queue();Check(d.Deadline==time.AddMinutes(5));Advance(300);Advance(9*3600);Check(!Click(d)&&gate.Notifications==1);});
  Test("P09",()=>{
   var d=Queue();time=time.AddMinutes(-1);Check(!Click(d));Reset();d=Queue();time=time.ToOffset(TimeSpan.FromHours(7));Check(!Click(d));
   Reset();d=Queue();ticks+=TimeSpan.FromMinutes(16);Check(!Click(d));Reset();d=Queue();gate.Revoke();Check(!Click(d));
  });
 }
 static IEnumerable<T> Find<T>(DependencyObject node) where T:DependencyObject {
  if(node is T)yield return (T)node;
  foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
   foreach(var match in Find<T>(child))yield return match;
 }
 static void Press(SpeechReviewPanel panel,string name){
  var button=Find<Button>(panel).Single(b=>b.Content.ToString().StartsWith(name));
  Check(button.IsEnabled&&!button.IsDefault);
  button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
 }
 static void Desktop(){
  Test("P10",()=>{
   var panel=new SpeechReviewPanel(gate,desktop);var d=Queue();panel.Render();
   Check(gate.Notice=="待審 1 則"&&!Find<TextBlock>(panel).Any(b=>b.Text.Contains(marker)||b.Text.Contains(context)));
   Press(panel,"待審");
   var all=String.Join("|",Find<TextBlock>(panel).Select(b=>b.Text));
   Check(new[]{marker,context,SpeechDraft.Destination,SpeechDraft.Source,"12:00:00","12:15:00"}.All(s=>all.Contains(s)));
   Press(panel,"編輯");Find<TextBox>(panel).Single().Text="edited sample";Press(panel,"儲存新版");
   Check(gate.Pending!=d&&gate.Pending.Text=="edited sample"&&gate.Simulations==0);
   Press(panel,"批准");Check(gate.Simulations==1&&!Find<TextBlock>(panel).Any(b=>b.Text.Contains("edited sample")));
  });
  Test("P11",()=>{
   var panel=new SpeechReviewPanel(gate,desktop);var d=Queue();panel.Render();
   Press(panel,"待審");Press(panel,"收合");Advance(800);Press(panel,"待審");Check(gate.Pending.Deadline==d.Deadline);
   Advance(100);Check(gate.Pending==null&&gate.Notifications==1);
  });
  Test("P12",()=>{var d=Queue();Check(gate.Reject(d)&&!Click(d)&&!gate.Reject(d)&&gate.Simulations==0);});
  Test("P13",()=>{var d=Queue();Check(d.Text==marker&&Click(d)&&gate.Accounting.Actions==1&&gate.Simulations==1&&!Click(d));});
  Test("P14",()=>{var d=Queue();int ok=0;Parallel.For(0,16,i=>{if(Click(d))Interlocked.Increment(ref ok);});Check(ok==1&&gate.Simulations==1);});
  Test("P15",()=>{
   var d=Queue();Advance(840);Check(gate.Edit(d,"新版")&&!Click(d));
   var v=gate.Pending;Check(v.Deadline==d.Deadline&&v.Version==2&&v.Text=="新版"&&gate.Simulations==0&&Click(v));
  });
  Test("P16",()=>{var d=Queue();Advance(900);Check(!gate.Edit(d,"new")&&!Click(d));Reset();d=Queue();gate.SetEnabled(false);Check(!gate.Edit(d,"x")&&!Click(d));});
  Test("P17",()=>{
   var d=Queue();Check(!gate.Approve(d,Guid.NewGuid()));
   var forged=new SpeechDraft(d.Id,d.Candidate,desktop,d.Text+"\n",context,d.Generated,d.Deadline,d.Version);
   Check(!Click(forged)&&d.Request().Fingerprint!=forged.Request().Fingerprint);
   var other=new SpeechDraft(d.Id,d.Candidate,Guid.NewGuid(),d.Text,context,d.Generated,d.Deadline,d.Version);
   var permit=new ActionPermit(d.Request());
   try{permit.Consume(other.Request());throw new Exception();}catch(UnauthorizedAccessException){}
   Check(gate.Simulations==0);
  });
 }
 static void Safety(){
  Test("P18",()=>{
   foreach(var input in new[]{"api_key=test","驗證碼 334455","abc@example.org","密 碼","密\u200B碼","ｐａｓｓｗｏｒｄ"})
    Check(!Offer(input)&&!Offer(marker,input)&&gate.Notifications==0);
  });
  Test("P19",()=>{
   bool block=false;Reset(true,t=>block);var d=Queue();
   Check(!gate.Edit(d,"token: abc"));block=true;Check(!Click(d)&&gate.Pending==null);
   Reset(true,t=>{if(block)throw new IOException(marker);return false;});block=false;d=Queue();block=true;
   Check(!Click(d)&&gate.Pending==null&&gate.Simulations==0);
  });
  Test("P20",()=>{
   foreach(var s in new[]{"   ",new string('字',81),"test\u202e","@everyone","<@123>","https://example.com"})Check(!Offer(s));
   Check(!Offer(tokens:128)&&Offer(new string('字',80),tokens:127));gate.Reject(gate.Pending);
   Check(Offer(String.Concat(Enumerable.Repeat("e\u0301",80))));
  });
  Test("P21",()=>{var d=Queue();gate.Revoke();Check(!Click(d)&&gate.Pending==null);});
  Test("P22",()=>{
   bool busy=true;Reset(true,null,()=>!busy);var d=Queue();Check(!Click(d));busy=false;Advance(1);
   Check(gate.Simulations==0&&gate.Pending==d&&Click(d));
  });
  Test("P24",()=>{
   var d=Queue();SafetyPolicy.StopAll();Check(!gate.Enabled&&gate.Pending==null&&!Click(d));
   Reset();d=Queue();Check(gate.Edit(d,"new"));d=gate.Pending;SafetyPolicy.StopAll();Check(!Click(d));
   Reset(true,null,()=>{SafetyPolicy.StopAll();return true;});d=Queue();Check(!Click(d)&&gate.Pending==null&&gate.Simulations==0);
  });
  Test("P25",()=>{
   var d=Queue();SafetyPolicy.StopAll();SafetyPolicy.Resume();Check(!gate.Enabled&&gate.Pending==null);
   gate.SetEnabled(true);Check(!Click(d)&&gate.Pending==null);d=Queue();gate.SetEnabled(false);gate.SetEnabled(true);Check(!Click(d));
   d=Queue();gate.Dispose();
   using(var restarted=new SpeechGate(desktop,()=>time,()=>ticks)){
    Check(!restarted.Enabled&&restarted.Pending==null);restarted.SetEnabled(true);Check(!restarted.Approve(d,desktop));
   }
  });
  Test("P26",()=>{
   var d=Queue();SafetyPolicy.Save(new SafetySettings{ReadOnly=true});Check(!Click(d)&&gate.Simulations==0);
   Reset();d=Queue();File.WriteAllText(SafetyPolicy.FilePath,"{");Check(!Click(d)&&gate.Simulations==0);
   Reset();d=Queue();
   using(File.Open(Directory.GetFiles(SecureFiles.Area("Data/Audit")).Single(),FileMode.Open,FileAccess.Read,FileShare.None))
    Check(!Click(d)&&gate.Simulations==0&&gate.Pending==null);
  });
  Test("P27",()=>{
   var t=time.AddHours(-4);var s=new ProactiveClockPolicy(t).Switch(t,true);
   for(int i=0;i<8;i++){
    time=t.AddHours(i);ticks=TimeSpan.FromHours(i);
    s=s.Offer(time,Guid.NewGuid(),time).Check(time,Lab.Idle());s=s.Begin(time,s.Candidate,s.Permit,Lab.Idle());
    Check(gate.Submit(s,s.Candidate,desktop,marker,context,20));
    if(i==0)Advance(900);else Check(gate.Reject(gate.Pending));
    s=gate.Accounting;Check(s.Attempts==i+1&&s.Reviews==i+1&&s.Actions==0);
    var early=s.Offer(time,Guid.NewGuid(),time).Check(time,Lab.Idle());Check(early.Permit==0);
   }
   time=time.AddHours(1);Check(s.Offer(time,Guid.NewGuid(),time).Stage==ClockStage.Empty);
  });
  Test("P28",()=>{
   foreach(var outcome in new[]{SimulationReceipt.Offline,SimulationReceipt.RateLimited,SimulationReceipt.Timeout,SimulationReceipt.Lost}){
    Reset();gate.Dispose();
    gate=new SpeechGate(desktop,()=>time,()=>ticks,simulatedReceipt:outcome);gate.SetEnabled(true);
    var d=Queue();Check(!Click(d)&&!Click(d)&&gate.Pending==null&&gate.Simulations==1&&gate.Status.Contains("不重試"));
    if(outcome==SimulationReceipt.Lost||outcome==SimulationReceipt.Timeout)Check(gate.Status.Contains("未知"));
    Advance(900);Check(gate.Simulations==1&&gate.Notifications==1);
   }
  });
  Test("P29",()=>{
   foreach(var origin in new[]{ActionOrigin.LocalModel,ActionOrigin.ExternalAdvisor}){
    try{SafetyPolicy.Demand("speech",origin);throw new Exception();}catch(UnauthorizedAccessException){}
   }
   var d=Queue();var p=new SpeechReviewPanel(gate,desktop);
   Check(!Find<Button>(p).Any(b=>b.IsDefault)&&gate.Simulations==0);
   try{new ActionPermit(new ActionReview("write","x","x","",ActionOrigin.UserInterface)).Consume(d.Request());throw new Exception();}catch(UnauthorizedAccessException){}
  });
  Test("P31",()=>{
   var d=Queue();Check(gate.Edit(d,"revised-4861"));Check(Click(gate.Pending));Check(gate.Reject(Queue()));
   var logs=Directory.GetFiles(SecureFiles.Home,"*",SearchOption.AllDirectories);
   Check(logs.Length>0);
   foreach(string f in logs){
    Check(f.EndsWith(".jsonl"));
    foreach(string line in File.ReadAllLines(f)){
     var record=SecureFiles.Json().Deserialize<Dictionary<string,object>>(line);
     Check(record.Count==4&&new[]{"utc","source","result","correlation"}.All(k=>record.ContainsKey(k)));
     Check(!new[]{marker,context,"revised-4861",d.Request().Fingerprint,SecureFiles.HashText(marker),desktop.ToString()}.Any(s=>line.Contains(s)));
    }
   }
  });
  Test("P32",()=>{
   var field=typeof(SpeechGate).GetField("alarm",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
   Check(field.GetValue(gate)==null);var d=Queue();Check(field.GetValue(gate)!=null);
   Check(Task.Run(()=>{lock(SecureFiles.Gate)return true;}).Wait(2000));
   gate.Reject(d);Check(field.GetValue(gate)==null);
   var start=time;var w=Stopwatch.StartNew();
   using(var test=new SpeechGate(desktop,()=>start+w.Elapsed,()=>w.Elapsed))
   using(var expired=new ManualResetEventSlim()){
    test.SetEnabled(true);
    var s=new ProactiveClockPolicy(start).Switch(start,true);
    s=s.Offer(start,Guid.NewGuid(),start.AddSeconds(-1799)).Check(start,Lab.Idle());
    var run=s.Begin(start,s.Candidate,s.Permit,Lab.Idle());
    test.Changed+=()=>{if(test.Status.Contains("逾時"))expired.Set();};
    Check(test.Submit(run,run.Candidate,desktop,marker,context,20));
    Check(expired.Wait(5000)&&test.Notifications==1&&test.Simulations==0&&field.GetValue(test)==null);
   }
  });
 }
 [STAThread] static int Main(string[] args){
  try{
   root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"speech-"+Guid.NewGuid().ToString("N"));
   SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);
   if(args.Length==1&&args[0]=="--preview"){Lab.Show();return 0;}
   Timing();Desktop();Safety();return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
  finally{if(gate!=null)gate.Dispose();}
 }
}
