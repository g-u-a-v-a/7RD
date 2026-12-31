using System;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;

namespace WhaleDesk {
 internal sealed partial class SpeechGate {
  // A click affects only this fresh probe, never the diary or clock's normal idle policy.
  sealed class ClickProbe:IDiaryProbe,IPressure {
   readonly IDiaryProbe inner;
   readonly uint? click;
   internal ClickProbe(IDiaryProbe sensor){
    inner=SustainedProbe.For(sensor);
    var initial=inner.Activity();
    var busy=initial.ForApproval().Busy();
    if(busy!=null)throw new SpeechBlocked("忙線，未送出 · "+busy);
    click=initial.LastInputTick;
   }
   public DiaryActivity Activity(){
    // IdlePolicy treats exceptions as sensor failures. Report a changed tick as
    // a busy signal on the approval snapshot only, never on the shared probe.
    var current=inner.Activity().ForApproval();
    current.ApprovalInputChanged=current.LastInputTick!=click;
    return current;
   }
   public DiaryResources Resources(CancellationToken ct){return inner.Resources(ct);}
   public double Gpu(CancellationToken ct){return inner.Gpu(ct);}
   public string Pressure {get{var p=inner as IPressure;return p==null?null:p.Pressure;}}
  }
  ProactiveClock ledger;
  IDiaryProbe sensors;
  Func<DiscordSpeechSession> connection;
  DiscordSpeechSession destination;
  CancellationTokenRegistration lost;
  CancellationTokenSource flight,checking;
  internal bool Checking {get{lock(sync)return checking!=null;}}
  internal Guid RefundedDraft {get;private set;}
  internal Action<string> GeneratedOutcome;
  internal event Action AuthorizationLost;
  internal DateTimeOffset? InvalidatedAt {get;private set;}
  internal TraceReason LastIssue {get;private set;}
  long authorization,invalidatedConnection;
  internal DiscordSpeechSession GetBound(out TraceReason issue,out long grant,out long number){
   DiscordSpeechSession result;
   bool revoked;
   lock(sync){
    var previous=destination;
    CheckTime();
    revoked=previous!=null&&destination==null;
    grant=authorization;
    issue=!Enabled?TraceReason.review_disabled:destination!=null?TraceReason.none:
     InvalidatedAt.HasValue?LastIssue:TraceReason.unauthorized;
    result=issue==TraceReason.none?destination:null;
    number=result!=null?result.Number:InvalidatedAt.HasValue?invalidatedConnection:0;
   }
   if(revoked)Notify();
   return result;
  }
  internal DiscordSpeechSession Bound {get{TraceReason issue;long grant,number;return GetBound(out issue,out grant,out number);}}
  internal bool Matches(DiscordSpeechSession session,long grant){
   lock(sync)return enabled&&authorization==grant&&destination==session&&DiscordCurrent();
  }
  internal string DiscordStatus {
   get{lock(sync){
    if(!HasDiscord)return "";
    bool connected=false;
    try{
     var current=connection();
     connected=current!=null?current.Active:connection==DiscordBot.SpeechSession&&DiscordBot.GatewayConnected;
    }catch{}
    var state=InvalidatedAt.HasValue?"已失效（"+ProactiveDiagnostics.Label(LastIssue)+"，"+
     InvalidatedAt.Value.ToString("MM/dd HH:mm:ss")+"），請重新啟用":destination!=null?(destination.Suspended?"暫停，等待恢復":"已啟用"):"未啟用";
    return "Discord Bot "+(connected?"已連線":"未連線")+"　·　本次發言授權"+state;
   }}
  }
  internal bool QueueGenerated(DiscordSpeechSession session,ProactiveClockPolicy run,string text,int tokens,int input,TaskOutcome outcome){
   if(session==null||run==null||input<1||input>1024)return false;
   var fact=DiscordConversation.Status(outcome);
   if(fact==null||!DiscordConversation.Safe(text))return false;
   // The model can opt out but its prose never crosses the channel boundary.
   return SubmitCore(run,run.Candidate,desktop,fact,fact,tokens,session.Address,true,input);
  }
  bool Refund(SpeechDraft draft){
   if(draft.GeneratedDiscord)return false;
   if(!ledger.RefundIdentityFailure(Accounting))return false;
   RefundedDraft=draft.Id;
   Accounting=ledger.Last;
   Status+="，已退還本次名額與間隔";
   return true;
  }
  internal Guid Desktop {get{return desktop;}}
  internal bool HasDiscord {get{return connection!=null;}}
  internal bool DiscordEnabled {get{lock(sync)return Enabled&&ConnectionIssue()==TraceReason.none;}}
  internal bool Sending {get{lock(sync)return flight!=null;}}
  internal string DeliveryStatus {get;private set;}
  internal void AttachDiscord(ProactiveClock clock,IDiaryProbe probe,Func<DiscordSpeechSession> current){
   if(clock==null||probe==null||current==null||Live||HasDiscord)throw new InvalidOperationException();
   ledger=clock;sensors=probe;connection=current;
  }
  TraceReason ConnectionIssue(){
   try{
    if(destination==null)return TraceReason.unauthorized;
    var current=connection();
    if(current==null)return TraceReason.connection_lost;
    if(destination!=current)return TraceReason.connection_replaced;
    if(!destination.Active&&!destination.Suspended)return TraceReason.connection_lost;
    return destination.BindingIssue();
   }catch{return TraceReason.verification_failed;}
  }
  bool DiscordCurrent(){return ConnectionIssue()==TraceReason.none&&destination.Active;}
  void Disconnect(TraceReason reason){
   var previous=destination;
   lost.Dispose();destination=null;
   if(checking!=null)checking.Cancel();
   if(flight!=null)flight.Cancel();
   if(previous!=null)ProactiveDiagnostics.Write(TraceEvent.speech_revoked,reason,previous.Number);
  }
  internal bool SetDiscord(bool value){
   lock(sync){
    CheckTime();
    if(disposed||!HasDiscord)return false;
    if(!value){
     Disconnect(TraceReason.channel_off);
     if(pending!=null&&pending.Address!=null)Clear("已關閉 Discord 發言，撤銷待辦","channel-off");
     else if(pending==null)Status="Discord 發言已關閉";
    }else if(!enabled)Status="請先明確啟用桌面審核";
    else if(!DiscordCurrent()){
     try{
      var next=connection();
      if(next==null)throw new SpeechBlocked("請先連接指定帳號的 Bot");
      next.Validate(stop);
      destination=next;authorization++;
      InvalidatedAt=null;LastIssue=TraceReason.none;
      lost=next.Lifetime.Register(()=>ThreadPool.QueueUserWorkItem(_=>Recheck()));
      Status="已啟用本次 Discord 私訊審核，每則都須本人批准";
     }catch(SpeechBlocked e){Status=e.Message;}
     catch{Status="Bot 身分、權限或帳號驗證失敗";}
    }
   }
   Notify();return DiscordEnabled;
  }
  // An explicit desktop request can check identity, but cannot open a DM or send.
  internal async Task<bool> PrepareDiscordAsync(SpeechAddress target,Func<ProactiveClockPolicy> prepare,string text,string background,int tokens){
   DiscordSpeechSession bound;
   CancellationTokenSource check;
   lock(sync){
    CheckTime();
    if(!enabled||pending!=null||flight!=null||checking!=null||!DiscordCurrent()||
       destination.Address!=target||!ledger.Last.Enabled)return false;
    bound=destination;
    check=checking=CancellationTokenSource.CreateLinkedTokenSource(stop,bound.Lifetime,bound.TransportToken);
    Status="正在唯讀核對 Bot，尚未使用名額";
    DeliveryStatus=null;
   }
   Notify();
   string error=null;
   try{
    await bound.VerifyIdentity(check.Token).ConfigureAwait(false);
    lock(sync){
     check.Token.ThrowIfCancellationRequested();
     if(!enabled||!DiscordCurrent()||destination!=bound||pending!=null||!ledger.Last.Enabled)
      throw new SpeechBlocked("預檢期間連線或權限已變更");
     var run=prepare();
     if(run==null){Status="身分核對成功，生物鐘未放行 · "+ledger.Last.Reason;return false;}
     return SubmitCore(run,run.Candidate,desktop,text,background,tokens,target);
    }
   }catch(SpeechBlocked e){error=e.Message;}
   catch(OperationCanceledException){error="預檢已取消或連線逾時";}
   catch(HttpRequestException){error="無法連線至 Discord，請檢查網路";}
   catch{error="無法驗證已儲存設定、權限或連線";}
   finally{
    lock(sync){
     checking=null;check.Dispose();
     if(error!=null&&enabled)Status=error+"，未建立草稿";
    }
    Notify();
   }
   return false;
  }
  void CheckRoute(SpeechDraft draft,DiscordSpeechSession bound,CancellationToken ct){
   ct.ThrowIfCancellationRequested();
   CheckTime();
   if(pending!=draft||!enabled||!DiscordCurrent()||bound!=destination||draft.Address!=bound.Address)
    throw new SpeechBlocked("稿件版本、指定帳號或工作階段已變更");
   var t=now();
   if(t.Hour>=23||t.Hour<8)throw new SpeechBlocked("安靜時段，已取消");
   if(draft.GeneratedDiscord&&!Accounting.CanDiscord(t))throw new SpeechBlocked("Discord 每日上限或三小時間隔未滿");
   if(ledger.Last!=Accounting||!ledger.Last.Enabled||Accounting.Stage!=ClockStage.Review||
      Accounting.Candidate!=draft.Candidate||Accounting.Actions>=ProactiveClockPolicy.Limit)
    throw new SpeechBlocked("生物鐘已停用、額度或候選狀態不符");
   bound.Validate(ct);
  }
  internal async Task<bool> ApproveDiscordAsync(SpeechDraft view,Guid target){
   DiscordSpeechSession bound;
   ActionPermit permit;
   CancellationTokenSource operation;
   ClickProbe probe;
   lock(sync){
    CheckTime();
    if(view==null||pending!=view||target!=desktop||view.Address==null||flight!=null)return false;
    bound=destination;
    try{
     probe=new ClickProbe(sensors);
     CheckRoute(view,bound,stop);
     var request=view.Request();
     permit=SafetyPolicy.Review(request,(r,ct)=>Task.FromResult(pending==view&&
      view.Request().Fingerprint==r.Fingerprint&&DiscordCurrent()),stop).GetAwaiter().GetResult();
     operation=CancellationTokenSource.CreateLinkedTokenSource(stop,bound.Lifetime,bound.TransportToken);
     operation.CancelAfter(TimeSpan.FromSeconds(25));
     flight=operation;DeliveryStatus=null;
     Status="已批准，正在核對私訊與忙線狀態";
    }catch(SpeechBlocked e){Clear(e.Message,"session");Notify();return false;}
    catch{Clear("權限、稽核或工作階段核對失敗","session");Notify();return false;}
   }
   Notify();
   try{return await Task.Run(()=>Deliver(view,bound,permit,probe,operation.Token)).ConfigureAwait(false);}
   finally{
    lock(sync){flight=null;operation.Dispose();}
    Notify();
   }
  }
  async Task<bool> Deliver(SpeechDraft view,DiscordSpeechSession bound,ActionPermit permit,ClickProbe probe,CancellationToken ct){
   bool claimed=false;
   ProactiveClockPolicy beforeClaim=null,claim=null;
   string reason="未能核對私訊，已取消";
   try{
    var busy=probe.Activity().Busy();
    if(busy!=null)throw new SpeechBlocked("忙線，未送出 · "+busy);
    string channel=await bound.Resolve(ct).ConfigureAwait(false);
    var idle=new IdleDecision();
    IdlePolicy.Evaluate(idle,new IdleState(),now(),probe,ct);
    if(!idle.Ready)throw new SpeechBlocked("未送出 · "+idle.Reason);
    Task<DiscordReceipt> post;
    lock(sync){
     CheckRoute(view,bound,ct);
     if(!Valid(view.Text,view.Background)||view.GeneratedDiscord&&!DiscordConversation.Fixed(view.Text,view.Background))throw new SpeechBlocked("敏感內容或長度檢查未通過");
     SafetyPolicy.SpeechAudit(view.Id,"claim",true);
     busy=probe.Activity().Busy();
     if(busy!=null)throw new SpeechBlocked("前景狀態變更，已停止 · "+busy);
     beforeClaim=Accounting;
     if(!ledger.UpdateSpeech(Accounting,false,true,0,0,view.GeneratedDiscord))
      throw new SpeechBlocked("已過期或額度核銷失敗");
     claim=Accounting=ledger.Last;
     CheckTime();
     ct.ThrowIfCancellationRequested();
     if(pending!=view||!DiscordCurrent()||!Accounting.Enabled||ledger.Last!=Accounting||Accounting.Stage!=ClockStage.Empty||
        Accounting.Actions<1||Accounting.Last==null||now()>=view.Deadline)
      throw new SpeechBlocked("核銷後時間、權限或連線已變更");
     busy=probe.Activity().Busy();
     if(busy!=null)throw new SpeechBlocked("前景狀態變更，已停止 · "+busy);
     post=bound.PostOnce(view,permit,channel,stop,ct,()=>{claimed=true;});
    }
    var receipt=await post.ConfigureAwait(false);
    lock(sync){
     if(view.GeneratedDiscord&&receipt==DiscordReceipt.Confirmed)
      ledger.Settle(claim,claim.ConfirmDiscord(now()));
     reason=receipt==DiscordReceipt.Confirmed?"Discord 已確認建立指定私訊":
      receipt==DiscordReceipt.Rejected?"Discord 拒絕傳送，不重試":"回執無法確認，結果未知，不重送";
     EndDelivery(view,reason,receipt==DiscordReceipt.Confirmed?"confirmed":receipt==DiscordReceipt.Rejected?"rejected":"unknown");
    }
    return receipt==DiscordReceipt.Confirmed;
   }catch(SpeechBlocked e){reason=e.Message;}
   catch(OperationCanceledException){reason="已撤權、連線中斷或等待逾時";}
   catch(UnauthorizedAccessException){reason="目前權限不允許傳送";}
   catch{reason="連線、偵測、身分或稽核檢查失敗";}
   lock(sync){
    // Only roll back a reservation if control never reached the HTTP send.
    if(view.GeneratedDiscord&&!claimed&&claim!=null)
     ledger.Settle(claim,beforeClaim.ReportReview(now(),view.Candidate,false,true));
    EndDelivery(view,claimed?reason+"，結果未知，不重送":reason+"，沒有傳送",claimed?"unknown":"blocked");
   }
   return false;
  }
  void EndDelivery(SpeechDraft view,string reason,string result){
   DeliveryStatus=reason;
   if(pending==view){
    pending=null;
    if(alarm!=null){alarm.Dispose();alarm=null;}
    Status=reason;
    if(ledger.Last.Stage==ClockStage.Review){
     if(result!="blocked"||!Refund(view))ledger.UpdateSpeech(Accounting,false,false,0,0);
     else DeliveryStatus=Status;
    }
   }
   if(view.GeneratedDiscord&&result=="confirmed"&&GeneratedOutcome!=null)GeneratedOutcome("approved");
   Audit(view.Id,result,true);
  }
 }
}
