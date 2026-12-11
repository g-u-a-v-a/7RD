using System;using System.IO;using System.Linq;using System.Text.RegularExpressions;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;
namespace WhaleDesk {
 public class OperationHelp {
  public string Kind{get;set;}public string Query{get;set;}public string Scope{get;set;}public string Stage{get;set;}public string TargetPath{get;set;}public string AppId{get;set;}
  public static OperationHelp Pending(IList<Message> history){if(history==null||history.Count<2)return null;var last=history[history.Count-1];var before=history[history.Count-2];return last.Role=="user"&&before.Role=="assistant"&&before.Source=="tool"?before.Help:null;}
 }
 public class FileLocation {
  public string Name{get;set;}public string Path{get;set;}public string Source{get;set;}public DateTime Updated{get;set;}
  public override string ToString(){return Name+" → "+Path;}
 }
 public static class FileLocationStore {
  public static string FilePath{get{return System.IO.Path.Combine(Storage.Root,"file-locations.json");}}
  public static List<FileLocation> Read(){if(!File.Exists(FilePath))return new List<FileLocation>();var rows=SecureFiles.Load<List<FileLocation>>(FilePath,256*1024);if(rows==null||rows.Count>100||rows.Any(x=>x==null||String.IsNullOrWhiteSpace(x.Name)||x.Name.Length>150||String.IsNullOrWhiteSpace(x.Path)||!Regex.IsMatch(x.Path,@"^[A-Za-z]:\\")||x.Path.Substring(2).Contains(":"))||rows.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Count)throw new IOException("已記住的檔案位置無法驗證；原檔保留。");return rows;}
  public static void Remember(string name,string path,string source){SafetyPolicy.Demand("write",ActionOrigin.UserInterface);lock(SecureFiles.Gate){var rows=Read();var existing=rows.FirstOrDefault(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));if(existing!=null&&!String.Equals(existing.Path,path,StringComparison.OrdinalIgnoreCase))throw new IOException("這個名稱已記住另一個位置，請到工具 → 檔案位置移除舊對應後再確認。");if(existing==null){if(rows.Count>=100)throw new IOException("檔案位置已達 100 筆。");existing=new FileLocation();rows.Add(existing);}existing.Name=name;existing.Path=path;existing.Source=source;existing.Updated=DateTime.UtcNow;SecureFiles.Save(FilePath,rows);}}
  public static void Forget(string name){SafetyPolicy.Demand("write",ActionOrigin.UserInterface);lock(SecureFiles.Gate){var rows=Read();rows.RemoveAll(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));SecureFiles.Save(FilePath,rows);}}
 }
 public partial class LocalTools {
  public static FileHit FileHitFor(string path){var info=new FileInfo(path);return new FileHit{Path=info.FullName,Name=info.Name,Bytes=info.Length,Modified=info.LastWriteTime};}
  static void HelpPath(string path){if(!Regex.IsMatch(path??"",@"^[A-Za-z]:\\")||path.Substring(2).Contains(":")||path.IndexOfAny(new[]{'\r','\n','"','<','>','|'})>=0)throw new IOException("請提供單一完整的本機路徑，不含命令參數。");SecureFiles.NoLinks(path);}
  static OperationHelp CopyHelp(OperationHelp h){if(h==null||!(h.Kind=="app"||h.Kind=="file")||String.IsNullOrWhiteSpace(h.Query)||h.Query.Length>150)throw new IOException("這次求助已失效，請重新提出要求。");return new OperationHelp{Kind=h.Kind,Query=h.Query,Scope=h.Scope};}
  public async Task<ToolOutcome> ResolveHelp(OperationHelp pending,Message user,CancellationToken token){
   if(user==null||user.Role!="user")throw new IOException("需要你本人補充位置。");token.ThrowIfCancellationRequested();if(!settings.LocalToolsEnabled)throw new IOException("本機工具已關閉。");var next=CopyHelp(pending);string text=(user.Text??"").Trim();
   if(Regex.IsMatch(text,@"^(?:取消|算了|不用了|先不要|停止)[。！!\s]*$"))return Result("已取消這次尋找；沒有新增對應或開啟程式。",true);
   if(pending.Stage=="confirm"&&Regex.IsMatch(text,@"^(?:確認|確認並記住|確認並記住及開啟|就是這個|對|是的|對，就是這個)[。！!\s]*$"))return await ConfirmHelp(pending,user.Id,token);
   text=Regex.Replace(text,@"^(?:程式|檔案|它)?(?:的)?(?:路徑是|位置是|正確名稱是|名字是|叫做|在|是)\s*[:：]?\s*","").Trim().Trim('"','「','」');
   string folder=text=="桌面"?Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory):text=="下載"||text=="下載資料夾"?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"):text=="文件"||text=="文件資料夾"?Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):text;
   if(Regex.IsMatch(folder,@"^[A-Za-z]:\\")){
    HelpPath(folder);if(Directory.Exists(folder))return await HelpFolder(next,folder,token);
    if(!File.Exists(folder))return new ToolOutcome{Help=next,Text="這個位置目前找不到檔案："+folder+"\n路徑有變動嗎？請重新選擇或提供完整路徑。"};
    if(next.Kind=="app"){
     await RefreshApps();string path=Path.GetFullPath(folder);if(Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase)){var shortcut=ReadHelpShortcut(path);if(shortcut==null)throw new IOException("此捷徑不是目前已知的可啟動程式，請改選 .exe 本體。");return HelpApp(next,shortcut);}
     if(!AllowedApp(path))throw new IOException("這不是允許的桌面程式 .exe，未新增或執行。");return HelpApp(next,new AppEntry{Id=CatalogId(path,""),Name=Path.GetFileNameWithoutExtension(path),Path=path,Arguments=""});
    }
    if(!OpenExtensions.Contains(Path.GetExtension(folder).ToLowerInvariant()))throw new IOException("此流程只確認文件、圖片等可開啟檔案；程式請使用「開啟程式名稱」。");
    next.Stage="confirm";next.TargetPath=Path.GetFullPath(folder);return new ToolOutcome{Success=true,Help=next,Text="找到你指定的檔案：\n"+next.TargetPath+"\n要把「"+next.Query+"」記成這個檔案嗎？回覆「確認」或按下方按鈕。只記住此檔案，不擴大整個資料夾的搜尋範圍。"};
   }
   if(next.Kind=="app"){await RefreshApps();var found=FindApps(text);if(found.Count==1)return HelpApp(next,found[0]);return new ToolOutcome{Help=next,Apps=found.Take(20).ToList(),Text=found.Count>0?"有幾個可能的程式，請選一個讓我核對路徑。":"還沒找到這個名稱。可以貼 .exe 的完整路徑，或按「選擇程式」讓我核對嗎？"};}
   var files=await Search(text,String.IsNullOrEmpty(next.Scope)?"all":next.Scope,token);files.Help=next;files.Text=files.Files.Count>0?"找到以下檔案，請選擇正確的位置讓我確認。":"仍未找到。請貼完整檔案路徑，或按「選擇檔案」。";return files;
  }
  ToolOutcome HelpApp(OperationHelp next,AppEntry app){next.Stage="confirm";next.TargetPath=app.Path;next.AppId=app.Id;return new ToolOutcome{Success=true,Help=next,Apps=new List<AppEntry>{app},Text="你指的是「"+app.Name+"」嗎？\n"+app.Path+(String.IsNullOrEmpty(app.Arguments)?"":"\n啟動參數："+app.Arguments)+"\n確認後會啟動並核對視窗，再記住「"+next.Query+"」的對應。"};}
  AppEntry ReadHelpShortcut(string path){object shell=null,link=null;try{var type=Type.GetTypeFromProgID("WScript.Shell");shell=Activator.CreateInstance(type);link=type.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{path});string target=Convert.ToString(link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null)),args=Convert.ToString(link.GetType().InvokeMember("Arguments",System.Reflection.BindingFlags.GetProperty,null,link,null));lock(gate)return apps.FirstOrDefault(a=>a.Id==CatalogId(target,args));}finally{if(link!=null&&System.Runtime.InteropServices.Marshal.IsComObject(link))System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);if(shell!=null&&System.Runtime.InteropServices.Marshal.IsComObject(shell))System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);}}
  async Task<ToolOutcome> HelpFolder(OperationHelp next,string folder,CancellationToken token){
   if(new DirectoryInfo(folder).Parent==null)throw new IOException("請指定較明確的資料夾，不直接查整顆磁碟。");
   if(next.Kind=="app"){await RefreshApps();var found=new List<AppEntry>();foreach(var path in Directory.EnumerateFiles(folder).Take(300)){token.ThrowIfCancellationRequested();if(FileIndex.HasLink(path))continue;AppEntry item=null;if(AllowedApp(path))item=new AppEntry{Id=CatalogId(path,""),Name=Path.GetFileNameWithoutExtension(path),Path=path,Arguments=""};else if(Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))item=ReadHelpShortcut(path);if(item!=null&&!found.Any(a=>a.Id==item.Id))found.Add(item);if(found.Count>=20)break;}return new ToolOutcome{Help=next,Apps=found,Text=found.Count>0?"這個資料夾第一層有以下程式或已知捷徑。哪個才是「"+next.Query+"」？":"這個資料夾第一層沒找到可用程式；請直接選擇 .exe 或告訴我更確切的位置。"};}
   var files=await Task.Run(()=>SearchFolders(new[]{folder},next.Query,token),token);files.Help=next;files.Text=files.Files.Count>0?"在你指定的資料夾找到以下檔案，請選擇要記住的位置。":"這個資料夾裡仍沒有符合檔名的結果，請提供正確檔名或直接選擇檔案。";return files;
  }
  async Task<ToolOutcome> ConfirmHelp(OperationHelp pending,string source,CancellationToken token){
   token.ThrowIfCancellationRequested();SafetyPolicy.Demand("write",ActionOrigin.UserInterface);if(pending.Kind=="app"){
    if(!AppAliasStore.ValidName(pending.Query))throw new IOException("這個稱呼不適合當程式別名，請用簡短名稱重新提出要求。");await RefreshApps();AppEntry app;lock(gate)app=apps.FirstOrDefault(a=>a.Id==pending.AppId&&String.Equals(a.Path,pending.TargetPath,StringComparison.OrdinalIgnoreCase));
    if(app==null){HelpPath(pending.TargetPath);if(pending.AppId!=CatalogId(pending.TargetPath,"")||!AllowedApp(pending.TargetPath))throw new IOException("目標已變更或不存在，請重新指定。");AddApp(pending.TargetPath);await RefreshApps();lock(gate)app=apps.FirstOrDefault(a=>a.Id==pending.AppId);}
    if(app==null)throw new IOException("沒有找到要確認的程式。");var valid=RememberAppAlias(app.Id,pending.Query,source,false);if(!valid.Success)return valid;token.ThrowIfCancellationRequested();var launched=await LaunchSelected(app.Id,ActionOrigin.UserInterface,pending.Query,token);if(launched.Success){launched.PendingAlias=pending.Query;launched.PendingAliasSource=source;launched.Text+="\n確認程式視窗後，才會保存這次的別名對應。";}return launched;
   }
   HelpPath(pending.TargetPath);if(!File.Exists(pending.TargetPath)||!OpenExtensions.Contains(Path.GetExtension(pending.TargetPath).ToLowerInvariant()))throw new IOException("檔案已不存在或類型不適用，請重新指定。");if(pending.Query.IndexOfAny(new[]{'*','?'})>=0)throw new IOException("萬用搜尋不能記成單一檔案，請用具體名稱重新搜尋。");FileLocationStore.Remember(pending.Query,pending.TargetPath,source);return new ToolOutcome{Success=true,Text="已記住「"+pending.Query+"」的位置，重開 Sunday 後仍可搜尋。\n"+pending.TargetPath+"\n可核對預覽後按開啟。",Files=new List<FileHit>{FileHitFor(pending.TargetPath)}};
  }
 }
}
