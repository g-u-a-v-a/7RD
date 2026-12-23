using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 public class AppEntry {
  public string Id {get;set;} public string Name {get;set;} public string Path {get;set;} public string Arguments {get;set;}
  public List<string> CatalogNames {get;set;}
  public string Aliases {get;set;} public override string ToString(){return Name;}
 }
 public class AppAlias {
  public string Alias{get;set;}public string AppId{get;set;}public string Name{get;set;}public string Path{get;set;}public string Arguments{get;set;}public string SourceMessageId{get;set;}public DateTime Updated{get;set;}
  public override string ToString(){return Alias+" → "+Name+"\n"+Path;}
 }
 public static class AppAliasStore {
  public static string FilePath{get{return System.IO.Path.Combine(Storage.Root,"app-aliases.json");}}
  public static bool ValidName(string name){return !String.IsNullOrWhiteSpace(name)&&name==name.Trim()&&Regex.IsMatch(name,@"^[\p{L}\p{N} _.\-（）()·]{1,80}$");}
  public static List<AppAlias> Read(){ChannelScope.DesktopRead();lock(SecureFiles.Gate){if(!File.Exists(FilePath))return new List<AppAlias>();var rows=SecureFiles.Load<List<AppAlias>>(FilePath,512*1024);if(rows==null||rows.Count>100||rows.Any(x=>x==null||!ValidName(x.Alias)||String.IsNullOrWhiteSpace(x.Path)||x.Arguments==null||x.Arguments.Length>4096||x.AppId!=LocalTools.CatalogId(x.Path,x.Arguments))||rows.Select(x=>x.Alias).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Count)throw new IOException("程式別名資料無法驗證，原檔保留，請先修復資料。");return rows;}}
  internal static void Save(List<AppAlias> rows){ChannelScope.DesktopWrite();SecureFiles.Save(FilePath,rows);Read();}
  public static string Context(string query){if(String.IsNullOrWhiteSpace(query))return "";try{return SecureFiles.Clip(String.Join("\n",Read().Where(x=>query.IndexOf(x.Alias,StringComparison.OrdinalIgnoreCase)>=0||(!String.IsNullOrWhiteSpace(x.Name)&&query.IndexOf(x.Name,StringComparison.OrdinalIgnoreCase)>=0)||query.IndexOf(Path.GetFileNameWithoutExtension(x.Path),StringComparison.OrdinalIgnoreCase)>=0).Take(3).Select(x=>x.Alias+" → "+x.Name)),400);}catch{return "";}}
 }
 public static class AppAliasStatement {
  public static bool Parse(string text,out string target,out string alias){target=alias=null;string t=(text??"").Trim();if(t.Length>220||Regex.IsMatch(t,@"不是|不要|不用|不必|不需|別記|假設|如果|例如|範例|舉例|翻譯|引用|他說|她說|嗎|是否|怎麼|如何|[?？\r\n;；<>「」『』""`]")||MemoryPolicy.Sensitive(t))return false;
   var m=Regex.Match(t,@"^(?:請記住[，,：:\s]*)?(.{1,80}?)\s*(?:就是|叫做|＝|=)\s*(.{1,80}?)(?:[，,。\s]+(?:請)?記住)?[。！!]?$");if(!m.Success)return false;target=m.Groups[1].Value.Trim();alias=m.Groups[2].Value.Trim();return AppAliasStore.ValidName(target)&&AppAliasStore.ValidName(alias);
  }
 }
 public class FileHit {
  public string Path {get;set;} public string Name {get;set;} public long Bytes {get;set;} public DateTime Modified {get;set;}
  public DateTime FirstSeen {get;set;} public bool IsNew {get;set;}
  public string Category {get{return Kind(Path);}} public string DisplayName {get{return (IsNew?"● 新檔 · ":"")+"["+Category+"] "+Name;}}
  public static string Kind(string path){string ext=System.IO.Path.GetExtension(path??"").ToLowerInvariant();if(new[]{".png",".jpg",".jpeg",".webp",".gif",".bmp",".tif",".tiff"}.Contains(ext))return "圖片";if(new[]{".mp4",".mkv",".mov",".avi",".webm"}.Contains(ext))return "影片";if(new[]{".mp3",".wav",".flac",".ogg",".m4a"}.Contains(ext))return "音訊";if(new[]{".txt",".pdf",".md",".docx",".xlsx",".pptx",".csv"}.Contains(ext))return "文件";if(new[]{".zip",".7z",".rar"}.Contains(ext))return "壓縮檔";return "其他";}
  public override string ToString(){return DisplayName+"\n"+Path;}
 }
 public class LaunchEvidence {public string AwayGameId{get;set;}public string AwayRunId{get;set;}public string RequestId{get;set;}public string RequestedName{get;set;}public DateTime RequestedUtc{get;set;}public bool IsLauncher{get;set;}public bool GameRequested{get;set;}public string GamePath{get;set;}public int GameProcessId{get;set;}public DateTime GameStartedUtc{get;set;}public string PendingAlias{get;set;}public string PendingAliasSource{get;set;}
  public string State{get;set;}public string TargetPath{get;set;}public int ProcessId{get;set;}public DateTime ProcessStartedUtc{get;set;}public DateTime ObservedUtc{get;set;}public string Detail{get;set;}
 }
 public class ToolOutcome {public string AutonomousTaskId{get;set;}public string AutonomousState{get;set;}public string PendingAlias{get;set;}public string PendingAliasSource{get;set;}
  public LaunchEvidence LaunchEvidence{get;set;}
  public OperationHelp Help{get;set;}
  public string LaunchedAppId{get;set;}public int LaunchProcessId{get;set;}
  public List<KnowledgeHit> Knowledge{get;set;}public string KnowledgeQuestion{get;set;}public string TaskId{get;set;}
  public string Text {get;set;} public List<FileHit> Files {get;set;} public List<AppEntry> Apps {get;set;}
  public bool Success {get;set;} public ToolOutcome(){Files=new List<FileHit>();Apps=new List<AppEntry>();}
 }
 public class ToolCall {public string Id="";public string Name="";public string Arguments="";}
 public class ModelReply {public string Finish="";public List<ToolCall> Calls=new List<ToolCall>();}
 public class MissingActionCallException:IOException {public MissingActionCallException():base("模型沒有產生有效的工具呼叫，這一步沒有執行；文字回覆不能當作啟動或儲存成功。"){} }
 // Both entry points call this read-only tool directly. No model clock, history or location lookup.
 internal static class LocalTimeTool {
  internal const string Name="get_local_time";
  static readonly Regex Request=new Regex(
   @"\A(?:[!！]?(?:時間|日期|幾點了?|time|date)|(?:what(?:'s| is) (?:the )?(?:current |local )?(?:time|date)|what time is it)(?: now)?|"+
   @"(?:sunday[,，]?|星期日[,，])?(?:你好[,，]?)?(?:請問|請|麻煩你?|你知道)?(?:可以|能不能|能)?(?:幫我|給我|告訴我|跟我說|報告|報一下|報|查詢|查一下|查|看一下|顯示|知道)?(?:查詢|查一下|查|看一下)?"+
   @"(?:現在|目前|當前|今天|今日|此刻)?(?:是|的)?(?:本機|本地|電腦|系統|這台電腦)?(?:的)?(?:現在|目前|今天)?(?:是)?"+
   @"(?:幾點(?:幾分(?:幾秒)?)?了?|幾月幾[日號](?:星期幾)?|幾[日號]|星期幾|禮拜幾|週幾|(?:日期(?:和|與|及|、)?時間|時間(?:和|與|及|、)?日期|日期|時間)(?:是?(?:多少|什麼|幾點(?:幾分(?:幾秒)?)?|幾月幾號|幾號))?)(?:呢|嗎|吧)?)\z",
   RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  internal static bool Matches(string text){
   if(String.IsNullOrWhiteSpace(text)||text.Length>96)return false;
   var q=text.Trim().TrimEnd('？','?','！','!','。','.').TrimEnd();
   if(!Regex.IsMatch(q,@"[a-zA-Z]")||q.StartsWith("Sunday",StringComparison.OrdinalIgnoreCase))
    q=Regex.Replace(q,@"[ \t　]+","");
   return Request.IsMatch(q);
  }
  internal static string Read(){return Format(DateTimeOffset.Now);}
  internal static string Format(DateTimeOffset now){
   return "本機時間："+now.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)+
    "（星期"+"日一二三四五六"[(int)now.DayOfWeek]+"）"+now.ToString("HH:mm:ss 'UTC'zzz",System.Globalization.CultureInfo.InvariantCulture);
  }
 }
 public static class ActionEvidence {
  public static bool NeedsTool(Conversation conversation){var user=conversation.Messages.LastOrDefault();if(user==null||user.Role!="user")return false;string text=user.Text??"",target,alias;
   return (!String.IsNullOrEmpty(LaunchFlow.Context(conversation))&&Regex.IsMatch(text,@"^(?:再檢查啟動|查看啟動|已確認系統|我已確認|我已經確認|開好了嗎|我已按.*開始)"))||(!String.IsNullOrEmpty(conversation.PendingTaskId)&&Regex.IsMatch(text,@"^(執行計畫|確認執行|開始執行|繼續任務|停止任務|任務進度|重新規劃)"))||QuickCommand.Parse(text)!=null||AppAliasStatement.Parse(text,out target,out alias)||Regex.IsMatch(text,@"^(?:開啟檔案|顯示檔案位置)\s+[A-Za-z]:[\\/]")||(OperationHelp.Pending(conversation.Messages)!=null&&Regex.IsMatch(text.Trim(),@"^(?:確認|確認並記住|確認並記住及開啟|就是這個|對|是的|取消|算了|不用了|在桌面|[A-Za-z]:[\\/].*)[。！!\s]*$"));
  }
  public static bool ClaimsExecution(string text){return Regex.IsMatch(text??"",@"(?:已(?:經)?(?:送出|啟動|開啟|打開|記住|儲存)|正在啟動|還在等待啟動)");}
 }
 public static class ToolDefinitions {
  public static object[] ForRequest(string text,bool pending=false){string t=text??"";string[] names;string target,alias;if(AppAliasStatement.Parse(t,out target,out alias))return All().Where(d=>Storage.Json().Serialize(d).Contains("remember_app_alias")).ToArray();if(pending&&QuickCommand.Parse(t)==null)return All().Where(d=>Storage.Json().Serialize(d).Contains("\"name\":\"resolve_help\"")).ToArray();
   if(Regex.IsMatch(t,@"^(?:開啟檔案|顯示檔案位置|找檔案)"))names=new[]{"search_files","open_file","reveal_file"};
   else if(Regex.IsMatch(t,@"(?i)python|程式碼|工作區|寫程式|執行程式|計算|運算|csv|資料分析"))names=new[]{"run_python","write_workspace_file","read_workspace_file","list_knowledge"};
   else if(Regex.IsMatch(t,@"知識庫|文件內容|文件裡|文件中|文件說|根據文件"))names=new[]{"search_knowledge","list_knowledge"};
   else if(Regex.IsMatch(t,@"檔案|檔名|下載|圖片|照片|pdf|docx|新檔",RegexOptions.IgnoreCase))names=new[]{"search_files","recent_files","search_knowledge","open_file","reveal_file"};
   else if(Regex.IsMatch(t,@"開啟|打開|啟動|程式|遊戲"))names=new[]{"open_app","list_apps"};else names=new[]{"open_app","list_apps","search_files","recent_files","open_file","reveal_file"};
   return All().Where(tdef=>{var d=Storage.Json().Deserialize<Dictionary<string,object>>(Storage.Json().Serialize(tdef));return names.Contains((string)((Dictionary<string,object>)d["function"])["name"]);}).ToArray();
  }
  public static object[] All(){return new object[]{
   Tool("resolve_help","Continue the immediately preceding structured help request using the current user reply (location, correct name, confirmation or cancellation). No guessed paths; no arguments.",new Dictionary<string,object>(),new string[0]),
   Tool("remember_app_alias","Remember an explicit user statement such as X 就是 Y. Uses the exact current user message; cannot invent a mapping. No arguments.",new Dictionary<string,object>(),new string[0]),
   Tool("reveal_file","Show a verified local file in Windows File Explorer. The complete path must come from the user or actual search results.",new Dictionary<string,object>{{"path",new{type="string"}}},new[]{"path"}),
   Tool("open_file","Open a user-requested document or image at a complete local path from the user or verified search results. Search first if the path is unknown. Cannot execute scripts or programs.",new Dictionary<string,object>{{"path",new{type="string"}}},new[]{"path"}),
   Tool("search_files","Search local filenames, not contents. query is a filename fragment or glob such as *.pdf. scope is all, desktop, documents, downloads or pictures.",new Dictionary<string,object>{{"query",new{type="string"}},{"scope",new{type="string",@enum=new[]{"all","desktop","documents","downloads","pictures"}}}},new[]{"query"}),
   Tool("open_app","Launch an installed app by its name, such as 記事本 or Chrome. Ambiguous names return choices. No commands or paths.",new Dictionary<string,object>{{"name",new{type="string"}}},new[]{"name"}),
   Tool("list_apps","List installed launchable apps and games; optional query filters names.",new Dictionary<string,object>{{"query",new{type="string"}}},new string[0]),
   Tool("recent_files","Show newly discovered local files, most recent first. Optional category: all, 圖片, 文件, 影片, 音訊.",new Dictionary<string,object>{{"category",new{type="string"}}},new string[0]),
   Tool("search_knowledge","Search content of documents the user explicitly imported. Return excerpts and citations for a grounded answer. Maximum query 500 characters.",new Dictionary<string,object>{{"query",new{type="string"}}},new[]{"query"}),
   Tool("list_knowledge","List imported document names and IDs; IDs may be selected as sandbox input copies.",new Dictionary<string,object>(),new string[0]),
   Tool("run_python","Propose Python standard-library code for user review, then execute in an offline AppContainer. No subprocesses. Write outputs to out/. Optional input_ids are imported knowledge document IDs; copies appear at input/ID.extension. Cannot grant itself permission.",new Dictionary<string,object>{{"purpose",new{type="string"}},{"code",new{type="string"}},{"input_ids",new{type="array",items=new{type="string"}}}},new[]{"purpose","code"}),
   Tool("write_workspace_file","Propose creating or replacing a text/source file within Sunday Workspace/Projects. Requires user review; existing file version is saved. Relative path only.",new Dictionary<string,object>{{"path",new{type="string"}},{"content",new{type="string"}}},new[]{"path","content"}),
   Tool("read_workspace_file","Read a text/source file inside Sunday Workspace/Projects by relative path.",new Dictionary<string,object>{{"path",new{type="string"}}},new[]{"path"})};}
  static object Tool(string name,string description,object properties,string[] required){return new{type="function",function=new{name=name,description=description,parameters=new{type="object",properties=properties,required=required,additionalProperties=false}}};}
 }
 public static class QuickCommand {
  public static ToolCall Parse(string text){
   string t=text.Trim().TrimEnd('。','！','!');Match m;
   m=Regex.Match(t,@"^(?:/知識庫\s+|問知識庫\s*[:：]?\s*|搜尋知識庫\s*[:：]?\s*)(.{1,500})$");if(m.Success)return Make("search_knowledge","query",m.Groups[1].Value.Trim());
   if(t=="知識庫文件"||t=="列出知識庫")return new ToolCall{Name="list_knowledge",Arguments="{}",Id="quick"};
   if(t=="列出程式"||t=="能開哪些程式"||t=="/程式")return Make("list_apps","query","");
   if(t=="新檔案"||t=="最近新增的檔案"||t=="/新檔")return Make("recent_files","category","all");
   m=Regex.Match(t,@"^(?:/開啟\s+|(?:請幫我|幫我|請|麻煩)?\s*(?:開啟|打開|啟動)\s*)(.{1,80})$",RegexOptions.IgnoreCase);
   if(m.Success&&!Regex.IsMatch(m.Groups[1].Value,@"[？?，,；;\r\n]|怎麼|如何|教學|方法|然後|並且|順便|不要"))return Make("open_app","name",m.Groups[1].Value.Trim());
   m=Regex.Match(t,@"^(?:/找檔\s+|(?:請幫我|幫我|請|麻煩)?\s*(?:找檔案|搜尋檔案|查找檔案|找檔)\s*[:：]?\s*)(.{1,100})$");
   if(m.Success)return Make("search_files","query",m.Groups[1].Value.Trim().Trim('「','」','"'));
   return null;
  }
  static ToolCall Make(string name,string key,string value){return new ToolCall{Name=name,Arguments=Storage.Json().Serialize(new Dictionary<string,string>{{key,value}}),Id="quick"};}
 }
 public partial class LocalTools:IDisposable {
  public Func<ActionReview,CancellationToken,Task<bool>> Reviewer;
  readonly Settings settings;List<AppEntry> apps=new List<AppEntry>();readonly object gate=new object();
  public FileIndex Index {get;private set;}
  public LocalTools(Settings s){settings=s;Index=new FileIndex(Folders);}
  public void Dispose(){Index.Dispose();}
  public static List<string> DefaultFolders(){return new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)}.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();}
  public string[] Folders(){lock(gate)return (settings.SearchFolders??DefaultFolders()).ToArray();}
  public void AddFolder(string folder){string p=Canonical(folder);if(!Directory.Exists(p))throw new IOException("找不到資料夾。");if(new DirectoryInfo(p).Parent==null)throw new IOException("請選擇資料夾，不要直接選整個磁碟。");lock(gate){if(settings.SearchFolders==null)settings.SearchFolders=DefaultFolders();if(!settings.SearchFolders.Contains(p,StringComparer.OrdinalIgnoreCase))settings.SearchFolders.Add(p);Storage.SaveSettings(settings);}Index.Refresh();}
  public void RemoveFolder(string folder){lock(gate){if(settings.SearchFolders!=null)settings.SearchFolders.RemoveAll(p=>String.Equals(p,folder,StringComparison.OrdinalIgnoreCase));Storage.SaveSettings(settings);}Index.Refresh();}
  public void AddApp(string path){if(!AllowedApp(path))throw new IOException("請選擇一般桌面程式的 .exe 檔。");lock(gate){if(settings.ExtraApps==null)settings.ExtraApps=new List<string>();if(!settings.ExtraApps.Contains(path,StringComparer.OrdinalIgnoreCase))settings.ExtraApps.Add(path);Storage.SaveSettings(settings);}}
  static string Canonical(string p){if(String.IsNullOrWhiteSpace(p)||p.StartsWith(@"\\")||!Path.IsPathRooted(p))throw new IOException("請使用本機資料夾。");string full=Path.GetFullPath(p);return full.Length==Path.GetPathRoot(full).Length?full:full.TrimEnd(Path.DirectorySeparatorChar);}
  static readonly string[] DeniedApps={"cmd","powershell","pwsh","wscript","cscript","mshta","rundll32","regsvr32","reg","msiexec","installutil","schtasks","shutdown","format","diskpart","bcdedit","wsl","bash","python","pythonw","node","wt","windowsterminal"};
  public static bool AllowedApp(string p){if(String.IsNullOrEmpty(p)||!Path.IsPathRooted(p)||p.StartsWith(@"\\")||!File.Exists(p)||!String.Equals(Path.GetExtension(p),".exe",StringComparison.OrdinalIgnoreCase))return false;string n=Path.GetFileNameWithoutExtension(p).ToLowerInvariant();return !DeniedApps.Contains(n)&&!n.Contains("unins")&&!n.Contains("uninstall")&&!n.Contains("setup")&&!n.Contains("installer");}
  public static string CatalogId(string path,string arguments){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant()+"\n"+arguments))).Replace("-","").Substring(0,20);}
  static string Id(string path,string arguments){return CatalogId(path,arguments);}
  static IEnumerable<string> NativeNames(AppEntry app){var game=AwayGames.Match(app.Path,app.Arguments);return new[]{app.Name}.Concat((app.Aliases??"").Split(' ')).Concat(app.CatalogNames??new List<string>()).Concat(game==null?new string[0]:AwayGames.Names(game.Id)).Where(x=>!String.IsNullOrWhiteSpace(x));}
  static bool Bound(AppAlias alias,AppEntry app){return alias.AppId==app.Id&&String.Equals(alias.Path,app.Path,StringComparison.OrdinalIgnoreCase)&&alias.Arguments==app.Arguments;}
  public static bool GameUri(string target){return target!=null&&(Regex.IsMatch(target,@"^steam://rungameid/\d+$",RegexOptions.IgnoreCase)||Regex.IsMatch(target,@"^com\.epicgames\.launcher://apps/[A-Za-z0-9_%:.-]+\?action=launch&silent=true$",RegexOptions.IgnoreCase));}
  public Task RefreshApps(){return Task.Run(()=>{
   var found=new List<AppEntry>();Action<string,string,string,string> add=(name,path,args,aliases)=>{try{if(!AllowedApp(path))return;args=args??"";var id=Id(path,args);var existing=found.FirstOrDefault(a=>a.Id==id);var names=new[]{name,Path.GetFileNameWithoutExtension(path)};if(existing!=null){existing.CatalogNames=existing.CatalogNames.Concat(names).Distinct(StringComparer.OrdinalIgnoreCase).ToList();return;}found.Add(new AppEntry{Id=id,Name=name,Path=path,Arguments=args,Aliases=aliases??"",CatalogNames=names.Distinct(StringComparer.OrdinalIgnoreCase).ToList()});}catch{}};
   string win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
   add("記事本",Path.Combine(win,"System32","notepad.exe"),"","notepad 記事本 筆記本");add("小算盤",Path.Combine(win,"System32","calc.exe"),"","計算機 計算器 calculator calc");add("檔案總管",Path.Combine(win,"explorer.exe"),"","explorer 檔案管理員");
   object shell=null;try{var type=Type.GetTypeFromProgID("WScript.Shell");if(type!=null)shell=Activator.CreateInstance(type);
    if(shell!=null)foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)}.Distinct(StringComparer.OrdinalIgnoreCase))foreach(string file in WalkLinks(root)){
     object shortcut=null;try{shortcut=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});string path=Convert.ToString(shortcut.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,shortcut,null));string args=Convert.ToString(shortcut.GetType().InvokeMember("Arguments",BindingFlags.GetProperty,null,shortcut,null));string name=Path.GetFileNameWithoutExtension(file);if(!Regex.IsMatch(name,"uninstall|解除安裝|卸載|移除",RegexOptions.IgnoreCase))add(name,path,args,"");}catch{}finally{if(shortcut!=null&&Marshal.IsComObject(shortcut))Marshal.FinalReleaseComObject(shortcut);}}
   }finally{if(shell!=null&&Marshal.IsComObject(shell))Marshal.FinalReleaseComObject(shell);}
   foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)}){if(!Directory.Exists(root))continue;foreach(string file in Directory.GetFiles(root,"*.url")){try{string target=File.ReadLines(file).FirstOrDefault(l=>l.StartsWith("URL=",StringComparison.OrdinalIgnoreCase));if(target==null)continue;target=target.Substring(4).Trim();if(GameUri(target)&&!found.Any(a=>a.Path==target))found.Add(new AppEntry{Id=Id(target,""),Name=Path.GetFileNameWithoutExtension(file),Path=target,Arguments="",Aliases="遊戲"});}catch(IOException){}}}
   string[] extra;lock(gate)extra=(settings.ExtraApps??new List<string>()).ToArray();foreach(string p in extra)add(Path.GetFileNameWithoutExtension(p),p,"","");lock(gate)apps=found.OrderBy(a=>a.Name).ToList();
  });}
  static IEnumerable<string> WalkLinks(string root){var files=new List<string>();if(!Directory.Exists(root))return files;var todo=new Stack<string>();todo.Push(root);int dirs=0;while(todo.Count>0&&dirs++<500){string d=todo.Pop();try{files.AddRange(Directory.GetFiles(d,"*.lnk"));foreach(string sub in Directory.GetDirectories(d))if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)==0)todo.Push(sub);}catch(UnauthorizedAccessException){}catch(IOException){}}return files;}
  public List<AppEntry> FindApps(string query){string q=(query??"").Trim();var aliases=AppAliasStore.Read();lock(gate){var saved=aliases.FirstOrDefault(x=>String.Equals(x.Alias,q,StringComparison.OrdinalIgnoreCase));if(saved!=null&&!apps.Any(a=>Bound(saved,a)))return new List<AppEntry>();var exact=apps.Where(a=>q.Length>0&&(NativeNames(a).Any(n=>String.Equals(n,q,StringComparison.OrdinalIgnoreCase))||aliases.Any(x=>Bound(x,a)&&String.Equals(x.Alias,q,StringComparison.OrdinalIgnoreCase)))).ToList();if(exact.Count>0)return exact;return apps.Where(a=>q.Length==0||NativeNames(a).Any(n=>n.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)||aliases.Any(x=>Bound(x,a)&&x.Alias.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).ToList();}}
  public ToolOutcome RememberAppAlias(string appId,string alias,string sourceMessageId,bool persist=true){
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);if(!settings.LocalToolsEnabled)return Result("本機工具已關閉，未儲存程式別名。",false);if(!AppAliasStore.ValidName(alias))return Result("別名格式不支援，未儲存。請使用 1–80 字的簡短名稱。",false);
   lock(gate){var app=apps.FirstOrDefault(a=>a.Id==appId);if(app==null||(!AllowedApp(app.Path)&&!GameUri(app.Path)))return Result("目標程式已不在清單或無法使用，未儲存別名。",false);
    lock(SecureFiles.Gate){var rows=AppAliasStore.Read();if(apps.Any(a=>a.Id!=appId&&NativeNames(a).Any(n=>String.Equals(n,alias,StringComparison.OrdinalIgnoreCase)))||rows.Any(x=>String.Equals(x.Alias,alias,StringComparison.OrdinalIgnoreCase)&&!Bound(x,app)))return Result("這個名稱已指向另一個程式，未覆寫。請到工具 → 程式別名查看或刪除舊對照。",false);
     if(!persist)return Result("別名對應可用，尚未儲存。",true);var row=rows.FirstOrDefault(x=>String.Equals(x.Alias,alias,StringComparison.OrdinalIgnoreCase));if(row==null){if(rows.Count>=100)return Result("程式別名已達 100 筆，請先在工具 → 程式別名整理。",false);row=new AppAlias();rows.Add(row);}row.Alias=alias;row.AppId=app.Id;row.Name=app.Name;row.Path=app.Path;row.Arguments=app.Arguments;row.SourceMessageId=SecureFiles.Clip(sourceMessageId,80);row.Updated=DateTime.UtcNow;AppAliasStore.Save(rows);
     return Result("已記住程式別名："+alias+" → "+app.Name+"\n"+app.Path+"\n已儲存在本機，重開 Sunday 後仍可用。下次輸入「開啟"+alias+"」。",true);
    }
   }
  }
  public void ForgetAppAlias(string alias){SafetyPolicy.Demand("write",ActionOrigin.UserInterface);lock(SecureFiles.Gate){var rows=AppAliasStore.Read();rows.RemoveAll(x=>String.Equals(x.Alias,alias,StringComparison.OrdinalIgnoreCase));AppAliasStore.Save(rows);}}
  public async Task<ToolOutcome> TryRememberAppAlias(Message user,IList<Message> history,CancellationToken token){
   string target,alias;if(user==null||user.Role!="user"||!AppAliasStatement.Parse(user.Text,out target,out alias))return null;
   token.ThrowIfCancellationRequested();await RefreshApps();token.ThrowIfCancellationRequested();List<AppEntry> matches;
   if(target=="這個"||target=="這個程式"||target=="剛剛那個程式"){
    var previous=history!=null&&history.Count>=2&&history[history.Count-1].Id==user.Id?history[history.Count-2]:null;
    lock(gate)matches=previous!=null&&previous.Role=="assistant"&&previous.Source=="tool"&&!String.IsNullOrEmpty(previous.LaunchedAppId)?apps.Where(a=>a.Id==previous.LaunchedAppId).ToList():new List<AppEntry>();
   }else{var aliases=AppAliasStore.Read();lock(gate)matches=apps.Where(a=>NativeNames(a).Any(n=>String.Equals(n,target,StringComparison.OrdinalIgnoreCase))||aliases.Any(x=>Bound(x,a)&&String.Equals(x.Alias,target,StringComparison.OrdinalIgnoreCase))).ToList();}
   if(matches.Count!=1)return Result("未儲存程式別名："+(matches.Count==0?"找不到明確對應的程式。":"名稱對應多個程式。")+"請到工具 → 程式別名選取，或用完整名稱說「程式名稱就是別名」。",false);
   return RememberAppAlias(matches[0].Id,alias,user.Id);
  }
  public ToolOutcome Launch(string id,ActionOrigin origin=ActionOrigin.UserInterface){SafetyPolicy.Demand("launch",origin);SafetyPolicy.Audit("launch",origin.ToString(),"requested",SecureFiles.HashText(id));if(!settings.LocalToolsEnabled)return Result("本機工具已關閉。",false);AppEntry app;lock(gate)app=apps.FirstOrDefault(a=>a.Id==id);if(app==null||(!AllowedApp(app.Path)&&!GameUri(app.Path)))return Result("程式已不在目前清單中，請重新整理後再試。",false);
   try{
    var psi=new ProcessStartInfo(app.Path,app.Arguments){UseShellExecute=true};if(!GameUri(app.Path))psi.WorkingDirectory=Path.GetDirectoryName(app.Path);
    var evidence=new LaunchEvidence{RequestedName=app.Name,RequestedUtc=DateTime.UtcNow,IsLauncher=LaunchFlow.IsLauncher(app.Path),GameRequested=LaunchFlow.IsLauncher(app.Path)&&LaunchFlow.WantsGame(app.Name),State="requested",TargetPath=app.Path,ObservedUtc=DateTime.UtcNow,Detail="Windows 已接受請求；可能交由既有程式處理，尚未確認視窗。"};
    using(var process=Process.Start(psi)){if(process!=null){evidence.ProcessId=process.Id;try{evidence.ProcessStartedUtc=process.StartTime.ToUniversalTime();ObserveLaunch(process,evidence);}catch(Exception){evidence.Detail="Windows 已提供 PID "+evidence.ProcessId+"，但目前無法讀取程序狀態；尚未確認視窗。";}}}
    SafetyPolicy.Audit("launch",origin.ToString(),"windows-accepted",SecureFiles.HashText(id+"|"+evidence.ProcessId));
    return new ToolOutcome{Success=true,LaunchedAppId=app.Id,LaunchProcessId=evidence.ProcessId,LaunchEvidence=evidence,Text="已實際呼叫 Windows 開啟「"+app.Name+"」。\n"+app.Path+"\n"+evidence.Detail};
   }catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode==1223)return new ToolOutcome{Success=false,LaunchedAppId=app.Id,LaunchEvidence=new LaunchEvidence{State="user_cancelled",TargetPath=app.Path,RequestedName=app.Name,ObservedUtc=DateTime.UtcNow,Detail="Windows回報使用者取消確認，沒有自動重試。"},Text="你已取消Windows的啟動確認；Sunday沒有自動重試。"};return Result("無法開啟「"+app.Name+"」："+e.Message,false);}catch(Exception e){return Result("無法開啟「"+app.Name+"」："+e.Message,false);}}
  static void ObserveLaunch(Process process,LaunchEvidence evidence){
   process.Refresh();evidence.ObservedUtc=DateTime.UtcNow;
   if(process.HasExited){evidence.State="exited";evidence.Detail="程序已結束（結束碼 "+process.ExitCode+"），尚未確認目標視窗；可能是啟動器轉交或程式退出。";}
   else if(process.MainWindowHandle!=IntPtr.Zero){evidence.State="window_observed";evidence.Detail="已觀察到程序視窗："+process.MainWindowTitle+"（PID "+process.Id+"）。";}
   else{evidence.State="process_observed";evidence.Detail="已建立程序 PID "+process.Id+"；視窗尚未確認。";}
  }
  public async Task VerifyLaunch(ToolOutcome result,CancellationToken token){
   var evidence=result.LaunchEvidence;if(evidence==null)return;if(!String.IsNullOrEmpty(evidence.AwayRunId)){if(evidence.State=="checking")await AwayFlow.Recheck(result,token);if(LaunchFlow.Observed(result.LaunchEvidence)&&!String.IsNullOrEmpty(result.PendingAlias)){var saved=RememberAppAlias(result.LaunchedAppId,result.PendingAlias,result.PendingAliasSource);result.Text+="\n"+saved.Text;if(saved.Success)result.PendingAlias=null;}return;}if(!String.IsNullOrEmpty(result.PendingAlias)){evidence.PendingAlias=result.PendingAlias;evidence.PendingAliasSource=result.PendingAliasSource;}if(!await LaunchFlow.ResolvePending(result,token))return;evidence=result.LaunchEvidence;string previous=evidence.Detail;
   try{
    if(evidence.ProcessId<=0||evidence.ProcessStartedUtc==default(DateTime))return;
    for(int attempt=0;attempt<9;attempt++){
     token.ThrowIfCancellationRequested();if(evidence.State=="window_observed"||evidence.State=="exited")break;
     try{using(var process=Process.GetProcessById(evidence.ProcessId)){
      if(process.StartTime.ToUniversalTime()!=evidence.ProcessStartedUtc){evidence.State="identity_changed";evidence.Detail="原程序已結束，PID 已被其他程序使用；尚未確認目標視窗。";break;}
      ObserveLaunch(process,evidence);
     }}catch(ArgumentException){evidence.State="exited";evidence.Detail="原程序已結束或轉交給其他程式；尚未確認目標視窗。";break;}
     catch(System.ComponentModel.Win32Exception){evidence.State="unavailable";evidence.Detail="無法讀取程序狀態；保留 Windows 已接受請求的證據，尚未確認視窗。";break;}
     catch(InvalidOperationException){evidence.State="unavailable";evidence.Detail="程序狀態已改變，尚未確認目標視窗。";break;}
     if(evidence.State=="process_observed"&&attempt<8)await Task.Delay(200,token);
    }
   }finally{LaunchFlow.ObserveGame(evidence);if(evidence.Detail!=previous){int index=result.Text.LastIndexOf(previous,StringComparison.Ordinal);result.Text=index<0?result.Text+"\n"+evidence.Detail:result.Text.Substring(0,index)+evidence.Detail+result.Text.Substring(index+previous.Length);}SafetyPolicy.Audit("launch_verify","LocalModel",evidence.State,SecureFiles.HashText(result.LaunchedAppId+"|"+evidence.ProcessId));if(LaunchFlow.Observed(evidence)&&!token.IsCancellationRequested&&!String.IsNullOrEmpty(result.PendingAlias)){var saved=RememberAppAlias(result.LaunchedAppId,result.PendingAlias,result.PendingAliasSource);result.Text+="\n"+saved.Text;if(saved.Success){result.PendingAlias=null;evidence.PendingAlias=null;evidence.PendingAliasSource=null;}}}
  }
  public async Task<ToolOutcome> Execute(ToolCall call,CancellationToken token){
   try{token.ThrowIfCancellationRequested();Validate(call);if(settings.LocalToolsEnabled&&ExperienceMemory.Current.ShouldRefreshApps(call,settings))await RefreshApps();token.ThrowIfCancellationRequested();var result=await ExecuteCore(call,token);ExperienceMemory.Current.ObserveTool(call,settings,result);return result;}catch(Exception e){ExperienceMemory.Current.ObserveError(call,settings,e);throw;}
  }
  async Task<ToolOutcome> ExecuteCore(ToolCall call,CancellationToken token){
   token.ThrowIfCancellationRequested();if(!settings.LocalToolsEnabled)return Result("本機工具已關閉，可在「本機工具」面板開啟。",false);
   if(SecureTools.Handles(call.Name))return await SecureTools.Execute(call,Reviewer,token);
   var args=Validate(call);string q=args.ContainsKey("query")?(string)args["query"]:"";
   if(call.Name=="resolve_help"||call.Name=="remember_app_alias"||call.Name=="check_launch")throw new IOException("此工具必須來自目前聊天的明確使用者訊息。");
   if(call.Name=="open_file"||call.Name=="reveal_file"){string path=(string)args["path"];try{return Result(OpenFile(path,call.Name=="reveal_file")+"\n"+path,true);}catch(IOException e){return new ToolOutcome{Help=new OperationHelp{Kind="file",Query=Path.GetFileName(path),Scope="all"},Text="未能開啟："+e.Message+"\n檔案是否移動過？你可以提供目前位置，或按「選擇檔案」重新核對。"};}}
   if(call.Name=="recent_files")return Index.Recent(args.ContainsKey("category")?(string)args["category"]:"all");
   if(call.Name=="search_files"){string scope=args.ContainsKey("scope")?(string)args["scope"]:"all";var found=await Search(q,scope,token);if(found.Files.Count==0){found.Help=new OperationHelp{Kind="file",Query=q,Scope=scope};found.Text+="\n\n你知道這個檔案在哪裡嗎？可以回覆完整路徑、正確檔名，或按「選擇檔案」。我會先列出找到的位置，等你確認。";}return found;}
   if(FindApps("").Count==0)await RefreshApps();token.ThrowIfCancellationRequested();
   if(call.Name=="list_apps"){var list=FindApps(q).Take(60).ToList();return new ToolOutcome{Success=true,Help=list.Count==0&&q.Length>0?new OperationHelp{Kind="app",Query=q}:null,Text=list.Count==0?"沒有符合這個名稱的程式。你知道正確名稱或位置嗎？可以告訴我路徑，或選擇程式讓我核對。":"找到 "+list.Count+" 個程式，請核對候選名稱與路徑。",Apps=list};}
   string wanted=(string)args["name"];var matches=FindApps(wanted);if(matches.Count==1)return await LaunchSelected(matches[0].Id,ActionOrigin.LocalModel,wanted,token);return new ToolOutcome{Success=matches.Count>0,Help=new OperationHelp{Kind="app",Query=wanted},Text=matches.Count==0?"我還沒找到「"+wanted+"」。你知道它在哪個資料夾，或正確的程式名稱嗎？\n可回覆完整 .exe 路徑、說「在桌面」，或按「選擇程式」。我會先核對，再請你確認是否記住並開啟。":"有多個符合的程式，請指出你要的項目，我會先列出路徑供你確認。",Apps=matches.Take(20).ToList()};
  }
  public static Dictionary<string,object> Validate(ToolCall call){
   if(call==null||call.Arguments==null||call.Arguments.Length>4096)throw new IOException("工具參數不完整，未執行操作。");
   if(SecureTools.Handles(call.Name))return SecureTools.Validate(call);
   if(!new[]{"open_app","list_apps","search_files","recent_files","open_file","reveal_file","resolve_help","remember_app_alias","check_launch"}.Contains(call.Name))throw new IOException("這個工具尚未提供，未執行操作。");
   Dictionary<string,object> args;try{args=Storage.Json().Deserialize<Dictionary<string,object>>(call.Arguments);}catch{throw new IOException("工具參數格式不正確，未執行操作。");}
   if(args==null)throw new IOException("工具參數不完整。");string[] keys=call.Name=="resolve_help"||call.Name=="remember_app_alias"||call.Name=="check_launch"?new string[0]:(call.Name=="open_file"||call.Name=="reveal_file")?new[]{"path"}:call.Name=="open_app"?new[]{"name"}:call.Name=="search_files"?new[]{"query","scope"}:call.Name=="recent_files"?new[]{"category"}:new[]{"query"};
   if(args.Keys.Any(k=>!keys.Contains(k))||args.Values.Any(v=>!(v is string)||((string)v).Length>((call.Name=="open_file"||call.Name=="reveal_file")?1000:150)))throw new IOException("工具參數不符合要求，未執行操作。");
   string required=(call.Name=="open_file"||call.Name=="reveal_file")?"path":call.Name=="open_app"?"name":call.Name=="search_files"?"query":null;if(required!=null&&(!args.ContainsKey(required)||String.IsNullOrWhiteSpace((string)args[required])))throw new IOException("請提供要搜尋的檔名或程式名稱。");
   if(args.ContainsKey("scope")&&!new[]{"all","desktop","documents","downloads","pictures"}.Contains((string)args["scope"]))throw new IOException("不支援這個搜尋範圍。");return args;
  }
  public Task<ToolOutcome> Search(string query,string scope,CancellationToken token){string[] roots=Folders();if(scope!="all"&&!String.IsNullOrEmpty(scope)){string wanted=ScopePath(scope);roots=roots.Where(r=>String.Equals(r,wanted,StringComparison.OrdinalIgnoreCase)).ToArray();}return Task.Run(()=>{var result=Index.Ready?Index.Find(query,roots,token):SearchFolders(roots,query,token);foreach(var saved in FileLocationStore.Read().Where(x=>String.Equals(x.Name,query.Trim(),StringComparison.OrdinalIgnoreCase)&&File.Exists(x.Path)&&(scope=="all"||String.IsNullOrEmpty(scope)||roots.Any(r=>x.Path.StartsWith(r.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))))){if(CanAccess(saved.Path)&&!result.Files.Any(x=>String.Equals(x.Path,saved.Path,StringComparison.OrdinalIgnoreCase)))result.Files.Insert(0,FileHitFor(saved.Path));}if(result.Files.Count>0)result.Text+="\n合計顯示 "+result.Files.Count+" 個結果（含符合的已記住位置）；請核對路徑與預覽。";return result;},token);}
  static string ScopePath(string s){switch(s){case "desktop":return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);case "documents":return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);case "downloads":return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");case "pictures":return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);default:return "";}}
  public static ToolOutcome SearchFolders(string[] roots,string query,CancellationToken token){
   if(String.IsNullOrWhiteSpace(query)||query.Length>150)return Result("請輸入檔名關鍵字，例如「報告」或「*.pdf」。",false);
   var terms=query.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).Select(t=>new Regex(t.Contains("*")||t.Contains("?")?"^"+Regex.Escape(t).Replace("\\*",".*").Replace("\\?",".")+"$":Regex.Escape(t),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100))).ToArray();
   var hits=new List<FileHit>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var todo=new Queue<string>();foreach(string r in roots)if(Directory.Exists(r))todo.Enqueue(r);
   int skipped=0,checkedFiles=0,dirs=0;bool limited=false;var clock=Stopwatch.StartNew();
   while(todo.Count>0){token.ThrowIfCancellationRequested();if(clock.Elapsed.TotalSeconds>=20||checkedFiles>=100000||dirs>=12000||hits.Count>=40){limited=true;break;}string dir=todo.Dequeue();string canonical;try{canonical=Path.GetFullPath(dir);if(!seen.Add(canonical))continue;if(FileIndex.HasLink(dir)){skipped++;continue;}dirs++;
    foreach(string file in Directory.EnumerateFiles(dir)){token.ThrowIfCancellationRequested();if(++checkedFiles>100000||clock.Elapsed.TotalSeconds>=20){limited=true;break;}if(!terms.All(t=>t.IsMatch(Path.GetFileName(file))))continue;
     try{var info=new FileInfo(file);if((info.Attributes&FileAttributes.ReparsePoint)!=0)continue;hits.Add(new FileHit{Path=info.FullName,Name=info.Name,Bytes=info.Length,Modified=info.LastWriteTime});}catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}if(hits.Count>=40){limited=true;break;}}
    if(limited)break;foreach(string sub in Directory.EnumerateDirectories(dir)){string name=Path.GetFileName(sub);if(name==".git"||name=="node_modules"||name==".venv"||name=="$RECYCLE.BIN"||name=="System Volume Information")continue;todo.Enqueue(sub);}
   }catch(UnauthorizedAccessException){skipped++;}catch(IOException){skipped++;}}
   string text=hits.Count==0?"在指定範圍內沒有找到「"+query+"」。":"找到 "+hits.Count+" 個符合「"+query+"」的檔案。";if(limited)text+="\n搜尋已達時間、掃描量或 40 筆結果上限，可縮小範圍或增加關鍵字。";if(skipped>0)text+="\n已略過 "+skipped+" 個無法讀取或連結的項目。";text+="\n依檔名搜尋；圖片可由介面預覽。";
   return new ToolOutcome{Success=true,Text=text,Files=hits.OrderByDescending(h=>h.Modified).ToList()};
  }
  public bool CanAccess(string path){try{string full=Canonical(path);if(!Folders().Any(r=>full.StartsWith(Canonical(r)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))&&!FileLocationStore.Read().Any(x=>String.Equals(x.Path,full,StringComparison.OrdinalIgnoreCase)))return false;for(string p=full;p!=null;p=Path.GetDirectoryName(p)){if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;if(p==Path.GetPathRoot(p))break;}return File.Exists(full);}catch{return false;}}
  static readonly string[] OpenExtensions={".txt",".md",".pdf",".docx",".xlsx",".pptx",".csv",".json",".log",".png",".jpg",".jpeg",".webp",".gif",".bmp",".mp3",".wav",".mp4",".mkv",".zip"};
  public string OpenFile(string path,bool reveal){SafetyPolicy.Demand("launch",ActionOrigin.UserInterface);SafetyPolicy.Audit("open-file","UserInterface","requested",SecureFiles.HashText(path));if(!settings.LocalToolsEnabled)throw new IOException("本機工具已關閉。");if(!CanAccess(path))throw new IOException("檔案已不存在，或不在目前設定的搜尋範圍內。請重新搜尋。");if(reveal){Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\""){UseShellExecute=true});return "已在檔案總管顯示位置。";}if(!OpenExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()))throw new IOException("這類檔案請使用「顯示位置」，再自行選擇開啟方式。");Process.Start(new ProcessStartInfo(path){UseShellExecute=true});return "已送出開啟檔案的請求。";}
  static ToolOutcome Result(string text,bool success){return new ToolOutcome{Text=text,Success=success};}
 }
}
