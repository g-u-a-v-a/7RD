using System;
using System.Diagnostics;
using System.Threading;

namespace WhaleDesk {
 // Only one timer callback owns this cache. Foreground signals are never cached.
 internal sealed class RoundProbe:IDiaryProbe {
  readonly IDiaryProbe source;
  internal RoundProbe Proactive(){return source is DiaryIdleProbe?new RoundProbe(SustainedProbe.For(source)):this;}
  internal IDiaryProbe Source {get{return source;}}
  Lazy<DiaryResources> resources;
  Lazy<double> gpu;
  internal bool ActivityRead,ResourcesRead,GpuRead;
  internal RoundProbe(IDiaryProbe source){this.source=source;}
  public DiaryActivity Activity(){ActivityRead=true;return source.Activity();}
  public DiaryResources Resources(CancellationToken token){
   ResourcesRead=true;
   if(resources==null)resources=new Lazy<DiaryResources>(()=>source.Resources(token));
   return resources.Value;
  }
  public double Gpu(CancellationToken token){
   GpuRead=true;
   if(gpu==null)gpu=new Lazy<double>(()=>source.Gpu(token));
   return gpu.Value;
  }
 }
 internal sealed partial class ProactiveClockPolicy {
  internal ProactiveClockPolicy Block(string reason){
   var s=At(Now);s.Halt(reason);return s;
  }
  internal ProactiveClockPolicy Observe(Func<DateTimeOffset> time,RoundProbe probe,CancellationToken token,
    bool priority,bool failure,bool consume){
   var s=At(time());
   if((priority||failure)&&s.Stage==ClockStage.Permitted)s.Stage=ClockStage.Waiting;
   else if(priority&&s.Stage==ClockStage.Waiting&&s.Next<=s.Now.AddMinutes(1))s.Next=s.Now;
   else if(!consume&&(s.Stage!=ClockStage.Waiting||s.Now<s.Next))return s;
   if(consume&&s.Stage!=ClockStage.Permitted||!s.Eligible())return s;
   if(priority||failure)
    return s.Decision(new IdleDecision{Reason=failure?"摘要排程核對失敗":"每日摘要優先"},failure?15:5,false);
   var d=new IdleDecision();
   probe=probe.Proactive();
   int delay=IdlePolicy.Evaluate(d,s.idle,s.Now,probe,token,InputPolicy.Proactive);
   token.ThrowIfCancellationRequested();
   s=s.At(time());
   s.ActivityRead=probe.ActivityRead;s.ResourcesRead=probe.ResourcesRead;s.GpuRead=probe.GpuRead;s.GpuValue=d.Gpu;
   if(s.Stage==ClockStage.Empty||!s.Eligible())return s;
   return s.Decision(d,delay,consume);
  }
 }
 internal sealed class ProactiveClock:IDisposable {
  readonly object gate=new object();
  readonly ProactiveClockStore store=new ProactiveClockStore();
  readonly Func<DateTimeOffset> time;
  readonly Func<TimeSpan> elapsed;
  DateTimeOffset wall;
  TimeSpan ticks;
  volatile ProactiveClockPolicy state;
  ProactiveClockPolicy beforeReservation;
  // Only a matching, unclaimed attempt may return its charge. Recover discards the permit
  // while retaining its serial, deduplication set and all earlier charges.
  internal bool RefundIdentityFailure(ProactiveClockPolicy expected){
   lock(gate){
    var prior=beforeReservation;
    var t=time();
    if(prior==null||expected!=state||!Last.Enabled||!Stable(t)||prior.Candidate!=state.Candidate||
       (state.Stage!=ClockStage.Review&&state.Stage!=ClockStage.Running)||state.Actions!=prior.Actions||
       state.Attempts!=prior.Attempts+1||state.Next<=t||state.Expiry<=t)return false;
    var restored=prior.Recover(t,false);
    Commit(restored);
    if(Last!=restored)return false;
    beforeReservation=null;
   }
   Notify();return true;
  }
  volatile bool disposed,fault;
  sealed class Grant {
   internal readonly CancellationToken Token=SafetyPolicy.StopToken;
  }
  volatile Grant grant=new Grant();
  CancellationTokenRegistration stop;
  void WatchStop(){
   stop=grant.Token.Register(()=>ThreadPool.QueueUserWorkItem(_=>Notify()));
  }
  internal event Action Changed;
  internal ProactiveClockPolicy Last {
   get{
    var s=state;
    if(disposed||grant.Token.IsCancellationRequested)return s.EmergencyStop(s.Now);
    return s;
   }
  }
  internal ProactiveClock(Func<DateTimeOffset> clock=null,Func<TimeSpan> monotonic=null){
   time=clock??(()=>DateTimeOffset.Now);
   var watch=Stopwatch.StartNew();
   elapsed=monotonic??(()=>watch.Elapsed);
   wall=time();ticks=elapsed();
   state=new ProactiveClockPolicy(wall);
   WatchStop();
   try{
    state=store.Open(wall);
    if(state.Enabled)Commit(state);
   }catch{Fail();}
  }
  void Fail(){
   fault=true;
   state=state.Block("狀態檔無法安全讀寫，已停用並保留原檔");
  }
  void Notify(){var notify=Changed;if(notify!=null)notify();}
  bool Stable(DateTimeOffset now){
   var stamp=elapsed();
   if(now<wall||wall.Offset!=now.Offset||Math.Abs(((now-wall)-(stamp-ticks)).TotalSeconds)>30)return false;
   wall=now;ticks=stamp;return true;
  }
  void Commit(ProactiveClockPolicy next){
   if(disposed||fault||grant.Token.IsCancellationRequested)return;
   try{
    store.Save(next);
    var old=state;
    state=next;
    if(old.Candidate!=Guid.Empty&&old.Candidate!=next.Candidate&&next.Actions<=old.Actions){
     var reason=next.DiscardReason;
     if(reason==TraceReason.none)reason=!next.Enabled?TraceReason.disabled:
      next.Candidate!=Guid.Empty?TraceReason.superseded:TraceReason.cancelled;
     ProactiveDiagnostics.Write(TraceEvent.candidate_discarded,reason,old.Connection);
    }
    if(next.Deferred!=TraceReason.none&&next.Stage==ClockStage.Waiting)
     ProactiveDiagnostics.Write(TraceEvent.clock_deferred,next.Deferred,next.Connection,
      next.Deferred==TraceReason.wake_delay||next.Deferred==TraceReason.backoff||next.Deferred==TraceReason.interval?
       null:next.IdleSeconds);
   }catch(OperationCanceledException){}
   catch{Fail();}
  }
  internal void SetEnabled(bool on){
   lock(gate){
    if(disposed||fault)return;
    var now=time();
    if(Last.Stopped){
     if(!on||SafetyPolicy.StopToken.IsCancellationRequested)return;
     if(now<state.Now||now.Date<state.Now.Date)return;
     var restored=Last.ConfirmTime(now);
     stop.Dispose();grant=new Grant();WatchStop();wall=now;ticks=elapsed();
     Commit(restored.Switch(now,true));
    }else if(!state.Enabled&&on){
     Commit(Stable(now)?state.Switch(now,true):state.Block("時間變動，請核對後啟用"));
    }else if(state.Enabled!=on)Commit(state.Switch(state.Now,false));
   }
   Notify();
  }
  internal volatile TraceReason LastRejection;
  internal bool Reject(TraceReason reason,long connection=0){
   LastRejection=reason;
   ProactiveDiagnostics.Write(TraceEvent.candidate_rejected,reason,connection);
   return false;
  }
  internal void Offer(Guid id,long connection=0,long historyRevision=0){
   lock(gate){
    if(!Last.Enabled){Reject(TraceReason.clock_disabled,connection);return;}
    var now=time();
    Commit(Stable(now)?state.Offer(now,id,now,connection:connection,historyRevision:historyRevision):state.Block("時間變動，請重新核對後啟用"));
    if(Last.Candidate==id&&id!=Guid.Empty)ProactiveDiagnostics.Write(TraceEvent.candidate_accepted,connection:connection);
    else Reject(fault?TraceReason.storage_error:now.Hour<8||now.Hour>=23?TraceReason.quiet:
     state.Attempts>=ProactiveClockPolicy.Limit||state.Seconds>=ProactiveClockPolicy.DailySeconds?TraceReason.quota:
     state.Earliest>now?TraceReason.interval:TraceReason.clock_rejected,connection);
   }
   Notify();
  }
  internal void Recover(bool wake){
   lock(gate){
    if(!Last.Enabled)return;
    var now=time();
    Commit(Stable(now)?state.Recover(now,wake):state.Block("時間異常，請重新核對後啟用"));
   }
   Notify();
  }
  internal void Poll(RoundProbe probe,CancellationToken ct,bool priority=false,bool failure=false){
   var old=state;
   Evaluate(probe,ct,priority,failure,Guid.Empty,0);
   if(state!=old)Notify();
  }
  internal bool Settle(ProactiveClockPolicy expected,ProactiveClockPolicy next){
   lock(gate){
    if(disposed||fault||state!=expected||!Last.Enabled||!Stable(time()))return false;
    Commit(next);
    if(state!=next)return false;
   }
   Notify();return true;
  }
  // Only the exact ledger snapshot that reserved this work may advance it.
  // Persist the attempt before I/O, even when a later receipt will be uncertain.
  internal bool UpdateSpeech(ProactiveClockPolicy expected,bool finish,bool send,int tokens,int characters,bool generated=false,int input=0){
   bool ok;
   lock(gate){
    var now=time();
    if(disposed||fault||!Last.Enabled||state!=expected||
       state.Stage!=(finish?ClockStage.Running:ClockStage.Review))return false;
    if(!Stable(now)){Commit(state.Block("時間異常，發言取消"));return false;}
    if(send&&(state.Actions>=ProactiveClockPolicy.Limit||state.Attempts>ProactiveClockPolicy.Limit||
       state.Seconds>ProactiveClockPolicy.DailySeconds||state.Reviews<=state.Actions))return false;
    var next=finish?state.Finish(now,state.Candidate,input,tokens,characters,true):
      state.ReportReview(now,state.Candidate,send,true,generated);
    Commit(next);
    ok=Last==next&&(finish?next.Stage==ClockStage.Review:!send||next.Actions==expected.Actions+1);
   }
   Notify();return ok;
  }
  // Accounting only. Never returns a delivery capability or starts work.
  internal bool Reserve(IDiaryProbe probe,CancellationToken ct,Guid id,long permit){
   if(permit<=0||id==Guid.Empty)return false;
   var result=Evaluate(new RoundProbe(probe),ct,false,false,id,permit);
   Notify();return result;
  }
  bool Evaluate(RoundProbe probe,CancellationToken ct,bool priority,bool failure,Guid id,long permit){
   bool consume=permit>0;
   ProactiveClockPolicy before;
   Grant permission;
   lock(gate){
    before=Last;permission=grant;
    if(!before.Enabled||!before.Next.HasValue)return false;
    if(consume&&(before.Permit!=permit||before.Candidate!=id))return false;
    if(!Stable(time())){Commit(before.Block("時間異常，請重新核對後啟用"));return false;}
    bool yield=(priority||failure)&&before.Permit>0||
     priority&&before.Stage==ClockStage.Waiting&&before.Next<=wall.AddMinutes(1);
    if(!consume&&wall<before.Next&&!yield)return false;
    try{store.CheckAccess();}catch{Fail();return false;}
   }
   using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct,permission.Token)){
    ProactiveClockPolicy next;
    try{next=before.Observe(time,probe,cancel.Token,priority,failure,consume);}
    catch(OperationCanceledException){
     if(cancel.IsCancellationRequested)return false;
     next=before.Observe(time,null,CancellationToken.None,false,true,false);
    }
    lock(gate){
     if(cancel.IsCancellationRequested||before!=state||disposed)return false;
     Commit(Stable(time())?next:before.Block("取樣期間時間變動，已停止"));
     if(!consume||Last.Stage!=ClockStage.Running)return false;
     beforeReservation=before;
     return true;
    }
   }
  }
  public void Dispose(){
   lock(gate){
    if(disposed)return;
    try{if(Last.Enabled)store.Save(state,true);}
    catch{Fail();}
    disposed=true;stop.Dispose();store.Dispose();
   }
  }
 }
}
