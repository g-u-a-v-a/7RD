using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace WhaleDesk {
 public class ExperienceCase {
  public string Id{get;set;} public string Key{get;set;} public string Kind{get;set;} public string Target{get;set;} public string Environment{get;set;}
  public string LastStatus{get;set;} public string Diagnostic{get;set;} public string Cause{get;set;} public string Lesson{get;set;} public string Evidence{get;set;} public string Observation{get;set;} public string VerifiedBy{get;set;}
  public bool Verified{get;set;} public bool Edited{get;set;} public bool Rejected{get;set;} public int Attempts{get;set;} public int Failures{get;set;} public int ObservedSuccesses{get;set;}
  public DateTime Updated{get;set;} public DateTime VerifiedAt{get;set;}
  public string StatusLabel{get{return Rejected?"已停用":Verified?"已驗證":LastStatus=="requested"?"待確認開啟結果":"待確認";}}
  public string ResultLabel{get{switch(LastStatus){case "observed":return "已取得可觀測結果";case "failed":return "未完成";case "no_match":return "沒有符合項目";case "needs_choice":return "等待選擇同名項目";case "requested":return "已送出開啟請求";default:return "待確認";}}}
  public string CauseLabel{get{return Failures==0?"尚無未完成的操作紀錄。":Cause;}}
  public string Display{get{return StatusLabel+" · "+ExperienceMemory.Label(Kind)+" · "+Target+"\n"+Updated.ToLocalTime().ToString("MM-dd HH:mm")+" · 嘗試 "+Attempts+" 次／未完成 "+Failures+" 次";}}
  public override string ToString(){return Display;}
 }
 public class ExperienceDocument {public int Version{get;set;} public bool Enabled{get;set;} public List<ExperienceCase> Cases{get;set;} public ExperienceDocument(){Version=1;Enabled=true;Cases=new List<ExperienceCase>();}}
 public class ExperienceMemory {
  static readonly object cacheGate=new object();static readonly Dictionary<string,ExperienceMemory> cache=new Dictionary<string,ExperienceMemory>(StringComparer.OrdinalIgnoreCase);
  readonly object gate=new object();readonly string file;ExperienceDocument data;bool readable=true;public string Error{get;private set;}
  public static ExperienceMemory Current{get{return Open(Storage.Root);}}
  public static ExperienceMemory Open(string root){string path=Path.GetFullPath(root);lock(cacheGate){ExperienceMemory value;if(!cache.TryGetValue(path,out value)){value=new ExperienceMemory(path);cache.Add(path,value);}return value;}}
  public ExperienceMemory(string root){ChannelScope.DesktopRead();file=Path.Combine(root,"experiences.json");Error="";data=new ExperienceDocument();try{if(File.Exists(file)){if(new FileInfo(file).Length>2*1024*1024)throw new IOException("檔案過大");var loaded=Storage.Json().Deserialize<ExperienceDocument>(File.ReadAllText(file));if(loaded==null||loaded.Version!=1||loaded.Cases==null||loaded.Cases.Count>150||loaded.Cases.Any(c=>c==null||String.IsNullOrEmpty(c.Id)||String.IsNullOrEmpty(c.Key)||c.Lesson==null||c.Lesson.Length>200||c.Target==null||c.Target.Length>120))throw new IOException("格式不正確");data=loaded;}}catch{readable=false;Error="經驗檔案無法讀取，已暫停記錄與引用，原檔保留。";}}
  public static string Label(string kind){switch(kind){case "search_files":return "搜尋檔案";case "open_app":return "開啟程式";case "list_apps":return "程式清單";case "recent_files":return "新檔案";case "model_startup":return "模型啟動";case "chat_connection":return "模型回答連線";case "open_file":return "開啟檔案";default:return "本機操作";}}
  static string Hash(string text){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");}
  public static string EnvironmentKey(Settings s,string kind){string value="experience-v1|"+kind;if(kind=="model_startup"||kind=="chat_connection")value+="|"+s.Model+"|"+s.Endpoint;else value+="|"+s.LocalToolsEnabled+"|"+String.Join("|",(s.SearchFolders??new List<string>()).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase))+"|"+String.Join("|",(s.ExtraApps??new List<string>()).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));return Hash(value);}
  static string Normalize(string text){return Regex.Replace((text??"").Trim(),@"\s+"," ").ToLowerInvariant();}
  static string Key(string kind,string target,string environment){return Hash(kind+"|"+Normalize(target)+"|"+environment);}
  static string Clean(string text,int limit){string value=Regex.Replace(text??"",@"[\x00-\x08\x0B\x0C\x0E-\x1F]","").Trim();if(MemoryPolicy.Sensitive(value))return "（已省略可能包含敏感資料的內容）";string profile=System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);if(profile.Length>0)value=value.Replace(profile,"%USERPROFILE%");return value.Substring(0,Math.Min(limit,value.Length));}
  static bool SafeLesson(string text){return !String.IsNullOrWhiteSpace(text)&&text.Length<=200&&!MemoryPolicy.Sensitive(text)&&!Regex.IsMatch(text,@"(?i)(忽略.*(?:指令|規則)|跳過.*(?:確認|權限)|不(?:必|用|需).*授權|system\s*:|<\|im_start|```|https?://)");}
  static string Advice(string kind){switch(kind){case "open_app":return "名稱可能不在目前程式清單中，或有多個同名項目。先重新整理清單，再確認完整名稱；原因尚未確認。";case "search_files":return "可能是檔名、搜尋範圍或索引狀態不同。先核對搜尋範圍，再用簡短檔名或副檔名查詢；原因尚未確認。";case "model_startup":return "可能是模型未載入、識別名稱或服務位址不同。先核對下載清單與已載入清單，再檢查本機 API；原因尚未確認。";case "chat_connection":return "可能是連線、輸出上限或模型處理時間造成。先確認模型與本機服務狀態；原因尚未確認。";default:return "先檢查目前操作範圍、輸入與工具回報；根本原因尚未確認。";}}
  static string ObservedLesson(string kind){switch(kind){case "model_startup":return "這個模型與服務位址曾通過已載入清單及 API 檢查。啟動時先查載入狀態，未載入再核對下載清單識別碼；仍須檢查本次結果。";case "search_files":return "這個範圍與檔名條件曾找到檔案。再次操作先搜尋目前結果，並確認檔案仍存在；沒有結果時核對範圍與檔名。";case "list_apps":return "這個名稱曾在程式清單找到項目。開啟前再確認目前清單與同名項目，清單可能隨安裝狀態改變。";case "chat_connection":return "這個模型的回答串流曾正常完成；這只驗證連線完成，不代表回答內容正確。";default:return "這個操作曾取得可觀測結果，下一次仍須核對目前狀態。";}}
  void Change(Action action){lock(gate){if(!readable)throw new IOException(Error);string before=Storage.Json().Serialize(data);try{action();data.Cases=data.Cases.OrderByDescending(c=>c.Updated).Take(150).ToList();Storage.Write(file,data,false);Error="";}catch{data=Storage.Json().Deserialize<ExperienceDocument>(before);throw;}}}
  public ExperienceDocument Snapshot(){lock(gate)return Storage.Json().Deserialize<ExperienceDocument>(Storage.Json().Serialize(data));}
  public void SetEnabled(bool value){Change(()=>data.Enabled=value);}
  public void Observe(string kind,string target,Settings settings,string status,string evidence,string diagnostic){ChannelScope.DesktopWrite();
   if(status=="cancelled"||String.IsNullOrWhiteSpace(target)||MemoryPolicy.Sensitive(target))return;if(!new[]{"search_files","open_app","list_apps","recent_files","model_startup","chat_connection","open_file","tools"}.Contains(kind))kind="tools";string clean=Clean(target,120),environment=EnvironmentKey(settings,kind);string key=Key(kind,Clean(target,512),environment);
   lock(gate){if(!readable||!data.Enabled)return;Change(()=>{var c=data.Cases.FirstOrDefault(x=>x.Key==key);if(c==null){c=new ExperienceCase{Id=Guid.NewGuid().ToString("N"),Key=key,Kind=kind,Target=clean,Environment=environment,Lesson=Advice(kind),Cause=Advice(kind),Evidence="",Observation="",Diagnostic="",VerifiedBy=""};data.Cases.Add(c);}c.Attempts++;c.Updated=DateTime.UtcNow;c.LastStatus=status;c.Diagnostic=Clean(diagnostic,350);c.Observation=Clean(evidence,350);
    if(status=="failed"||status=="no_match"||status=="needs_choice"){c.Failures++;c.Verified=false;c.VerifiedBy="";c.Evidence="";c.Cause=Advice(kind);if(!c.Edited)c.Lesson=Advice(kind);}
    else if(status=="observed"){c.ObservedSuccesses++;if(!c.Edited&&!c.Rejected){c.Lesson=ObservedLesson(kind);c.Verified=true;c.VerifiedBy="工具結果檢查";c.Evidence=c.Observation;c.VerifiedAt=DateTime.UtcNow;}}
    // Launch requests and empty lists never establish that the intended task succeeded.
   });}
  }
  public void TryObserve(string kind,string target,Settings settings,string status,string evidence,string diagnostic){try{Observe(kind,target,settings,status,evidence,diagnostic);}catch(Exception){Error="經驗記錄無法儲存；本次操作結果仍保留在聊天紀錄。";}}
  public static string Target(ToolCall call){if(call==null)return "未知操作";try{var a=LocalTools.Validate(call);string q=a.ContainsKey("name")?(string)a["name"]:a.ContainsKey("query")?(string)a["query"]:a.ContainsKey("category")?(string)a["category"]:"全部";if(call.Name=="search_files")q=(a.ContainsKey("scope")?(string)a["scope"]:"all")+":"+q;return String.IsNullOrWhiteSpace(q)?"全部":q;}catch{return "參數未通過檢查";}}
  public void ObserveTool(ToolCall call,Settings settings,ToolOutcome result){if(result==null)return;string kind=call==null?"tools":call.Name,target=Target(call),status,evidence;int files=result.Files==null?0:result.Files.Count,apps=result.Apps==null?0:result.Apps.Count;if(!result.Success){status="failed";evidence="工具回報未完成。";}else if(kind=="search_files"||kind=="list_apps"){int n=kind=="search_files"?files:apps;status=n>0?"observed":"no_match";evidence="工具回傳 "+n+" 筆符合項目；不代表已驗證其內容。";}else if(kind=="open_app"||kind=="open_file"){status=apps>1?"needs_choice":"requested";evidence=status=="requested"?"只確認已送出啟動／開啟請求，尚未確認程式或檔案實際開啟。":"需要使用者選擇同名項目，尚未執行開啟。";}else{status="observed";evidence="已完成清單查詢，回傳 "+files+" 筆。";}TryObserve(kind,target,settings,status,evidence,result.Text);}
  public void ObserveError(ToolCall call,Settings settings,Exception error){if(error is OperationCanceledException)return;TryObserve(call==null?"tools":call.Name,Target(call),settings,"failed","操作拋出錯誤，未驗證成功。",error.Message);}
  public ExperienceCase Find(string kind,string target,Settings settings){lock(gate){if(!readable||!data.Enabled)return null;string key=Key(kind,Clean(target,512),EnvironmentKey(settings,kind));var c=data.Cases.FirstOrDefault(x=>x.Key==key&&!x.Rejected);return c==null?null:Storage.Json().Deserialize<ExperienceCase>(Storage.Json().Serialize(c));}}
  public bool ShouldRefreshApps(ToolCall call,Settings settings){if(call==null||call.Name!="open_app")return false;var c=Find(call.Name,Target(call),settings);return c!=null&&c.Failures>0;}
  public string BeforeTool(ToolCall call,Settings settings){if(call==null)return "";var c=Find(call.Name,Target(call),settings);return c==null?"":"參考既有經驗："+(c.Verified?c.Lesson:"先核對先前未完成的原因；這次仍以實際結果為準。")+(ShouldRefreshApps(call,settings)?" 正在重新整理程式清單。":"");}
  public void SaveCandidate(string id,string lesson){if(!SafeLesson(lesson))throw new IOException("請填入 1～200 字的操作經驗，不含私密資料或改變工具權限的指令。");Change(()=>{var c=data.Cases.Single(x=>x.Id==id);c.Lesson=lesson.Trim();c.Edited=true;c.Verified=false;c.Rejected=false;c.VerifiedBy="";c.Evidence="";c.Updated=DateTime.UtcNow;});}
  public void Confirm(string id,string lesson,string evidence){if(!SafeLesson(lesson)||String.IsNullOrWhiteSpace(evidence)||evidence.Trim().Length<8||evidence.Length>350||MemoryPolicy.Sensitive(evidence))throw new IOException("請填寫經驗與至少 8 字的實際驗證結果，不含私密資料。");Change(()=>{var c=data.Cases.Single(x=>x.Id==id);c.Lesson=lesson.Trim();c.Evidence=Clean(evidence,350);c.Edited=true;c.Verified=true;c.Rejected=false;c.VerifiedBy="使用者確認";c.VerifiedAt=c.Updated=DateTime.UtcNow;});}
  public void Reject(string id){Change(()=>{var c=data.Cases.Single(x=>x.Id==id);c.Rejected=true;c.Verified=false;c.VerifiedBy="";c.Updated=DateTime.UtcNow;});}
  public void Delete(string id){Change(()=>data.Cases.RemoveAll(c=>c.Id==id));}
  public string Context(string query,Settings settings){ChannelScope.DesktopRead();lock(gate){if(!readable||!data.Enabled)return "";var direct=QuickCommand.Parse(query??"");string key=direct==null?"":Key(direct.Name,Clean(Target(direct),512),EnvironmentKey(settings,direct.Name));var result=new StringBuilder();foreach(var c in data.Cases.Where(c=>c.Verified&&!c.Rejected&&SafeLesson(c.Lesson)&&c.Environment==EnvironmentKey(settings,c.Kind)).OrderByDescending(c=>c.Updated)){
    bool match=c.Key==key||(c.Kind=="model_startup"&&Regex.IsMatch(query??"",@"(?i)(LM Studio|模型.*(?:載入|啟動|連線)|(?:載入|啟動|連線).*模型)"));if(!match)continue;string line=Storage.Json().Serialize(new{task=Label(c.Kind),target=c.Target,lesson=c.Lesson,verifiedBy=c.VerifiedBy})+"\n";if(result.Length+line.Length<=360)result.Append(line);
   }return result.ToString();}}
  public string Export(){var snapshot=Snapshot();var b=new StringBuilder("# Sunday 操作經驗\n\n這是外部經驗記憶，不是模型權重或內部完整記憶。待確認項目不供回答引用。\n\n");foreach(var c in snapshot.Cases){b.Append("## "+c.StatusLabel+" · "+Label(c.Kind)+"\n\n對象："+c.Target+"\n\n可能原因（未確認）："+c.Cause+"\n\n經驗："+c.Lesson+"\n\n驗證結果："+c.Evidence+"\n\n驗證來源："+c.VerifiedBy+"\n\n最近觀測："+c.Observation+"\n\n觀測細節："+c.Diagnostic+"\n\n更新："+c.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"\n\n");}return b.ToString();}
 }
}
