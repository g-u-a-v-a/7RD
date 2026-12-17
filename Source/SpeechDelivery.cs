using System;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 internal sealed partial class SpeechGate {
  // A click affects only this fresh probe, never the diary or clock's normal idle policy.
  sealed class ClickProbe:IDiaryProbe {
   readonly IDiaryProbe inner;
   readonly uint? click;
   internal ClickProbe(IDiaryProbe sensor){
    inner=sensor;
    var initial=inner.Activity();
    var busy=initial.ForApproval().Busy();
    if(busy!=null)throw new SpeechBlocked("忙線，未送出 · "+busy);
    click=initial.LastInputTick;
   }
   public DiaryActivity Activity(){
    var current=inner.Activity();
    if(current.LastInputTick!=click)throw new SpeechBlocked("批准後有新輸入，已取消");
    return current.ForApproval();
   }
   public DiaryResources Resources(CancellationToken ct){return inner.Resources(ct);}
   public double Gpu(CancellationToken ct){return inner.Gpu(ct);}
  }
  ProactiveClock ledger;
  IDiaryProbe sensors;
  Func<DiscordSpeechSession> connection;
  DiscordSpeechSession destination;
  CancellationTokenRegistration lost;
  CancellationTokenSource flight;
  internal Guid Desktop {get{return desktop;}}
  internal bool HasDiscord {get{return connection!=null;}}
  internal bool DiscordEnabled {get{lock(sync)return Enabled&&Current();}}
  internal bool Sending {get{lock(sync)return flight!=null;}}
  internal string DeliveryStatus {get;private set;}
  internal void AttachDiscord(ProactiveClock clock,IDiaryProbe probe,Func<DiscordSpeechSession> current){
   if(clock==null||probe==null||current==null||HasDiscord)throw new InvalidOperationException();
   ledger=clock;sensors=probe;connection=current;
  }
  bool Current(){
   try{return destination!=null&&destination==connection()&&destination.Active;}
   catch{return false;}
  }
  void Disconnect(){
   lost.Dispose();destination=null;
   if(flight!=null)flight.Cancel();
  }
  internal bool SetDiscord(bool value){
   lock(sync){
    CheckTime();
    if(disposed||!HasDiscord)return false;
    if(!value){
     Disconnect();
     if(pending!=null&&pending.Address!=null)Clear("已關閉 Discord 發言，撤銷待辦","channel-off");
     else if(pending==null)Status="Discord 發言已關閉";
    }else if(!enabled)Status="請先明確啟用桌面審核";
    else if(!Current()){
     try{
      var next=connection();
      if(next==null)throw new SpeechBlocked("請先連接指定帳號的 Bot");
      next.Validate(stop);
      destination=next;
      lost=next.Lifetime.Register(()=>ThreadPool.QueueUserWorkItem(_=>Recheck()));
      Status="已啟用本次 Discord 私訊審核，每則都須本人批准";
     }catch(SpeechBlocked e){Status=e.Message;}
     catch{Status="Bot 身分、權限或帳號驗證失敗";}
    }
   }
   Notify();return DiscordEnabled;
  }
  internal bool SubmitDiscord(ProactiveClockPolicy run,SpeechAddress target,string text,string background,int tokens){
   if(run==null||target==null||!HasDiscord)return false;
   bool ok=SubmitCore(run,run.Candidate,desktop,text,background,tokens,target);
   Notify();return ok;
  }
  void CheckRoute(SpeechDraft draft,DiscordSpeechSession bound,CancellationToken ct){
   ct.ThrowIfCancellationRequested();
   CheckTime();
   if(pending!=draft||!enabled||!Current()||bound!=destination||draft.Address!=bound.Address)
    throw new SpeechBlocked("稿件版本、指定帳號或工作階段已變更");
   var t=now();
   if(t.Hour>=23||t.Hour<8)throw new SpeechBlocked("安靜時段，已取消");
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
      view.Request().Fingerprint==r.Fingerprint&&Current()),stop).GetAwaiter().GetResult();
     operation=CancellationTokenSource.CreateLinkedTokenSource(stop,bound.Lifetime);
     operation.CancelAfter(TimeSpan.FromSeconds(25));
     flight=operation;DeliveryStatus=null;
     Status="已批准，正在核對私訊與忙線狀態";
    }catch(SpeechBlocked e){Clear(e.Message,"blocked");Notify();return false;}
    catch{Clear("權限、稽核或工作階段核對失敗","blocked");Notify();return false;}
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
     if(!Valid(view.Text,view.Background))throw new SpeechBlocked("敏感內容或長度檢查未通過");
     SafetyPolicy.SpeechAudit(view.Id,"claim",true);
     busy=probe.Activity().Busy();
     if(busy!=null)throw new SpeechBlocked("前景狀態變更，已停止 · "+busy);
     if(!ledger.UpdateSpeech(Accounting,false,true,0,0))
      throw new SpeechBlocked("已過期或額度核銷失敗");
     Accounting=ledger.Last;
     CheckTime();
     ct.ThrowIfCancellationRequested();
     if(pending!=view||!Current()||!Accounting.Enabled||ledger.Last!=Accounting||Accounting.Stage!=ClockStage.Empty||
        Accounting.Actions<1||Accounting.Last==null||now()>=view.Deadline)
      throw new SpeechBlocked("核銷後時間、權限或連線已變更");
     busy=probe.Activity().Busy();
     if(busy!=null)throw new SpeechBlocked("前景狀態變更，已停止 · "+busy);
     claimed=true;
     post=bound.PostOnce(view,permit,channel,stop,ct);
    }
    var receipt=await post.ConfigureAwait(false);
    lock(sync){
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
    EndDelivery(view,claimed?reason+"，結果未知，不重送":reason+"，沒有傳送",claimed?"unknown":"blocked");
   }
   return false;
  }
  void EndDelivery(SpeechDraft view,string reason,string result){
   DeliveryStatus=reason;
   if(pending==view){
    pending=null;
    if(alarm!=null){alarm.Dispose();alarm=null;}
    if(ledger.Last.Stage==ClockStage.Review)ledger.UpdateSpeech(Accounting,false,false,0,0);
    Status=reason;
   }
   Audit(view.Id,result,true);
  }
 }
}
