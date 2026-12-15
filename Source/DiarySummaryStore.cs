using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 internal sealed class SummaryItem {
  public string Text;
  public string[] SourceEventIds;
 }
 internal sealed class DiarySummary {
  public int Version;
  public string Day,SourceDigest,GeneratedAt,Model,Status;
  public bool UserEdited;
  public SummaryItem[] Items;
 }
 // The revision identifies the exact ciphertext the user saw, even for an invalid file.
 internal sealed class DiaryView {
  public DateTime Date;
  public List<DiaryEntry> Events;
  public DiarySummary Summary;
  public string Revision,Digest,Status;
  public bool Protected {get{return Summary!=null&&(Summary.UserEdited||Summary.Status=="Confirmed");}}
 }
 internal static partial class DiaryStore {
  static string SummaryName(string day){return "Summaries/"+day;}
  static string Revision(string name){
   string path=PathFor(name);
   if(!File.Exists(path))return null;
   SecureFiles.SingleLink(path);
   return SecureFiles.HashFile(path);
  }
  static void DeleteSummary(string day){
   string path=PathFor(SummaryName(day));
   if(!File.Exists(path))return;
   SecureFiles.SingleLink(path);
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
   SuppressClearedDay(day);
   File.Delete(path);ReferenceChange(SummaryName(day));
  }
  static bool ValidSummary(DiarySummary s,string day){
   DateTimeOffset time;
   return s!=null&&s.Version==1&&s.Day==day&&!String.IsNullOrWhiteSpace(s.Model)&&
    DateTimeOffset.TryParseExact(s.GeneratedAt,"o",CultureInfo.InvariantCulture,DateTimeStyles.None,out time)&&
    (s.Status=="Generated"||s.Status=="Confirmed"||s.Status=="UserEdited")&&
    !String.IsNullOrEmpty(s.SourceDigest)&&s.Items!=null&&s.Items.Length>0&&
    s.Items.All(i=>i!=null&&!String.IsNullOrWhiteSpace(i.Text)&&!MemoryPolicy.Sensitive(i.Text)&&
     i.SourceEventIds!=null&&i.SourceEventIds.Length>0);
  }
  public static DiaryView View(DateTime date){
   lock(SecureFiles.Gate){
    string day=Day(date),name=SummaryName(day);
    var rows=Entries(day);
    var view=new DiaryView{Date=date.Date,Events=rows,Revision=Revision(name),
     Digest=SecureFiles.HashText(SecureFiles.Json().Serialize(rows)),Status="Missing"};
    if(view.Revision==null)return view;
    view.Status="Invalid";
    DiarySummary s;
    try{s=Read<DiarySummary>(name);}catch(IOException){return view;}
    if(!ValidSummary(s,day))return view;
    if(s.SourceDigest!=view.Digest)view.Status="Stale";
    else{
     var ids=new HashSet<string>(rows.Select(x=>x.Id));
     if(!s.Items.All(x=>x.SourceEventIds.All(ids.Contains)))return view;
     view.Status=s.Status;
    }
    view.Summary=s;
    return view;
   }
  }
  static DiaryView Current(DiaryView expected){
   var actual=View(expected.Date);
   if(expected.Revision!=actual.Revision||expected.Digest!=actual.Digest)
    throw new IOException("日記或摘要已變更，請重新讀取後再操作。");
   return actual;
  }
  static void RequireEnabled(){
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
   if(!Enabled)throw new IOException("請先啟用本機日記。");
  }
  public static void ClearSummary(DiaryView expected){
   lock(SecureFiles.Gate)using(BeginWrite()){
    DeleteSummary(Day(Current(expected).Date));
   }
   NotifySchedule();
  }
  public static void ReviewSummary(DiaryView expected,string[] edits){
   lock(SecureFiles.Gate)using(BeginWrite()){
    RequireEnabled();
    var current=Current(expected);
    var s=current.Summary;
    if(s==null||current.Status=="Stale")throw new IOException("無法確認或修改失效的摘要。");
    if(edits==null)s.Status="Confirmed";
    else{
     if(edits.Length!=s.Items.Length||edits.Any(x=>String.IsNullOrWhiteSpace(x)||MemoryPolicy.Sensitive(x))||
        edits.Sum(x=>x.Length)>1500)throw new IOException("請逐項修正，總長不超過 1,500 字，且不可含敏感內容。");
     for(int i=0;i<edits.Length;i++)s.Items[i].Text=edits[i].Trim();
     s.UserEdited=true;s.Status="UserEdited";
    }
    Write(SummaryName(s.Day),s);
   }
   NotifySchedule();
  }

  // The per-day lease spans inference. Never hold the general file lock across network I/O.
  static int manualRuns;
  internal static bool ManualBusy {get{return Volatile.Read(ref manualRuns)>0;}}
  public static async Task GenerateSummary(DiaryView expected,IDiarySummarizer model,bool regenerate,CancellationToken cancel){
   using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,SafetyPolicy.StopToken)){
    stop.CancelAfter(TimeSpan.FromSeconds(90));
    var ct=stop.Token;
    await BackgroundInference.YieldToManual(ct).ConfigureAwait(false);
    string day=Day(expected.Date),setting;
    DiaryView snapshot;
    FileStream lease;
    lock(SecureFiles.Gate){
     ct.ThrowIfCancellationRequested();
     RequireEnabled();
     snapshot=Current(expected);
     if(snapshot.Events.Count==0)throw new IOException("當日沒有事件。");
     if(snapshot.Status=="Invalid"||snapshot.Protected)
      throw new IOException("已確認、手動修正或損壞的摘要不會被覆蓋。需要重建時請先清除摘要。");
     if(snapshot.Status=="Generated"&&!regenerate)throw new IOException("已有相同來源的摘要。");
     setting=Revision("enabled");
     try{lease=new FileStream(SecureFiles.Inside(Root,day+".summary.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);}
     catch(IOException){throw new IOException("無法取得生成鎖，請確認當日是否正在整理。");}
    }
    using(lease){
     string input=DiaryPrompt.Input(snapshot.Events);
     string output;
     Interlocked.Increment(ref manualRuns);
     try{output=await model.Generate(input,ct).ConfigureAwait(false);}
     finally{Interlocked.Decrement(ref manualRuns);}
     ct.ThrowIfCancellationRequested();
     var summary=new DiarySummary{Version=1,Day=day,Model=model.Model,Status="Generated",
      SourceDigest=snapshot.Digest,GeneratedAt=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture),
      Items=DiaryPrompt.Parse(output,snapshot.Events)};
     lock(SecureFiles.Gate)using(BeginWrite()){
      RequireEnabled();
      Current(snapshot);
      if(Revision("enabled")!=setting)throw new IOException("日記開關已變更，未採用舊結果。");
      ct.ThrowIfCancellationRequested();
      Write(SummaryName(day),summary);
     }
    }
   }
   NotifySchedule();
  }
 }
}
