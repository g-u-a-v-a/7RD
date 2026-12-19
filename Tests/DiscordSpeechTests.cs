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
  internal Lab(bool on=true){
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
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
   TestIsolation();TestChecks();PanelTest();return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
