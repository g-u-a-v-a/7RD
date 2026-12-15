using System;
using System.IO;
using System.Threading;

namespace WhaleDesk {
 internal static partial class DiaryStore {
  const string ScheduleFile="auto-summary-state";
  internal static event Action ScheduleChanged;
  static void NotifySchedule(){
   var notify=ScheduleChanged;
   if(notify!=null)notify();
  }
  internal static DiaryScheduleState Schedule(){
   lock(SecureFiles.Gate){
    if(!File.Exists(PathFor(ScheduleFile)))return new DiaryScheduleState();
    var state=Read<DiaryScheduleState>(ScheduleFile);
    if(state==null||state.Version!=1||state.Requests<0||state.Successes<0||state.Seconds<0||
       state.NextUtc<0||state.NextUtc>DateTime.MaxValue.Ticks)
     throw new IOException("排程狀態異常，保留原檔並停止模擬。");
    return state;
   }
  }
  internal static void EnableSimulation(bool enabled){
   lock(SecureFiles.Gate)using(BeginWrite()){
    if(enabled&&!Enabled)throw new IOException("請先開啟本機日記。");
    var state=Schedule();
    state.Enabled=enabled;state.ClearQueue();state.Reason=null;
    Write(ScheduleFile,state);
   }
   NotifySchedule();
  }
  // Called under BeginWrite before deletion. Keep both days across midnight and restarts.
  static void SuppressClearedDay(string day){
   string today=Day(DateTime.Today),yesterday=Day(DateTime.Today.AddDays(-1));
   if(day!=today&&day!=yesterday)return;
   DiaryScheduleState state;
   try{state=Schedule();}catch(IOException){return;} // damaged schedule already fails closed
   if(day==today){
    if(state.SkipToday==yesterday)state.SkipYesterday=yesterday;
    state.SkipToday=day;
   }else state.SkipYesterday=day;
   if(state.Pending==day)state.ClearQueue();
   Write(ScheduleFile,state);
  }
  internal static DiaryDecision Decide(DateTimeOffset now,IDiaryProbe probe,CancellationToken ct,Func<DateTimeOffset> clock){
   DiaryScheduleState state;
   DiaryView source;
   string stamp;
   lock(SecureFiles.Gate){
    state=Schedule();
    if(!state.Enabled||!Enabled)return new DiaryDecision{Reason="模擬已關閉"};
    SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
    stamp=Revision(ScheduleFile);
    source=View(now.Date.AddDays(-1));
   }
   var result=DiarySchedulePolicy.Plan(state,now,source);
   DiarySchedulePolicy.Evaluate(result,state,now,probe,ct);
   ct.ThrowIfCancellationRequested();
   lock(SecureFiles.Gate)using(BeginWrite()){
    var end=clock();
    if(!Enabled||stamp!=Revision(ScheduleFile)||end.Date!=now.Date||end<now||
       (result.Sample&&(end.Hour>=23||end.Hour<8)))
     throw new IOException("狀態或時段已變更");
    Current(source);
    ct.ThrowIfCancellationRequested();
    Write(ScheduleFile,state);
   }
   return result;
  }
 }

 // One-shot timer; never create a model client, consume a request, or save a summary.
 internal sealed class DiarySchedule:IDisposable {
  readonly object gate=new object();
  readonly IDiaryProbe probe;
  Timer timer;
  CancellationTokenSource run;
  volatile bool disposed;
  bool again,halted;
  CancellationTokenRegistration stop;
  internal DiaryDecision Last {get;private set;}
  internal event Action Changed;
  internal DiarySchedule(IDiaryProbe sensors){
   probe=sensors;
   DiaryStore.ScheduleChanged+=Reset;
   Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChanged;
   Microsoft.Win32.SystemEvents.TimeChanged+=ClockChanged;
   Reset(true);
  }
  static DiaryDecision Pause(string reason){return new DiaryDecision{Reason=reason,GpuSkip=reason};}
  void Publish(DiaryDecision d){
   Last=d;
   var notify=Changed;
   if(notify!=null)notify();
  }
  void Halt(){
   lock(gate){
    if(disposed)return;
    if(timer!=null){timer.Dispose();timer=null;}
    again=false;halted=true;
    if(run!=null)run.Cancel();
    Publish(Pause("緊急停止，需手動恢復"));
   }
  }
  void PowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){
   if(e.Mode==Microsoft.Win32.PowerModes.Resume)Reset(true);
  }
  void ClockChanged(object sender,EventArgs e){Reset(false);}
  void Reset(){Reset(false);}
  readonly object resetGate=new object();
  void Reset(bool restore){
   lock(resetGate)Rearm(restore);
  }
  void Rearm(bool restore){
   if(disposed)return;
   stop.Dispose();
   var token=SafetyPolicy.StopToken;
   // Read files outside the timer lock: emergency-stop callbacks also need that lock.
   DiaryScheduleState state=null;
   bool diaryEnabled=false;
   try{
    state=DiaryStore.Schedule();
    if(state.Enabled)diaryEnabled=DiaryStore.Enabled;
   }catch{state=null;}
   lock(gate){
    if(disposed)return;
    if(timer!=null){timer.Dispose();timer=null;}
    if(run!=null)run.Cancel();
    again=false;
    try{
     if(state==null){Publish(Pause("排程設定無法讀取，已停止"));return;}
     if(!state.Enabled){halted=false;Publish(Pause("模擬已關閉"));return;}
     if(!diaryEnabled){Publish(Pause("日記已停用"));return;}
     if(halted){Publish(Pause("緊急停止後請重新勾選模擬"));return;}
     if(token.IsCancellationRequested){Halt();return;}
     stop=token.Register(Halt);
     if(token.IsCancellationRequested)return;
     var now=DateTimeOffset.Now;
     if(restore&&run==null&&state.Pending==DiarySchedulePolicy.Day(now.Date.AddDays(-1))&&state.NextUtc>now.UtcTicks&&
        state.NextUtc<=DiarySchedulePolicy.Local(now.Date.AddDays(1)).UtcTicks){
      var due=new DateTimeOffset(state.NextUtc,TimeSpan.Zero);
      var previous=Pause("恢復排程 · "+state.Reason);
      previous.Next=due;previous.Pending=state.Pending;previous.Requests=state.Requests;previous.Successes=state.Successes;
      Publish(previous);Arm(due-now);return;
     }
     Publish(Pause("等待檢查"));
     if(run!=null)again=true;
     else Arm(TimeSpan.Zero);
    }catch{Publish(Pause("排程設定無法讀取，已停止"));}
   }
  }
  void Arm(TimeSpan delay){
   if(timer!=null)timer.Dispose();
   timer=new Timer(Tick,null,delay,Timeout.InfiniteTimeSpan);
  }
  void Tick(object unused){
   CancellationToken token;
   lock(gate){
    if(disposed||run!=null||timer==null)return;
    run=new CancellationTokenSource();token=run.Token;
   }
   DiaryDecision d;
   try{d=DiaryStore.Decide(DateTimeOffset.Now,probe,token,()=>DateTimeOffset.Now);}
   catch{
    d=Pause("權限、來源或狀態核對失敗，延後檢查");
    d.Next=DateTimeOffset.Now.AddMinutes(15);
   }
   lock(gate){
    run.Dispose();run=null;
    if(disposed)return;
    if(again){again=false;Arm(TimeSpan.Zero);return;}
    if(token.IsCancellationRequested)return;
    Publish(d);
    if(d.Next.HasValue){
     var delay=d.Next.Value-DateTimeOffset.Now;
     Arm(delay<TimeSpan.FromMinutes(1)?TimeSpan.FromMinutes(1):delay);
    }
   }
  }
  public void Dispose(){
   DiaryStore.ScheduleChanged-=Reset;
   Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChanged;
   Microsoft.Win32.SystemEvents.TimeChanged-=ClockChanged;
   lock(gate){
    disposed=true;
    if(timer!=null)timer.Dispose();
    if(run!=null)run.Cancel();
   }
   stop.Dispose();
  }
 }
}
