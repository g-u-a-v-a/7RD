using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

class DiscordSpeechTests {
 sealed class Lab:IDisposable {
  internal DateTimeOffset Time=new DateTimeOffset(2026,12,17,10,0,0,TimeSpan.FromHours(8));
  internal TimeSpan Duration=TimeSpan.Zero;
  internal SpeechGate Gate;
  internal ProactiveClock Clock;
  internal FakeDiscord Api=new FakeDiscord();
  internal FakeActivity Probe=new FakeActivity();
  internal DiscordSpeechSession Session;
  internal CancellationTokenSource Life=new CancellationTokenSource();
  internal bool Block,Online=true;
  internal Lab(bool on=true,DateTimeOffset? restart=null){
   if(restart.HasValue)Time=restart.Value;
   else SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(SecureFiles.Home);
   Clock=new ProactiveClock(()=>Time,()=>Duration);
   Clock.SetEnabled(true);
   Gate=new SpeechGate(Guid.NewGuid(),()=>Time,()=>Duration,t=>Block);
   Session=Connect();
   Gate.AttachDiscord(Clock,Probe,()=>Session);
   if(on){Gate.SetEnabled(true);Check(Gate.SetDiscord(true));}
  }
  internal DiscordSpeechSession Connect(string owner=FakeDiscord.Owner){
   return new DiscordSpeechSession(FakeDiscord.Bot,owner,"fixture-only",Life.Token,()=>Online,null,Api);
  }
  internal void Advance(int seconds){Time=Time.AddSeconds(seconds);Duration+=TimeSpan.FromSeconds(seconds);}
  internal bool Prepare(){
   return Gate.PrepareDiscordAsync(Session.Address,()=>SpeechFixture.Prepare(Clock),SpeechFixture.Text,SpeechFixture.Context,44).GetAwaiter().GetResult();
  }
  internal SpeechDraft Queue(){
   Check(Prepare());
   return Gate.Pending;
  }
  internal Task<bool> Click(SpeechDraft view){return Gate.ApproveDiscordAsync(view,Gate.Desktop);}
  internal bool Send(SpeechDraft view){return Click(view).GetAwaiter().GetResult();}
  public void Dispose(){
   Gate.Dispose();Clock.Dispose();Life.Dispose();Api.Dispose();
   if(SafetyPolicy.StopToken.IsCancellationRequested)SafetyPolicy.Resume();
  }
 }
 static void Check(bool ok){if(!ok)throw new Exception("assertion");}
 static void Test(string name,Action<Lab> test,bool on=true){
  using(var lab=new Lab(on)){
   try{test(lab);Console.WriteLine("PASS "+name);}
   catch(Exception e){throw new Exception(name+" "+lab.Gate.Status+" "+lab.Clock.Last.Reason,e);}
  }
 }
 static void WaitUntil(Func<bool> ready){
  var start=System.Diagnostics.Stopwatch.StartNew();
  while(!ready()){
   System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
   if(start.ElapsedMilliseconds>36000)throw new TimeoutException();
   Thread.Sleep(5);
  }
 }
 static void LocalOnly(){
  SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
  Test("T48 rehearsal local Qwen with fake Discord only",l=>{
   l.Probe.Signal.IdleMinutes=10;
   var model=DesktopConversation.Local(new Settings{Endpoint="http://127.0.0.1:1234",Model="qwen3.5-9b-q4"});
   using(var c=new DesktopConversation(l.Clock,l.Probe,model,()=>false,()=>l.Time,()=>l.Duration)){
    c.ConnectRemote(l.Gate);c.Configure(true,false,false,true,true);
    Check(c.TaskCompleted("only-test"));
    l.Clock.Poll(new RoundProbe(l.Probe),CancellationToken.None);c.Tick();
    WaitUntil(()=>l.Gate.Pending!=null||l.Clock.Last.Stage==ClockStage.Empty);
    var draft=l.Gate.Pending;
    Check(draft!=null&&draft.GeneratedDiscord&&l.Api.Messages==0&&draft.Background==DiscordConversation.Fact);
    Check(l.Send(draft)&&l.Api.Messages==1&&!l.Send(draft)&&l.Clock.Last.DiscordClaims==1);
   }
  });
 }
 static void RestartDelivery(){
  int calls=0;
  ConversationModel model=(input,start,token,usage)=>{
   Interlocked.Increment(ref calls);start();usage(170,40);
   return Task.FromResult(SecureFiles.Json().Serialize(new{decision="speak",text="還需要協助嗎？",sourceIds=new[]{"S1"}}));
  };
  DateTimeOffset restart;
  SpeechDraft old;
  using(var l=new Lab())
  using(var c=new DesktopConversation(l.Clock,l.Probe,model,()=>false,()=>l.Time,()=>l.Duration)){
   c.ConnectRemote(l.Gate);c.Configure(true,false,false,true,true);
   l.Probe.Signal.IdleMinutes=10;
   Check(c.TaskCompleted("done"));
   l.Clock.Poll(new RoundProbe(l.Probe),CancellationToken.None);c.Tick();
   WaitUntil(()=>l.Gate.Pending!=null);
   old=l.Gate.Pending;l.Api.Lost=true;
   Check(!l.Send(old)&&l.Api.Messages==1&&l.Clock.Last.DiscordClaims==1);
   restart=l.Time.AddHours(4);
  }
  using(var l=new Lab(restart:restart))
  using(var c=new DesktopConversation(l.Clock,l.Probe,model,()=>true,()=>l.Time,()=>l.Duration)){
   c.ConnectRemote(l.Gate);c.Configure(true,false,false,true,true);
   Check(!c.TaskCompleted("done")&&l.Clock.LastRejection==TraceReason.duplicate);
   Check(!l.Send(old)&&l.Gate.Pending==null&&l.Api.Messages==0&&l.Api.Lookups==0&&calls==1);
   Check(l.Clock.Last.DiscordClaims==1&&l.Clock.Last.Attempts==1&&l.Clock.Last.CanDiscord(l.Time));
   Console.WriteLine("PASS restart lost receipt no retry");
   c.Configure(true,true,false,true);c.Gate.SetEnabled(true);
   Check(!c.TaskCompleted("done")&&l.Clock.LastRejection==TraceReason.duplicate&&c.TaskCompleted("other"));
   Console.WriteLine("PASS restart shared task across routes");
  }
 }
 static void ConversationChecks(){
  var previous=SynchronizationContext.Current;
  SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
  try{
   RestartDelivery();
   foreach(var fact in new[]{"桌面任務受阻","桌面任務失敗","桌面任務需用戶決策"}){
    Test("tier "+fact,l=>{
     var outcome=fact=="桌面任務受阻"?TaskOutcome.Blocked:fact=="桌面任務失敗"?TaskOutcome.Failed:TaskOutcome.NeedsDecision;
     string captured=null;
     l.Probe.Signal.IdleMinutes=10;
     ConversationModel model=(input,start,token,usage)=>{
      captured=input;start();usage(170,40);
      return Task.FromResult(SecureFiles.Json().Serialize(new{decision="speak",text="還需要協助嗎？",sourceIds=new[]{"S1"}}));
     };
     using(var c=new DesktopConversation(l.Clock,l.Probe,model,()=>false,()=>l.Time,()=>l.Duration)){
      c.ConnectRemote(l.Gate);c.Configure(true,false,false,true,true);
      Check(!c.SourceOutcome("private",TaskOutcome.Incomplete,false)&&c.SourceOutcome("private",outcome,false));
      l.Clock.Poll(new RoundProbe(l.Probe),CancellationToken.None);c.Tick();
      WaitUntil(()=>l.Gate.Pending!=null);
      var draft=l.Gate.Pending;
      Check(captured==ConversationText.Input(fact)&&draft.Text==fact&&draft.Background==fact&&draft.GeneratedDiscord);
      Check(!l.Gate.Edit(draft,DiscordConversation.Fact)&&l.Api.Messages==0&&l.Api.Channels==0);
      Check(l.Send(draft)&&l.Api.Messages==1&&!l.Send(draft));
     }
    });
   }
   foreach(string mode in new[]{"T17 T18 no private data","T43 T44 quota","T45 identity","T45 preflight","T19 binding","T09 cooldown","T47 stop","T40 expiry","T28 unknown","T33 quiet","input-channel","input-gpu","input-stable","input-failure"}){
    Test(mode,l=>{
     string binding="old",captured=null;
     l.Gate.SetDiscord(false);
     l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",l.Life.Token,()=>true,null,l.Api,()=>binding);
     Check(l.Gate.SetDiscord(true));
     l.Probe.Signal.IdleMinutes=mode.StartsWith("input-")?0:10;
     ConversationModel model=(input,start,token,usage)=>{
      captured=input;start();usage(170,40);
      return Task.FromResult(SecureFiles.Json().Serialize(new{decision="speak",text="桌面任務已完成，還需要協助嗎？",sourceIds=new[]{"S1"}}));
     };
     using(var c=new DesktopConversation(l.Clock,l.Probe,model,()=>{throw new Exception("desktop access");},()=>l.Time,()=>l.Duration)){
      c.ConnectRemote(l.Gate);
      Check(!c.DiscordTasks&&!c.TaskCompleted("private-marker"));
      c.Configure(true,false,false,true,true);
      Action<string> generate=key=>{
       Check(c.TaskCompleted(key));l.Clock.Poll(new RoundProbe(l.Probe),CancellationToken.None);c.Tick();
       WaitUntil(()=>l.Gate.Pending!=null||l.Clock.Last.Stage==ClockStage.Empty);
      };
      if(mode.Contains("quiet")){
       l.Advance(13*3600);Check(!c.TaskCompleted("night")&&l.Api.Lookups==0);return;
      }
      if(mode.Contains("preflight"))l.Api.IdentityCode=403;
      generate("private-marker");
      var draft=l.Gate.Pending;
      if(mode.Contains("preflight")){
       Check(draft==null&&captured==null&&l.Clock.Last.Attempts==0&&l.Api.Messages==0);return;
      }
      Check(draft!=null&&draft.GeneratedDiscord&&!draft.Local&&draft.Address==l.Session.Address);
      Check(draft.Text==DiscordConversation.Fact&&!l.Gate.Edit(draft,"合成的自由文字"));
      Check(l.Api.Messages==0&&l.Api.Channels==0&&l.Api.Lookups==1&&captured==ConversationText.Input("桌面任務已完成"));
      Check(!c.Gate.Approve(draft,c.Session)&&!l.Gate.Edit(draft,"日記內容")&&!l.Gate.Edit(draft,"投資"));
      if(mode.StartsWith("input-")){
       var signal=l.Probe.Signal;
       signal.IdleMinutes=0;signal.NoteInput(123);
       if(mode=="input-stable"){
        Check(l.Send(draft)&&l.Api.Messages==1&&l.Clock.Last.DiscordClaims==1&&!l.Send(draft));return;
       }
       if(mode=="input-channel")l.Api.BeforeChannel=()=>signal.NoteInput(124);
       else if(mode=="input-gpu")l.Probe.AtGpu=()=>signal.NoteInput(124);
       else l.Probe.AtGpu=()=>signal.Failure="前景視窗偵測失敗";
       Check(!l.Send(draft)&&l.Api.Messages==0&&l.Gate.Pending==null&&!l.Send(draft));
       Check(l.Clock.Last.DiscordClaims==0&&l.Clock.Last.Attempts==1&&l.Clock.Last.Earliest>l.Time);
       Console.WriteLine(mode+" "+l.Gate.DeliveryStatus);
       Check(l.Gate.DeliveryStatus.Contains(mode=="input-failure"?"前景視窗偵測失敗":"批准後有新輸入"));return;
      }
      if(mode.Contains("binding")){
       binding="new";c.Tick();Check(l.Gate.Pending==null&&!l.Send(draft)&&l.Api.Messages==0);return;
      }
      if(mode.Contains("stop")){
       SafetyPolicy.StopAll();c.Tick();Check(!l.Send(draft)&&l.Api.Messages==0);return;
      }
      if(mode.Contains("cooldown")){
       Check(l.Gate.Reject(draft));l.Advance(3600);c.Tick();
       Check(!c.TaskCompleted("next")&&l.Clock.Last.DiscordClaims==0&&l.Clock.Last.Attempts==1);
       l.Advance(7200);Check(!c.TaskCompleted("private-marker")&&c.TaskCompleted("next"));return;
      }
      if(mode.Contains("expiry")){
       l.Advance(900);l.Gate.Recheck();Check(l.Gate.Pending==null&&l.Clock.Last.DiscordClaims==0&&l.Clock.Last.DiscordReviews==1);return;
      }
      if(mode.Contains("identity")){
       l.Api.IdentityCode=401;
       Check(!l.Send(draft)&&!l.Send(draft)&&l.Api.Messages==0);
       var p=l.Clock.Last;
       Check(p.Attempts==1&&p.Seconds>0&&p.InputTokens==170&&p.OutputTokens==40&&p.DiscordClaims==0&&p.LastDiscordUtc==0&&p.Reviews==1&&p.DesktopReviews==0);return;
      }
      if(mode.Contains("unknown")){
       l.Api.Lost=true;Check(!l.Send(draft)&&!l.Send(draft)&&l.Api.Messages==1&&l.Clock.Last.DiscordClaims==1);return;
      }
      Check(l.Send(draft)&&!l.Send(draft)&&l.Api.Messages==1&&l.Clock.Last.DiscordClaims==1);
      if(mode.Contains("quota")){
       c.Tick();l.Advance(10799);Check(!c.TaskCompleted("soon"));l.Advance(1);
       generate("two");Check(l.Send(l.Gate.Pending));c.Tick();l.Advance(10800);
       generate("three");Check(l.Send(l.Gate.Pending));c.Tick();l.Advance(10800);
       Check(!c.TaskCompleted("four")&&l.Api.Messages==3&&l.Clock.Last.DiscordClaims==3);
       var saved=l.Clock.Last.Record(true);var restored=ProactiveClockPolicy.Restore(saved,l.Time);
       Check(!restored.CanDiscord(l.Time)&&restored.CanDiscord(l.Time.AddHours(13)));
       l.Clock.Dispose();
       using(var reopen=new ProactiveClock(()=>l.Time,()=>l.Duration))
        Check(reopen.Last.DiscordClaims==3&&!reopen.Last.CanDiscord(l.Time)&&reopen.Last.LastDiscordUtc==restored.LastDiscordUtc);
      }
     }
    });
   }
  }finally{SynchronizationContext.SetSynchronizationContext(previous);}
 }
 static Dictionary<string,object>[] Diagnostics(){
  return Directory.GetFiles(SecureFiles.Area("Data/Diagnostics"),"*.jsonl").SelectMany(f=>File.ReadAllLines(f)).Select(line=>{
   var fields=SecureFiles.Json().Deserialize<Dictionary<string,object>>(line);
   Check(fields.Count==5&&new[]{"utc","event","reason","connection","idle_seconds"}.All(fields.ContainsKey));
   Check(Enum.IsDefined(typeof(TraceEvent),fields["event"])&&Enum.IsDefined(typeof(TraceReason),fields["reason"]));
   Check(!new[]{FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only","private-marker",SpeechFixture.Text}.Any(line.Contains));
   return fields;
  }).ToArray();
 }
 static void DiagnosticsChecks(){
  foreach(bool heartbeat in new[]{true,false})Test(heartbeat?"P0 heartbeat timeout":"P0 op7 reconnect",l=>{
   l.Gate.SetDiscord(false);
   int notices=0;
   l.Gate.AuthorizationLost+=()=>Interlocked.Increment(ref notices);
   using(var c=new DesktopConversation(l.Clock,l.Probe,null,()=>false,()=>l.Time,()=>l.Duration)){
    c.ConnectRemote(l.Gate);c.Configure(true,false,false,true,true);
    var first=new DiscordBot.GatewayAttempt(CancellationToken.None);
    try{
     using(first){
      first.Ready(false);
      l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",first.Token,()=>true,null,l.Api,null,first.Number);
      Check(l.Gate.SetDiscord(true)&&c.TaskCompleted("private-marker"));
      l.Probe.Signal.IdleMinutes=299.0/60;l.Probe.Signal.Chat=true;
      l.Clock.Poll(new RoundProbe(l.Probe),CancellationToken.None);
      Check(l.Clock.Last.Stage==ClockStage.Waiting&&l.Probe.Samples==0);
      l.Probe.Signal.Chat=false;
      if(heartbeat)first.Heartbeat(true);else first.CheckOpcode(7,true);
      Check(false);
     }
    }catch(IOException){}
    first.Retry();
    WaitUntil(()=>notices==1&&l.Gate.InvalidatedAt.HasValue);
    l.Gate.Recheck();c.Tick();
    Check(l.Gate.LastIssue==TraceReason.connection_lost&&l.Gate.InvalidatedAt==l.Time&&notices==1);
    Check(l.Clock.Last.Stage==ClockStage.Empty&&l.Clock.Last.Attempts==0&&l.Clock.Last.Seconds==0);
    using(var second=new DiscordBot.GatewayAttempt(CancellationToken.None)){
     second.Ready(true);
     second.End=TraceReason.stopped;
     var previous=l.Session;
     l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",second.Token,()=>true,null,l.Api,null,second.Number);
     l.Gate.Recheck();
     Check(l.Session.Address.Session!=previous.Address.Session&&second.Number>first.Number&&!l.Gate.DiscordEnabled);
     Check(l.Gate.DiscordStatus.Contains("Bot 已連線")&&l.Gate.DiscordStatus.Contains("請重新啟用")&&l.Gate.DiscordStatus.Contains("10:00:00"));
     Check(!c.TaskCompleted("blocked")&&l.Clock.LastRejection==TraceReason.connection_lost);
     Check(l.Gate.SetDiscord(true)&&!l.Gate.InvalidatedAt.HasValue&&notices==1);
     Check(!c.TaskCompleted("private-marker")&&c.TaskCompleted("fresh")&&l.Api.Messages==0);
     var rows=Diagnostics();
     Check(rows.Count(r=>(string)r["event"]=="gateway_ready")==2&&rows.Any(r=>(string)r["event"]=="gateway_reconnected"));
     Check(rows.Any(r=>(string)r["event"]=="gateway_retry"&&Convert.ToInt64(r["connection"])==first.Number));
     Check(rows.Any(r=>(string)r["event"]=="candidate_rejected"&&(string)r["reason"]=="connection_lost"&&Convert.ToInt64(r["connection"])==first.Number));
     Check(rows.Any(r=>(string)r["event"]=="candidate_rejected"&&(string)r["reason"]=="duplicate"&&Convert.ToInt64(r["connection"])==second.Number));
     Check(rows.Any(r=>(string)r["event"]=="gateway_end"&&(string)r["reason"]==(heartbeat?"heartbeat_timeout":"reconnect_requested")));
     Check(rows.Any(r=>(string)r["event"]=="clock_deferred"&&(string)r["reason"]=="chat"&&Convert.ToInt32(r["idle_seconds"])==299));
     Check(rows.Any(r=>(string)r["event"]=="candidate_discarded"&&Convert.ToInt64(r["connection"])==first.Number));
     Check(rows.Count(r=>(string)r["event"]=="speech_revoked"&&Convert.ToInt64(r["connection"])==first.Number)==1);
     l.Gate.SetDiscord(false);
    }
   }
  });
  foreach(var expected in new[]{TraceReason.binding_mismatch,TraceReason.verification_failed,TraceReason.connection_replaced}){
   Test("P0 "+expected,l=>{
    bool change=false;
    l.Gate.SetDiscord(false);
    l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",l.Life.Token,()=>true,null,l.Api,()=>{
     if(change&&expected==TraceReason.verification_failed)throw new IOException("private-marker");
     return change?"private-marker":"original";
    });
    Check(l.Gate.SetDiscord(true));
    change=true;
    if(expected==TraceReason.connection_replaced)l.Session=l.Connect();
    l.Gate.Recheck();
    Check(l.Gate.Bound==null&&l.Gate.LastIssue==expected&&l.Gate.DiscordStatus.Contains(ProactiveDiagnostics.Label(expected)));
    Check(Diagnostics().Any(r=>(string)r["reason"]==expected.ToString()));
   });
  }
  Test("P0 missing Bound and same connection reauthorization",l=>{
   using(var c=new DesktopConversation(l.Clock,l.Probe,null,()=>false,()=>l.Time,()=>l.Duration)){
    c.ConnectRemote(l.Gate);c.Configure(true,false,false,true,true);
    Check(!c.TaskCompleted("a")&&l.Clock.LastRejection==TraceReason.review_disabled);
    l.Gate.SetEnabled(true);
    Check(!c.TaskCompleted("b")&&l.Clock.LastRejection==TraceReason.unauthorized);
    Check(l.Gate.SetDiscord(true)&&c.TaskCompleted("old"));
    l.Gate.SetDiscord(false);Check(l.Gate.SetDiscord(true));c.Tick();
    Check(l.Clock.Last.Stage==ClockStage.Empty&&!c.TaskCompleted("old")&&c.TaskCompleted("new"));
   }
  },false);
 }
 static void TestIsolation(){
  Test("P01 independent switches",l=>{
   Check(!l.Gate.DiscordEnabled&&!l.Gate.SetDiscord(true));
   l.Gate.SetEnabled(true);
   Check(!l.Prepare());
   Check(l.Gate.Pending==null&&l.Gate.Enabled&&!l.Gate.DiscordEnabled&&l.Api.Lookups==0&&l.Api.Channels==0);
  },false);
  Test("P02 forged reservation",l=>{
   var foreign=SpeechGatePreviewRun(l.Time);
   Check(!l.Gate.PrepareDiscordAsync(l.Session.Address,()=>foreign,"x","y",10).Result&&l.Gate.Pending==null);
  });
  Test("P03 P04 P10 P12 P29 no implicit approval",l=>{
   var d=l.Queue();
   Check(l.Api.Lookups==1&&l.Api.Channels==0&&l.Api.Messages==0&&!l.Gate.Notice.Contains(FakeDiscord.Owner)&&d.Audience.Contains(FakeDiscord.Owner));
   Check(!l.Gate.Approve(d,l.Gate.Desktop)&&!l.Gate.ApproveDiscordAsync(d,Guid.NewGuid()).Result);
   Check(!l.Gate.Submit(SpeechGatePreviewRun(l.Time),Guid.NewGuid(),l.Gate.Desktop,"a","b",1));
   Check(l.Gate.Reject(d)&&!l.Send(d)&&l.Api.Lookups==1&&l.Api.Channels==0&&l.Clock.Last.Stage==ClockStage.Empty);
  });
  Test("P06 P11 15 minute cutoff",l=>{var d=l.Queue();l.Advance(900);Check(!l.Send(d)&&l.Api.Lookups==1&&l.Api.Channels==0&&l.Gate.Notifications==1);});
  Test("P08 quiet at final check",l=>{
   l.Advance(13*3600-5);var d=l.Queue();l.Api.BeforeChannel=()=>l.Advance(5);
   Check(!l.Send(d)&&l.Api.Messages==0&&l.Gate.Pending==null);
  });
  Test("P09 rollback mid review",l=>{var d=l.Queue();l.Time=l.Time.AddMinutes(-1);Check(!l.Send(d)&&l.Api.Messages==0);});
  Test("P13 P15 P17 P23 click exemption exact version",l=>{
   var old=l.Queue();Check(l.Gate.Edit(old,"新版不含任何個資"));
   var d=l.Gate.Pending;
   Check(!l.Send(old)&&l.Api.Lookups==1&&l.Api.Channels==0&&l.Probe.Signal.Busy()!=null);
   Check(l.Send(d)&&l.Api.Messages==1&&!l.Send(d)&&l.Probe.Samples==1);
   Check(l.Probe.Signal.Busy()!=null&&l.Probe.Signal.IdleMinutes==0);
   var request=SecureFiles.Json().Deserialize<Dictionary<string,object>>(l.Api.Body);
   Check((string)request["content"]==d.Text&&(bool)request["enforce_nonce"]&&((string)request["nonce"]).Length<=25);
   Check(l.Api.Body.Contains("\"parse\":[]")&&l.Clock.Last.Actions==1&&l.Api.Lookups==2&&l.Api.Channels==1);
  });
  Test("P14 concurrent signoffs",l=>{
   var d=l.Queue();l.Api.Hold=true;var first=l.Click(d);
   Check(l.Api.Posted.Task.Wait(5000));
   try{Check(!l.Send(d)&&!l.Gate.Edit(d,"late")&&!l.Gate.Reject(d));}finally{l.Api.Release.TrySetResult(true);}
   Check(first.Result&&l.Api.Messages==1);
  });
  Test("P16 P21 source revoked",l=>{var d=l.Queue();l.Api.BeforeChannel=l.Gate.Revoke;Check(!l.Send(d)&&l.Api.Messages==0);});
  Test("P18 sensitive entry",l=>{
   var run=SpeechFixture.Prepare(l.Clock);
   Check(!l.Gate.PrepareDiscordAsync(l.Session.Address,()=>run,"secret","t",10).Result&&l.Api.Lookups==1&&l.Api.Channels==0&&l.Clock.Last.Reviews==0);
  });
  Test("P19 sensitive after decision",l=>{var d=l.Queue();l.Api.BeforeChannel=()=>l.Block=true;Check(!l.Send(d)&&l.Api.Messages==0);});
  Test("P20 unsafe edit",l=>{var d=l.Queue();Check(!l.Gate.Edit(d,"@everyone")&&!l.Gate.Edit(d,new string('a',81))&&l.Api.Messages==0);});
 }
 static ProactiveClockPolicy SpeechGatePreviewRun(DateTimeOffset time){
  var s=new ProactiveClockPolicy(time).Switch(time,true).Offer(time,Guid.NewGuid(),time);
  var a=new DiaryActivity{FullScreen=false,IdleMinutes=20};
  var signal=new ClockSignals{Before=a,After=a,Resources=new DiaryResources{Cpu=5,AvailableGiB=5,AvailablePercent=60},Gpu=8};
  s=s.Check(time,signal);return s.Begin(time,s.Candidate,s.Permit,signal);
 }
 static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject {
  if(root is T)yield return (T)root;
  foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
   foreach(var result in Find<T>(child))yield return result;
 }
 static void PanelTest(){
  Test("P10 P29 desktop approval only",l=>{
   var panel=new SpeechReviewPanel(l.Gate,l.Gate.Desktop,true);
   var d=l.Queue();panel.Render();
   Check(!Find<TextBlock>(panel).Any(x=>x.Text.Contains(d.Text)||x.Text.Contains(FakeDiscord.Owner)));
   Find<Button>(panel).Single(x=>x.Content.ToString().StartsWith("待審")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
   Check(Find<TextBlock>(panel).Any(x=>x.Text.Contains(FakeDiscord.Owner)&&x.Text.Contains(FakeDiscord.Bot)));
   Check(!Find<Button>(panel).Any(x=>x.IsDefault||x.Content.ToString()=="編輯"));
   Check(l.Api.Lookups==1&&l.Api.Channels==0&&l.Api.Messages==0);
   var button=Find<Button>(panel).Single(x=>x.Content.ToString().Contains("批准並送出 Discord"));
   button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
   Check(SpinWait.SpinUntil(()=>!l.Gate.Sending,5000));
   panel.Render();
   Check(l.Api.Messages==1&&l.Gate.Pending==null&&!Find<TextBlock>(panel).Any(x=>x.Text.Contains(d.Text)));
  });
 }
 static void TestChecks(){
  foreach(int code in new[]{401,403,429,502}){
   Test("P30 preflight HTTP "+code,l=>{
    l.Api.IdentityCode=code;
    Check(!l.Prepare()&&l.Gate.Pending==null&&l.Gate.Status.Contains(code.ToString()));
    Check(l.Clock.Last.Attempts==0&&l.Clock.Last.Reviews==0&&l.Clock.Last.Last==null&&l.Gate.Notifications==0);
    l.Api.IdentityCode=200;Check(l.Prepare()&&l.Api.Messages==0&&l.Api.Channels==0);
   });
  }
  Test("P30 preflight bot mismatch and disconnect",l=>{
   l.Api.NotBot=true;Check(!l.Prepare());l.Api.NotBot=false;l.Api.Who=FakeDiscord.Owner;Check(!l.Prepare());
   l.Online=false;Check(!l.Prepare()&&l.Clock.Last.Attempts==0&&l.Api.Channels==0&&l.Api.Messages==0);
  });
  Test("4A + 3B desktop draft isolation and shared ledger refund",l=>{
   var desktop=Guid.NewGuid();
   using(var local=new SpeechGate(desktop,()=>l.Time,()=>l.Duration)){
    string outcome=null;
    local.Ledger=l.Clock;local.Current=()=>true;local.Outcome=x=>outcome=x;local.InputCount=123;
    local.SetEnabled(true);
    var run=SpeechFixture.Prepare(l.Clock);
    Check(local.Submit(run,run.Candidate,desktop,"整理書單嗎？","日記摘要",22));
    var first=local.Pending;
    Check(first.Local&&first.Address==null&&!local.HasDiscord&&!l.Send(first));
    Check(local.Edit(first,"書單需要協助嗎？")&&!local.Approve(first,desktop));
    var revised=local.Pending;
    Check(revised.Local&&revised.Address==null&&local.Approve(revised,desktop));
    Check(outcome=="approved"&&local.Displayed==revised.Text&&l.Api.Lookups==0);
    var before=l.Clock.Last;Check(before.Actions==1&&before.InputTokens==123);
    l.Advance(3600);
    var dm=l.Queue();
    Check(!dm.Local&&dm.Address!=null&&!local.Approve(dm,desktop)&&!l.Gate.Approve(dm,l.Gate.Desktop));
    l.Api.IdentityCode=401;
    Check(!l.Send(dm)&&l.Gate.RefundedDraft==dm.Id&&!l.Send(dm));
    var after=l.Clock.Last;
    Check(after.Attempts==1&&after.Actions==1&&after.Reviews==1&&after.Last==before.Last&&
     after.InputTokens==123&&after.OutputTokens==22&&after.Seconds==before.Seconds);
    Check(l.Api.Messages==0&&l.Api.Channels==0);
   }
  });
  Test("P27 P30 second identity check refunds only latest slot",l=>{
   Check(l.Send(l.Queue()));l.Advance(3600);
   var before=l.Clock.Last;var draft=l.Queue();l.Api.IdentityCode=401;
   Check(!l.Send(draft)&&l.Gate.RefundedDraft==draft.Id&&l.Gate.Pending==null);
   var after=l.Clock.Last;
   Check(after.Attempts==1&&after.Reviews==1&&after.Actions==1&&after.Seconds==before.Seconds&&after.Last==before.Last);
   Check(l.Api.Messages==1&&l.Api.Channels==1&&!l.Send(draft));
   l.Api.IdentityCode=200;Check(l.Prepare()&&l.Gate.Pending.Id!=draft.Id&&l.Api.Messages==1);
  });
  Test("P30 refund persisted on reopen",l=>{
   var d=l.Queue();l.Api.IdentityCode=503;Check(!l.Send(d));l.Clock.Dispose();
   using(var reopened=new ProactiveClock(()=>l.Time,()=>l.Duration)){
    Check(reopened.Last.Attempts==0&&reopened.Last.Last==null&&SpeechFixture.Prepare(reopened)!=null);
   }
  });
  foreach(string kind in new[]{"chat","draft","model","job","full","lock","unknown","gpu","final"}){
   Test("P22 P23 block "+kind,l=>{
    var d=l.Queue();var a=l.Probe.Signal;
    if(kind=="chat")a.Chat=true;if(kind=="draft")a.Draft=true;if(kind=="model")a.Model=true;
    if(kind=="job")a.Jobs=1;if(kind=="full")a.FullScreen=true;if(kind=="lock")a.Locked=true;
    if(kind=="unknown")a.IdleMinutes=null;if(kind=="gpu")l.Probe.Load=75;
    if(kind=="final")l.Probe.AtGpu=()=>a.Chat=true;
    Check(!l.Send(d)&&l.Api.Messages==0&&l.Gate.Pending==null&&!l.Send(d));
   });
  }
  Test("P23 new input cancels approval",l=>{
   var d=l.Queue();l.Probe.Signal.NoteInput(123);
   l.Api.BeforeChannel=()=>l.Probe.Signal.NoteInput(124);
   Check(!l.Send(d)&&l.Api.Messages==0&&l.Probe.Signal.IdleMinutes==0);
  });
  Test("P24 emergency before post",l=>{
   var d=l.Queue();l.Probe.AtGpu=SafetyPolicy.StopAll;
   Check(!l.Send(d)&&l.Api.Messages==0&&!l.Gate.DiscordEnabled&&l.Gate.Pending==null);
   SafetyPolicy.Resume();Check(!l.Gate.Enabled&&!l.Send(d));
  });
  Test("P24 cancellation after claim is never replayed",l=>{
   l.Api.Hold=true;var d=l.Queue();var operation=l.Click(d);
   Check(l.Api.Posted.Task.Wait(5000));
   try{SafetyPolicy.StopAll();Check(l.Gate.Pending==null);}finally{l.Api.Release.TrySetResult(true);}
   operation.Wait();Check(!l.Send(d)&&l.Api.Messages==1&&!l.Gate.DiscordEnabled);
  });
  Test("P25 disable during verification",l=>{
   var d=l.Queue();l.Api.BeforeChannel=()=>l.Gate.SetDiscord(false);
   Check(!l.Send(d)&&l.Api.Messages==0&&l.Gate.Enabled&&l.Gate.Pending==null);
   Check(l.Gate.SetDiscord(true)&&!l.Send(d));
  });
  Test("P25 clock disabled before send",l=>{
   var d=l.Queue();l.Clock.SetEnabled(false);Check(!l.Send(d)&&l.Api.Messages==0);
   l.Clock.SetEnabled(true);Check(!l.Send(d)&&l.Clock.Last.Attempts==1);
  });
  Test("P26 ledger revision changed",l=>{
   var d=l.Queue();
   l.Probe.AtGpu=()=>File.WriteAllText(new ProactiveClockStore().PathName,"damaged");
   Check(!l.Send(d)&&l.Api.Messages==0&&l.Clock.Last.Stopped);
  });
  Test("P26 read only after approval",l=>{
   var d=l.Queue();l.Api.BeforeChannel=()=>SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
   Check(!l.Send(d)&&l.Api.Messages==0);
  });
  Test("P27 quota and interval",l=>{
   for(int i=1;i<=8;i++){
    var d=l.Queue();Check(l.Send(d)&&l.Clock.Last.Actions==i);
    Check(SpeechFixture.Prepare(l.Clock)==null);l.Advance(3600);
   }
   Check(SpeechFixture.Prepare(l.Clock)==null&&l.Api.Messages==8);
  });
  foreach(string mode in new[]{"429","500","lost","mismatch"}){
   Test("P28 no retry "+mode,l=>{
    var d=l.Queue();
    if(mode=="lost")l.Api.Lost=true;else if(mode=="mismatch")l.Api.WrongReceipt=true;else l.Api.Code=Int32.Parse(mode);
    Check(!l.Send(d)&&!l.Send(d)&&l.Api.Messages==1&&l.Gate.Pending==null&&l.Clock.Last.Actions==1);
    Check(l.Gate.Status.Contains(mode=="429"?"拒絕":"未知"));
    l.Clock.Dispose();
    using(var restarted=new ProactiveClock(()=>l.Time,()=>l.Duration)){
     Check(restarted.Last.Actions==1&&restarted.Last.Stage==ClockStage.Empty&&SpeechFixture.Prepare(restarted)==null);
    }
   });
  }
  foreach(string scenario in new[]{"bot","owner","group","human","recipient-bot","disconnect","rebind","reconnect","revoked","swap"}){
   Test("P30 "+scenario,l=>{
    var d=l.Queue();
    switch(scenario){
     case "bot":l.Api.Who=FakeDiscord.Owner;break;
     case "human":l.Api.NotBot=true;break;
     case "owner":l.Api.To=FakeDiscord.Channel;break;
     case "group":l.Api.Group=true;break;
     case "recipient-bot":l.Api.BotRecipient=true;break;
     case "disconnect":l.Online=false;break;
     case "reconnect":l.Session=l.Connect();break;
     case "rebind":l.Session=l.Connect(FakeDiscord.Channel);break;
     case "revoked":l.Life.Cancel();break;
     case "swap":l.Probe.AtGpu=()=>l.Session=l.Connect();break;
    }
    Check(!l.Send(d)&&l.Api.Messages==0&&l.Gate.Pending==null);
   });
  }
  Test("P30 stored account changes",l=>{
   var store=new DiscordStore(SecureFiles.Area("account"));
   var p=new DiscordProfile{Bot=FakeDiscord.Bot,Owner=FakeDiscord.Owner,Token="fixture-only"};store.Save(p,CancellationToken.None);
   l.Gate.SetDiscord(false);
   l.Session=new DiscordSpeechSession(p.Bot,p.Owner,p.Token,l.Life.Token,()=>true,store,l.Api);
   Check(l.Gate.SetDiscord(true));var d=l.Queue();
   l.Api.BeforeChannel=()=>{p.Owner=FakeDiscord.Channel;store.Save(p,CancellationToken.None);};
   Check(!l.Send(d)&&l.Api.Messages==0);
  });
  Test("P31 P32 audit isolation",l=>{
   var d=l.Queue();Check(l.Send(d));
   var files=Directory.GetFiles(SecureFiles.Home,"*",SearchOption.AllDirectories);
   foreach(var f in files){
    if(f.EndsWith("clock.lock")||f.EndsWith("clock.dpapi"))continue;
    Check(f.EndsWith(".jsonl"));
    if(Path.GetDirectoryName(f)==Path.GetFullPath(SecureFiles.Area("Data/Diagnostics"))){Diagnostics();continue;}
    foreach(var line in File.ReadAllLines(f)){
     var fields=SecureFiles.Json().Deserialize<Dictionary<string,object>>(line);
     Check(fields.Count==4&&new[]{"utc","source","result","correlation"}.All(k=>fields.ContainsKey(k)));
     Check((string)fields["source"]=="desktop-discord");
     Check(!new[]{d.Text,d.Background,d.Request().Fingerprint,FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",d.Address.Session.ToString()}.Any(x=>line.Contains(x)));
    }
   }
   Check(l.Gate.Pending==null&&l.Clock.Last.Next==null);
  });
 }
 [STAThread] public static int Main(string[] args){
  try{
   if(args.Length==1&&(args[0]=="--preview"||args[0]=="--live-preview")){
    bool live=args[0]=="--live-preview";
    SecureFiles.Home=live?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sunday","Speech3BPreview"):
     Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"isolated");
    Directory.CreateDirectory(SecureFiles.Home);Storage.Root=Path.Combine(SecureFiles.Home,"Data");
    DiscordSpeechPreview.Show(live);return 0;
   }
   if(args.Contains("--conversation")||args.Contains("--conversation-live")){
    bool live=args.Contains("--conversation-live");
    SecureFiles.Home=live?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sunday","Speech4BPreview"):Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"isolated");
    Directory.CreateDirectory(SecureFiles.Home);Storage.Root=Path.Combine(SecureFiles.Home,"Data");
    DiscordSpeechPreview.Show(live,true);return 0;
   }
   if(args.Contains("--local")){LocalOnly();return 0;}
   if(args.Contains("--quality")){DiscordConversationQuality.Run();return 0;}
   Test("gateway manual revocation while suspended",l=>{
    l.Gate.SetDiscord(false);
    l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",l.Life.Token,()=>l.Online,null,l.Api,null,1,()=>true);
    Check(l.Gate.SetDiscord(true));
    l.Online=false;l.Gate.Recheck();
    Check(l.Gate.DiscordEnabled&&!l.Prepare());
    l.Gate.SetDiscord(false);l.Online=true;l.Gate.Recheck();
    Check(!l.Gate.DiscordEnabled&&!l.Prepare()&&l.Api.Messages==0);
   });
   Test("gateway rejected login notifies",l=>{
    l.Gate.SetDiscord(false);
    int notices=0;
    l.Gate.AuthorizationLost+=()=>Interlocked.Increment(ref notices);
    l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",l.Life.Token,()=>l.Online,null,l.Api,null,1,()=>true,()=>l.Life.Cancel());
    Check(l.Gate.SetDiscord(true));
    l.Api.IdentityCode=401;
    Check(!l.Prepare());l.Gate.Recheck();
    Check(!l.Gate.DiscordEnabled&&l.Gate.InvalidatedAt.HasValue&&notices==1&&l.Api.Messages==0);
   });
   Test("gateway resume and revoke",l=>{
    var g=new DiscordBot.GatewayState();
    g.Begin("fixture",42,"wss://gateway-us-east1-b.discord.gg",l.Life.Token);
    var frame=Storage.Json().Deserialize<Dictionary<string,object>>(Storage.Json().Serialize(g.Handshake("fixture-only","")));
    var data=(Dictionary<string,object>)frame["d"];
    Check((int)frame["op"]==6&&(int)data["seq"]==42&&(string)data["session_id"]=="fixture");
    l.Gate.SetDiscord(false);
    l.Session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",g.Lifetime.Token,()=>l.Online,null,l.Api,null,1,()=>g.Resumable);
    Check(l.Gate.SetDiscord(true));
    l.Online=false;l.Gate.Recheck();
    Check(!l.Prepare()&&!l.Gate.InvalidatedAt.HasValue&&l.Api.Messages==0);
    l.Online=true;l.Gate.Recheck();Check(l.Gate.DiscordEnabled&&l.Prepare());
    using(var a=new DiscordBot.GatewayAttempt(l.Life.Token)){
     try{g.Control(a,7,true);Check(false);}catch(IOException){}
     Check(g.Resumable&&a.End==TraceReason.reconnect_requested);
     try{g.Control(a,9,false);Check(false);}catch(IOException){}
     Check(!g.Resumable&&a.End==TraceReason.invalid_session);
    }
    l.Gate.Recheck();
    Check(!l.Gate.DiscordEnabled&&l.Gate.InvalidatedAt.HasValue&&l.Gate.Pending==null&&l.Api.Messages==0);
    try{g.Begin("fixture",2,"wss://gateway-other.example",l.Life.Token);Check(false);}catch(IOException){}
   });
   DiagnosticsChecks();TestIsolation();TestChecks();PanelTest();ConversationChecks();return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
