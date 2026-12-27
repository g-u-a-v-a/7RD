using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WhaleDesk {
 internal sealed class ScreenshotEntry {
  public string Relative,Target,Digest,FileId;
  public long Bytes,UtcTicks;
 }

 internal sealed class ScreenshotBatch {
  public string Id,Root;
  public ScreenshotEntry[] Entries;
  internal readonly HashSet<int> Remaining=new HashSet<int>();
  internal MoveHistoryItem History;
  internal static ScreenshotBatch Prepare(ScreenshotPlan plan,bool lowOnly=false){
   var entries=plan.Items.Where(i=>i.Selected&&(!lowOnly||i.LowConfidence)).Select(i=>new ScreenshotEntry{
    Relative=i.Relative,Target=i.Target,Bytes=i.Bytes,UtcTicks=i.Modified.ToUniversalTime().Ticks,Digest=i.Digest,FileId=i.FileId
   }).ToArray();
   if(entries.Length==0)throw new InvalidOperationException("請先勾選要搬移的圖片。");
   return new ScreenshotBatch{Root=plan.Root,Entries=entries};
  }
 }

 internal sealed class ScreenshotResult {
  internal int Success,Skipped,Failed;
  internal readonly Dictionary<string,string> Issues=new Dictionary<string,string>();
  internal readonly List<string> Details=new List<string>();
  internal string Summary {
   get{return String.Format("成功 {0} 項、跳過 {1} 項、失敗 {2} 項。",Success,Skipped,Failed)+
    String.Concat(Details.Select(s=>Environment.NewLine+s));}
  }
 }

 internal static class ScreenshotMove {
  static readonly MoveJournal journal=new MoveJournal("ScreenshotMoves",ValidTarget,"整理截圖");
  internal static MoveHistory History(){return journal.History();}
  internal static ScreenshotResult Restore(MoveHistoryItem selected){return journal.Restore(selected);}
  internal static ScreenshotBatch Last(){return journal.Last();}
  internal static ScreenshotResult Run(ScreenshotBatch request,bool undo){return journal.Run(request,undo);}
  static bool ValidMonth(string value){
   // Verify the recorded month without recalculating it in a potentially different time zone on undo.
   DateTime month;
   return DateTime.TryParseExact(value,"yyyy-MM",System.Globalization.CultureInfo.InvariantCulture,
    System.Globalization.DateTimeStyles.None,out month);
  }
  static bool ValidTarget(string relative,string target){
   var parts=target.Split('\\');
   bool classified=parts.Length>=4&&ScreenshotClassifier.IsCategory(parts[1])&&ValidMonth(parts[2])&&
    target==Path.Combine("整理後",parts[1],parts[2],relative);
   bool fallback=parts.Length>=3&&(parts[1]=="待確認"||ValidMonth(parts[1]))&&
    target==Path.Combine("整理後",parts[1],relative);
   return parts[0]=="整理後"&&(classified||fallback)&&
    FileHit.Kind(relative)=="圖片"&&!relative.StartsWith(@"整理後\",StringComparison.OrdinalIgnoreCase);
  }
 }

 internal sealed class MoveHistory {
  internal readonly List<MoveHistoryItem> Items=new List<MoveHistoryItem>();
  internal readonly List<string> Errors=new List<string>();
 }

 internal sealed class MoveHistoryItem {
  internal string Id,Root,Tool,Hash,PendingOutcome;
  internal string Prompt {
   get{return "復原所選批次剩餘 "+Remaining+" 項？\n"+Detail+"\n搬回原始位置，保留空資料夾。";}
  }
  internal DateTime Time;
  internal int Success,Skipped,Failed,Unknown,Remaining;
  public string Detail {
   get{
    string state=Success==0?"無成功搬移":Remaining==0?"已復原":Remaining==Success?"未復原":"部分復原";
    return Time.ToString("yyyy-MM-dd HH:mm:ss")+" · "+Tool+" · "+state+" · 待復原 "+Remaining+
     "\n搬移成功 "+Success+" · 跳過 "+Skipped+" · 失敗 "+Failed+(Unknown>0?" · 結果未記錄 "+Unknown:"")+
     "\n"+Root+" · "+Id.Substring(Id.Length-8);
   }
  }
 }

 // Keep the existing screenshot DTOs and on-disk schema. Each tool owns its
 // own journal directory, target policy and latest successful batch.
 internal sealed class MoveJournal {
  readonly string directory;
  readonly Func<string,string,bool> validTarget;
  readonly string tool;
  readonly bool reportSuccess;
  internal MoveJournal(string directory,Func<string,string,bool> validTarget,string tool,bool reportSuccess=false){
   this.directory=directory;this.validTarget=validTarget;this.tool=tool;this.reportSuccess=reportSuccess;
  }
  sealed class Attempt {
   public int Index;
   public bool Undo;
   public string FileId;
  }
  sealed class Record {
   public int? Index {get;set;}
   public bool? Undo {get;set;}
   public string FileId {get;set;}
   public string Issue {get;set;}
  }
  static readonly object gate=new object();
  string Folder {get{return SecureFiles.Inside(Storage.Root,directory);}}
  // No replace-existing or cross-volume copy/delete fallback.
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern bool MoveFileEx(string from,string to,uint flags);

  // Plan, then pairs of (intent, outcome). Flush the identity before renaming
  // so even an interrupted outcome write can be reconciled without guessing by name.
  static void Append(FileStream file,string line){
   var bytes=Encoding.UTF8.GetBytes((file.Position==0?"":"\n")+line);
   file.Write(bytes,0,bytes.Length);
   file.Flush(true);
  }
  static bool Arrived(ScreenshotBatch batch,ScreenshotEntry item,bool undo){
   ScreenshotPlan.LocalRoot(batch.Root);
   string path=SecureFiles.Inside(batch.Root,undo?item.Relative:item.Target);
   if(!File.Exists(path))return false;
   using(var stream=File.OpenRead(path))return SecureFiles.FileIdentity(stream)==item.FileId;
  }
  const string Stamp="yyyyMMddTHHmmssfffffffZ";
  IEnumerable<string> Paths(){
   string folder=Folder;
   if(!Directory.Exists(folder))return Enumerable.Empty<string>();
   return Directory.GetFiles(folder,"*.jsonl").OrderByDescending(p=>p,StringComparer.Ordinal);
  }
  static void Require(bool valid){
   if(!valid)throw new InvalidDataException("搬移紀錄格式或項次不符。");
  }
  ScreenshotBatch Read(string path){
   SecureFiles.SingleLink(path);
   using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
    Require(file.Length>0&&file.Length<=64*1024*1024);
    string hash=SecureFiles.HashStream(file);
    file.Position=0;
    using(var reader=new StreamReader(file,new UTF8Encoding(false,true))){
     var json=Storage.Json();
     var batch=json.Deserialize<ScreenshotBatch>(reader.ReadLine());
     Require(batch!=null&&batch.Id==Path.GetFileNameWithoutExtension(path)&&
      batch.Entries!=null&&batch.Entries.Length>0&&batch.Entries.All(e=>e!=null&&
      !String.IsNullOrWhiteSpace(e.Relative)&&!String.IsNullOrWhiteSpace(e.Target))&&
      !String.IsNullOrEmpty(batch.Root)&&batch.Root.Length>=3&&batch.Root[1]==':'&&batch.Root[2]=='\\'&&
      Path.GetFullPath(batch.Root)==batch.Root);
     var stamp=batch.Id.Split('-');
     Guid guid;
     Require(stamp.Length==2&&Guid.TryParseExact(stamp[1],"N",out guid));
     var row=batch.History=new MoveHistoryItem{Id=batch.Id,Root=batch.Root,Tool=tool,Hash=hash,
      Time=DateTime.ParseExact(stamp[0],Stamp,System.Globalization.CultureInfo.InvariantCulture,
       System.Globalization.DateTimeStyles.AssumeUniversal).ToLocalTime()};
     var recorded=new HashSet<int>();
     var attempted=new HashSet<int>();
     bool restoring=false;
     string line;
     while((line=reader.ReadLine())!=null){
      if(line.Length==0)continue;
      var record=json.Deserialize<Record>(line);
      Require(record!=null&&record.Index.HasValue&&record.Undo.HasValue);
      int index=record.Index.Value;
      bool undo=record.Undo.Value;
      Require(index>=0&&index<batch.Entries.Length);
      if(undo){
       restoring=true;
       Require(batch.Remaining.Contains(index));
      }else Require(!restoring&&!recorded.Contains(index));
      if(record.Issue!=null){
       Require((record.Issue=="skipped"||record.Issue=="failed")&&record.FileId==null);
       if(!undo){
        recorded.Add(index);
        if(record.Issue=="skipped")row.Skipped++;else row.Failed++;
       }
       continue;
      }
      var entry=batch.Entries[index];
      Require((undo||attempted.Add(index))&&record.FileId!=null&&record.FileId.Length==24&&
       record.FileId==entry.FileId&&entry.Digest!=null&&entry.Digest.Length==64&&validTarget(entry.Relative,entry.Target));
      string outcome=reader.ReadLine();
      if(outcome==null){
       // Reconcile an interrupted final rename in memory. Only a confirmed undo appends the receipt.
       outcome=row.PendingOutcome=Arrived(batch,entry,undo)?"1":"0";
      }
      Require(outcome=="0"||outcome=="1");
      if(outcome=="0")continue;
      if(undo)batch.Remaining.Remove(index);
      else{
       recorded.Add(index);
       batch.Remaining.Add(index);
       row.Success++;
      }
     }
     row.Unknown=batch.Entries.Length-recorded.Count;
     row.Remaining=batch.Remaining.Count;
     return batch;
    }
   }
  }
  internal MoveHistory History(){
   ChannelScope.DesktopRead();
   lock(gate){
    var history=new MoveHistory();
    foreach(string path in Paths()){
     try{history.Items.Add(Read(path).History);}
     catch(Exception){history.Errors.Add("已跳過損壞或無法讀取的紀錄："+Path.GetFileName(path));}
    }
    return history;
   }
  }
  internal ScreenshotBatch Last(){
   ChannelScope.DesktopRead();
   lock(gate){
    foreach(string path in Paths()){
     ScreenshotBatch batch;
     try{batch=Read(path);}
     catch(Exception){throw new InvalidDataException("無法判定上一批，請從搬移歷史選取。已跳過："+Path.GetFileName(path));}
     if(batch.History.Success>0)return batch.Remaining.Count==0?null:batch;
    }
    return null;
   }
  }
  internal ScreenshotResult Restore(MoveHistoryItem selected){
   if(selected==null||selected.Tool!=tool||selected.Remaining<=0)
    throw new InvalidOperationException("請選擇尚有待復原項目的批次。");
   return RunCore(null,true,selected);
  }
  internal ScreenshotResult Run(ScreenshotBatch request,bool undo){
   return RunCore(request,undo,null);
  }
  ScreenshotResult RunCore(ScreenshotBatch request,bool undo,MoveHistoryItem selected){
   ChannelScope.DesktopWrite();
   lock(gate){
    string action=undo?"restore":"write";
    SafetyPolicy.Demand(action,ActionOrigin.UserInterface);
    var batch=request;
    if(selected!=null){
     batch=Read(SecureFiles.Inside(Folder,selected.Id+".jsonl"));
     if(batch.History.Hash!=selected.Hash||batch.Remaining.Count==0||batch.History.PendingOutcome!=selected.PendingOutcome)
      throw new InvalidOperationException("所選批次已變更或已復原，請重新載入搬移歷史。");
    }else if(undo){
     batch=Last();
     if(batch==null||request==null||request.History==null||batch.History.Hash!=request.History.Hash||Storage.Json().Serialize(batch)!=Storage.Json().Serialize(request)||
        !batch.Remaining.SetEquals(request.Remaining))
      throw new InvalidOperationException("上一批已變更或已復原，請重新確認。");
    }else{
     if(batch.Entries.Length==0||batch.Id!=null)throw new InvalidOperationException("請重新盤點並勾選項目。");
     batch.Id=DateTime.UtcNow.ToString(Stamp,System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N");
    }
    ScreenshotPlan.LocalRoot(batch.Root);
    string folder=Folder;
    if((folder+"\\").StartsWith(batch.Root+"\\",StringComparison.OrdinalIgnoreCase))
     throw new IOException("盤點範圍包含復原紀錄目錄，請選擇較小的範圍。");
    if(!undo)Directory.CreateDirectory(folder);
    string path=SecureFiles.Inside(folder,batch.Id+".jsonl");
    if(undo)SecureFiles.SingleLink(path);
    using(var file=new FileStream(path,undo?FileMode.Open:FileMode.CreateNew,undo?FileAccess.ReadWrite:FileAccess.Write,FileShare.None)){
     if(undo){
      if(SecureFiles.HashStream(file)!=batch.History.Hash)throw new IOException("復原紀錄已變更。");
      file.Seek(0,SeekOrigin.End);
      if(batch.History.PendingOutcome!=null)Append(file,batch.History.PendingOutcome);
     }else Append(file,Storage.Json().Serialize(batch));

     var result=new ScreenshotResult();
     var journal=new Journal(file,result);
     for(int i=0;i<batch.Entries.Length;i++){
      if(undo&&!batch.Remaining.Contains(i))continue;
      var entry=batch.Entries[i];
      try{
       if(journal.Stop!=null)throw new IOException(journal.Stop);
       SafetyPolicy.Demand(action,ActionOrigin.UserInterface);
       string reason=Transfer(batch.Root,entry,undo,journal,i);
       if(reason!=null){
        result.Skipped++;
        result.Issues[entry.Relative]="【跳過】";
        result.Details.Add("跳過 "+entry.Relative+"　"+reason);
        journal.Issue(i,undo,"skipped",reason);
        continue;
       }
      }catch(Exception ex){
       result.Failed++;
       result.Issues[entry.Relative]="【失敗】";
       result.Details.Add("失敗 "+entry.Relative+"　"+ex.Message);
       journal.Issue(i,undo,"failed",ex.Message);
       continue;
      }
      result.Success++;
      if(reportSuccess||selected!=null)result.Details.Add("成功 "+entry.Relative);
     }
     return result;
    }
   }
  }

  sealed class Journal {
   readonly FileStream file;
   readonly ScreenshotResult result;
   internal string Stop;
   internal Journal(FileStream file,ScreenshotResult result){this.file=file;this.result=result;}
   internal void Issue(int index,bool undo,string status,string reason){
    if(Stop!=null)return;
    try{Append(file,Storage.Json().Serialize(new{Issue=status,Index=index,Undo=undo,Reason=reason}));}
    catch(Exception ex){Stop="寫入逐項結果失敗，已停止。"+ex.Message;result.Details.Add(Stop);}
   }
   internal int Rename(FileStream source,string from,string to,int index,bool undo){
    var attempt=new Attempt{Index=index,Undo=undo,FileId=SecureFiles.FileIdentity(source)};
    try{Append(file,Storage.Json().Serialize(attempt));}
    catch(Exception ex){Stop="寫入復原紀錄失敗，已停止。"+ex.Message;throw new IOException(Stop);}
    int error=-1;
    try{
     SecureFiles.NoLinks(from);
     SecureFiles.NoLinks(to);
     using(var current=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
      if(SecureFiles.FileIdentity(current)!=attempt.FileId)throw new IOException("檔案已被替換。");
      error=MoveFileEx(from,to,0)?0:Marshal.GetLastWin32Error();
     }
    }finally{RecordOutcome(error,from,to);}
    return error;
   }
   void RecordOutcome(int error,string from,string to){
    try{Append(file,error==0?"1":"0");}
    catch(Exception ex){
     Stop="復原紀錄更新失敗，已停止。"+ex.Message;
     result.Details.Add(Stop+" 請核對："+from+" → "+to);
    }
   }
  }
  string Transfer(string root,ScreenshotEntry item,bool undo,Journal journal,int index){
   string original=SecureFiles.Inside(root,item.Relative);
   string target=SecureFiles.Inside(root,item.Target);
   if(!validTarget(item.Relative,item.Target))throw new IOException("路徑不符合整理計畫。");
   string from=undo?target:original,to=undo?original:target;
   if(File.Exists(to)||Directory.Exists(to))return "目的地已有同名項目："+to;
   var info=new FileInfo(from);
   if(!info.Exists)return "找不到或無法讀取："+from;
   if((info.Attributes&FileAttributes.Offline)!=0||item.Digest==null)return "離線或缺少盤點雜湊。";
   if(info.Length!=item.Bytes||info.LastWriteTimeUtc.Ticks!=item.UtcTicks)return "大小或修改時間已變更："+from;
   using(var stream=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
    if(SecureFiles.FileIdentity(stream)!=item.FileId)return "檔案已被替換："+from;
    if(SecureFiles.HashStream(stream)!=item.Digest)return "檔案內容已變更："+from;
    SecureFiles.NoLinks(to);
    Directory.CreateDirectory(Path.GetDirectoryName(to));
    int error=journal.Rename(stream,from,to,index,undo);
    if(error!=0){
     if(error==80||error==183)return "目的地已有同名項目："+to;
     throw new Win32Exception(error);
    }
   }
   return null;
  }
 }
}
