using System;
using System.Collections.Generic;
using System.Threading;

namespace WhaleDesk {
 // This adapter has no link to Windows counters. All observations belong to one simulated tick.
 internal sealed class ClockSignals {
  internal DiaryActivity Before {get;set;}
  internal DiaryActivity After {get;set;}
  internal DiaryResources Resources {get;set;}
  internal double? Gpu {get;set;}
  internal TimeSpan Elapsed {get;set;}
  internal bool Emergency {get;set;}
  internal bool DisabledDuringSample {get;set;}
  internal sealed class Sample:IDiaryProbe {
   readonly ClockSignals values;
   internal bool ActivityRead,ResourcesRead,GpuRead;
   internal Sample(ClockSignals snapshot){values=snapshot;}
   public DiaryActivity Activity(){
    var current=ActivityRead?values.After:values.Before;
    ActivityRead=true;
    return current;
   }
   public DiaryResources Resources(CancellationToken ct){ResourcesRead=true;return values.Resources;}
   public double Gpu(CancellationToken ct){GpuRead=true;return values.Gpu.Value;}
  }
 }
 internal enum ClockStage { Empty, Waiting, Permitted, Running, Review }

 // Each transition returns a new snapshot. No timer, I/O, message body, or delivery capability.
 internal sealed partial class ProactiveClockPolicy {
  internal const int Limit=8,DailySeconds=180,RunSeconds=30,MaxOutput=128,MaxCharacters=80;
  internal const int IntervalMinutes=60,LifetimeMinutes=30,ReviewMinutes=15,PermitSeconds=30;
  internal DateTimeOffset? JudgedAt {get;private set;}
  internal int? IdleSeconds {get;private set;}
  internal TraceReason Deferred {get;private set;}
  internal TraceReason DiscardReason {get;private set;}
  internal long Connection {get;private set;}
  internal DateTimeOffset Now {get;private set;}
  internal bool Enabled {get;private set;}
  internal bool Stopped {get;private set;}
  internal ClockStage Stage {get;private set;}
  internal string Reason {get;private set;}
  internal DateTimeOffset? Next {get;private set;}
  internal DateTimeOffset? Last {get;private set;}
  internal DateTimeOffset? Expiry {get;private set;}
  internal Guid Candidate {get;private set;}
  internal int Attempts {get;private set;}
  internal int Reviews {get;private set;}
  internal int Actions {get;private set;}
  internal int DiscordReviews {get;private set;}
  internal int DiscordClaims {get;private set;}
  internal long LastDiscordUtc {get;private set;}
  // Minimum durable source history revision. Unlike daily counters it survives midnight.
  internal long HistoryRevision {get;private set;}
  internal int DesktopReviews {get{return Reviews-DiscordReviews;}}
  internal bool CanDiscord(DateTimeOffset t){
   return Enabled&&!Stopped&&t>=Now&&t.Offset==Now.Offset&&t.Hour>=8&&t.Hour<23&&
    (t.Date>Now.Date||DiscordClaims<3)&&(LastDiscordUtc==0||t.UtcTicks-LastDiscordUtc>=TimeSpan.FromHours(3).Ticks);
  }
  internal ProactiveClockPolicy ConfirmDiscord(DateTimeOffset t){
   var s=At(t);
   if(!s.Stopped&&LastDiscordUtc>0)s.LastDiscordUtc=t.UtcTicks;
   return s;
  }
  internal int Seconds {get;private set;}
  internal long InputTokens {get;private set;}
  internal long OutputTokens {get;private set;}
  internal bool ActivityRead {get;private set;}
  internal bool ResourcesRead {get;private set;}
  internal bool GpuRead {get;private set;}
  internal double? GpuValue {get;private set;}
  internal long Permit {get{return Stage==ClockStage.Permitted?serial:0;}}
  internal DateTimeOffset? Earliest {get{return Last.HasValue?Last.Value.AddMinutes(IntervalMinutes):(DateTimeOffset?)null;}}
  HashSet<Guid> seen=new HashSet<Guid>();
  IdleState idle=new IdleState();
  DateTimeOffset? retry;
  DateTimeOffset createdAt;
  int priority,reserved;
  long serial;
  public ProactiveClockPolicy(DateTimeOffset now){Now=now;Reason="生物鐘預設關閉";}
  static DateTimeOffset Min(DateTimeOffset a,DateTimeOffset b){return a<b?a:b;}
  internal bool Quiet {get{return Now.Hour>=23||Now.Hour<8;}}
  void Drop(string reason){
   Stage=ClockStage.Empty;Candidate=Guid.Empty;Next=Expiry=null;Reason=reason;
   idle=new IdleState();retry=null;
  }
  void Halt(string reason){
   Enabled=false;Stopped=true;Drop(reason);
  }
  ProactiveClockPolicy At(DateTimeOffset time){
   var s=(ProactiveClockPolicy)MemberwiseClone();
   s.idle=idle.Copy();
   s.Deferred=s.DiscardReason=TraceReason.none;
   s.ActivityRead=s.ResourcesRead=s.GpuRead=false;s.GpuValue=null;
   if(time<Now||time.Date<Now.Date||time.Offset!=Now.Offset){
    s.Halt("時間倒退或時區變更，暫停至重新核對");return s;
   }
   s.Now=time;
   if(time.Date!=Now.Date){
    s.seen=new HashSet<Guid>();
    s.DiscordClaims=s.DiscordReviews=0;s.Attempts=s.Reviews=s.Actions=s.Seconds=0;s.InputTokens=s.OutputTokens=0;
    s.Drop(Stopped?"緊急停止，請手動恢復":Enabled?"已換日，不補跑":"已關閉");
   }else if(Stage!=ClockStage.Empty&&(s.Quiet||time>=Expiry)){
    s.Drop(s.Quiet?"安靜時段，已丟棄":"候選到期，已丟棄");
    s.DiscardReason=s.Quiet?TraceReason.quiet:TraceReason.expired;
   }else if(Stage!=ClockStage.Empty&&Stage!=ClockStage.Waiting&&time>=Next){
    s.DiscardReason=TraceReason.expired;
    s.Drop(Stage==ClockStage.Permitted?"一次性許可過期":Stage==ClockStage.Running?"模擬執行逾時":"待批准已到期");
   }
   return s;
  }
  internal ProactiveClockPolicy Switch(DateTimeOffset now,bool on){
   var s=At(now);
   if(s.Stopped)return s;
   if(on!=s.Enabled){s.Enabled=on;s.Drop(on?"已啟用，沒有候選":"已關閉並清除待辦");}
   return s;
  }
  internal ProactiveClockPolicy EmergencyStop(DateTimeOffset now){
   var s=At(now);s.Halt("緊急停止，已撤銷全部機會");return s;
  }
  internal ProactiveClockPolicy Resume(DateTimeOffset now){
   var s=At(now);
   if(s.Stopped&&now>=Now&&now.Offset==Now.Offset){
    s.Stopped=false;s.Drop("已解除停止，須重新啟用");
   }
   return s;
  }
  bool Eligible(){
   if(Quiet){Drop("安靜時段，已丟棄");return false;}
   if(Attempts>=Limit||Seconds>=DailySeconds){Drop("每日配額已用盡，已丟棄");return false;}
   if(Now<Earliest){
    if(Earliest>=Expiry)Drop("間隔未滿，候選無法在到期前執行");
    else{Deferred=TraceReason.interval;Next=Earliest;Reason="延後 · 最小間隔 60 分鐘";}
    return false;
   }
   return true;
  }
  internal ProactiveClockPolicy Offer(DateTimeOffset now,Guid id,DateTimeOffset created,int rank=0,long connection=0,long historyRevision=0){
   var s=At(now);
   if(!s.Enabled||id==Guid.Empty||s.seen.Contains(id))return s;
   if(historyRevision!=0){
    if(historyRevision<=s.HistoryRevision)return s;
    s.HistoryRevision=historyRevision;
   }
   s.seen=new HashSet<Guid>(s.seen){id};
   if(s.Stage!=ClockStage.Empty&&(s.Stage!=ClockStage.Waiting||rank<s.priority||created<createdAt))return s;
   var expires=Min(created.AddMinutes(LifetimeMinutes),new DateTimeOffset(now.Date.AddHours(23),now.Offset));
   if(created.Offset!=now.Offset||created.Date!=now.Date||created.Hour<8||created.Hour>=23||created>now||expires<=now){
    if(s.Stage==ClockStage.Empty)s.Drop(s.Quiet?"安靜時段，已丟棄":"候選已過期或時間無效");
    return s;
   }
   s.Connection=connection;
   s.Stage=ClockStage.Waiting;s.Candidate=id;s.priority=rank;s.Expiry=expires;s.createdAt=created;
   s.Next=now;s.Reason="已排隊，等待判定";
   if(s.Eligible()&&s.retry>now){
    s.Deferred=TraceReason.backoff;
    s.Next=Min(expires,s.retry.Value);s.Reason="延後 · 保留原忙線退避";
   }
   return s;
  }
  // Recheck both after sampling and when consuming the short-lived permit.
  ProactiveClockPolicy Sample(ClockSignals signals,bool consume){
   if(signals==null)signals=new ClockSignals();
   var probe=new ClockSignals.Sample(signals);
   var d=new IdleDecision();
   int delay=IdlePolicy.Evaluate(d,idle,Now,probe,CancellationToken.None,InputPolicy.Proactive);
   var s=At(Now.Add(signals.Elapsed));
   s.ActivityRead=probe.ActivityRead;s.ResourcesRead=probe.ResourcesRead;s.GpuRead=probe.GpuRead;s.GpuValue=d.Gpu;
   if(signals.Emergency){s.Halt("取樣中緊急停止");return s;}
   if(signals.DisabledDuringSample)return s.Switch(s.Now,false);
   if(!s.Enabled||s.Stage==ClockStage.Empty||!s.Eligible())return s;
   return s.Decision(d,delay,consume);
  }
  ProactiveClockPolicy Decision(IdleDecision d,int delay,bool consume){
   var s=this;
   s.JudgedAt=s.Now;
   s.IdleSeconds=DiaryIdleProbe.Seconds(d.Activity==null?null:d.Activity.IdleMinutes);
   if(!d.Ready){
    s.Deferred=ProactiveDiagnostics.Delay(d.Reason);
    s.Stage=ClockStage.Waiting;
    s.Reason="延後 · "+d.Reason;
    s.retry=s.Now.AddMinutes(delay);
    s.Next=Min(s.Expiry.Value,s.retry.Value);
   }else if(!consume){
    s.Stage=ClockStage.Permitted;s.serial++;s.retry=null;
    s.Next=Min(s.Expiry.Value,s.Now.AddSeconds(PermitSeconds));
    s.Reason="可執行 · 只核發一次性許可，未批准發言";
   }else{
    s.Stage=ClockStage.Running;s.Attempts++;s.Last=s.Now;
    s.reserved=Math.Min(RunSeconds,DailySeconds-s.Seconds);
    s.Seconds+=s.reserved;
    s.Next=Min(s.Expiry.Value,s.Now.AddSeconds(s.reserved));
    s.Reason="模擬執行中 · 已預扣秒數";
   }
   return s;
  }
  internal ProactiveClockPolicy Check(DateTimeOffset now,ClockSignals signals){
   var s=At(now);
   if(s.Stage!=ClockStage.Waiting||now<s.Next||!s.Eligible())return s;
   return s.Sample(signals,false);
  }
  internal ProactiveClockPolicy Begin(DateTimeOffset now,Guid id,long permit,ClockSignals signals){
   var s=At(now);
   if(s.Stage!=ClockStage.Permitted||permit!=s.Permit||id!=s.Candidate)return s;
   return s.Sample(signals,true);
  }
  // Simulated accounting only. A timed-out or abandoned run retains its reservation.
  internal ProactiveClockPolicy Finish(DateTimeOffset now,Guid id,int input,int output,int characters,bool discord=false){
   var s=At(now);
   if(s.Stage!=ClockStage.Running||s.Candidate!=id)return s;
   if(input<0||output<0||characters<0){s.Drop("統計無效，保留預扣");return s;}
   s.InputTokens+=input;s.OutputTokens+=output;
   s.Seconds+=Math.Max(1,(int)Math.Ceiling((now-s.Last.Value).TotalSeconds))-s.reserved;
   if(output==0||output>=MaxOutput||characters==0||characters>MaxCharacters){
    s.DiscardReason=TraceReason.generation_failed;
    s.Drop("輸出超限、可能截斷或空白，已丟棄");return s;
   }
   s.Stage=ClockStage.Review;s.Reviews++;if(discord)s.DiscordReviews++;s.Last=now;
   s.Next=Min(s.Expiry.Value,now.AddMinutes(ReviewMinutes));s.Reason=discord?"等待桌面審核 Discord 私訊":"模擬待批准 · 不會發言";
   return s;
  }
  // Account for an externally reported outcome without granting approval or sending anything.
  internal ProactiveClockPolicy ReportReview(DateTimeOffset now,Guid id,bool delivered,bool discord=false,bool generated=false){
   var s=At(now);
   if(s.Stage!=ClockStage.Review||s.Candidate!=id)return s;
   if(delivered&&generated){
    if(!discord||!s.CanDiscord(now)){s.Drop("Discord 配額或間隔不足");return s;}
    s.DiscordClaims++;s.LastDiscordUtc=now.UtcTicks;
   }
   if(delivered){s.Actions++;s.Last=now;}
   s.Drop(discord?(delivered?"已核銷一次傳送嘗試，結果見發言審核":"私訊待辦已撤銷"):(delivered?"模擬記帳完成，未傳送":"模擬拒絕，已丟棄"));
   return s;
  }
 }
}
