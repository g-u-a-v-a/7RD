using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WhaleDesk {
 // Prepare all replacements before publishing. Hold the desktop and recall locks
 // through rollback. Delete the conversation last, without creating .bak files.
 internal sealed class RoomDeletion {
  sealed class Change {
   internal string Path;
   internal byte[] Before,After;
  }
  readonly List<Change> changes=new List<Change>();
  // File.Exists also returns false on access errors. Never treat those as empty stores.
  internal static bool Present(string path){
   try{
    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
    return true;
   }catch(FileNotFoundException){return false;}
    catch(DirectoryNotFoundException){return false;}
  }
  internal void Include(string path,byte[] after=null){
   SecureFiles.SingleLink(path);
   if((File.GetAttributes(path)&FileAttributes.ReadOnly)!=0)throw new IOException();
   changes.Add(new Change{Path=path,Before=File.ReadAllBytes(path),After=after});
  }
  internal void Json(string path,object value){
   Include(path,Encoding.UTF8.GetBytes(Storage.Json().Serialize(value)));
  }
  static void Publish(string path,byte[] bytes){
   if(bytes==null){File.Delete(path);return;}
   string temp=path+".delete-"+Guid.NewGuid().ToString("N");
   var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
   try{
    using(output){output.Write(bytes,0,bytes.Length);output.Flush(true);}
    if(File.Exists(path))File.Replace(temp,path,null);
    else File.Move(temp,path);
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  internal void Commit(){
   int n=0;
   try{
    foreach(var c in changes){
     if(!File.ReadAllBytes(c.Path).SequenceEqual(c.Before))throw new IOException();
     Publish(c.Path,c.After);
     n++;
    }
   }catch{
    var errors=new List<Exception>();
    while(n>0){
     var c=changes[--n];
     try{Publish(c.Path,c.Before);}catch(Exception ex){errors.Add(ex);}
    }
    if(errors.Count!=0)throw new AggregateException(errors);
    throw;
   }
  }
 }

 public partial class MemoryStore {
  // Use the live service instance so a subsequent explicit note cannot restore deleted facts.
  internal void RemoveRoom(Guid room,RoomDeletion plan,Action commit){
   lock(gate)lock(SecureFiles.Gate){
    if(readOnly || path!=Path.Combine(Storage.Root,"auto-memory.json"))throw new InvalidDataException();
    if(!RoomDeletion.Present(path)&&(data.AllFacts().Any()||data.Pending.Count!=0))throw new IOException();
    MemoryDocument next=null;
    foreach(string file in new[]{path,path+".bak",path+".tmp"}){
     if(!RoomDeletion.Present(file))continue;
     var doc=SecureFiles.Load<MemoryDocument>(file);
     if(file==path && Storage.Json().Serialize(doc)!=Storage.Json().Serialize(data))throw new IOException();
     Predicate<string> belongs=id=>{Guid g;return Guid.TryParse(id,out g)&&g==room;};
     var seen=new HashSet<string>(doc.AllFacts().Where(f=>belongs(f.ConversationId)).Select(f=>f.SourceId));
     seen.Remove(null);
     int removed=doc.Facts.RemoveAll(f=>belongs(f.ConversationId))+
      doc.Explicit.RemoveAll(f=>belongs(f.ConversationId))+doc.Pending.RemoveAll(j=>belongs(j.ConversationId));
     if(removed==0)continue;
     seen.ExceptWith(doc.AllFacts().Select(f=>f.SourceId));
     doc.Seen.RemoveAll(seen.Contains);
     doc.Revision++;
     plan.Json(file,doc);
     if(file==path)next=doc;
    }
    commit();
    if(next!=null)data=next;
   }
  }
 }

 internal sealed partial class ChatRoomStore {
  internal void RemoveDesktopRoom(Guid room,RoomDeletion plan,Action commit){
   using(Lock(FileMode.Open)){
    SecureFiles.SingleLink(PathOf(Catalog));
    var catalog=Rooms();
    if(RoomDeletion.Present(PathOf(RecallKey)))SecureFiles.SingleLink(PathOf(RecallKey));
    // A failed earlier publication may have left a mixed-room encrypted journal.
    // Do not discard it or report a successful cleanup.
    if(Directory.EnumerateFiles(root,RecallKey+".*.tmp").Any())throw Damage(RecallKey);
    var j=JournalRead();
    // Schema 1 addresses entries by one-based array position. Compact in
    // chronological order and translate all three types of reference together.
    if(j.Items.Any(r=>r.Room==room)){
     j.Items.RemoveAll(r=>r.Room==room&&r.Scope==ContextScope.Room);
     var versions=new Dictionary<int,int>{{0,0}};
     foreach(var r in j.Items){
      versions.Add(r.Version,versions.Count);
      r.Version=versions[r.Version];
      if(r.Room==room){
       // Keep promoted desktop entries manageable after their parent disappears.
       r.Room=Guid.Empty;
       if(!versions.ContainsKey(r.Parent))r.Parent=0;
      }
      r.Parent=versions[r.Parent];
      r.Replaces=versions[r.Replaces];
      r.Overrides=versions[r.Overrides];
     }
     if(!ValidJournal(j))throw Damage(RecallKey);
     plan.Include(PathOf(RecallKey),Encode(RecallKey,j));
    }
    if(catalog.Rooms.RemoveAll(x=>x.Id==room)>0)plan.Include(PathOf(Catalog),Encode(Catalog,catalog));
    string prefix=room.ToString("N")+".";
    foreach(string file in Directory.GetFiles(root,prefix+"*")){
     string key=Path.GetFileName(file);
     long first;
     if(key==Tail(room)||key==SummaryKey(room)||
        (Int64.TryParse(Path.GetFileNameWithoutExtension(key).Substring(prefix.Length),out first)&&key==Frozen(room,first)))
      plan.Include(file);
     else throw new InvalidDataException();
    }
    commit();
   }
  }
 }

 internal sealed partial class DesktopSessions {
  internal void DeleteArchived(Conversation chat,MemoryStore memory){
   ChannelScope.DesktopWrite();
   Guid room;
   if(ReadOnly||!Chats.Contains(chat)||!Guid.TryParse(chat.Id,out room)||room==Guid.Empty||
      !Archived(chat)||Chats.Count(c=>Guid.Parse(c.Id)==room)!=1)throw new InvalidOperationException();
   var plan=new RoomDeletion();
   memory.RemoveRoom(room,plan,()=>{
    string file=SecureFiles.Inside(Storage.Root,Path.Combine("Chats",chat.Id+".json"));
    foreach(string suffix in new[]{".bak",".tmp",""}){
     string source=file+suffix;
     if(suffix!=""&&!RoomDeletion.Present(source))continue;
     var record=SecureFiles.Load<Conversation>(source,64*1024*1024);
     if(record==null||record.Id!=chat.Id||record.Messages==null)throw new InvalidDataException();
     if(suffix!="")plan.Include(source);
    }
    var next=new Dictionary<string,Preference>(preferences);
    next.Remove(chat.Id);
    foreach(string p in new[]{path+".bak",path+".tmp",path}){
     if(p!=path&&!RoomDeletion.Present(p))continue;
     var saved=SecureFiles.Load<Dictionary<string,Preference>>(p);
     if(p==path&&Storage.Json().Serialize(saved)!=Storage.Json().Serialize(preferences))throw new IOException();
     if(saved.Remove(chat.Id))plan.Json(p,saved);
    }
    Action finish=()=>{plan.Include(file);plan.Commit();};
    string root=DesktopRecall.DirectoryPath;
    SecureFiles.NoLinks(root);
    if(RoomDeletion.Present(root)){
     SecureFiles.NoLinks(Path.Combine(root,"store.lock"));
     SecureFiles.NoLinks(Path.Combine(root,"rooms.bin"));
     new ChatRoomStore(root,false).RemoveDesktopRoom(room,plan,finish);
    }else finish();
    preferences=next;
    Chats.Remove(chat);
    created.Remove(chat.Id);
   });
  }
 }
}
