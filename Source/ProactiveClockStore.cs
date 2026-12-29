using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WhaleDesk {
 // Queue metadata is a checkpoint, never a command to replay after restart.
 internal sealed class ClockRecord {
  public int DiscordReviews,DiscordClaims;
  public long LastDiscordUtc,HistoryRevision;
  public int Version=1,Offset,Attempts,Reviews,Actions,Seconds,Priority;
  public long SavedUtc,LastUtc,InputTokens,OutputTokens,Serial,CreatedUtc,ExpiryUtc,NextUtc;
  public bool Enabled,Stopped,ActiveSession;
  public Guid[] Seen;
  public Guid Candidate;
  public ClockStage Stage;
 }
 internal sealed partial class ProactiveClockPolicy {
  internal ClockRecord Record(bool closing){
   return new ClockRecord{
    HistoryRevision=HistoryRevision,
    DiscordReviews=DiscordReviews,DiscordClaims=DiscordClaims,LastDiscordUtc=LastDiscordUtc,
    Offset=(int)Now.Offset.TotalMinutes,SavedUtc=Now.UtcTicks,LastUtc=Last.HasValue?Last.Value.UtcTicks:0,
    Attempts=Attempts,Reviews=Reviews,Actions=Actions,Seconds=Seconds,InputTokens=InputTokens,OutputTokens=OutputTokens,
    Enabled=Enabled,Stopped=Stopped,ActiveSession=Enabled&&!closing,Serial=serial,Seen=seen.ToArray(),
    Candidate=Candidate,Stage=Stage,Priority=priority,CreatedUtc=Candidate==Guid.Empty?0:createdAt.UtcTicks,
    ExpiryUtc=Expiry.HasValue?Expiry.Value.UtcTicks:0,NextUtc=Next.HasValue?Next.Value.UtcTicks:0};
  }
  internal static ProactiveClockPolicy Restore(ClockRecord r,DateTimeOffset now){
   if(r==null||r.Version!=1||r.HistoryRevision<0||r.SavedUtc<=0||r.LastUtc>r.SavedUtc||r.Seen==null||r.Attempts>Limit||
      r.DiscordReviews<0||r.DiscordReviews>r.Reviews||r.DiscordClaims<0||r.DiscordClaims>3||
      r.DiscordClaims>r.Actions||r.DiscordClaims>r.DiscordReviews||r.LastDiscordUtc<0||r.LastDiscordUtc>r.SavedUtc||
      (r.DiscordClaims>0&&r.LastDiscordUtc==0)||
      r.Actions<0||r.Actions>r.Reviews||r.Reviews>r.Attempts||r.Seconds<0||r.Seconds>DailySeconds||
      r.InputTokens<0||r.OutputTokens<0||r.Serial<0||r.Stopped&&r.Enabled||
      !Enum.IsDefined(typeof(ClockStage),r.Stage)||(r.Stage!=ClockStage.Empty&&
       (!r.Seen.Contains(r.Candidate)||r.NextUtc<=0||r.ExpiryUtc<r.NextUtc)))throw new InvalidDataException();
   var stamp=new DateTimeOffset(r.SavedUtc,TimeSpan.Zero).ToOffset(TimeSpan.FromMinutes(r.Offset));
   var s=new ProactiveClockPolicy(stamp){
    HistoryRevision=r.HistoryRevision,
    DiscordReviews=r.DiscordReviews,DiscordClaims=r.DiscordClaims,LastDiscordUtc=r.LastDiscordUtc,
    Attempts=r.Attempts,Actions=r.Actions,Reviews=r.Reviews,Seconds=r.Seconds,serial=r.Serial,
    InputTokens=r.InputTokens,OutputTokens=r.OutputTokens,Enabled=r.Enabled,Stopped=r.Stopped,
    seen=new HashSet<Guid>(r.Seen)};
   if(r.LastUtc!=0)s.Last=new DateTimeOffset(r.LastUtc,TimeSpan.Zero).ToOffset(stamp.Offset);
   s=s.At(now);
   if(r.ActiveSession||r.Stopped||s.Stopped)s.Halt("未正常結束、已停止或時鐘異常，請確認後重新啟用");
   else s.Drop(s.Enabled?"已恢復額度，舊機會不補跑":"生物鐘已關閉");
   return s;
  }
  internal ProactiveClockPolicy Recover(DateTimeOffset now,bool wake){
   var s=At(now);
   if(s.Stage==ClockStage.Waiting&&wake){
    var due=now.AddMinutes(5);
    if(due>=s.Expiry)s.Drop("喚醒緩衝超過期限，已丟棄");
    else{if(s.Next<due)s.Next=due;s.Deferred=TraceReason.wake_delay;s.retry=s.Next;s.Reason="喚醒後等待重新取樣";}
   }else if(s.Stage!=ClockStage.Empty&&s.Stage!=ClockStage.Waiting)s.Drop("中斷後不重播舊許可");
   return s;
  }
  internal ProactiveClockPolicy ConfirmTime(DateTimeOffset now){
   if(now.UtcTicks<Now.UtcTicks||now.Date<Now.Date)throw new InvalidOperationException();
   var s=(ProactiveClockPolicy)MemberwiseClone();
   // A manual reset after a zone change cannot create another daily budget.
   if(now.Offset!=Now.Offset)s.Now=now;
   return s.Resume(now);
  }
 }
 // A single process owns the ledger. A second process cannot issue permits from an old copy.
 internal sealed class ProactiveClockStore:IDisposable {
  static readonly byte[] entropy=Encoding.UTF8.GetBytes("Sunday.Proactive.Clock.v1");
  readonly string home=SecureFiles.Home;
  FileStream owner;
  string stamp;
  internal string PathName {get{return SecureFiles.Inside(home,"Data/Proactive/clock.dpapi");}}
  string Revision(){
   string path=PathName;
   try{File.GetAttributes(path);}
   catch(FileNotFoundException){return null;}
   catch(DirectoryNotFoundException){return null;}
   SecureFiles.SingleLink(path);
   if(new FileInfo(path).Length>4*1024*1024)throw new InvalidDataException();
   return SecureFiles.HashFile(path);
  }
  void Acquire(){
   if(owner!=null)return;
   string path=PathName;
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   owner=new FileStream(SecureFiles.Inside(home,"Data/Proactive/clock.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
  }
  internal ProactiveClockPolicy Open(DateTimeOffset now){
   if(Revision()==null)return new ProactiveClockPolicy(now);
   Acquire();
   stamp=Revision();
   var raw=SecureFiles.Load<string>(PathName,4*1024*1024);
   var data=ProtectedData.Unprotect(Convert.FromBase64String(raw),entropy,DataProtectionScope.CurrentUser);
   try{return ProactiveClockPolicy.Restore(SecureFiles.Json().Deserialize<ClockRecord>(Encoding.UTF8.GetString(data)),now);}
   finally{Array.Clear(data,0,data.Length);}
  }
  internal void CheckAccess(){
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
   if(owner==null||stamp!=Revision())throw new IOException();
  }
  internal void Save(ProactiveClockPolicy state,bool closing=false){
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
   Acquire();
   if(stamp!=Revision())throw new IOException("排程狀態已被變更。");
   var bytes=Encoding.UTF8.GetBytes(SecureFiles.Json().Serialize(state.Record(closing)));
   try{
    var encrypted=ProtectedData.Protect(bytes,entropy,DataProtectionScope.CurrentUser);
    SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
    SecureFiles.Save(PathName,Convert.ToBase64String(encrypted));
    stamp=Revision();
   }finally{Array.Clear(bytes,0,bytes.Length);}
  }
  public void Dispose(){if(owner!=null){owner.Dispose();owner=null;}}
 }
}
