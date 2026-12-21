// Compiled only by Tests/Run-ChatRoomsS4.ps1. No application data discovery.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Row = System.Collections.Generic.Dictionary<string,object>;

namespace WhaleDesk {
 internal sealed class LegacyEvidence {
  internal Guid Main;
  internal readonly Dictionary<string,RoomSource> Origins=new Dictionary<string,RoomSource>();
  internal readonly Dictionary<string,long> Times=new Dictionary<string,long>();
  internal bool PrivateModeA;
  internal static string Key(Guid chat,Guid id) { return chat.ToString("N")+"/"+id.ToString("N"); }
 }

 internal sealed class MigrationReport {
  internal int Files,Chats,Messages,DiscordChats,DiscordMessages,Unknown,MissingTime,
   TooLong,Damaged,Unsupported,Duplicates,HeldChats,HeldMessages,Segments,Eligible;
  internal bool Blocked;
  internal string Fingerprint,TargetDigest;
  public override string ToString() {
   return String.Format("來源檔 {0}，可辨識對話 {1}，訊息槽位 {2}\nDiscord 整室排除 {3} 室 / {4} 則，待決 {5} 室 / {6} 則\n來源不明 {7}（待 Master 決定），缺時間 {8}，超長 {9}，損壞 {10}，不支援 {11}，重複 {12}\n可匯入 {13} 則，預估 {14} 段，{15}",
    Files,Chats,Messages,DiscordChats,DiscordMessages,HeldChats,HeldMessages,Unknown,MissingTime,
    TooLong,Damaged,Unsupported,Duplicates,Eligible,Segments,Blocked?"禁止執行":"僅限已確認的完整對話");
  }
 }

 internal sealed class ChatRoomMigration {
  sealed class Chat {
   internal Guid Id,Room;
   internal string Title;
   internal List<RoomMessage> Items=new List<RoomMessage>();
  }
  sealed class Plan {
   internal MigrationReport Report=new MigrationReport();
   internal List<Chat> Chats=new List<Chat>();
  }
  readonly string root,source,target,pending,done,undo,approvedTree;
  readonly LegacyEvidence evidence;
  internal Action<string> Checkpoint;
  internal ChatRoomMigration(string sandbox,LegacyEvidence proof,string syntheticDigest) {
   root=sandbox;
   source=Path.Combine(root,"Chats");
   target=Path.Combine(root,"Rooms");
   pending=Path.Combine(root,"pending");
   done=Path.Combine(root,"committed");
   undo=Path.Combine(root,"undo");
   evidence=proof;
   approvedTree=syntheticDigest;
  }
  static void Require(bool ok) { if(!ok) throw new InvalidDataException("S4 check failed"); }
  static string Hash(byte[] data) {
   using(var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(data));
  }
  static string Hash(string value) { return Hash(new UTF8Encoding(false,true).GetBytes(value)); }
  static void Plain(string path) { Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0); }
  // Include empty directories, relative names and every byte, including .tmp and .bak.
  internal static string Tree(string path) {
   Plain(path);
   var lines=new StringBuilder();
   foreach(string entry in Directory.GetFileSystemEntries(path).OrderBy(x=>x,StringComparer.Ordinal)) {
    Plain(entry);
    bool dir=Directory.Exists(entry);
    lines.Append(dir?"D":"F").Append(Hash(Path.GetFileName(entry)))
     .Append(dir?Tree(entry):Hash(File.ReadAllBytes(entry)));
   }
   return Hash(lines.ToString());
  }
  static void Copy(string from,string to) {
   Plain(from);
   Require(!Directory.Exists(to));
   Directory.CreateDirectory(to);
   foreach(string file in Directory.GetFiles(from)) {
    Plain(file);
    File.Copy(file,Path.Combine(to,Path.GetFileName(file)));
   }
   foreach(string dir in Directory.GetDirectories(from)) Copy(dir,Path.Combine(to,Path.GetFileName(dir)));
  }
  static string Field(Row row,string name) {
   object value;
   return row!=null && row.TryGetValue(name,out value) ? value as string : null;
  }
  static bool ValidId(Row row,out Guid id) {
   return Guid.TryParse(Field(row,"Id"),out id) && id!=Guid.Empty;
  }
  static bool Discord(string value) { return String.Equals(value,"discord",StringComparison.OrdinalIgnoreCase); }
  static bool Extra(Row row,params string[] allowed) {
   return row.Any(p=>p.Value!=null && !allowed.Contains(p.Key));
  }
  static bool Flag(Row row,string key) {
   return row.ContainsKey(key) && !Object.Equals(row[key],false);
  }
  static void Privacy(Row row,MigrationReport r) {
   if(row!=null && row.Keys.Any(k=>k.IndexOf("private",StringComparison.OrdinalIgnoreCase)>=0)) r.Blocked=true;
  }
  Plan Scan() {
   var plan=new Plan();
   var r=plan.Report;
   if(evidence.PrivateModeA) { r.Blocked=true; return plan; }
   Plain(root);
   string digest=Tree(source);
   Require(digest==approvedTree);
   var seen=new HashSet<Guid>();
   var json=new JavaScriptSerializer { MaxJsonLength=64*1024*1024 };
   foreach(string path in Directory.GetFiles(source,"*.json").OrderBy(x=>x,StringComparer.Ordinal)) {
    r.Files++;
    Row row;
    try { row=json.DeserializeObject(File.ReadAllText(path,new UTF8Encoding(false,true))) as Row; }
    catch(ArgumentException) { r.Damaged++; continue; }
    catch(InvalidOperationException) { r.Damaged++; continue; }
    Privacy(row,r);
    object raw;
    if(row==null || !row.TryGetValue("Messages",out raw) || !(raw is object[])) { r.Damaged++; continue; }
    var rows=((object[])raw).Select(x=>x as Row).ToArray();
    r.Chats++; r.Messages+=rows.Length;
    var chat=new Chat { Title=Field(row,"Title") };
    Guid fileId;
    bool hold=false, discord=Discord(Field(row,"Source"));
    if(!ValidId(row,out chat.Id) || !Guid.TryParse(Path.GetFileNameWithoutExtension(path),out fileId) || fileId!=chat.Id) {
     hold=true; r.Damaged++;
    } else if(!seen.Add(chat.Id)) { r.Duplicates++; r.Blocked=true; }
    if(String.IsNullOrWhiteSpace(chat.Title) || chat.Title.Length>128 || chat.Title.Trim()!=chat.Title ||
       Extra(row,"Id","Title","Updated","Messages","Source") || rows.Length==0) {
     hold=true; r.Unsupported++;
    }
    bool ambiguous=row.ContainsKey("Source") && row["Source"]!=null && !discord;
    var ids=new HashSet<Guid>();
    foreach(var m in rows) {
     Privacy(m,r);
     string marker=Field(m,"Source"), role=Field(m,"Role"), text=Field(m,"Text");
     Guid id;
     bool valid=ValidId(m,out id);
     string key=LegacyEvidence.Key(chat.Id,id);
     RoomSource origin;
     evidence.Origins.TryGetValue(key,out origin);
     if(Discord(marker) || origin==RoomSource.Discord) discord=true;
     else if(ambiguous || (m!=null && m.ContainsKey("Source") && m["Source"]!=null) ||
             (origin!=RoomSource.DesktopUser && origin!=RoomSource.DesktopAssistant)) {
      r.Unknown++; hold=true;
     } else if(role!=(origin==RoomSource.DesktopUser?"user":"assistant")) {
      r.Damaged++; hold=true;
     }
     long ticks;
     if(!evidence.Times.TryGetValue(key,out ticks) || ticks<=0 || ticks>DateTime.MaxValue.Ticks) {
      r.MissingTime++; hold=true;
     }
     if(!valid || String.IsNullOrEmpty(text)) { r.Damaged++; hold=true; }
     else if(!ids.Add(id)) { r.Duplicates++; hold=true; }
     if(text!=null && text.Length>32768) { r.TooLong++; hold=true; }
     if(m!=null && (Extra(m,"Id","Role","Text","Source","Incomplete","LaunchProcessId") ||
        Flag(m,"Incomplete") || (m.ContainsKey("LaunchProcessId") && !Object.Equals(m["LaunchProcessId"],0)) ||
        (marker!=null && !Discord(marker)) || (m.ContainsKey("Source") && m["Source"]!=null && marker==null))) {
      r.Unsupported++; hold=true;
     }
     chat.Items.Add(new RoomMessage { Id=id,Source=origin,Text=text,UtcTicks=ticks });
    }
    if(discord) { r.DiscordChats++; r.DiscordMessages+=rows.Length; }
    else if(hold) { r.HeldChats++; r.HeldMessages+=rows.Length; }
    else {
     plan.Chats.Add(chat);
     r.Eligible+=rows.Length;
     r.Segments+=(rows.Length+ChatRoomStore.Capacity-1)/ChatRoomStore.Capacity;
    }
   }
   if(plan.Chats.Count(c=>c.Id==evidence.Main)!=1) r.Blocked=true;
   r.Fingerprint=Hash(digest+evidence.Main.ToString("N")+String.Join("",plan.Chats.Select(c=>
    c.Id.ToString("N")+String.Join("",c.Items.Select(ItemHash))))+r.ToString());
   return plan;
  }
  static string ItemHash(RoomMessage m) {
   return Hash(m.Id.ToString("N")+"|"+m.Source+"|"+m.UtcTicks+"|"+m.Text);
  }
  internal MigrationReport DryRun() {
   var report=Scan().Report;
   if(!report.Blocked) {
    // An interrupted swap will restore this tree before attempting a fresh import.
    string original=new[]{pending,undo}.Select(x=>Path.Combine(x,"original")).FirstOrDefault(Directory.Exists);
    report.TargetDigest=Tree(original ?? target);
   }
   return report;
  }


  void Hit(string point) { if(Checkpoint!=null) Checkpoint(point); }
  FileStream Lock() {
   return new FileStream(Path.Combine(root,"migration.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
  }
  static void Record(string folder,string name,params string[] lines) {
   using(var file=new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
    var bytes=Encoding.UTF8.GetBytes(String.Join("\n",lines));
    file.Write(bytes,0,bytes.Length);
    file.Flush(true);
   }
  }
  static string[] Read(string folder,string name) { return File.ReadAllLines(Path.Combine(folder,name)); }
  static void Verify(Plan plan,string path,string journal) {
   var store=new ChatRoomStore(path);
   var rooms=store.ListRooms(false);
   var map=Read(journal,"mapping");
   Require(map.Length==plan.Chats.Count);
   var seen=new HashSet<Guid>();
   foreach(var chat in plan.Chats) {
    string prefix=chat.Id.ToString("N")+" ";
    Guid room=Guid.ParseExact(map.Single(x=>x.StartsWith(prefix,StringComparison.Ordinal)).Substring(prefix.Length),"N");
    Require(seen.Add(room) && (room==Guid.Empty)==(chat.Room==Guid.Empty));
    Require(rooms.Single(x=>x.Id==room).Name==(room==Guid.Empty?"主聊天室":chat.Title));
    var actual=store.Range(room,1,long.MaxValue);
    Require(actual.Length==chat.Items.Count);
    for(int i=0;i<actual.Length;i++)
     Require(actual[i].Sequence==i+1 && ItemHash(actual[i])==ItemHash(chat.Items[i]));
   }
  }
  void Archive(string txn) {
   Directory.Move(txn,Path.Combine(root,"restored-"+Guid.NewGuid().ToString("N")));
  }
  // original exists only after the complete backups and prepared tree were verified.
  void Restore(string txn) {
   string original=Path.Combine(txn,"original");
   if(Directory.Exists(original)) {
    string expected=Read(txn,"backup")[3];
    Require(Tree(original)==expected);
    if(Directory.Exists(target)) Directory.Move(target,Path.Combine(txn,"withdrawn"));
    Directory.Move(original,target);
    Require(Tree(target)==expected);
   }
   Archive(txn);
  }
  void Recover() {
   if(Directory.Exists(undo)) Restore(undo);
   if(Directory.Exists(pending)) Restore(pending);
  }
  internal void Rollback(bool confirmed) {
   Require(confirmed && !evidence.PrivateModeA);
   using(Lock()) {
    if(Directory.Exists(undo) || Directory.Exists(pending)) { Recover(); return; }
    Require(Directory.Exists(done) && Tree(target)==Read(done,"published")[0]);
    Require(Tree(Path.Combine(done,"original"))==Read(done,"backup")[3]);
    Directory.Move(done,undo);
    Restore(undo);
   }
  }
  internal int Execute(MigrationReport reviewed,bool confirmed) {
   Require(confirmed && reviewed!=null && !reviewed.Blocked && !evidence.PrivateModeA);
   using(Lock()) {
    Recover();
    var plan=Scan();
    Require(!plan.Report.Blocked && plan.Report.Fingerprint==reviewed.Fingerprint &&
     Tree(target)==reviewed.TargetDigest);
    foreach(var chat in plan.Chats) chat.Room=chat.Id==evidence.Main ? Guid.Empty : chat.Id;
    if(Directory.Exists(done)) {
     Require(Read(done,"backup")[4]==reviewed.Fingerprint && Tree(target)==Read(done,"published")[0]);
     Verify(plan,target,done);
     return 0;
    }
    Directory.CreateDirectory(pending);
    try {
     string old=Path.Combine(pending,"source-copy"), before=Path.Combine(pending,"target-copy");
     string stage=Path.Combine(pending,"stage");
     string baseline=reviewed.TargetDigest;
     Copy(source,old);
     Hit("before-target-backup");
     Copy(target,before);
     Require(Tree(old)==approvedTree && Tree(before)==baseline);
     Record(pending,"backup","source-copy",approvedTree,"target-copy",baseline,reviewed.Fingerprint);
     Copy(before,stage);
     var store=new ChatRoomStore(stage);
     Require(store.Recent(Guid.Empty,1).Length==0);
     foreach(var chat in plan.Chats) {
      if(chat.Id!=evidence.Main) chat.Room=store.Create(chat.Title);
      foreach(var m in chat.Items) store.Import(chat.Room,m.Source,m.Text,m.Id,m.UtcTicks);
     }
     Record(pending,"mapping",plan.Chats.Select(c=>c.Id.ToString("N")+" "+c.Room.ToString("N")).ToArray());
     Verify(plan,stage,pending);
     Record(pending,"published",Tree(stage));
     Require(Tree(source)==approvedTree && Tree(target)==baseline);
     Directory.Move(target,Path.Combine(pending,"original"));
     Hit("between-renames");
     Directory.Move(stage,target);
     Hit("before-verify");
     Verify(plan,target,pending);
     Require(Tree(target)==Read(pending,"published")[0] && Tree(source)==approvedTree);
     Directory.Move(pending,done);
     return plan.Report.Eligible;
    } catch {
     try { Restore(pending); }
     catch { throw new IOException("S4 還原未完成，保留備份，請停止操作"); }
     throw new IOException("S4 中止，目標維持或已還原至執行前狀態");
    }
   }
  }
 }
}
