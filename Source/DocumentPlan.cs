using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WhaleDesk {
 internal sealed class DocumentItem {
  internal string Relative,Category;
  internal long Bytes;
  internal DateTime Modified;
  internal int Duplicate;
  public bool Selected {get;set;}
  public string Name {get{return Path.GetFileName(Relative);}}
  internal string Extension {get{return Path.GetExtension(Name);}}
  internal string Target {get{return Path.Combine("整理後",Category,Relative);}}
  internal string Reason {
   get{return "依副檔名 "+Extension+" 歸入「"+Category+"」。"+
    (Duplicate>0?"同組內容相同，建議核對後只保留一份。":"");}
  }
  public string Detail {
   get{return (Duplicate>0?"疑似重複組 "+Duplicate+" · ":"")+Name+" · "+Extension+" · "+
    Bytes.ToString("N0")+" B · 修改 "+Modified.ToString("yyyy-MM-dd HH:mm:ss")+
    "\n來源　"+Relative+"\n建議　"+Category+" → "+Target+"\n理由　"+Reason;}
  }
 }

 internal sealed class DocumentPlan {
  internal const int Limit=2000;
  static readonly Dictionary<string,string> Types=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
   {".pdf","PDF"},{".doc","文件"},{".docx","文件"},{".xls","試算表"},{".xlsx","試算表"},
   {".ppt","簡報"},{".pptx","簡報"},{".txt","文字"},{".md","文字"},{".csv","試算表"},{".zip","壓縮檔"}
  };
  internal static string Extensions {get{return String.Join("、",Types.Keys);}}
  internal readonly List<DocumentItem> Items=new List<DocumentItem>();
  internal int DuplicateGroups,Skipped;
  internal bool Truncated;
  internal string Summary {
   get{return String.Format("共 {0} 筆 · {1:N0} B · 重複 {2} 組 · 已勾選 {3} · 略過 {4} 項",
    Items.Count,Items.Sum(i=>(decimal)i.Bytes),DuplicateGroups,Items.Count(i=>i.Selected),Skipped)+
    (Truncated?"\n已截斷，僅列出並比對前 "+Items.Count+" 筆。":" · 未截斷");}
  }
  static bool Excluded(FileAttributes attributes){
   return (attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0;
  }
  internal static DocumentPlan Scan(string folder,bool recursive,CancellationToken token){
   ChannelScope.DesktopRead();
   if(String.IsNullOrEmpty(folder)||folder.Length<3||folder[1]!=':'||(folder[2]!='\\'&&folder[2]!='/'))
    throw new IOException("請選擇本機磁碟內的資料夾，不接受網路位置或相對路徑。");
   var root=ScreenshotPlan.LocalRoot(folder);
   string prefix=root.FullName.TrimEnd('\\')+"\\";
   var plan=new DocumentPlan();
   var pending=new Stack<DirectoryInfo>();
   pending.Push(root);
   while(pending.Count>0&&!plan.Truncated){
    token.ThrowIfCancellationRequested();
    var current=pending.Pop();
    try{
     if(current!=root)ScreenshotPlan.LocalRoot(current.FullName);
     foreach(var entry in current.EnumerateFileSystemInfos()){
      token.ThrowIfCancellationRequested();
      try{
       if(Excluded(entry.Attributes)){plan.Skipped++;continue;}
       var child=entry as DirectoryInfo;
       if(child!=null){
        if(recursive)pending.Push(child);
        continue;
       }
       string category;
       if(!Types.TryGetValue(entry.Extension,out category))continue;
       // Check read access without reading content for unique sizes.
       using(var stream=File.OpenRead(entry.FullName)){
        if(plan.Items.Count==Limit){plan.Truncated=true;break;}
        plan.Items.Add(new DocumentItem{Relative=entry.FullName.Substring(prefix.Length),
         Bytes=stream.Length,Modified=entry.LastWriteTime,Category=category});
       }
      }catch(IOException){plan.Skipped++;}
       catch(UnauthorizedAccessException){plan.Skipped++;}
       catch(System.Security.SecurityException){plan.Skipped++;}
     }
    }catch(IOException){plan.Skipped++;}
     catch(UnauthorizedAccessException){plan.Skipped++;}
     catch(System.Security.SecurityException){plan.Skipped++;}
   }
   plan.Items.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Relative,b.Relative));
   plan.FindDuplicates(prefix,token);
   return plan;
  }
  void FindDuplicates(string prefix,CancellationToken token){
   var unreadable=new HashSet<DocumentItem>();
   foreach(var size in Items.GroupBy(i=>i.Bytes).Where(g=>g.Count()>1)){
    var first=new Dictionary<string,DocumentItem>();
    foreach(var item in size){
     token.ThrowIfCancellationRequested();
     try{
      string path=Path.Combine(prefix,item.Relative);
      ScreenshotPlan.LocalRoot(Path.GetDirectoryName(path));
      if(Excluded(File.GetAttributes(path))){unreadable.Add(item);continue;}
      string digest;
      using(var stream=File.OpenRead(path)){
       if(stream.Length!=item.Bytes||File.GetLastWriteTime(path)!=item.Modified){unreadable.Add(item);continue;}
       digest=SecureFiles.HashStream(stream);
      }
      DocumentItem match;
      if(first.TryGetValue(digest,out match)){
       if(match.Duplicate==0)match.Duplicate=++DuplicateGroups;
       item.Duplicate=match.Duplicate;
      }else first.Add(digest,item);
     }catch(IOException){unreadable.Add(item);}
      catch(UnauthorizedAccessException){unreadable.Add(item);}
      catch(System.Security.SecurityException){unreadable.Add(item);}
    }
   }
   Skipped+=Items.RemoveAll(unreadable.Contains);
  }
 }
}
