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
    if(state==null||state.Version!=1||(state.Automatic&&String.IsNullOrEmpty(state.Consent))||state.Requests<0||state.Successes<0||state.Seconds<0||
       state.NextUtc<0||state.NextUtc>DateTime.MaxValue.Ticks)
     throw new IOException("排程狀態異常，保留原檔並停止排程。");
    return state;
   }
  }
  internal static void EnableSimulation(bool enabled){SetSchedule(enabled,false);}
  internal static void SetSchedule(bool enabled,bool automatic){
   lock(SecureFiles.Gate)using(BeginWrite()){
    if(enabled&&!Enabled)throw new IOException("請先開啟本機日記。");
    var state=Schedule();
    state.Enabled=enabled;state.Automatic=enabled&&automatic;
    state.Consent=state.Automatic?Guid.NewGuid().ToString("N"):null;
    state.ClearQueue();state.Reason=null;
    Write(ScheduleFile,state);
   }
   NotifySchedule();
  }
  // Turning the diary back on must not revive an earlier grant.
  static void RevokeAutomatic(){
   DiaryScheduleState state;
   try{state=Schedule();}catch(IOException){return;} // corrupted file is already blocked
   if(!state.Automatic)return;
   state.Enabled=state.Automatic=false;state.Consent=null;
   state.ClearQueue();state.Reason=null;
   Write(ScheduleFile,state);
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
    if(!state.Enabled||!Enabled)return new DiaryDecision{Reason="排程已關閉"};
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

 // A legacy simulation setting never authorizes model calls.
 internal sealed class DiarySchedule:IDisposable {
  readonly object gate=new object();
  readonly IDiaryProbe probe;
  Timer timer;
  DateTimeOffset? diaryDue;
  long generation;
  internal DesktopConversation Conversation;
  internal readonly ProactiveClock Proactive;
  internal readonly SpeechGate Speech;
  CancellationTokenSource run;
  volatile bool disposed;
  bool again,halted,suspended;
  CancellationTokenRegistration stop;
  volatile DiaryDecision last;
  internal DiaryDecision Last {get{return last;}}
  internal event Action Changed;
  readonly Func<IAutomaticSummarizer> factory;
  readonly Func<DateTimeOffset> clock;
  internal bool CanGenerate {get{return factory!=null;}}
  internal DiarySchedule(IDiaryProbe sensors,Func<IAutomaticSummarizer> modelFactory=null,Func<DateTimeOffset> time=null,ProactiveClock proactive=null){
   Proactive=proactive;
   if(Proactive!=null){
    Proactive.Changed+=Refresh;
    Speech=new SpeechGate(Guid.NewGuid(),time);
    Speech.AttachDiscord(Proactive,sensors,DiscordBot.SpeechSession);
    Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChanged;
   }
   clock=time??(()=>DateTimeOffset.Now);
   factory=modelFactory;
   probe=sensors;
   DiaryStore.ScheduleChanged+=Reset;
   Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChanged;
   Microsoft.Win32.SystemEvents.TimeChanged+=ClockChanged;
   Reset(true);
  }
  static DiaryDecision Pause(string reason){return new DiaryDecision{Reason=reason,GpuSkip=reason};}
  void Publish(DiaryDecision d){
   last=d;
   var notify=Changed;
   if(notify!=null)notify();
  }
  void Halt(){
   lock(gate){
    if(disposed)return;
    if(timer!=null){timer.Dispose();timer=null;}
    diaryDue=null;again=false;halted=true;
    if(run!=null)run.Cancel();
    Publish(Pause("緊急停止，需手動恢復"));
   }
  }
  void SessionChanged(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
   if(Conversation!=null)Conversation.Returned();
   if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock||e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLogoff||
      e.Reason==Microsoft.Win32.SessionSwitchReason.RemoteDisconnect||e.Reason==Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect)
    Speech.Revoke();
  }
  void PowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){
   if(e.Mode==Microsoft.Win32.PowerModes.Suspend){
    if(Speech!=null)Speech.Revoke();
    lock(gate){
     suspended=true;
     if(run!=null)run.Cancel();
     Refresh();
    }
    if(Proactive!=null)Proactive.Recover(false);
   }else if(e.Mode==Microsoft.Win32.PowerModes.Resume){
    if(Conversation!=null)Conversation.Returned();
    if(Proactive!=null)Proactive.Recover(true);
    lock(gate)suspended=false;
    Reset(true);
   }
  }
  void ClockChanged(object sender,EventArgs e){if(Speech!=null)Speech.Revoke();if(Proactive!=null)Proactive.Recover(false);Reset(false);}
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
    diaryDue=null;again=false;
    try{
     if(state==null){Publish(Pause("排程設定無法讀取，已停止"));return;}
     if(!state.Enabled){halted=false;Publish(Pause("排程已關閉"));return;}
     if(!diaryEnabled){Publish(Pause("日記已停用"));return;}
     if(halted){Publish(Pause("緊急停止後請先關閉排程再重新啟用"));return;}
     if(token.IsCancellationRequested){Halt();return;}
     stop=token.Register(Halt);
     if(token.IsCancellationRequested)return;
     var now=clock();
     if(restore&&run==null&&state.Pending==DiarySchedulePolicy.Day(now.Date.AddDays(-1))&&state.NextUtc>now.UtcTicks&&
        state.NextUtc<=DiarySchedulePolicy.Local(now.Date.AddDays(1)).UtcTicks){
      var due=new DateTimeOffset(state.NextUtc,TimeSpan.Zero);
      var previous=Pause("恢復排程 · "+state.Reason);
      previous.Automatic=state.Automatic;previous.Seconds=state.Seconds;
      previous.Next=due;previous.Pending=state.Pending;previous.Requests=state.Requests;previous.Successes=state.Successes;
      Publish(previous);Arm(due-now);return;
     }
     Publish(Pause("等待檢查"));
     if(run!=null)again=true;
     else Arm(TimeSpan.Zero);
    }catch{Publish(Pause("排程設定無法讀取，已停止"));}
    finally{Refresh();}
   }
  }
  void Arm(TimeSpan delay){
   diaryDue=clock()+delay;
   Refresh();
  }
  void Refresh(){
   lock(gate){
    generation++;
    if(timer!=null){timer.Dispose();timer=null;}
    if(disposed||run!=null||suspended)return;
    var due=diaryDue;
    var state=Proactive==null?null:Proactive.Last;
    var other=state==null?null:state.Next;
    // Coalesce close retries without delaying an expiry or using an earlier idle result.
    bool together=other<due&&state.Stage==ClockStage.Waiting&&due<state.Expiry&&
     (due.Value-other.Value).TotalSeconds<=2;
    if(!together&&(!due.HasValue||other<due))due=other;
    if(!due.HasValue)return;
    var delay=due.Value-clock();
    if(delay<TimeSpan.Zero)delay=TimeSpan.Zero;
    else if(delay.TotalMilliseconds<1)delay=TimeSpan.FromMilliseconds(1);
    timer=new Timer(Tick,generation,delay,Timeout.InfiniteTimeSpan);
   }
  }
  async void Tick(object ticket){
   CancellationToken token;
   bool diary;
   lock(gate){
    if(disposed||suspended||run!=null||timer==null||(long)ticket!=generation)return;
    diary=diaryDue<=clock();
    if(diary)diaryDue=null;
    run=new CancellationTokenSource();token=run.Token;
   }
   DiaryDecision d=null;
   try{
    var initial=Proactive==null?null:Proactive.Last;
    var round=new RoundProbe(probe);
    if(diary)d=DiaryStore.Decide(clock(),round,token,clock);
    token.ThrowIfCancellationRequested();
    if(Proactive!=null){
     bool priority=d!=null&&d.Ready;
     if(priority||initial==Proactive.Last)Proactive.Poll(round,token,priority,d!=null&&d.Failed);
    }
    if(d!=null&&d.Ready&&d.Automatic){
     if(factory==null)throw new InvalidOperationException();
     lock(gate){
      token.ThrowIfCancellationRequested();
      Publish(new DiaryDecision{Automatic=true,Pending=d.Pending,Reason="正在核對並生成昨日摘要…",Activity=d.Activity,
       Gpu=d.Gpu,Checked=d.Checked,Requests=d.Requests,Seconds=d.Seconds});
     }
     d=await DiaryStore.RunAutomatic(d,probe,factory,token,clock).ConfigureAwait(false);
    }
   }
   catch{
    if(!token.IsCancellationRequested){
     if(Proactive!=null&&d==null)Proactive.Poll(null,token,false,true);
     if(diary){
      d=Pause("權限、來源或狀態核對失敗，延後檢查");
      d.Next=clock().AddMinutes(15);
     }
    }
   }
   lock(gate){
    run.Dispose();run=null;
    if(disposed)return;
    if(again){again=false;Arm(TimeSpan.Zero);return;}
    if(token.IsCancellationRequested||d==null){Refresh();return;}
    Publish(d);
    if(d.Next.HasValue){
     var delay=d.Next.Value-clock();
     Arm(delay<TimeSpan.FromMinutes(1)?TimeSpan.FromMinutes(1):delay);
    }else Refresh();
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
   if(Conversation!=null)Conversation.Dispose();
   if(Speech!=null){Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChanged;Speech.Dispose();}
   if(Proactive!=null){Proactive.Changed-=Refresh;Proactive.Dispose();}
  }
 }
}
