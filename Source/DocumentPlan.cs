using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace WhaleDesk {
 internal sealed class DocumentItem {
  internal string Relative,Category,Digest,FileId;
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

 internal sealed class DocumentDuplicateGroup {
  internal readonly DocumentItem[] Copies;
  internal readonly decimal Reclaimable;
  internal DocumentDuplicateGroup(IEnumerable<DocumentItem> items,int number){
   Copies=items.OrderBy(i=>i.Modified).ThenBy(i=>i.Relative,StringComparer.Ordinal).ToArray();
   foreach(var item in Copies)item.Duplicate=number;
   // Multiple paths to the same file share storage.
   Reclaimable=(decimal)Copies[0].Bytes*(Copies.Select(i=>i.FileId).Distinct().Count()-1);
  }
  internal IEnumerable<string> Rows(){
   var keep=Copies[0];
   yield return String.Format("重複組 {0} · {1} 份 · 預估可釋放 {2:N0} B\nSHA-256  {3}",
    keep.Duplicate,Copies.Length,Reclaimable,keep.Digest);
   foreach(var item in Copies)
    yield return (item==keep?"建議保留 · ":"")+item.Relative+"\n"+
     item.Bytes.ToString("N0")+" B · 修改 "+item.Modified.ToString("yyyy-MM-dd HH:mm:ss");
  }
 }

 internal sealed class DocumentPlan {
  internal const int Limit=2000;
  static readonly Dictionary<string,string> Types=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
   {".pdf","PDF"},{".doc","文件"},{".docx","文件"},{".xls","試算表"},{".xlsx","試算表"},
   {".ppt","簡報"},{".pptx","簡報"},{".txt","文字"},{".md","文字"},{".csv","試算表"},{".zip","壓縮檔"}
  };
  internal string Root;
  internal static bool ValidTarget(string relative,string target){
   string category;
   return relative.IndexOf('/')<0&&!relative.StartsWith(@"整理後\",StringComparison.OrdinalIgnoreCase)&&
    Types.TryGetValue(Path.GetExtension(relative),out category)&&target==Path.Combine("整理後",category,relative);
  }
  internal static string Extensions {get{return String.Join("、",Types.Keys);}}
  internal readonly List<DocumentItem> Items=new List<DocumentItem>();
  internal readonly List<DocumentDuplicateGroup> Groups=new List<DocumentDuplicateGroup>();
  internal int DuplicateGroups {get{return Groups.Count;}}
  internal int Skipped;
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
   var plan=new DocumentPlan{Root=root.FullName.TrimEnd('\\')};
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
        if(recursive&&!(current==root&&child.Name=="整理後"))pending.Push(child);
        continue;
       }
       string category;
       if(!Types.TryGetValue(entry.Extension,out category))continue;
       string relative=entry.FullName.Substring(prefix.Length);
       using(var stream=File.OpenRead(SecureFiles.Inside(plan.Root,relative))){
        if(plan.Items.Count==Limit){plan.Truncated=true;break;}
        plan.Items.Add(new DocumentItem{Relative=relative,Bytes=stream.Length,
         Modified=File.GetLastWriteTime(entry.FullName),Category=category,
         FileId=SecureFiles.FileIdentity(stream),Digest=SecureFiles.HashStream(stream)});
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
   foreach(var group in plan.Items.GroupBy(i=>i.Digest).Where(g=>g.Count()>1))
    plan.Groups.Add(new DocumentDuplicateGroup(group,plan.Groups.Count+1));
   return plan;
  }
 }
}
