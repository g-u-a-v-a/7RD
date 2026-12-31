using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 // Only an explicit address can target Discord. Local drafts never leave the desktop.
 internal sealed class SpeechDraft {
  internal readonly Guid Id,Candidate,Desktop;
  internal readonly SpeechAddress Address;
  internal string Audience {get{return Local?"本機桌面":Address==null?Destination:"Discord 私訊 "+Address.Owner+"  ·  Bot "+Address.Bot;}}
  internal readonly string Text,Background;
  internal readonly bool Local,GeneratedDiscord;
  internal readonly DateTimeOffset Generated,Deadline;
  internal readonly int Version;
  internal const string Source="合成草稿",Destination="本機桌面（模擬）";
  internal SpeechDraft(Guid id,Guid candidate,Guid desktop,string text,string background,
    DateTimeOffset generated,DateTimeOffset deadline,int version,SpeechAddress address=null,bool local=false,bool generatedDiscord=false){
   if(generatedDiscord&&address==null)throw new ArgumentException();
   GeneratedDiscord=generatedDiscord;
   if(local&&address!=null)throw new ArgumentException();
   Address=address;Local=local;
   Id=id;Candidate=candidate;Desktop=desktop;Text=text;Background=background;
   Generated=generated;Deadline=deadline;Version=version;
  }
  internal ActionReview Request(){
   // Structured fields prevent ambiguities between text, audience and version.
   var binding=SecureFiles.Json().Serialize(new{Id,Candidate,Desktop,Source=Local||GeneratedDiscord?"主動搭話":Source,Destination=Audience,Version,Text,Background,
    audience=Audience,session=Address==null?Guid.Empty:Address.Session,generated=Generated.UtcTicks,expires=Deadline.UtcTicks});
   return new ActionReview(Address==null?"speech":"discord-speech",Id.ToString("N"),binding,"",ActionOrigin.UserInterface);
  }
 }

 internal enum SimulationReceipt { Accepted, Offline, RateLimited, Timeout, Lost }
 internal sealed partial class SpeechGate:IDisposable {
  internal ProactiveClock Ledger;
  internal int InputCount;
  internal Action<string> Outcome;
  internal string Displayed;
  internal Func<bool> Current;
  internal bool Live {get{return Ledger!=null;}}
  readonly SimulationReceipt receipt;
  readonly object sync=new object();
  readonly Func<DateTimeOffset> now;
  readonly Func<TimeSpan> elapsed;
  readonly Guid desktop;
  readonly HashSet<Guid> settled=new HashSet<Guid>();
  readonly Func<string,bool> additionalBlock;
  readonly Func<bool> available;
  CancellationToken stop;
  CancellationTokenRegistration registration;
  Timer alarm;
  SpeechDraft pending;
  DateTimeOffset wall;
  TimeSpan started;
  bool enabled,disposed;
  internal event Action Changed;
  internal int Notifications {get;private set;}
  internal int Simulations {get;private set;}
  internal ProactiveClockPolicy Accounting {get;private set;}
  internal string Status {get;private set;}
  internal string Notice {get{return Pending==null?"":"待審 1 則";}}
  internal bool Enabled {get{lock(sync)return enabled&&!stop.IsCancellationRequested;}}
  internal SpeechDraft Pending {get{lock(sync){CheckTime();return pending;}}}
  internal SpeechGate(Guid desktopSession,Func<DateTimeOffset> clock=null,Func<TimeSpan> monotonic=null,
    Func<string,bool> extraScan=null,Func<bool> canSimulate=null,SimulationReceipt simulatedReceipt=SimulationReceipt.Accepted){
   if(desktopSession==Guid.Empty)throw new ArgumentException();
   receipt=simulatedReceipt;
   desktop=desktopSession;now=clock??(()=>DateTimeOffset.Now);
   var watch=Stopwatch.StartNew();
   elapsed=monotonic??(()=>watch.Elapsed);
   additionalBlock=extraScan;available=canSimulate;
   Status="審核已關閉";
  }
  void Notify(){var handler=Changed;if(handler!=null)handler();}
  void Audit(Guid id,string result,bool discord=false){
   try{SafetyPolicy.SpeechAudit(id,result,discord);}catch{Status="稽核寫入失敗，已停止本次操作";}
  }
  void Clear(string reason,string result){
   var old=pending;pending=null;
   if(alarm!=null){alarm.Dispose();alarm=null;}
   Status=reason;
   if(old==null)return;
   if(old.Address!=null){
    if(flight!=null)flight.Cancel();
    if(old.GeneratedDiscord||result!="session"||!Refund(old))ledger.UpdateSpeech(Accounting,false,false,0,0);
    if(old.GeneratedDiscord&&GeneratedOutcome!=null)GeneratedOutcome(result);
   }
   var previous=Accounting;
   Accounting=Accounting.ReportReview(now(),old.Candidate,false);
   if(Live){Ledger.Settle(previous,Accounting);Outcome(result);}
   Audit(old.Id,result,old.Address!=null);
  }
  void CheckTime(){
   if(enabled&&stop.IsCancellationRequested){
    enabled=false;Disconnect(TraceReason.stopped);Clear("緊急停止，請解除後重新啟用","stopped");
   }
   var issue=ConnectionIssue();
   if(destination!=null&&issue!=TraceReason.none){
    LastIssue=issue;InvalidatedAt=now();invalidatedConnection=destination.Number;
    Disconnect(issue);
    if(pending!=null&&pending.Address!=null)Clear("Bot 工作階段或帳號已變更，草稿已撤銷","session");
    else if(pending==null)Status="Bot 工作階段已變更，請重新啟用 Discord 發言";
    var lostHandler=AuthorizationLost;
    if(lostHandler!=null)lostHandler();
   }
   if(pending==null)return;
   if(Live&&(!Ledger.Last.Enabled||!Current())){Clear("來源或授權已變更","revoked");return;}
   var time=now();
   var age=elapsed()-started;
   if(time.Offset!=wall.Offset||time<wall||age<TimeSpan.Zero||Math.Abs(((time-wall)-age).TotalSeconds)>30)
    Clear("時間變動，草稿已撤銷","clock-change");
   else if(time>=pending.Deadline||age>=pending.Deadline-wall)Clear("待審逾時，已丟棄","expired");
  }
  void Expire(object id){
   lock(sync){
    if(pending==null||pending.Id!=(Guid)id)return;
    CheckTime();
    if(pending!=null){Arm();return;}
   }
   Notify();
  }
  void Arm(){
   var remaining=pending.Deadline-now();
   if(remaining<TimeSpan.FromMilliseconds(1))remaining=TimeSpan.FromMilliseconds(1);
   if(alarm!=null)alarm.Dispose();
   alarm=new Timer(Expire,pending.Id,remaining,Timeout.InfiniteTimeSpan);
  }
  internal void Recheck(){lock(sync)CheckTime();Notify();}
  internal void Revoke(){lock(sync){if(pending==null)return;Clear("來源或工作階段已撤銷","revoked");}Notify();}
  internal void SetEnabled(bool value){
   lock(sync){
    if(disposed)return;
    CheckTime();
    if(enabled==value)return;
    if(!value){
     enabled=false;Disconnect(TraceReason.disabled);Clear("審核已關閉，待審已清除","disabled");
    }else{
     try{
      SafetyPolicy.Demand("speech",ActionOrigin.UserInterface);
      registration.Dispose();
      stop=SafetyPolicy.StopToken;
      stop.ThrowIfCancellationRequested();
      // StopAll holds the policy lock. Never wait for this gate or the UI in that callback.
      registration=stop.Register(()=>ThreadPool.QueueUserWorkItem(_=>Recheck()));
      enabled=true;Status=Live?"等待桌面候選":"已啟用，等待合成草稿";
     }catch{Status="目前權限不允許啟用";}
    }
   }
   Notify();
  }
  bool Safe(string text){
   if(String.IsNullOrWhiteSpace(text)||text.Length>512)return false;
   string normalized=text.Normalize(NormalizationForm.FormKC);
   if(MemoryPolicy.Sensitive(text)||MemoryPolicy.Sensitive(normalized)||
      Regex.IsMatch(normalized,@"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]|@|https?://|www\.|<#[0-9]+>",RegexOptions.IgnoreCase)||
      MemoryPolicy.Sensitive(Regex.Replace(normalized,@"[\s\p{Mn}]+","")))return false;
   return additionalBlock==null||!additionalBlock(text);
  }
  static int Length(string text){return new StringInfo(text).LengthInTextElements;}
  bool Valid(string text,string background){
   return Safe(text)&&Length(text)<=ProactiveClockPolicy.MaxCharacters&&Safe(background);
  }
  // The producer must consume a clock permit before submission.
  internal bool Submit(ProactiveClockPolicy run,Guid candidate,Guid target,string text,string background,int tokens){
   return SubmitCore(run,candidate,target,text,background,tokens,null);
  }
  bool SubmitCore(ProactiveClockPolicy run,Guid candidate,Guid target,string text,string background,int tokens,SpeechAddress route,bool generated=false,int input=0){
   ChannelScope.Persistent();bool accepted=false;
   lock(sync){
    CheckTime();
    if(run==null||run.Stage!=ClockStage.Running||candidate!=run.Candidate||!settled.Add(candidate))return false;
    if(!enabled||pending!=null||flight!=null||target!=desktop)return false;
    if(route!=null&&(Live||destination==null||destination.Address!=route||ledger.Last!=run))return false;
    if(generated&&(!DiscordCurrent()||!run.CanDiscord(now())||!DiscordConversation.Safe(text)))return false;
    Guid id=Guid.NewGuid();
    var time=now();
    Accounting=run;
    try{
     SafetyPolicy.Demand("speech",ActionOrigin.UserInterface);
     stop.ThrowIfCancellationRequested();
     if(route!=null)destination.Validate(stop);
     if(!Valid(text,background)||tokens<=0||tokens>=ProactiveClockPolicy.MaxOutput){
      if(route!=null)ledger.UpdateSpeech(run,true,false,Math.Max(0,tokens),0,generated,input);
      Accounting=run.Finish(time,candidate,0,Math.Max(0,tokens),0);
      Status="草稿未通過檢查，已丟棄";Audit(id,"blocked",route!=null);return false;
     }
     var review=run.Finish(time,candidate,InputCount,tokens,Length(text));
     if(review.Stage!=ClockStage.Review){Accounting=review;Status="時機無效，未入列";return false;}
     SafetyPolicy.SpeechAudit(id,"queued",route!=null);
     if(route!=null){
      if(!ledger.UpdateSpeech(run,true,false,tokens,Length(text),generated,input))throw new InvalidOperationException();
      review=ledger.Last;
      if(review.Stage!=ClockStage.Review||review.Candidate!=candidate)throw new InvalidOperationException();
     }
     stop.ThrowIfCancellationRequested();
     if(Live&&(!Current()||review.DesktopReviews>4||!Ledger.Settle(run,review)))return false;
     Accounting=review;
     wall=time;started=elapsed();
     pending=new SpeechDraft(id,candidate,desktop,text,background,time,review.Next.Value,1,route,Live,generated);
     CheckTime();
     if(pending==null)return false;
     Arm();Notifications++;Status="等待桌面本人審核";accepted=true;
    }catch{
     if(route!=null&&!generated)ledger.RefundIdentityFailure(run);
     Clear("檢查或稽核失敗，未入列","blocked");
     Accounting=run.Finish(time,candidate,0,0,0);
    }
   }
   Notify();return accepted;
  }
  internal bool Edit(SpeechDraft view,string text){
   bool saved=false;
   lock(sync){
    CheckTime();
    if(view==null||pending!=view||flight!=null)return false;
    try{
     SafetyPolicy.Demand("speech",ActionOrigin.UserInterface);
     if(!Valid(text,view.Background)||view.GeneratedDiscord&&!DiscordConversation.Fixed(text,view.Background)){
      Status="修訂內容未通過檢查，請修改或拒絕";return false;
     }
     SafetyPolicy.SpeechAudit(view.Id,"edited",view.Address!=null);
     CheckTime();if(pending!=view)return false;
     pending=new SpeechDraft(view.Id,view.Candidate,desktop,text,view.Background,view.Generated,view.Deadline,checked(view.Version+1),view.Address,view.Local,view.GeneratedDiscord);
     Status="已更新，請核對新版後另按批准";saved=true;
    }catch{Clear("修訂失敗，草稿已撤銷","edit-failed");}
   }
   Notify();return saved;
  }
  internal bool Reject(SpeechDraft view){
   lock(sync){
    CheckTime();
    if(view==null||view!=pending||flight!=null)return false;
    Clear("已拒絕，未送出","denied");
   }
   Notify();return true;
  }
  // Explicit click on the exact displayed snapshot. No external permit is accepted.
  internal bool Approve(SpeechDraft view,Guid target){
   bool sent=false;
   lock(sync){
    CheckTime();
    if(view==null||pending!=view||view.Address!=null||desktop!=target)return false;
    try{
     var request=view.Request();
     // This reviewer is synchronous. The sign-off has already happened on the desktop.
     var permit=SafetyPolicy.Review(request,(r,token)=>Task.FromResult(
      pending==view&&view.Desktop==target&&view.Request().Fingerprint==r.Fingerprint),stop).GetAwaiter().GetResult();
     if(!Valid(view.Text,view.Background)){
      Clear("送出前檢查未通過，已攔截","blocked");return false;
     }
     if(available!=null&&!available()){
      Status="目前忙線，本次批准失效，需重新批准";Audit(view.Id,"busy");return false;
     }
     CheckTime();
     if(pending!=view)return false;
     SafetyPolicy.Demand("speech",ActionOrigin.UserInterface);
     SafetyPolicy.SpeechAudit(view.Id,Live?"desktop-claimed":"simulation-claimed");
     CheckTime();
     if(pending!=view)return false;
     var result=Accounting.ReportReview(now(),view.Candidate,true);
     if(result.Actions!=Accounting.Actions+1){Clear("已過期，未送出","expired");return false;}
     SafetyPolicy.ConsumeSpeech(permit,view.Request(),stop);
     if(Live&&(!Current()||!Ledger.Settle(Accounting,result))){Clear("已失效","revoked");return false;}
     Accounting=result;Simulations++;
     pending=null;
     alarm.Dispose();alarm=null;
     sent=receipt==SimulationReceipt.Accepted;
     bool failed=receipt==SimulationReceipt.Offline||receipt==SimulationReceipt.RateLimited;
     Status=sent?"已批准並模擬送出，沒有傳送訊息":failed?"模擬未送達，不重試":"模擬結果未知，不重試";
     if(Live){
      Outcome("approved");stop.ThrowIfCancellationRequested();
      if(!Current())return false;
      Displayed=view.Text;Status="已批准 · 僅本機暫時顯示";Audit(view.Id,"displayed");
     }else Audit(view.Id,sent?"simulated":failed?"not-sent":"unknown");
    }catch{Clear("已撤銷或檢查失敗，未送出","failed");}
   }
   Notify();return sent;
  }
  public void Dispose(){
   lock(sync){
    if(disposed)return;
    disposed=true;enabled=false;Disconnect(TraceReason.disposed);
    registration.Dispose();
    Clear("已關閉","closed");
   }
  }
 }
}
