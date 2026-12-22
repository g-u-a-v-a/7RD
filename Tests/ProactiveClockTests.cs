using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using WhaleDesk;
using Clock=WhaleDesk.ProactiveClockPolicy;

static class ClockLab {
 internal static readonly DateTimeOffset Morning=new DateTimeOffset(2026,12,15,8,0,0,TimeSpan.FromHours(8));
 internal static DateTimeOffset Noon {get{return Morning.AddHours(4);}}
 internal static ClockSignals Idle(double gpu=10,double cpu=12,double ram=48,double gib=6,double input=600,double chat=600){
  var a=new DiaryActivity{FullScreen=false,IdleMinutes=input/60,RecentChat=IdlePolicy.RecentChat(TimeSpan.FromSeconds(chat).Ticks)};
  return new ClockSignals{Before=a,After=a,Gpu=gpu,Resources=new DiaryResources{Cpu=cpu,AvailablePercent=ram,AvailableGiB=gib}};
 }
 internal static Clock Start(DateTimeOffset now){return new Clock(now).Switch(now,true);}
 internal static Clock Offer(Clock s){return s.Offer(s.Now,Guid.NewGuid(),s.Now);}
 internal static Clock Ready(Clock s){return Offer(s).Check(s.Now,Idle());}
 internal static Clock Begin(Clock s){return s.Begin(s.Now,s.Candidate,s.Permit,Idle());}
 internal static Clock Spent(int count,int seconds=8,int tokens=1200){
  var s=Start(Morning);
  for(int i=0;i<count;i++){
   if(i!=0)s=s.Check(s.Now.AddHours(1),Idle());
   s=Begin(Ready(s));
   s=s.Finish(s.Now.AddSeconds(seconds),s.Candidate,tokens,36,32);
   s=s.ReportReview(s.Now,s.Candidate,true);
  }
  return s;
 }
}

class ProactiveClockTests {
 static DateTimeOffset t=ClockLab.Noon;
 static Clock Waiting(){return ClockLab.Offer(ClockLab.Start(t));}
 static Clock Ready(){return ClockLab.Ready(ClockLab.Start(t));}
 static ClockSignals Idle(){return ClockLab.Idle();}
 static Clock Check(Clock s,ClockSignals v){return s.Check(s.Now,v);}
 static bool Empty(Clock s){return s.Stage==ClockStage.Empty&&s.Permit==0&&!s.Next.HasValue;}
 static bool Wait(Clock s){return s.Stage==ClockStage.Waiting&&s.Attempts==0&&s.Permit==0;}
 static void Assert(bool ok,string test){
  if(!ok)throw new Exception(test);
  Console.WriteLine("PASS "+test);
 }
 static void Timing(){
  var busy=ClockLab.Idle(cpu:75,input:299);
  var waiting=Waiting().Check(t,busy);
  Assert(Wait(waiting)&&waiting.IdleSeconds==299&&waiting.JudgedAt==t&&waiting.Next==t.AddMinutes(5)&&
   ProactiveClockPanel.Timing(waiting).Contains("04 分 59 秒"),"P0 CPU busy at 4:59");
  var permitted=Waiting().Check(t,ClockLab.Idle(input:300));
  Assert(permitted.Permit>0&&permitted.IdleSeconds==300&&ProactiveClockPanel.Timing(permitted).Contains("05 分 00 秒"),"P0 5:00 permit");
  waiting=waiting.Check(t.AddMinutes(5),busy).Check(t.AddMinutes(10),busy).Check(t.AddMinutes(12),Idle());
  var timing=ProactiveClockPanel.Timing(waiting);
  Assert(waiting.JudgedAt==t.AddMinutes(10)&&timing.Contains("12:10:00")&&timing.Contains("12:25:00")&&
   timing.Contains("12:30:00")&&timing.Contains("04 分 59 秒"),"P0 backoff preserves sample and expiry");
  waiting=waiting.Check(t.AddMinutes(30),Idle());
  Assert(Empty(waiting)&&waiting.DiscardReason==TraceReason.expired&&waiting.Attempts==0&&waiting.Seconds==0&&
   !waiting.ActivityRead&&Empty(waiting.Check(t.AddMinutes(31),Idle())),"P0 expiry no charge or replay");
  var s=new Clock(t);
  Assert(!s.Enabled&&Empty(ClockLab.Offer(s))&&!s.ActivityRead,"A01 default closed");
  var start=ClockLab.Morning;
  var end=start.AddHours(15);
  s=ClockLab.Ready(ClockLab.Start(end.AddSeconds(-1)));
  Assert(s.Permit>0&&s.Next==end&&Empty(s.Check(end,Idle())),"A02 quiet boundary revokes permit");
  Assert(Empty(ClockLab.Ready(ClockLab.Start(end)))&&Empty(ClockLab.Ready(ClockLab.Start(end.AddSeconds(1)))),"A02 23:00 and after");
  s=ClockLab.Offer(ClockLab.Start(start.AddSeconds(-1)));
  Assert(Empty(s)&&Empty(s.Check(start,Idle()))&&ClockLab.Ready(s.Check(start,Idle())).Permit>0,"A03 07:59:59 to 08:00 no replay");
  s=ClockLab.Spent(1);
  var midnight=new DateTimeOffset(t.Date.AddDays(1),t.Offset);
  var next=s.Check(midnight,Idle());
  Assert(next.Attempts==0&&next.Seconds==0&&next.Last==s.Last&&next.InputTokens==0&&!next.ActivityRead,"A04 midnight");
  var later=s.Now.AddMinutes(59).AddSeconds(59);
  next=ClockLab.Offer(s.Check(later,Idle()));
  Assert(next.Next==s.Now.AddHours(1)&&!next.Check(later,Idle()).ActivityRead&&next.Check(later.AddSeconds(1),Idle()).Permit>0,"A05 59:59 and 60:00");
  Assert(Empty(ClockLab.Offer(s.Switch(s.Now,false).Switch(s.Now,true))),"A05 cannot fit interval before expiry");
  s=ClockLab.Begin(Ready());
  Assert(s.Last==t&&s.Attempts==1&&s.Seconds==30,"A06 debit on simulated start");
  s=s.Finish(t.AddSeconds(8),s.Candidate,1200,60,70);
  Assert(s.Last==s.Now&&s.Next==s.Now.AddMinutes(15)&&s.Reviews==1&&s.Seconds==8,"A06 review starts new interval");
  s=s.ReportReview(t.AddMinutes(12),s.Candidate,true);
  Assert(s.Earliest==t.AddMinutes(72)&&s.Actions==1&&s.Attempts==1,"A06 last action, no double charge");
  s=ClockLab.Spent(8,5,50000);
  Assert(s.Attempts==8&&s.Actions==8&&s.Reviews==8&&s.InputTokens==400000&&s.OutputTokens==288,"A07 eight, token counters not caps");
  next=ClockLab.Ready(s.Check(s.Now.AddHours(1),Idle()));
  Assert(Empty(next)&&!next.ActivityRead&&next.Attempts==8,"A07 ninth denied");
  next=next.Switch(next.Now,false).Switch(next.Now,true);
  Assert(next.Attempts==8&&Empty(ClockLab.Offer(next))&&ClockLab.Ready(next.Check(start.AddDays(1),Idle())).Permit>0,"A08 toggle and day reset");
  s=Waiting();
  var id=s.Candidate;
  for(int i=0;i<10;i++)s=s.Offer(t.AddMinutes(i),id,t.AddMinutes(i));
  Assert(s.Expiry==t.AddMinutes(30)&&s.Candidate==id,"A09 duplicate never extends lifetime");
  var higher=Guid.NewGuid();
  s=s.Offer(s.Now,higher,s.Now,2);
  Assert(s.Candidate==higher&&s.Offer(s.Now,id,s.Now,3).Candidate==higher&&ClockLab.Offer(s).Candidate==higher,"A10 replacement and retired IDs");
  s=Ready();
  Assert(ClockLab.Offer(s).Candidate==s.Candidate&&ClockLab.Offer(ClockLab.Begin(s)).Candidate==s.Candidate,"A10 one permit or run");
  var review=ClockLab.Begin(s).Finish(t.AddSeconds(4),s.Candidate,600,24,16);
  Assert(ClockLab.Offer(review).Candidate==s.Candidate&&Empty(review.Check(review.Next.Value,Idle())),"A10 one review, expires at 15 minutes");
  s=Waiting();
  Assert(s.Check(s.Expiry.Value.AddSeconds(-1),Idle()).Permit>0&&Empty(s.Check(s.Expiry.Value,Idle()))&&Empty(s.Check(s.Expiry.Value.AddSeconds(1),Idle())),"A11 expiry boundary");
  next=s.Check(s.Expiry.Value,Idle());
  Assert(Empty(next.Offer(next.Now,s.Candidate,next.Now))&&!next.ActivityRead,"A11 no replay");
  s=ClockLab.Offer(ClockLab.Start(end.AddMinutes(-5)));
  Assert(s.Expiry==end&&Empty(s.Check(end,Idle()))&&Empty(s.Check(start.AddDays(1),Idle())),"A12 quiet clamp");
  s=Ready();
  Assert(s.Permit!=0&&s.Attempts==0&&s.Actions==0&&s.Next==t.AddSeconds(30),"A13 permit only");
  Assert(Empty(s.Begin(t.AddSeconds(30),s.Candidate,s.Permit,Idle()))&&s.Begin(t,Guid.NewGuid(),s.Permit,Idle()).Attempts==0,"A13 expired and foreign");
  next=ClockLab.Begin(s);
  Assert(next.Begin(t,s.Candidate,s.Permit,Idle()).Attempts==1&&next.Permit==0,"A13 single use");
  s=Waiting();
  for(int i=0;i<100;i++)if(Check(s,Idle()).Permit!=1)throw new Exception("non deterministic");
  Assert(Wait(s)&&!s.ActivityRead&&s.Next==t,"A14 100 pure evaluations");
  Assert(!Check(ClockLab.Start(t),Idle()).ActivityRead&&!Check(ClockLab.Start(end),Idle()).ActivityRead,"A15 no work no sensing");
 }
 static void Signals(){
  foreach(var mode in new[]{"chat","draft","manual","tasks","memory","question","fullscreen","lock","shell"}){
   var v=Idle();var a=v.Before;
   a.Chat=mode=="chat"||mode=="question";a.Draft=mode=="draft";a.Jobs=mode=="tasks"?1:0;
   a.Model=mode=="manual"||mode=="memory";a.FullScreen=mode=="fullscreen";a.Locked=mode=="lock";a.ShellBusy=mode=="shell";
   var r=Check(Waiting(),v);
   Assert(Wait(r)&&r.ActivityRead&&!r.ResourcesRead&&!r.GpuRead&&r.Next==t.AddMinutes(5),
    (a.Chat||a.Model||a.Draft||a.Jobs>0?"A16 ":"A18 ")+mode);
  }
  foreach(int seconds in new[]{0,1,18,299}){
   var allowed=Check(Waiting(),ClockLab.Idle(input:seconds));
   Assert(allowed.Permit>0&&allowed.IdleSeconds==seconds&&ProactiveClockPanel.Timing(allowed).Contains("僅供參考")&&
    allowed.Begin(t,allowed.Candidate,allowed.Permit,ClockLab.Idle(input:0)).Stage==ClockStage.Running,"A17 light use "+seconds);
  }
  Assert(Wait(Check(Waiting(),ClockLab.Idle(chat:179)))&&Check(Waiting(),ClockLab.Idle(chat:180)).Permit>0,"A17 chat 3 minutes");
  Assert(IdlePolicy.RecentDraft(299*TimeSpan.TicksPerSecond)&&!IdlePolicy.RecentDraft(300*TimeSpan.TicksPerSecond),"A17 draft 5 minutes");
  var s=Check(Waiting(),ClockLab.Idle(cpu:75,input:0));
  var next=s.Check(s.Next.Value,ClockLab.Idle(cpu:60));
  Assert(Wait(s)&&!s.GpuRead&&Wait(next)&&!next.GpuRead&&next.Check(next.Next.Value,ClockLab.Idle(cpu:50)).Permit>0,"A19 CPU recovery");
  s=Check(Waiting(),ClockLab.Idle(ram:14));
  next=s.Check(s.Next.Value,ClockLab.Idle(ram:20,gib:2.9));
  Assert(Wait(s)&&!s.GpuRead&&Wait(next)&&next.Check(next.Next.Value,ClockLab.Idle(ram:20,gib:3)).Permit>0,"A20 both recovery thresholds");
  Assert(Wait(Check(Waiting(),ClockLab.Idle(gib:1.9)))&&Check(Waiting(),ClockLab.Idle(gib:2,ram:15)).Permit>0,"A20 RAM lower bounds");
  s=Check(Waiting(),ClockLab.Idle(45));
  next=s.Check(s.Next.Value,ClockLab.Idle(35));
  Assert(Wait(s)&&s.GpuRead&&next.Permit>0,"A21 initial band then 35");
  Assert(ClockLab.Begin(next).Stage==ClockStage.Running&&next.Begin(next.Now,next.Candidate,next.Permit,ClockLab.Idle(59)).Attempts==1,"A21 59 after idle");
  s=next.Begin(next.Now,next.Candidate,next.Permit,ClockLab.Idle(60,input:0));
  Assert(Wait(s)&&Wait(s.Check(s.Next.Value,ClockLab.Idle(36))),"A21 GPU 60 to 36 revokes permit");
  var failure=Idle();failure.Before.Failure="偵測失敗";
  var noInput=Idle();noInput.Before.IdleMinutes=null;
  var invalidAfter=Idle();invalidAfter.After=Idle().After;invalidAfter.After.IdleMinutes=double.NaN;
  var missing=Idle();missing.Resources=null;
  foreach(var bad in new[]{failure,noInput,invalidAfter,missing,null,ClockLab.Idle(double.NaN),ClockLab.Idle(101),ClockLab.Idle(cpu:-1),ClockLab.Idle(gib:double.PositiveInfinity)}){
   var d=Check(Waiting(),bad);
   Assert(Wait(d)&&d.Next==t.AddMinutes(15)&&d.Reason.Contains("失敗"),"A22 failed signal "+d.Reason);
  }
  var busy=ClockLab.Idle(cpu:75,input:60);
  s=Check(Waiting(),busy);
  var replace=ClockLab.Offer(s.Check(t.AddSeconds(1),Idle()));
  Assert(replace.Next==s.Next&&!replace.Check(t.AddMinutes(1),Idle()).ActivityRead,"A23 replacement preserves delay");
  s=s.Check(s.Next.Value,busy);s=s.Check(s.Next.Value,busy);
  Assert(s.Next==t.AddMinutes(25)&&s.Check(s.Next.Value,Idle()).Permit>0,"A23 5 5 15 idle recovery");
  s=s.Check(s.Next.Value,busy);
  Assert(s.Next==s.Expiry&&Empty(s.Check(s.Next.Value,Idle()))&&s.Attempts==0,"A23 clamp to expiry");
  Assert(Check(Waiting(),ClockLab.Idle(85)).Next==t.AddMinutes(15),"A23 GPU 85");
  var state=new IdleState();
  foreach(int delay in new[]{15,30,60,60}){
   int minutes=IdlePolicy.Evaluate(new IdleDecision(),state,t,new ClockSignals.Sample(failure),CancellationToken.None);
   Assert(minutes==delay,"A23 isolated failure delay "+delay);
  }
  state=new IdleState{BusySinceUtc=t.AddHours(-1).UtcTicks};
  Assert(IdlePolicy.Evaluate(new IdleDecision(),state,t,new ClockSignals.Sample(busy),CancellationToken.None)==30,"A23 long busy");
  var change=Idle();change.After=Idle().After;change.After.Chat=true;
  s=Check(Waiting(),change);
  Assert(Wait(s)&&s.GpuRead,"A24 chat during GPU");
  change=Idle();change.Emergency=true;
  s=Check(Waiting(),change);
  Assert(s.Stopped&&Empty(s)&&!s.Switch(t,true).Enabled&&!s.Resume(t).Enabled&&s.Resume(t).Switch(t,true).Enabled,"A24 stop latched");
  change=Idle();change.DisabledDuringSample=true;
  s=Check(Waiting(),change);
  Assert(!s.Enabled&&Empty(s)&&s.Attempts==0,"A24 disabled during sampling");
  change=Idle();change.Elapsed=TimeSpan.FromSeconds(2);
  Assert(Empty(Check(ClockLab.Offer(ClockLab.Start(ClockLab.Morning.AddHours(15).AddSeconds(-1))),change)),"A24 cross 23 during sample");
  Assert(Empty(Ready().EmergencyStop(t))&&Empty(ClockLab.Begin(Ready()).EmergencyStop(t)),"A24 stop permit and execution");
  var json=SecureFiles.Json();
  var legacy=json.Deserialize<DiaryScheduleState>("{\"Enabled\":true,\"GpuKnown\":true,\"GpuBusy\":true,\"CpuBusy\":true,\"RamBusy\":true,\"Failures\":2,\"BusyChecks\":4,\"BusySinceUtc\":1234}");
  var restored=json.Deserialize<DiaryScheduleState>(json.Serialize(legacy));
  Assert(restored.Enabled&&restored.GpuKnown&&restored.GpuBusy&&restored.CpuBusy&&restored.RamBusy&&restored.Failures==2&&restored.BusyChecks==4&&restored.BusySinceUtc==1234,"B01 legacy diary state field roundtrip");
  var diary=new DiaryScheduleState();
  var shared=new IdleState();
  foreach(var v in new[]{busy,missing,ClockLab.Idle(cpu:77),ClockLab.Idle(ram:10),ClockLab.Idle(70),ClockLab.Idle(36),ClockLab.Idle(35),Idle()}){
   var d=new DiaryDecision{Sample=true};var other=new IdleDecision();
   DiarySchedulePolicy.Evaluate(d,diary,t,new ClockSignals.Sample(v),CancellationToken.None);
   int min=IdlePolicy.Evaluate(other,shared,t,new ClockSignals.Sample(v),CancellationToken.None);
   Assert(d.Next==t.AddMinutes(min)&&other.Ready==d.Ready&&other.Reason==d.Reason&&other.Gpu==d.Gpu,"B01 parity "+d.Reason);
  }
 }
 static void Accounting(){
  var late=ClockLab.Begin(ClockLab.Ready(ClockLab.Start(ClockLab.Morning.AddHours(14).AddMinutes(59))));
  var cutoff=late.Finish(late.Now.AddSeconds(2),late.Candidate,200,70,50);
  Assert(cutoff.Next==ClockLab.Morning.AddHours(15)&&Empty(cutoff.Check(cutoff.Next.Value,Idle())),"A12 pending review stops at quiet hours");
  var s=ClockLab.Begin(Ready());
  Assert(Empty(s.Check(t.AddSeconds(30),Idle()))&&s.Seconds==30,"G02 simulated deadline");
  Assert(Empty(s.Finish(t.AddSeconds(2),s.Candidate,100,128,40))&&Empty(s.Finish(t.AddSeconds(2),s.Candidate,100,30,81)),"G02 token or visible character limit");
  var r=s.Finish(t.AddSeconds(2),s.Candidate,1234,127,80);
  Assert(r.Stage==ClockStage.Review&&r.InputTokens==1234&&r.OutputTokens==127&&r.Seconds==2,"G03 separate counts");
  r=r.ReportReview(r.Now,r.Candidate,false);
  Assert(Empty(r)&&r.Attempts==1&&r.Actions==0,"G01 rejected still charged");
  s=ClockLab.Spent(6,29);
  s=ClockLab.Begin(ClockLab.Ready(s.Check(s.Now.AddHours(1),Idle())));
  Assert(s.Next==s.Now.AddSeconds(6)&&s.Seconds==180&&s.Attempts==7,"G02 only six seconds left");
  s=ClockLab.Ready(s.Check(s.Now.AddHours(1),Idle()));
  Assert(Empty(s)&&!s.ActivityRead&&s.Seconds==180,"G02 daily seconds cap");
  s=Ready().Check(t.AddSeconds(-1),Idle());
  Assert(s.Stopped&&!s.Enabled&&Empty(s),"B05 simulated backwards");
 }
 [STAThread] static int Main(string[] args){
  Console.OutputEncoding=new UTF8Encoding(false);
  try{
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   if(args.Contains("--preview")){new ProactiveClockPreview().ShowDialog();return 0;}
   Timing();Signals();Accounting();
   ProactiveClockPreview.Smoke();
   Assert(!Directory.Exists(SecureFiles.Home),"A14 no data, logs or state written");
   return 0;
  }catch(Exception ex){Console.WriteLine("FAIL "+ex);return 1;}
 }
}
