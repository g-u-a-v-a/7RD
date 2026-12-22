using System;
using System.Threading;

namespace WhaleDesk {
 // Keep the original public diary state field names for encrypted JSON compatibility.
 internal class IdleState {
  public bool GpuKnown,GpuBusy,CpuBusy,RamBusy;
  public int Failures,BusyChecks;
  public long BusySinceUtc;
  internal IdleState Copy(){return (IdleState)MemberwiseClone();}
 }
 internal class IdleDecision {
  public bool Ready,Failed;
  public string Reason;
  public DiaryActivity Activity;
  public double? Gpu;
 }
 internal enum InputPolicy { RequireIdle, Proactive }
 internal static class IdlePolicy {
  internal static bool RecentChat(long elapsedTicks){return elapsedTicks<3*TimeSpan.TicksPerMinute;}
  internal static bool RecentDraft(long elapsedTicks){return elapsedTicks<5*TimeSpan.TicksPerMinute;}
  static bool Percent(double value){return value>=0&&value<=100;}
  static string Probe(IdleDecision d,IdleState state,IDiaryProbe probe,CancellationToken ct,InputPolicy input){
   string stage="前景活動";
   try{
    ct.ThrowIfCancellationRequested();
    d.Activity=probe.Activity();
    string busy=d.Activity.Busy(input);
    if(busy!=null){d.Failed=d.Activity.Failure!=null||busy.Contains("失敗");return busy;}
    stage="CPU／RAM";ct.ThrowIfCancellationRequested();
    var r=probe.Resources(ct);
    if(!Percent(r.Cpu)||!Percent(r.AvailablePercent)||!(r.AvailableGiB>=0)||Double.IsInfinity(r.AvailableGiB))
     throw new InvalidOperationException();
    state.CpuBusy=r.Cpu>=75||(state.CpuBusy&&r.Cpu>50);
    state.RamBusy=r.AvailablePercent<15||r.AvailableGiB<2||(state.RamBusy&&(r.AvailablePercent<20||r.AvailableGiB<3));
    if(state.CpuBusy)return "CPU 忙線";
    if(state.RamBusy)return "可用記憶體不足";
    stage="GPU";ct.ThrowIfCancellationRequested();
    double value=probe.Gpu(ct);
    if(!Percent(value))throw new InvalidOperationException();
    d.Gpu=value;
    state.GpuBusy=value>=60||(value>35&&(state.GpuBusy||!state.GpuKnown));
    state.GpuKnown=true;
    if(state.GpuBusy)return "GPU 忙線，等待降至 35%";
    stage="前景活動";ct.ThrowIfCancellationRequested();
    d.Activity=probe.Activity();
    busy=d.Activity.Busy(input);
    d.Failed=d.Activity.Failure!=null||(busy!=null&&busy.Contains("失敗"));
    return busy;
   }catch(OperationCanceledException){throw;}
   catch{d.Failed=true;return stage+"偵測失敗";}
  }
  internal static int Evaluate(IdleDecision d,IdleState state,DateTimeOffset now,IDiaryProbe probe,CancellationToken ct,InputPolicy input=InputPolicy.RequireIdle){
   string busy=Probe(d,state,probe,ct,input);
   d.Ready=busy==null;d.Reason=busy??"可執行";
   int minutes=5;
   if(d.Ready){
    state.BusyChecks=state.Failures=0;state.BusySinceUtc=0;
    minutes=15;
   }else{
    if(state.BusySinceUtc==0)state.BusySinceUtc=now.UtcTicks;
    state.BusyChecks++;
    state.Failures=d.Failed?state.Failures+1:0;
    if(state.BusyChecks>=3||d.Gpu>=85)minutes=15;
    if(now.UtcTicks-state.BusySinceUtc>=TimeSpan.TicksPerHour)minutes=30;
    if(d.Failed)minutes=state.Failures==1?15:state.Failures==2?30:60;
   }
   return minutes;
  }
 }
}
