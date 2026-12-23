using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace WhaleDesk {
 internal static class DesktopRecall {
  internal static string DirectoryPath {get{return Path.Combine(Storage.Root,"DesktopRecall");}}
  internal static ChatRoomStore Open(){
   ChannelScope.DesktopWrite();
   return new ChatRoomStore(DirectoryPath);
  }
  internal static string Identity(MemoryFact fact){
   return SecureFiles.HashText(Storage.Json().Serialize(new[]{fact.Key,fact.ConversationId,fact.SourceId,fact.Text.Trim()}));
  }
  internal static string Context(Conversation chat,string query,out bool suppressed,bool legacyOnly=false){
   ChannelScope.DesktopRead();
   suppressed=true;
   Guid room;
   if(ChannelScope.IsPrivateQuestion || !Guid.TryParse(chat.Id,out room))return "";
   if(!Directory.Exists(DirectoryPath))return MemoryStore.Context(query,out suppressed,null,room);
   try{
    var db=new ChatRoomStore(DirectoryPath);
    HashSet<string> imported;
    var journal=db.DesktopHistory(out imported);
    if(journal.Length==0 && imported.Count==0)return MemoryStore.Context(query,out suppressed,null,room);
    string legacy=MemoryStore.Context(query,out suppressed,fact=>imported.Contains(Identity(fact)),room);
    if(legacyOnly)return legacy;
    if(suppressed)return "";
    var budget=new RoomContext{Room=room,MemoryBudget=RoomContextBuilder.MemoryTarget};
    var selected=RecallReader.Select(journal,room);
    var fallback=legacy.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
     .Select(line=>new ContextItem(ContextScope.DesktopShared,null,RoomSource.DesktopUser,false,line));
    new RoomContextBuilder(db,"").AddMemories(budget,selected.Concat(fallback));
    return String.Join("\n",budget.Memories.Select(m=>m.Text));
   }catch(Exception e){
    if(e is OutOfMemoryException)throw;
    Storage.Warning="長期記憶暫時無法讀取，本輪略過背景。";
    suppressed=true;return "";
   }
  }
 }

 internal sealed partial class ChatRoomStore {
  // Only register the existing GUID. Never copy a conversation or open S4 data.
  void RegisterDesktopRoom(Guid room){
   var d=Rooms();
   if(d.Rooms.Any(x=>x.Id==room))return;
   var info=new RoomInfo{Id=room,Name="副室 "+room.ToString("N").Substring(0,8)};
   if(!File.Exists(PathOf(Tail(room))))Initialize(info);
   d.Rooms.Add(info);
   Save(Catalog,d,true);
  }
  internal Recall[] DesktopHistory(){
   HashSet<string> ignored;
   return DesktopHistory(out ignored);
  }
  internal Recall[] DesktopHistory(out HashSet<string> imported){
   ChannelScope.DesktopRead();
   using(Lock()){
    var j=JournalRead();
    imported=new HashSet<string>(j.Excluded);
    imported.UnionWith(j.Items.Where(x=>x.ImportId!=null).Select(x=>x.ImportId));
    return j.Items.ToArray();
   }
  }
  internal int ExtractDesktop(Conversation chat){
   ChannelScope.DesktopWrite();
   var room=Guid.Parse(chat.Id);
   using(Lock()){
    RegisterDesktopRoom(room);
    Writable(room);
    var j=JournalRead();
    int before=j.Items.Count;
    foreach(var m in chat.Messages.Skip(Math.Max(0,chat.Messages.Count-Capacity))){
     Guid id;
     if(m.Role!="user" || m.Incomplete || !String.IsNullOrEmpty(m.Source) ||
        !String.IsNullOrEmpty(m.ImageId) || !Guid.TryParse(m.Id,out id) || id==Guid.Empty)continue;
     foreach(var r in RecallRules.Extract(new RoomMessage{Text=m.Text,Source=RoomSource.DesktopUser})){
      if(j.Items.Any(x=>x.Room==room && x.DesktopMessage==id.ToString("N") && x.Text==r.Text))continue;
      r.Room=room;r.DesktopMessage=id.ToString("N");
      r.Scope=room==Guid.Empty?ContextScope.DesktopShared:ContextScope.Room;
      var prior=Existing(j,r);
      if(prior==null || prior.Text!=r.Text)Register(j,r,RecallState.Candidate);
     }
    }
    if(before!=j.Items.Count)JournalSave(j);
    return j.Items.Count-before;
   }
  }

  internal int ImportS1(IEnumerable<Conversation> chats,out int skipped,out int repeated){
   ChannelScope.DesktopWrite();
   var source=new MemoryStore(Storage.Root);
   if(source.Warning.Length!=0)throw new InvalidDataException();
   var snapshot=source.Snapshot();
   var known=chats.ToLookup(c=>Guid.Parse(c.Id));
   var entries=MemoryNotes.ReadChecked().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
    .Select(line=>new MemoryFact{Key="manual",Text=line}).Concat(snapshot.AllFacts());
   skipped=repeated=0;
   using(Lock()){
    var j=JournalRead();
    int before=j.Items.Count;
    int blocked=j.Excluded.Count;
    var seen=new HashSet<string>(j.Items.Select(x=>x.ImportId));
    var excluded=new HashSet<string>(j.Excluded);
    foreach(var f in entries){
     string text=f.Text.Trim();
     string identity=DesktopRecall.Identity(f);
     if(excluded.Contains(identity)){skipped++;continue;}
     if(seen.Contains(identity)){repeated++;continue;}
     bool manual=f.Key=="manual",explicitNote=f.Key.StartsWith("explicit:",StringComparison.Ordinal);
     Guid room=Guid.Empty,msg=Guid.Empty;
     bool located=!manual && Guid.TryParse(f.ConversationId,out room) && known[room].Count()==1;
     bool linked=Guid.TryParse(f.SourceId,out msg) && msg!=Guid.Empty;
     var matches=located && linked?known[room].Single().Messages.Where(m=>{
      Guid id;return Guid.TryParse(m.Id,out id) && id==msg;
     }).ToArray():new Message[0];
     if(matches.Any(m=>m.Role!="user" || m.Incomplete || !String.IsNullOrEmpty(m.Source) || !String.IsNullOrEmpty(m.ImageId))){
      // Retain only an exclusion fingerprint so S1 fallback cannot re-inject a non-desktop record.
      excluded.Add(identity);j.Excluded.Add(identity);skipped++;continue;
     }
     if(!RecallRules.Safe(text)){skipped++;continue;}
     if(!located)room=Guid.Empty; // review inbox, never infer a source
     string origin=manual?"S1 人工筆記":explicitNote?"S1 明確記住":"S1 既有事實";
     if(!manual)origin+=located?" · 室 "+room.ToString("N"):" · 來源室不明，確認後桌面共用";
     if(!manual)origin+=matches.Length==1?" · 訊息 "+msg.ToString("N"):" · 原訊息不明";
     var match=RecallRules.Extract(new RoomMessage{Text=text,Source=RoomSource.DesktopUser}).FirstOrDefault(x=>x.Text==text);
     string topic=f.Key=="language"?"語言":f.Key=="occupation"?"職業":MemoryPolicy.Label(f.Key);
     if(manual || explicitNote)topic=match!=null?match.Topic:"筆記 "+identity.Substring(0,12);
     if(f.Edited)origin+=" · 已人工修正";
     seen.Add(identity);
     RegisterDesktopRoom(room);
     Register(j,new Recall{Room=room,Scope=room==Guid.Empty?ContextScope.DesktopShared:ContextScope.Room,
      ImportId=identity,Origin=origin,Text=text,Topic=topic,Kind=match==null?RecallKind.Fact:match.Kind,
      Method=RecallMethod.Manual},RecallState.Candidate);
    }
    if(before!=j.Items.Count || blocked!=j.Excluded.Count)JournalSave(j);
    return j.Items.Count-before;
   }
  }
 }
}
