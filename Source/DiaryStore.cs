using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace WhaleDesk {
 internal sealed class DiaryEntry {
  public string Id,At,Text,TaskId;
 }

 internal static partial class DiaryStore {
  static string Root {get{ChannelScope.DesktopRead();return SecureFiles.Inside(SecureFiles.Home,"Data/Diary");}}
  static string PathFor(string name){return SecureFiles.Inside(Root,name+".dpapi");}
  static string Day(DateTime date){return date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
  static byte[] Scope(string name){return Encoding.UTF8.GetBytes("Sunday.Diary.v1|"+name);}

  // Authenticate the entire day, including record order and count, before changing it.
  static T Read<T>(string name) {
   string path=PathFor(name);
   try {
    SecureFiles.SingleLink(path);
    if(new FileInfo(path).Length>8*1024*1024)throw new InvalidDataException();
    string raw=File.ReadAllText(path);
    var json=SecureFiles.Json();
    string cipher=json.Deserialize<string>(raw);
    if(json.Serialize(cipher)!=raw)throw new InvalidDataException();
    byte[] data=ProtectedData.Unprotect(Convert.FromBase64String(cipher),Scope(name),DataProtectionScope.CurrentUser);
    try{return json.Deserialize<T>(Encoding.UTF8.GetString(data));}
    finally{Array.Clear(data,0,data.Length);}
   }catch(Exception ex){throw new IOException("日記無法解密或讀取，已保留原檔。請檢查 "+name+"。",ex);}
  }
  internal static event Action<string> ReferenceChanged;
  static void ReferenceChange(string name){
   var changed=ReferenceChanged;
   if(changed!=null)changed(name);
  }
  static void Write(string name,object value) {
   WriteEncrypted(name,value);
   ReferenceChange(name);
  }
  static void WriteEncrypted(string name,object value) {
   byte[] data=Encoding.UTF8.GetBytes(SecureFiles.Json().Serialize(value));
   try {
    string cipher=Convert.ToBase64String(ProtectedData.Protect(data,Scope(name),DataProtectionScope.CurrentUser));
    if(cipher.Length>8*1024*1024-2)throw new IOException("當日日記已達容量上限。");
    SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
    SecureFiles.Save(PathFor(name),cipher);
   }finally{Array.Clear(data,0,data.Length);}
  }
  public static bool Enabled {
   get{lock(SecureFiles.Gate)return File.Exists(PathFor("enabled"))&&Read<bool>("enabled");}
  }
  // Exclude another instance during read-modify-replace. No directory is made on reads.
  static FileStream BeginWrite(){ChannelScope.DesktopWrite();
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
   Directory.CreateDirectory(Root);
   return new FileStream(SecureFiles.Inside(Root,"write.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
  }
  public static void SetEnabled(bool enabled){
   lock(SecureFiles.Gate)using(BeginWrite()){
    if(Enabled!=enabled){
     if(enabled)RevokeAutomatic();
     Write("enabled",enabled);
    }
   }
   NotifySchedule();
  }
  static bool Valid(DiaryEntry entry,string day){
   DateTimeOffset at;
   return entry!=null&&!String.IsNullOrEmpty(entry.Text)&&
    DateTimeOffset.TryParseExact(entry.At,"o",CultureInfo.InvariantCulture,DateTimeStyles.None,out at)&&
    Day(at.Date)==day&&entry.Id==Key(day,entry.Text,entry.TaskId);
  }
  static List<DiaryEntry> Entries(string day){
   if(!File.Exists(PathFor(day)))return new List<DiaryEntry>();
   var rows=Read<List<DiaryEntry>>(day);
   if(rows==null||rows.Any(x=>!Valid(x,day))||rows.Select(x=>x.Id).Distinct().Count()!=rows.Count)
    throw new IOException("日記格式異常，已保留原檔。");
   return rows;
  }
  public static List<DiaryEntry> On(DateTime date){
   lock(SecureFiles.Gate)return Entries(Day(date));
  }
  public static void ClearDay(DateTime date){
   lock(SecureFiles.Gate)using(BeginWrite()){
    string day=Day(date);
    Entries(day); // Validate the original before removing either file.
    DeleteSummary(day);
    SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
    File.Delete(PathFor(day));ReferenceChange(day);
   }
   NotifySchedule();
  }
  static string Key(string day,string text,string taskId){
   return SecureFiles.HashText(taskId==null?"note|"+day+"|"+text:"task|"+taskId);
  }
  public static bool AddNote(Message input,DateTimeOffset now){
   if(input==null||input.Role!="user"||input.Incomplete||!String.IsNullOrEmpty(input.Source))
    throw new UnauthorizedAccessException("只接受手動輸入的本機文字。");
   return Append((input.Text??"").Replace("\r\n","\n").Trim(),null,now);
  }
  public static string Summary(AgentTask task){
   if(task.Status!="完成"||task.Steps==null||task.Steps.Count==0||task.Steps.Any(s=>!s.Verified||s.Status!="完成"))
    throw new IOException("僅可加入全部步驟已核對的完成任務。");
   return "已完成「"+task.Goal+"」（"+task.Steps.Count+" 個步驟已核對）";
  }
  public static bool AddTask(string id,string preview,DateTimeOffset now){
   lock(SecureFiles.Gate){
    var task=AutonomousTasks.Read(id);
    if(Summary(task)!=preview)throw new IOException("任務已變更，請重新核對。");
    return Append(preview,id,now);
   }
  }
  static bool Append(string text,string taskId,DateTimeOffset now){
   if(text.Length<1||text.Length>1500)throw new IOException("請輸入 1 至 1,500 字。");
   if(MemoryPolicy.Sensitive(text))throw new IOException("內容可能含敏感資訊，未寫入日記。");
   lock(SecureFiles.Gate){
    if(!Enabled)throw new IOException("請先在記憶頁啟用本機日記。");
    using(BeginWrite()){
     if(!Enabled)throw new IOException("日記已停用。");
     string day=Day(now.Date),id=Key(day,text,taskId);
     var rows=Entries(day);
     if(rows.Any(x=>x.Id==id))return false;
     // A task may be selected again after midnight. Fail closed if history cannot be checked.
     if(taskId!=null){
      foreach(string file in Directory.GetFiles(Root,"????-??-??.dpapi")){
       string other=Path.GetFileNameWithoutExtension(file);
       if(other!=day&&Entries(other).Any(x=>x.Id==id))return false;
      }
     }
     rows.Add(new DiaryEntry{Id=id,At=now.ToString("o",CultureInfo.InvariantCulture),TaskId=taskId,Text=text});
     Write(day,rows);
     return true;
    }
   }
  }
 }
}
