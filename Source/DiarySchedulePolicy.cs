using System;
using System.Threading;

namespace WhaleDesk {
 // Policy only determines admission. The automatic worker accounts for the actual POST.
 internal sealed class DiaryScheduleState:IdleState {
  public int Version=1;
  public bool Automatic;
  public string Consent,BlockedDay,ChargeId;
  public int ModelFailures,SourceErrors,OfflineChecks;
  public long RetryUtc;
  public bool Enabled;
  public string BudgetDay,Pending,SkipToday,SkipYesterday,Reason;
  public int Successes,Requests,Seconds;
  public long LastRequestUtc=0,NextUtc;
  public void ClearQueue(){
   Pending=null;NextUtc=BusySinceUtc=0;BusyChecks=Failures=0;
   GpuKnown=GpuBusy=CpuBusy=RamBusy=false;
  }
 }
 internal sealed class DiaryDecision:IdleDecision {
  public string Pending,GpuSkip;
  public bool Sample,Automatic;
  public string SourceHash,SummaryRevision,Consent;
  public int Seconds;
  public DateTimeOffset? Next,Checked;
  public int Requests,Successes;
 }
 internal static class DiarySchedulePolicy {
  internal static string Day(DateTime date){return date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);}
  internal static DateTimeOffset Local(DateTime date){return new DateTimeOffset(DateTime.SpecifyKind(date,DateTimeKind.Unspecified));}
  internal static DiaryDecision Plan(DiaryScheduleState state,DateTimeOffset now,DiaryView source){
   DateTime today=now.Date;
   string date=Day(today),target=Day(today.AddDays(-1));
   var d=new DiaryDecision{Checked=now,Next=Local(today.AddDays(1)),Reason="昨日沒有待整理事件"};
   bool expired=state.Pending!=null&&state.Pending!=target;
   if(!state.Enabled){d.Reason="模擬已關閉";d.Next=null;return d;}
   if(String.CompareOrdinal(state.BudgetDay,date)>0){
    d.Reason="系統日期倒退，暫停排程";d.Next=now.AddMinutes(30);return d;
   }
   if(state.BudgetDay!=date){
    state.BudgetDay=date;state.Successes=state.Requests=state.Seconds=0;state.ClearQueue();
    state.ModelFailures=state.SourceErrors=state.OfflineChecks=0;state.RetryUtc=0;state.ChargeId=null;
   }
   d.Successes=state.Successes;d.Requests=state.Requests;d.Seconds=state.Seconds;
   d.Automatic=state.Automatic;d.Consent=state.Consent;
   if(state.Pending!=target)state.ClearQueue();
   if(state.SkipToday==target||state.SkipYesterday==target)d.Reason="此日摘要曾手動清除";
   else if(source==null||source.Date!=today.AddDays(-1)||source.Events.Count==0)d.Reason=expired?"舊工作已到期，昨日沒有事件":"昨日沒有待整理事件";
   else if(source.Protected)d.Reason="保留人工確認或修正版本";
   else if(source.Status=="Invalid")d.Reason="摘要損壞，保留原檔";
   else if(source.Status=="Generated")d.Reason="昨日已有有效摘要";
   else if(state.Automatic&&state.BlockedDay==target)d.Reason="此日期已停止自動重試，請手動處理";
   else if(state.Successes>=1||state.Requests>=3||state.Seconds>=180)d.Reason="已達每日配額";
   else{
    state.Pending=d.Pending=target;
    d.SourceHash=source.Digest;d.SummaryRevision=source.Revision;
    if(now.Hour>=23||now.Hour<8){
     d.Reason="安靜時段";
     if(now.Hour<8)d.Next=Local(today.AddHours(8));
    }else if(state.Automatic&&state.RetryUtc>now.UtcTicks){
     d.Reason="等待下次重試";
     d.Next=Earlier(Local(today.AddHours(23)),new DateTimeOffset(state.RetryUtc,TimeSpan.Zero));
    }else if(state.LastRequestUtc>now.UtcTicks-TimeSpan.FromMinutes(15).Ticks){
     d.Reason="請求間隔未滿 15 分鐘";
     d.Next=Earlier(d.Next.Value,new DateTimeOffset(state.LastRequestUtc,TimeSpan.Zero).AddMinutes(15));
    }else{d.Sample=true;d.Reason="等待偵測";}
    return d;
   }
   state.ClearQueue();return d;
  }
  static DateTimeOffset Earlier(DateTimeOffset a,DateTimeOffset b){return a<b?a:b;}
  internal static void Evaluate(DiaryDecision d,DiaryScheduleState state,DateTimeOffset now,IDiaryProbe probe,CancellationToken ct){
   if(d.Sample){
    int minutes=IdlePolicy.Evaluate(d,state,now,probe,ct);
    d.Next=Earlier(Local(now.Date.AddHours(23)),now.AddMinutes(minutes));
   }
   if(!d.Gpu.HasValue)d.GpuSkip=d.Reason;
   state.Reason=d.Reason;
   state.NextUtc=d.Next.HasValue?d.Next.Value.UtcTicks:0;
  }
 }
}
