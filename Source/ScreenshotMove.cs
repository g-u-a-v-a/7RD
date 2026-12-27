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
  internal long Length;
  internal string PendingOutcome;
  internal static ScreenshotBatch Prepare(ScreenshotPlan plan){
   var entries=plan.Items.Where(i=>i.Selected).Select(i=>new ScreenshotEntry{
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
  sealed class Attempt {
   public int Index;
   public bool Undo;
   public string FileId;
  }
  static readonly object gate=new object();
  static string Folder {get{return SecureFiles.Inside(Storage.Root,"ScreenshotMoves");}}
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
  static bool Arrived(ScreenshotBatch batch,Attempt attempt){
   ScreenshotPlan.LocalRoot(batch.Root);
   var item=batch.Entries[attempt.Index];
   string path=SecureFiles.Inside(batch.Root,attempt.Undo?item.Relative:item.Target);
   if(!File.Exists(path))return false;
   using(var stream=File.OpenRead(path))return SecureFiles.FileIdentity(stream)==attempt.FileId;
  }
  internal static ScreenshotBatch Last(){
   ChannelScope.DesktopRead();
   lock(gate){
    if(!Directory.Exists(Folder))return null;
    foreach(var path in Directory.GetFiles(Folder,"*.jsonl").OrderByDescending(p=>p,StringComparer.Ordinal)){
     SecureFiles.NoLinks(path);
     var lines=File.ReadAllLines(path).Where(s=>s.Length!=0).ToArray();
     if(lines.Length<2)continue;
     var batch=Storage.Json().Deserialize<ScreenshotBatch>(lines[0]);
     if(batch.Id!=Path.GetFileNameWithoutExtension(path))throw new InvalidDataException("復原紀錄識別不符。");
     bool moved=false;
     for(int i=1;i<lines.Length;i++){
      if(!lines[i].EndsWith("}"))continue; // Interrupted intent, before rename.
      var attempt=Storage.Json().Deserialize<Attempt>(lines[i]);
      if(attempt.Index<0||attempt.Index>=batch.Entries.Length)throw new InvalidDataException("復原紀錄項次錯誤。");
      bool ok;
      if(i+1<lines.Length&&(lines[i+1]=="1"||lines[i+1]=="0"))ok=lines[++i]=="1";
      else{
       ok=Arrived(batch,attempt);
       batch.PendingOutcome=ok?"1":"0";
      }
      if(!ok)continue;
      if(attempt.Undo)batch.Remaining.Remove(attempt.Index);
      else{batch.Remaining.Add(attempt.Index);moved=true;}
     }
     if(!moved)continue;
     batch.Length=new FileInfo(path).Length;
     return batch.Remaining.Count==0?null:batch;
    }
    return null;
   }
  }
  internal static ScreenshotResult Run(ScreenshotBatch request,bool undo){
   ChannelScope.DesktopWrite();
   lock(gate){
    string action=undo?"restore":"write";
    SafetyPolicy.Demand(action,ActionOrigin.UserInterface);
    var batch=request;
    if(undo){
     batch=Last();
     if(batch==null||batch.Length!=request.Length||Storage.Json().Serialize(batch)!=Storage.Json().Serialize(request)||
        !batch.Remaining.SetEquals(request.Remaining))
      throw new InvalidOperationException("上一批已變更或已復原，請重新確認。");
    }else{
     if(batch.Entries.Length==0||batch.Id!=null)throw new InvalidOperationException("請重新盤點並勾選圖片。");
     batch.Id=DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffffZ",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N");
    }
    ScreenshotPlan.LocalRoot(batch.Root);
    string folder=Folder;
    if((folder+"\\").StartsWith(batch.Root+"\\",StringComparison.OrdinalIgnoreCase))
     throw new IOException("盤點範圍包含復原紀錄目錄，請選擇較小的範圍。");
    Directory.CreateDirectory(folder);
    string path=SecureFiles.Inside(folder,batch.Id+".jsonl");
    using(var file=new FileStream(path,undo?FileMode.Open:FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     if(undo){
      if(file.Length!=batch.Length)throw new IOException("復原紀錄已變更。");
      file.Seek(0,SeekOrigin.End);
      if(batch.PendingOutcome!=null)Append(file,batch.PendingOutcome);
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
        continue;
       }
      }catch(Exception ex){
       result.Failed++;
       result.Issues[entry.Relative]="【失敗】";
       result.Details.Add("失敗 "+entry.Relative+"　"+ex.Message);
       continue;
      }
      result.Success++;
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
  static string Transfer(string root,ScreenshotEntry item,bool undo,Journal journal,int index){
   string original=SecureFiles.Inside(root,item.Relative);
   string target=SecureFiles.Inside(root,item.Target);
   var parts=item.Target.Split('\\');
   // Verify the recorded month without recalculating it in a potentially different time zone on undo.
   DateTime month;
   bool classified=parts.Length>=4&&ScreenshotClassifier.IsCategory(parts[1])&&
    DateTime.TryParseExact(parts[2],"yyyy-MM",System.Globalization.CultureInfo.InvariantCulture,
     System.Globalization.DateTimeStyles.None,out month)&&item.Target==Path.Combine("整理後",parts[1],parts[2],item.Relative);
   if(parts.Length<3||parts[0]!="整理後"||(!classified&&item.Target!=Path.Combine("整理後",parts[1],item.Relative))||
      FileHit.Kind(item.Relative)!="圖片"||item.Relative.StartsWith(@"整理後\",StringComparison.OrdinalIgnoreCase))
    throw new IOException("路徑不符合整理計畫。");
   string from=undo?target:original,to=undo?original:target;
   if(File.Exists(to)||Directory.Exists(to))return "目的地已有同名項目："+to;
   var info=new FileInfo(from);
   if(!info.Exists)return "找不到或無法讀取："+from;
   if((info.Attributes&FileAttributes.Offline)!=0||item.Digest==null)return "離線或缺少盤點雜湊。";
   if(info.Length!=item.Bytes||info.LastWriteTimeUtc.Ticks!=item.UtcTicks)return "大小或修改時間已變更："+from;
   using(var stream=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
    if(SecureFiles.FileIdentity(stream)!=item.FileId)return "檔案已被替換："+from;
    if(SecureFiles.HashStream(stream)!=item.Digest)return "檔案內容已變更："+from;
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
