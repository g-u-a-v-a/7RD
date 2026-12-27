using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Media.Imaging;

namespace WhaleDesk {
 internal sealed class ScreenshotItem {
  internal string Relative,Dimensions,Category,Target,Reason;
  internal long Bytes;
  internal DateTime Modified;
  internal int Duplicate;
  internal bool HashFailed;
  public bool Selected {get;set;}
  public string Name {get{return Path.GetFileName(Relative);}}
  public string Detail {
   get {
    string mark=Duplicate>0?"重複組 "+Duplicate+" · ":HashFailed?"比對失敗 · ":"";
    return mark+Name+" · "+Dimensions+" · "+Bytes.ToString("N0")+" B · "+Modified.ToString("yyyy-MM-dd HH:mm:ss")+
     "\n來源　"+Relative+"\n建議　"+Category+" → "+Target+"\n理由　"+Reason;
   }
  }
  internal void Suggest(){
   bool unknown=Dimensions=="尺寸讀不到";
   Category=unknown?"待確認":Modified.ToString("yyyy-MM",CultureInfo.InvariantCulture);
   Target=Path.Combine("整理後",Category,Relative);
   Reason=unknown?"可能損壞或缺少解碼器，請先檢查。":"依修改月份分類，保留原目錄層級。";
   if(Duplicate>0)Reason+=" 同組內容相同，請核對後只保留一份。";
   if(HashFailed)Reason+=" 無法讀取完整內容，未完成重複比對。";
  }
 }

 internal sealed class ScreenshotPlan {
  internal const int Limit=2000;
  internal readonly List<ScreenshotItem> Items=new List<ScreenshotItem>();
  internal int DuplicateGroups,Skipped;
  internal bool Truncated;
  internal string Summary {
   get {
    return String.Format("共 {0} 張 · {1:N0} B · 重複 {2} 組 · 已勾選 {3}",Items.Count,Items.Sum(i=>i.Bytes),
     DuplicateGroups,Items.Count(i=>i.Selected))+
     (Truncated?"\n已截斷，僅列出並比對前 "+Items.Count+" 張。":"")+
     (Skipped>0?"\n略過 "+Skipped+" 個連結、離線或無法讀取的項目（可能包含子目錄）。":"");
   }
  }

  internal static ScreenshotPlan Scan(string folder,bool recursive,CancellationToken token,int limit=Limit){
   ChannelScope.DesktopRead();
   if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder)||limit<1||limit>Limit)
    throw new ArgumentException("請指定資料夾及有效上限。");
   var root=new DirectoryInfo(folder);
   if(root.Parent==null||root.FullName.StartsWith(@"\\")||new DriveInfo(root.Root.FullName).DriveType==DriveType.Network)
    throw new IOException("請選擇本機磁碟內的資料夾，不能選整個磁碟或網路位置。");
   for(var dir=root;dir!=null;dir=dir.Parent)
    if(Excluded(dir.Attributes))throw new IOException("請選擇可讀取的本機實體資料夾。");

   var plan=new ScreenshotPlan();
   string prefix=root.FullName.TrimEnd('\\')+"\\";
   var pending=new Stack<DirectoryInfo>();
   pending.Push(root);
   while(pending.Count>0&&!plan.Truncated){
    token.ThrowIfCancellationRequested();
    var current=pending.Pop();
    try{
     foreach(var entry in current.EnumerateFileSystemInfos()){
      token.ThrowIfCancellationRequested();
      var child=entry as DirectoryInfo;
      if(child!=null&&!recursive)continue;
      if(child==null&&FileHit.Kind(entry.Name)!="圖片")continue;
      try{
       if(Excluded(entry.Attributes)){plan.Skipped++;continue;}
       if(child!=null){pending.Push(child);continue;}
       if(plan.Items.Count==limit){plan.Truncated=true;break;}
       var file=(FileInfo)entry;
       plan.Items.Add(new ScreenshotItem{Relative=file.FullName.Substring(prefix.Length),Bytes=file.Length,
        Modified=file.LastWriteTime,Dimensions=ReadDimensions(file.FullName)});
      }catch(IOException){plan.Skipped++;}
       catch(UnauthorizedAccessException){plan.Skipped++;}
     }
    }catch(IOException){plan.Skipped++;}
     catch(UnauthorizedAccessException){plan.Skipped++;}
   }
   plan.Items.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Relative,b.Relative));
   plan.FindDuplicates(prefix,token);
   foreach(var item in plan.Items)item.Suggest();
   return plan;
  }

  static bool Excluded(FileAttributes attributes){
   return (attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0;
  }
  static string ReadDimensions(string path){
   try{
    using(var stream=File.OpenRead(path)){
     var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand).Frames[0];
     int width=frame.PixelWidth,height=frame.PixelHeight;
     // Probe the last pixel so a readable header alone is insufficient.
     frame.CopyPixels(new System.Windows.Int32Rect(width-1,height-1,1,1),new byte[32],32,0);
     return width+"×"+height;
    }
   }catch(Exception){return "尺寸讀不到";}
  }
  void FindDuplicates(string prefix,CancellationToken token){
   foreach(var size in Items.GroupBy(i=>i.Bytes).Where(g=>g.Count()>1)){
    var first=new Dictionary<string,ScreenshotItem>();
    foreach(var item in size){
     token.ThrowIfCancellationRequested();
     try{
      string digest;
      using(var stream=File.OpenRead(Path.Combine(prefix,item.Relative)))
      using(var sha=SHA256.Create())digest=Convert.ToBase64String(sha.ComputeHash(stream));
      ScreenshotItem match;
      if(first.TryGetValue(digest,out match)){
       if(match.Duplicate==0)match.Duplicate=++DuplicateGroups;
       item.Duplicate=match.Duplicate;
      }else first.Add(digest,item);
     }catch(IOException){item.HashFailed=true;}
      catch(UnauthorizedAccessException){item.HashFailed=true;}
    }
   }
  }
 }
}
