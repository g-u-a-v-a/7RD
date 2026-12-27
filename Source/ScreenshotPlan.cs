using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media.Imaging;

namespace WhaleDesk {
 internal sealed class ScreenshotItem:INotifyPropertyChanged {
  public event PropertyChangedEventHandler PropertyChanged;
  internal string Relative,Dimensions,Category,Target,Reason,Digest,FileId;
  internal long Bytes;
  internal DateTime Modified;
  internal int Duplicate;
  internal bool HashFailed;
  public bool Selected {get;set;}
  public string Name {get{return Path.GetFileName(Relative);}}
  public string Detail {
   get {
    string mark=Duplicate>0?"重複組 "+Duplicate+" · ":HashFailed?"比對失敗 · ":"";
    string status=MoveStatus+(manual&&Category!="待確認"?"【手動】":Failure!=null?"【未分類】":Category=="待確認"?"【待確認】":
     ScreenshotClassifier.IsCategory(Category)?"":"【待分類】");
    return status+mark+Name+" · "+Dimensions+" · "+Bytes.ToString("N0")+" B · "+Modified.ToString("yyyy-MM-dd HH:mm:ss")+
     "\n來源　"+Relative+"\n建議　"+Category+" → "+Target+"\n理由　"+Reason;
   }
  }
  internal string Failure,MoveStatus;
  string confidence,prediction;
  bool cached,manual;
  Action undoChoice;
  internal bool CanUndoChoice {get{return undoChoice!=null;}}
  internal static void ValidateChoice(string value){
   if(value!="未分類"&&!ScreenshotClassifier.IsCategory(value))throw new ArgumentException("無效的截圖類別。");
  }
  internal bool HasSuggestion {get{return manual||Failure!=null||prediction!=null;}}
  internal bool LowConfidence {get{return confidence=="低";}}
  public string Choice {
   get{return ScreenshotClassifier.IsCategory(Category)?Category:"未分類";}
   set{
    ValidateChoice(value);
    if(value==Choice)return;
    manual=true;
    Failure=null;
    UpdateTarget(value=="未分類"?null:value);
   }
  }
  internal void ApplyBatchChoice(string value){
   string prior=Choice,failure=Failure;
   bool wasManual=manual;
   Choice=value;
   undoChoice=delegate{
    manual=wasManual;
    Failure=failure;
    UpdateTarget(prior=="未分類"?null:prior);
   };
  }
  internal void FinishBatchChoice(bool restore){
   if(restore&&undoChoice!=null)undoChoice();
   undoChoice=null;
  }
  internal void KeepSuggestion(ScreenshotItem previous){
   if(Digest==null||Digest!=previous.Digest||Modified!=previous.Modified||FileId!=previous.FileId)return;
   if(!previous.HasSuggestion)return;
   manual=previous.manual;
   Failure=previous.Failure;
   prediction=previous.prediction;
   confidence=previous.confidence;
   cached=previous.cached;
   UpdateTarget(previous.Choice=="未分類"?null:previous.Choice);
  }
  internal void MarkMove(string status){
   MoveStatus=status;
   NotifyDetail();
  }
  void NotifyDetail(){
   var changed=PropertyChanged;
   if(changed!=null)changed(this,new PropertyChangedEventArgs("Detail"));
  }
  internal void Suggest(string category=null,string confidence=null,string failure=null,bool cached=false){
   if(category!=null&&!ScreenshotClassifier.IsCategory(category))throw new ArgumentException("無效的截圖類別。");
   manual=false;
   prediction=category;
   Failure=failure;
   this.confidence=confidence;
   this.cached=cached;
   UpdateTarget(category);
  }
  void UpdateTarget(string category){
   // A later individual edit or a fresh prediction supersedes the batch for this row.
   undoChoice=null;
   bool unknown=Dimensions=="尺寸讀不到";
   string month=Modified.ToString("yyyy-MM",CultureInfo.InvariantCulture);
   Category=category??(unknown?"待確認":month);
   Target=category==null?Path.Combine("整理後",Category,Relative):Path.Combine("整理後",category,month,Relative);
   Reason=manual?"手動設定為「"+Choice+"」。":"";
   if(prediction!=null)Reason+="本機 4B "+(cached?"快取":"即時判定")+"「"+prediction+"」，模型信心："+confidence+"。";
   if(Failure!=null)Reason+="未分類（程式："+Failure+"）。";
   if(unknown)Reason+="可能損壞或缺少解碼器，請先檢查。";
   else if(category==null)Reason+="依修改月份分類，保留原目錄層級。";
   if(Duplicate>0)Reason+=" 同組內容相同，請核對後只保留一份。";
   if(HashFailed)Reason+=" 無法讀取完整內容，未完成重複比對。";
   var changed=PropertyChanged;
   if(changed!=null)changed(this,new PropertyChangedEventArgs("Choice"));
   NotifyDetail();
  }
 }

 internal sealed class ScreenshotPlan {
  internal string Root {get;private set;}
  internal const int Limit=2000;
  internal readonly List<ScreenshotItem> Items=new List<ScreenshotItem>();
  internal int DuplicateGroups,Skipped;
  internal bool Truncated;
  internal IEnumerable<ScreenshotItem> VisibleItems(bool lowOnly){
   return lowOnly?Items.Where(i=>i.LowConfidence):Items;
  }
  internal IEnumerable<ScreenshotItem> CheckedItems(bool lowOnly){
   return VisibleItems(lowOnly).Where(i=>i.Selected);
  }
  internal bool CanUndoBatch {get{return Items.Any(i=>i.CanUndoChoice);}}
  internal void ApplyBatch(string choice,bool lowOnly){
   ScreenshotItem.ValidateChoice(choice);
   var changed=CheckedItems(lowOnly).Where(i=>i.Choice!=choice).ToArray();
   if(changed.Length==0)return;
   foreach(var item in Items)item.FinishBatchChoice(false);
   foreach(var item in changed)item.ApplyBatchChoice(choice);
  }
  internal void UndoBatch(){
   foreach(var item in Items)item.FinishBatchChoice(true);
  }
  internal string Summary {get{return SummaryFor(false);}}
  internal string SummaryFor(bool lowOnly){
   var choices=ScreenshotClassifier.Choices();
   var counts=choices.ToDictionary(c=>c,c=>0);
   int low=0,selected=0;
   long bytes=0;
   foreach(var item in VisibleItems(lowOnly)){
    counts[item.Choice]++;
    if(item.LowConfidence)low++;
    if(item.Selected){selected++;bytes+=item.Bytes;}
   }
   return String.Format("全體盤點共 {0} 張 · {1:N0} B · 重複 {2} 組",Items.Count,Items.Sum(i=>i.Bytes),DuplicateGroups)+
    (Truncated?"\n已截斷，僅列出並比對前 "+Items.Count+" 張。":"")+
    (Skipped>0?"\n略過 "+Skipped+" 個連結、離線或無法讀取的項目（可能包含子目錄）。":"")+
    (lowOnly?"\n可見項目（只看低信心）":"\n全部項目")+
    String.Format(" · 原判定低信心 {0} 張 · 已勾選 {1} 張 · 預估搬移 {2:N0} B",
     low,selected,bytes)+
    "\n"+String.Join(" · ",choices.Select(c=>c+" "+counts[c]));
  }

  internal static DirectoryInfo LocalRoot(string folder){
   if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder))throw new ArgumentException("請指定資料夾。");
   var root=new DirectoryInfo(folder);
   if(root.Parent==null||root.FullName.StartsWith(@"\\")||new DriveInfo(root.Root.FullName).DriveType==DriveType.Network)
    throw new IOException("請選擇本機磁碟內的資料夾，不能選整個磁碟或網路位置。");
   for(var dir=root;dir!=null;dir=dir.Parent)
    if(Excluded(dir.Attributes))throw new IOException("請選擇可讀取的本機實體資料夾。");

   return root;
  }
  internal static ScreenshotPlan Scan(string folder,bool recursive,CancellationToken token,int limit=Limit,ScreenshotAuto auto=null){
   ChannelScope.DesktopRead();
   if(limit<1||limit>Limit)throw new ArgumentException("請指定有效上限。");
   var root=LocalRoot(folder);
   var plan=new ScreenshotPlan{Root=root.FullName.TrimEnd('\\')};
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
       if(child!=null){
        if(current==root&&child.Name.Equals("整理後",StringComparison.OrdinalIgnoreCase))continue;
        pending.Push(child);continue;
       }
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
   foreach(var item in plan.Items)if(auto==null||!auto.Apply(item))item.Suggest();
   return plan;
  }

  static bool Excluded(FileAttributes attributes){
   return (attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0;
  }
  static string ReadDimensions(string path){
   try{
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
     var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand).Frames[0];
     int width=frame.PixelWidth,height=frame.PixelHeight;
     // Probe the last pixel so a readable header alone is insufficient.
     frame.CopyPixels(new System.Windows.Int32Rect(width-1,height-1,1,1),new byte[32],32,0);
     return width+"×"+height;
    }
   }catch(Exception){return "尺寸讀不到";}
  }
  void FindDuplicates(string prefix,CancellationToken token){
   foreach(var size in Items.GroupBy(i=>i.Bytes)){
    var first=new Dictionary<string,ScreenshotItem>();
    foreach(var item in size){
     token.ThrowIfCancellationRequested();
     try{
      using(var stream=new FileStream(Path.Combine(prefix,item.Relative),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
       item.FileId=SecureFiles.FileIdentity(stream);
       item.Digest=SecureFiles.HashStream(stream);
      }
      ScreenshotItem match;
      if(first.TryGetValue(item.Digest,out match)){
       if(match.Duplicate==0)match.Duplicate=++DuplicateGroups;
       item.Duplicate=match.Duplicate;
      }else first.Add(item.Digest,item);
     }catch(IOException){item.HashFailed=true;}
      catch(UnauthorizedAccessException){item.HashFailed=true;}
    }
   }
  }
 }
}
