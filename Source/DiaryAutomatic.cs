using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 internal static partial class DiaryStore {
  static void ForegroundCheck(IDiaryProbe probe){
   // Only inexpensive activity signals during inference. Qwen itself can saturate the GPU.
   try{if(probe.Activity().Busy()==null)return;}catch{}
   throw new OperationCanceledException();
  }
  static async Task WatchForeground(IDiaryProbe probe,CancellationTokenSource stop,Func<DateTimeOffset> clock){
   try{
    while(true){
     await Task.Delay(500,stop.Token).ConfigureAwait(false);
     if(clock().Hour>=23||clock().Hour<8||SafetyPolicy.Read().ReadOnly)break;
     ForegroundCheck(probe);
    }
   }catch(OperationCanceledException){if(stop.IsCancellationRequested)return;}
   catch{} // Unknown activity or permissions must not allow continuing.
   stop.Cancel();
  }

  static DiaryView Authorize(DiaryDecision ticket,DiaryScheduleState state,DateTimeOffset now,bool starting){
   RequireEnabled();
   if(!ticket.Automatic||!state.Enabled||!state.Automatic||ticket.Consent!=state.Consent||
      now.Hour<8||now.Hour>=23||Day(now.Date)!=state.BudgetDay||Day(now.Date.AddDays(-1))!=ticket.Pending||
      state.Pending!=ticket.Pending||state.Successes>=1||state.BlockedDay==ticket.Pending||
      state.SkipToday==ticket.Pending||state.SkipYesterday==ticket.Pending)
    throw new OperationCanceledException();
   if(starting&&(state.Requests>=3||state.Seconds>=180||state.RetryUtc>now.UtcTicks||
     state.LastRequestUtc>now.UtcTicks-TimeSpan.FromMinutes(15).Ticks))throw new OperationCanceledException();
   var source=View(now.Date.AddDays(-1));
   if(source.Digest!=ticket.SourceHash||source.Revision!=ticket.SummaryRevision||source.Events.Count==0||
      source.Protected||(source.Status!="Missing"&&source.Status!="Stale"))throw new OperationCanceledException();
   return source;
  }
  sealed class AutomaticRun {
   internal string Id=Guid.NewGuid().ToString("N");
   internal int Reserved;
   internal Stopwatch Elapsed=new Stopwatch();
   internal DiarySummary Result;
   internal DiaryFailure Failure=DiaryFailure.Interrupted;
  }

  internal static async Task<DiaryDecision> RunAutomatic(DiaryDecision ticket,IDiaryProbe probe,
   Func<IAutomaticSummarizer> factory,CancellationToken cancel,Func<DateTimeOffset> clock){
   if(!ticket.Ready||!ticket.Automatic||String.IsNullOrEmpty(ticket.Consent))throw new InvalidOperationException();
   using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,SafetyPolicy.StopToken))
   using(var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90)))
   using(var linked=CancellationTokenSource.CreateLinkedTokenSource(stop.Token,deadline.Token)){
    var run=new AutomaticRun();
    if(!BackgroundInference.TryDiary(stop)){
     ticket.Ready=false;ticket.Reason="其他背景推論進行中";ticket.Next=clock().AddMinutes(5);return ticket;
    }
    FileStream lease=null;
    Task watcher=null;
    var token=linked.Token;
    try{
     try{
      token.ThrowIfCancellationRequested();
      ForegroundCheck(probe);
      DiaryView source;
      lock(SecureFiles.Gate){
       source=Authorize(ticket,Schedule(),clock(),true);
       lease=new FileStream(SecureFiles.Inside(Root,ticket.Pending+".summary.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
      }
      IAutomaticSummarizer model;
      try{model=factory();}
      catch(IOException){throw new DiaryError(DiaryFailure.Permanent,"本機模型設定不符");}
      var input=DiaryPrompt.Input(source.Events);
      watcher=WatchForeground(probe,stop,clock);
      string response=await model.GenerateAutomatic(input,()=>{
       token.ThrowIfCancellationRequested();
       ForegroundCheck(probe);
       lock(SecureFiles.Gate)using(BeginWrite()){
        var now=clock();
        var state=Schedule();
        Authorize(ticket,state,now,true);
        token.ThrowIfCancellationRequested();
        // Reserve before POST. A crash cannot give the next process free attempts or time.
        int seconds=Math.Min(90,180-state.Seconds);
        state.Requests++;state.LastRequestUtc=now.UtcTicks;state.Seconds+=seconds;state.ChargeId=run.Id;
        state.NextUtc=now.AddMinutes(15).UtcTicks;state.Reason="本機摘要生成中";
        Write(ScheduleFile,state);
        run.Reserved=seconds;
        run.Elapsed.Start();
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
       }
      },token).ConfigureAwait(false);
      token.ThrowIfCancellationRequested();
      if(run.Reserved==0||run.Elapsed.Elapsed.TotalSeconds>=run.Reserved)throw new DiaryError(DiaryFailure.Timeout,"逾時");
      var items=DiaryPrompt.Parse(response,source.Events);
      run.Result=new DiarySummary{Day=ticket.Pending,Status="Generated",Version=1,Model=model.Model,
       SourceDigest=source.Digest,GeneratedAt=clock().ToString("o",System.Globalization.CultureInfo.InvariantCulture),Items=items};
     }catch(DiaryError ex){run.Failure=ex.Kind;}
     catch(IOException){run.Failure=DiaryFailure.Transient;}
     catch(HttpRequestException){run.Failure=DiaryFailure.Transient;}
     catch(OperationCanceledException){run.Failure=deadline.IsCancellationRequested?DiaryFailure.Timeout:DiaryFailure.Interrupted;}
     catch(Exception){run.Failure=DiaryFailure.Permanent;}
     // Do not do file I/O inside the caller's cancellation callback.
     run.Elapsed.Stop();
     await Task.Yield();
     if(stop.IsCancellationRequested){run.Result=null;run.Failure=DiaryFailure.Interrupted;}
     else if(deadline.IsCancellationRequested){run.Result=null;run.Failure=DiaryFailure.Timeout;}
     return FinishAutomatic(ticket,run,probe,clock,token);
    }finally{
     try{
      stop.Cancel();
      if(watcher!=null)watcher.GetAwaiter().GetResult();
     }finally{
      try{if(lease!=null)lease.Dispose();}
      finally{BackgroundInference.EndDiary();}
     }
    }
   }
  }


  static DiaryDecision FinishAutomatic(DiaryDecision d,AutomaticRun run,IDiaryProbe probe,
   Func<DateTimeOffset> clock,CancellationToken token){
   if(run.Result!=null){
    try{ForegroundCheck(probe);token.ThrowIfCancellationRequested();}
    catch(OperationCanceledException){run.Result=null;run.Failure=DiaryFailure.Interrupted;}
   }
   d.Ready=false;
   lock(SecureFiles.Gate)using(BeginWrite()){
    var now=clock();
    var s=Schedule();
    if(run.Reserved>0){
     if(s.ChargeId!=run.Id)throw new OperationCanceledException();
     int spent=Math.Max(1,(int)Math.Ceiling(run.Elapsed.Elapsed.TotalSeconds));
     s.Seconds-=Math.Max(0,run.Reserved-spent);
     s.ChargeId=null;
    }
    d.Seconds=s.Seconds;d.Requests=s.Requests;
    try{
     if(!Enabled)throw new OperationCanceledException();
     Authorize(d,s,now,false);
    }
    catch(OperationCanceledException){
     d.Reason="來源或授權已變更，未寫入摘要";
     d.Next=now.AddMinutes(5);
     if(s.Consent==d.Consent&&s.Pending==d.Pending){
      s.ClearQueue();
      s.Reason=d.Reason;s.NextUtc=d.Next.Value.UtcTicks;
     }
     if(run.Reserved>0||s.Consent==d.Consent)Write(ScheduleFile,s);
     d.Pending=s.Pending;
     return d;
    }
    if(run.Result!=null&&!token.IsCancellationRequested){
     // Persist the daily cap first; failures must not cause an unbounded replay.
     s.Successes=1;s.ClearQueue();s.Reason="昨日摘要已在本機保存";
     s.NextUtc=DiarySchedulePolicy.Local(now.Date.AddDays(1)).UtcTicks;
     Write(ScheduleFile,s);
     try{
      token.ThrowIfCancellationRequested();
      Write(SummaryName(run.Result.Day),run.Result);
     }catch{
      s.Successes=0;s.Reason="摘要未保存";s.NextUtc=now.AddMinutes(15).UtcTicks;
      Write(ScheduleFile,s);throw;
     }
     d.Successes=1;
    }else{
     var delay=Backoff(s,run.Failure,run.Reserved>0);
     if(s.Requests>=3||s.Seconds>=180||delay==0){
      if(delay!=0)s.Reason+="，已達每日配額";
      s.BlockedDay=d.Pending;s.ClearQueue();
      s.NextUtc=DiarySchedulePolicy.Local(now.Date.AddDays(1)).UtcTicks;
     }else{
      s.RetryUtc=Math.Max(now.AddMinutes(delay).UtcTicks,s.LastRequestUtc+TimeSpan.FromMinutes(15).Ticks);
      s.NextUtc=Math.Min(s.RetryUtc,DiarySchedulePolicy.Local(now.Date.AddHours(23)).UtcTicks);
     }
     Write(ScheduleFile,s);
    }
    d.Reason=s.Reason;d.Next=new DateTimeOffset(s.NextUtc,TimeSpan.Zero);d.Pending=s.Pending;
    return d;
   }
  }

  static int Backoff(DiaryScheduleState s,DiaryFailure failure,bool sent){
   if(failure==DiaryFailure.Interrupted){
    s.Reason="前景優先，已中斷本次整理";return 5;
   }
   if(failure==DiaryFailure.Permanent){
    s.Reason="資料或安全檢查未通過，請手動處理";return 0;
   }
   if(failure==DiaryFailure.Unloaded){
    s.Reason="指定模型未載入，未送出日記";return 30;
   }
   if(!sent){
    s.Reason="本機服務暫時無法使用";
    s.OfflineChecks++;return s.OfflineChecks==1?15:s.OfflineChecks==2?30:60;
   }
   s.OfflineChecks=0;
   s.Reason=failure==DiaryFailure.Timeout?"本機摘要逾時":
    failure==DiaryFailure.InvalidJson?"摘要格式有誤":failure==DiaryFailure.SourceId?"摘要來源編號有誤":"本機服務暫時無法使用";
   if(failure==DiaryFailure.SourceId&&++s.SourceErrors>=2){s.Reason+="，已停止重試";return 0;}
   s.ModelFailures++;
   return s.ModelFailures==1?15:s.ModelFailures==2?60:0;
  }
 }
}
