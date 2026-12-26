using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal enum RoomSource { Unknown, DesktopUser, DesktopAssistant, Discord }
 internal sealed class RoomInfo {
  public Guid Id;
  public string Name;
  public bool Archived;
  public bool IsMain { get { return Id == Guid.Empty; } }
 }
 internal class RoomMessage {
  public Guid Id;
  public long Sequence;
  public RoomSource Source;
  public long UtcTicks;
  public string Text;
 }

 // The mutable tail doubles as the index. All earlier blocks are immutable.
 internal sealed partial class ChatRoomStore {
  internal const int Capacity = 64;
  const string Catalog = "rooms.bin";
  readonly string root;
  internal int SegmentReads { get; private set; }
  internal Action<string> BeforePublish { get; set; } // fault injection after durable temp write

  sealed class DirectoryData {
   public int Version;
   public List<RoomInfo> Rooms;
  }
  sealed class Block<T> where T:RoomMessage {
   public int Version;
   public long First;
   public List<T> Items;
  }
  internal ChatRoomStore(string directory) : this(directory,true) {}
  internal ChatRoomStore(string directory,bool initialize) {
   root = Path.GetFullPath(directory);
   if (!initialize) {
    // Existing stores only. Never repair or bootstrap a catalog on a mobile read.
    using (Lock(FileMode.Open)) Rooms();
    return;
   }
   Directory.CreateDirectory(root);
   using (Lock()) {
    if (!File.Exists(PathOf(Catalog))) {
     if (Directory.EnumerateFiles(root, "*.bin").Any(f=>Path.GetFileName(f)!=Tail(Guid.Empty)))
      throw new InvalidDataException("Missing room catalog");
     var main = new RoomInfo { Id = Guid.Empty, Name = "主聊天室" };
     if (!File.Exists(PathOf(Tail(main.Id)))) Initialize(main);
     else if (Load(Tail(main.Id),0).Items.Count!=0) throw Damage(Catalog);
     Save(Catalog, new DirectoryData { Version=1, Rooms=new List<RoomInfo>{main} }, false);
    }
    Rooms();
   }
  }
  FileStream Lock(FileMode mode=FileMode.OpenOrCreate) {
   return new FileStream(PathOf("store.lock"), mode, FileAccess.ReadWrite, FileShare.None);
  }
  string PathOf(string key) { return Path.Combine(root,key); }
  static string Tail(Guid id) { return id.ToString("N") + ".tail.bin"; }
  static string Frozen(Guid id,long first) { return id.ToString("N")+"."+first.ToString(System.Globalization.CultureInfo.InvariantCulture)+".bin"; }
  static byte[] Context(string key) { return Encoding.UTF8.GetBytes("Sunday.Rooms/"+key); }
  static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength=16*1024*1024 }; }
  static InvalidDataException Damage(string key) { return new InvalidDataException("Unreadable room data: "+key); }

  T Read<T>(string key, Func<T,bool> valid) {
   try {
    byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(PathOf(key)),Context(key),DataProtectionScope.CurrentUser);
    T value = Json().Deserialize<T>(Encoding.UTF8.GetString(data));
    if (valid(value)) return value;
   } catch (Exception e) {
    if (e is OutOfMemoryException) throw;
    // Never include serializer exceptions (they may echo plaintext).
   }
   throw Damage(key);
  }
  static byte[] Encode(string key,object value) {
   return ProtectedData.Protect(Encoding.UTF8.GetBytes(Json().Serialize(value)),Context(key),DataProtectionScope.CurrentUser);
  }
  void Save(string key,object value,bool replace) {
   byte[] data=Encode(key,value);
   string path=PathOf(key), temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   using (var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
    file.Write(data,0,data.Length);
    file.Flush(true);
   }
   if (BeforePublish!=null) BeforePublish(key);
   if (replace) File.Replace(temp,path,null);
   else File.Move(temp,path);
  }
  DirectoryData Rooms() {
   return Read<DirectoryData>(Catalog,d=>d.Version==1 && d.Rooms[0].IsMain && !d.Rooms[0].Archived &&
    d.Rooms.All(r=>!String.IsNullOrWhiteSpace(r.Name)) && d.Rooms.Select(r=>r.Id).Distinct().Count()==d.Rooms.Count);
  }
  static RoomInfo Find(DirectoryData d,Guid id) {
   var room=d.Rooms.FirstOrDefault(r=>r.Id==id);
   if (room==null) throw new KeyNotFoundException("Unknown room");
   return room;
  }
  internal RoomInfo[] ListRooms(bool archived) {
   using (Lock()) return Rooms().Rooms.Where(r=>r.Archived==archived).ToArray();
  }
  static string Name(string name) {
   if (String.IsNullOrWhiteSpace(name) || name.Length>128) throw new ArgumentException("Invalid room name");
   return name.Trim();
  }
  void Initialize(RoomInfo room) {
   Save(Tail(room.Id),new Block<RoomMessage> { Version=1,First=1,Items=new List<RoomMessage>() },false);
  }
  internal Guid Create(string name) {
   using (Lock()) {
    var d=Rooms();
    var room=new RoomInfo { Id=Guid.NewGuid(),Name=Name(name) };
    Initialize(room);
    d.Rooms.Add(room);
    Save(Catalog,d,true);
    return room.Id;
   }
  }
  void Change(Guid id,Action<RoomInfo> edit) {
   if (id==Guid.Empty) throw new InvalidOperationException("Main room is fixed");
   using (Lock()) {
    var d=Rooms();
    edit(Find(d,id));
    Save(Catalog,d,true);
   }
  }
  internal void Rename(Guid id,string name) { Change(id,r=>r.Name=Name(name)); }
  internal void Archive(Guid id,bool archived) { Change(id,r=>r.Archived=archived); }

  static bool Desktop(RoomSource source) {
   return source==RoomSource.DesktopUser || source==RoomSource.DesktopAssistant;
  }
  Block<RoomMessage> Load(string key,long expected) { return Load<RoomMessage>(key,expected,m=>Desktop(m.Source)); }
  Block<T> Load<T>(string key,long expected,Func<T,bool> allowed) where T:RoomMessage {
   SegmentReads++;
   return Read<Block<T>>(key,b=>b.Version==1 && b.First>=1 && (b.First-1)%Capacity==0 &&
    (expected==0 || (b.First==expected && b.Items.Count==Capacity)) &&
    b.Items.Count<=Capacity && (b.First==1 || b.Items.Count>0) &&
    b.Items.Select((m,i)=>m.Sequence==b.First+i && m.Id!=Guid.Empty && allowed(m) &&
     m.UtcTicks>0 && m.Text!=null).All(ok=>ok));
  }
  void Freeze(Guid id,Block<RoomMessage> block) {
   string key=Frozen(id,block.First);
   if (!File.Exists(PathOf(key))) Save(key,block,false);
   // A crash after freeze but before tail replacement leaves an exact duplicate.
   else if (Json().Serialize(Load(key,block.First))!=Json().Serialize(block)) throw Damage(key);
  }
  internal RoomMessage Append(Guid id,RoomSource source,string text,bool privateModeA) {
   return AppendCore(id,source,text,privateModeA,Guid.Empty,0);
  }
#if S4_PREVIEW
  internal void Import(Guid room,RoomSource source,string text,Guid legacyId,long utcTicks) {
   if (legacyId==Guid.Empty || utcTicks<=0 || utcTicks>DateTime.MaxValue.Ticks) throw new InvalidDataException();
   AppendCore(room,source,text,false,legacyId,utcTicks);
  }
#endif
  RoomMessage AppendCore(Guid id,RoomSource source,string text,bool privateModeA,Guid messageId,long ticks) {
   if (privateModeA || !Desktop(source)) throw new InvalidOperationException("Persistence denied");
   if (String.IsNullOrEmpty(text) || text.Length>32768) throw new ArgumentException("Invalid message length");
   using (Lock()) {
    if (Find(Rooms(),id).Archived) throw new InvalidOperationException("Archived room");
    var b=Load(Tail(id),0);
    long next=checked(b.First+b.Items.Count);
    if (b.Items.Count==Capacity) {
     Freeze(id,b);
     b=new Block<RoomMessage> { Version=1, First=next, Items=new List<RoomMessage>() };
    }
    var message=new RoomMessage { Id=messageId==Guid.Empty ? Guid.NewGuid() : messageId,Sequence=next,Source=source,Text=text,UtcTicks=ticks==0 ? DateTime.UtcNow.Ticks : ticks };
    b.Items.Add(message);
    Save(Tail(id),b,true);
    return message;
   }
  }
  internal RoomMessage[] Recent(Guid id,int count) {
   if (count<1) throw new ArgumentOutOfRangeException("count");
   return Query(id,1,long.MaxValue,count);
  }
  internal RoomMessage[] Range(Guid id,long first,long last) {
   if (first<1 || last<first) throw new ArgumentOutOfRangeException("first");
   return Query(id,first,last,0);
  }
  RoomMessage[] Query(Guid id,long first,long last,int recent) {
   return Query<RoomMessage>(id,first,last,recent,m=>Desktop(m.Source));
  }
  T[] Query<T>(Guid id,long first,long last,int recent,Func<T,bool> allowed) where T:RoomMessage {
   using (Lock()) {
    Find(Rooms(),id);
    var tail=Load(Tail(id),0,allowed);
    last=Math.Min(last,tail.First-1+tail.Items.Count);
    if (recent>0) first=Math.Max(1,last-recent+1);
    var result=new List<T>();
    for (long start=first-(first-1)%Capacity;start<=last && first<=last;start+=Capacity) {
     var block=start==tail.First ? tail : Load(Frozen(id,start),start,allowed);
     result.AddRange(block.Items.Where(m=>m.Sequence>=first && m.Sequence<=last));
     if (start==tail.First) break;
    }
    return result.ToArray();
   }
  }
 }
}
