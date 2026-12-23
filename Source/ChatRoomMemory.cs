using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WhaleDesk {
 internal enum RecallState { Candidate=1, Confirmed, Rejected, Superseded }
 internal enum RecallMethod { Extracted=1, Manual }
 internal enum RecallKind { Setting=1, Preference, Agreement, Fact }
 internal sealed class Recall {
  public int Version,Parent,Replaces,Overrides;
  public Guid Room;
  public long First,Last,CreatedUtc,UpdatedUtc;
  public string Topic,Text;
  public string ImportId,Origin,DesktopMessage;
  public ContextScope Scope;
  public RecallKind Kind;
  public RecallMethod Method;
  public RecallState State;
  internal bool Visible(Guid room){return Scope==ContextScope.DesktopShared || Room==room;}
 }

 // Extract verbatim clauses only. Do not try to infer facts from a model response.
 internal static class RecallRules {
  internal static bool Safe(string text){
   return MemoryPolicy.Eligible(text) && text.Length<=180 && text.Trim()==text &&
    !Regex.IsMatch(text,@"[\p{Cc}]|私人模式|私訊|Discord|不(?:要|用|可).*記|示例|範本|例句|假想|別保存",RegexOptions.IgnoreCase);
  }
  internal static IEnumerable<Recall> Extract(RoomMessage row){
   if(row.Source!=RoomSource.DesktopUser || !MemoryPolicy.Eligible(row.Text) ||
      Regex.IsMatch(row.Text,@"不|並非|也許|可能|暫時|暫用|這次|此次|這回|今天|明天|本週|這週|今晚|今日|現在先|剛才|以前|曾經|已經改|記住|示例|範本|例子|例句|假想|別人|他人|說過|別保存|禁止保存|勿記|不要|僅供|轉述|只是|嗎|是不是|還沒|沒有|並沒|未曾|並無|未必|沒說|不再|玩笑|幫我|請幫|[‘’'：:]|私人模式|私訊|Discord",RegexOptions.IgnoreCase))
    yield break;
   foreach(string clause in MemoryPolicy.Clauses(row.Text)){
    if(!Safe(clause))continue;
    string topic=null;
    RecallKind kind=RecallKind.Preference;
    if(MemoryPolicy.Matches("name",clause)){topic="稱呼";kind=RecallKind.Setting;}
    else if(Regex.IsMatch(clause,@"^(?:我的)?預設(?:時區|語言|單位)(?:是|為|設為).+")){
     topic=clause.Contains("時區")?"時區":clause.Contains("單位")?"單位":"語言";kind=RecallKind.Setting;
    }
    else if(Regex.IsMatch(clause,@"^(我偏好|我喜歡|我習慣|以後|之後|請一律|回覆一律|回答一律)")){
     if(MemoryPolicy.Matches("language",clause))topic="語言";
     else if(MemoryPolicy.Matches("answer_style",clause))topic="回答方式";
     else if(MemoryPolicy.Matches("image_previews",clause))topic="圖片呈現";
     else if(Regex.IsMatch(clause,@"^我(?:偏好|喜歡|習慣)[^，,]{2,}$"))
      topic=Regex.IsMatch(clause,@"咖啡|茶|飲料")?"飲品":"其他偏好";
    }
    else if(Regex.IsMatch(clause,@"^(?:我們約定|約定以後|我們說好)[，, ]?.{3,}$")){
     topic="約定";kind=RecallKind.Agreement;
    }
    else if(Regex.IsMatch(clause,@"^我(?:是|的工作是|的職業是).{2,}$") && MemoryPolicy.Matches("occupation",clause)){
     topic="職業";kind=RecallKind.Fact;
    }
    else if(Regex.IsMatch(clause,@"^我(?:的|使用|用)")){
     foreach(var key in new[]{"gpu","cpu","ram","os"})
      if(MemoryPolicy.Matches(key,clause)){topic=MemoryPolicy.Label(key);kind=RecallKind.Fact;break;}
    }
    if(topic!=null)yield return new Recall{Topic=topic,Kind=kind,Text=clause,First=row.Sequence,Last=row.Sequence,Method=RecallMethod.Extracted};
   }
  }
 }

 internal sealed partial class ChatRoomStore {
  internal const string RecallKey="room-memory.bin";
  sealed class Journal {
   public int Schema;
   public List<Recall> Items;
   public List<string> Excluded=new List<string>();
  }
  static bool ValidRecall(Recall r){
   Guid message;
   return r!=null && (r.DesktopMessage==null || (Guid.TryParseExact(r.DesktopMessage,"N",out message) && message!=Guid.Empty && r.First==0)) &&
    (r.ImportId==null || (r.ImportId.Length==64 && !String.IsNullOrEmpty(r.Origin) && r.First==0)) &&
    (RecallRules.Safe(r.Text) || MondaySeeds.ApprovedLanguage(r)) && RecallRules.Safe(r.Topic) && r.Topic.Length<=32 &&
    r.First>=0 && r.Last==r.First && (r.First>0 || r.Method==RecallMethod.Manual || !String.IsNullOrEmpty(r.DesktopMessage)) &&
    r.CreatedUtc>0 && r.CreatedUtc<=r.UpdatedUtc && r.UpdatedUtc<=DateTime.MaxValue.Ticks &&
    (r.Scope==ContextScope.Room || r.Scope==ContextScope.DesktopShared) &&
    Enum.IsDefined(typeof(RecallMethod),r.Method) && Enum.IsDefined(typeof(RecallKind),r.Kind) &&
    Enum.IsDefined(typeof(RecallState),r.State);
  }
  static bool ValidJournal(Journal j){
   if(j==null || j.Schema!=1 || j.Items==null || j.Excluded==null)return false;
   int index=0;
   var active=new HashSet<string>();
   foreach(var r in j.Items){
    if(!ValidRecall(r) || r.Version!=++index || r.Parent<0 || r.Parent>=index ||
       r.Replaces<0 || r.Replaces>=index)return false;
    if(r.Parent!=0){
     var p=j.Items[r.Parent-1];
     if(p.Room!=r.Room || p.First!=r.First || p.Topic!=r.Topic)return false;
    }
    if(r.Overrides!=0){
     if(r.Overrides<1 || r.Overrides>=index || r.Scope!=ContextScope.Room)return false;
     var shared=j.Items[r.Overrides-1];
     if(shared.Scope!=ContextScope.DesktopShared || shared.Topic!=r.Topic)return false;
    }
    if(r.Replaces!=0){
     var old=j.Items[r.Replaces-1];
     if(old.Topic!=r.Topic || old.State!=RecallState.Superseded || old.Scope!=r.Scope ||
        (r.Scope==ContextScope.Room && r.Room!=old.Room))return false;
    }
    if(r.State==RecallState.Confirmed && !active.Add((r.Scope==ContextScope.Room?r.Room.ToString("N"):"shared")+":"+r.Topic))return false;
   }
   return true;
  }
  Journal JournalRead(){
   ChannelScope.DesktopRead();
   return File.Exists(PathOf(RecallKey))?Read<Journal>(RecallKey,ValidJournal):new Journal{Schema=1,Items=new List<Recall>()};
  }
  void JournalSave(Journal j){
   ChannelScope.DesktopWrite();
   if(!ValidJournal(j))throw new InvalidDataException("記憶欄位或版本無效");
   Save(RecallKey,j,File.Exists(PathOf(RecallKey)));
  }
  static void Mark(Recall r,RecallState state){
   r.State=state;r.UpdatedUtc=Math.Max(r.CreatedUtc,DateTime.UtcNow.Ticks);
  }
  static Recall Register(Journal j,Recall r,RecallState state){
   r.Version=j.Items.Count+1;r.CreatedUtc=DateTime.UtcNow.Ticks;
   Mark(r,state);j.Items.Add(r);return r;
  }
  static Recall Require(Journal j,int version,RecallState state){
   if(version<1 || version>j.Items.Count || j.Items[version-1].State!=state)
    throw new InvalidOperationException("版本已變更，請重新檢視");
   return j.Items[version-1];
  }
  static Recall Existing(Journal j,Recall r){
   return j.Items.Where(x=>x.State==RecallState.Confirmed && x.Topic==r.Topic && x.Visible(r.Room) &&
    (r.Scope==ContextScope.Room || x.Scope==ContextScope.DesktopShared))
    .OrderByDescending(x=>x.Scope==ContextScope.Room).FirstOrDefault();
  }
  void Writable(Guid room){
   if(Find(Rooms(),room).Archived)throw new InvalidOperationException("封存室唯讀");
  }
  // Hold the S2 lock through provenance verification and commit. No inference or network I/O.
  SummarySource[] Evidence(Guid room,long first,long last){
   if(first<1 || last<first || last-first>=Capacity)throw new ArgumentOutOfRangeException("first");
   Find(Rooms(),room);
   var rows=new List<SummarySource>();
   var tail=Load<SummarySource>(Tail(room),0,m=>true);
   for(long start=first-(first-1)%Capacity;start<=last && start<=tail.First;start+=Capacity){
    var b=start==tail.First?tail:Load<SummarySource>(Frozen(room,start),start,m=>true);
    rows.AddRange(b.Items.Where(x=>x.Sequence>=first && x.Sequence<=last));
    if(start==tail.First)break;
   }
   var batch=rows.ToArray();
   SummarySource.Original(room,first,last,batch);
   return batch;
  }
  internal Recall[] ExtractMemories(Guid room,long first,long last){
   ChannelScope.DesktopWrite();
   using(Lock()){
    Writable(room);
    var rows=Evidence(room,first,last);
    var j=JournalRead();
    int before=j.Items.Count;
    foreach(var row in rows)foreach(var r in RecallRules.Extract(row)){
     if(j.Items.Any(x=>x.Room==room && x.First==row.Sequence && x.Method==RecallMethod.Extracted && x.Text==r.Text))continue;
     r.Room=room;r.Scope=room==Guid.Empty?ContextScope.DesktopShared:ContextScope.Room;
     var old=Existing(j,r);
     if(old==null || old.Text!=r.Text)Register(j,r,RecallState.Candidate);
    }
    if(j.Items.Count!=before)JournalSave(j);
    return j.Items.Skip(before).ToArray();
   }
  }
  internal Recall ConflictFor(Guid room,int version){
   ChannelScope.DesktopRead();
   using(Lock()){
    var j=JournalRead();var r=Require(j,version,RecallState.Candidate);
    if(r.Room!=room)throw new InvalidOperationException("來源室不符");
    return Existing(j,r);
   }
  }
  internal Recall[] RecallHistory(Guid room){
   ChannelScope.DesktopRead();
   using(Lock()){
    Find(Rooms(),room);
    return JournalRead().Items.Where(x=>x.Room==room || (x.Scope==ContextScope.DesktopShared && x.State==RecallState.Confirmed)).ToArray();
   }
  }
  internal string RecallSource(Guid room,int version){
   ChannelScope.DesktopRead();
   using(Lock()){
    var history=JournalRead();
    var r=history.Items.Single(x=>x.Room==room && x.Version==version);
    if(r.Origin!=null || r.DesktopMessage!=null){
     while(r.Parent!=0)r=history.Items[r.Parent-1];
     return (r.Origin??("桌面訊息 "+r.DesktopMessage))+"\n"+r.Text;
    }
    return r.First==0?"人工筆記":Evidence(room,r.First,r.Last).Single().Text;
   }
  }
  // Explicit notes do not require extraction. A conflicting note still needs a choice.
  internal Recall WriteNote(Guid room,string topic,RecallKind kind,string text){
   ChannelScope.DesktopWrite();
   using(Lock()){
    Writable(room);
    var j=JournalRead();
    var r=new Recall{Room=room,Scope=room==Guid.Empty?ContextScope.DesktopShared:ContextScope.Room,
     Topic=topic,Kind=kind,Text=text,Method=RecallMethod.Manual};
    Register(j,r,Existing(j,r)==null?RecallState.Confirmed:RecallState.Candidate);
    JournalSave(j);return r;
   }
  }
  internal Recall EditActive(int version,string text){
   ChannelScope.DesktopWrite();
   using(Lock()){
    var j=JournalRead();var r=Require(j,version,RecallState.Confirmed);Writable(r.Room);
    Mark(r,RecallState.Superseded);
    var next=Revision(j,r,text,RecallState.Confirmed);
    next.Replaces=version;next.Overrides=r.Overrides;
    JournalSave(j);return next;
   }
  }
  internal void RevokeRecall(int version){
   ChannelScope.DesktopWrite();
   using(Lock()){
    var j=JournalRead();var r=Require(j,version,RecallState.Confirmed);
    Mark(r,RecallState.Superseded);JournalSave(j);
   }
  }
  internal Recall PromoteRecall(int version){
   ChannelScope.DesktopWrite();
   using(Lock()){
    var j=JournalRead();var r=Require(j,version,RecallState.Confirmed);Writable(r.Room);
    if(r.Scope!=ContextScope.Room || j.Items.Any(x=>x.Parent==version && x.State==RecallState.Candidate))
     throw new InvalidOperationException("無法重複晉升");
    var next=Revision(j,r,r.Text,RecallState.Candidate);
    next.Scope=ContextScope.DesktopShared;
    JournalSave(j);return next;
   }
  }
  static Recall Revision(Journal j,Recall r,string text,RecallState state){
   return Register(j,new Recall{Room=r.Room,Scope=r.Scope,First=r.First,Last=r.Last,Topic=r.Topic,
    Origin=r.Origin,DesktopMessage=r.DesktopMessage,ImportId=r.ImportId,Kind=r.Kind,Text=text,Method=RecallMethod.Manual,Parent=r.Version},state);
  }
  internal Recall DecideRecall(int version,bool confirm,int replace=0,string edit=null){
   ChannelScope.DesktopWrite();
   using(Lock()){
    var j=JournalRead();var r=Require(j,version,RecallState.Candidate);Writable(r.Room);
    if(!confirm){
     if(replace!=0 || edit!=null)throw new InvalidOperationException();
     Mark(r,RecallState.Rejected);
    }else{
     var prior=Existing(j,r);
     if(prior!=null && prior.Version>r.Version && (edit==null || edit==r.Text)){
      // A newer confirmed entry needs a fresh revision for a backward-only version link.
      edit=r.Text;
     }
     if((prior==null?0:prior.Version)!=replace)throw new InvalidOperationException("需指定目前生效的衝突版本");
     if(r.Parent!=0)Mark(Require(j,r.Parent,RecallState.Confirmed),RecallState.Superseded);
     bool localOverride=prior!=null && prior.Scope!=r.Scope;
     if(prior!=null && !localOverride)Mark(prior,RecallState.Superseded);
     if(edit!=null){
      Mark(r,RecallState.Superseded);r=Revision(j,r,edit,RecallState.Confirmed);
     }else Mark(r,RecallState.Confirmed);
     if(localOverride)r.Overrides=replace;
     else r.Replaces=replace;
    }
    JournalSave(j);return r;
   }
  }
 }

 internal sealed class RecallReader : IRoomContextReader {
  readonly ChatRoomStore store;
  readonly bool suppressed;
  internal RecallReader(ChatRoomStore db,bool suppressContext=false){store=db;suppressed=suppressContext;}
  public ContextItem Summary(Guid room){ChannelScope.DesktopRead();return new SummaryReader(store).Summary(room);}
  public IEnumerable<ContextItem> Memories(Guid room){
   if(suppressed)return Enumerable.Empty<ContextItem>();
   return Select(store.RecallHistory(room),room);
  }
  internal static IEnumerable<ContextItem> Select(IEnumerable<Recall> rows,Guid room){
   var active=rows.Where(x=>x.Visible(room)).Where(x=>x.State==RecallState.Confirmed);
   // A room-specific exception never changes the shared record in another room.
   return active.GroupBy(x=>x.Topic).Select(g=>g.OrderByDescending(x=>x.Scope==ContextScope.Room).First())
    .OrderByDescending(x=>x.Method==RecallMethod.Manual).ThenByDescending(x=>x.Version)
    .Select(x=>new ContextItem(x.Scope,x.Scope==ContextScope.Room?(Guid?)room:null,RoomSource.DesktopUser,false,x.Text));
  }
 }
}
