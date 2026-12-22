using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WhaleDesk {
 internal enum SummaryState { Candidate=1, Confirmed, Superseded, Rejected }
 internal enum SummaryMethod { LocalQwen=1, Manual }
 internal sealed class RoomSummary {
  public Guid Room;
  public long First,Last,CreatedUtcTicks,UpdatedUtcTicks;
  public int Version;
  public SummaryState State;
  public SummaryMethod Method;
  public string Text;
  internal string Framed { get { return String.Format("[#{0}–{1}] {2}",First,Last,Text); } }
  internal int Estimate { get { return RoomContextBuilder.Frame+new ByteTokenCounter().Count(Framed); } }
 }

 internal sealed partial class ChatRoomStore {
  sealed class History {
   public int Schema;
   public List<RoomSummary> Items;
  }
  static string SummaryKey(Guid room) { return room.ToString("N")+".summaries.bin"; }
  static void ValidateText(string text) {
   if(String.IsNullOrWhiteSpace(text) || text.Length>32768) throw new SummaryError("摘要空白或過長。");
   new ByteTokenCounter().Count(text);
  }
  static bool ValidHistory(History h,Guid room) {
   if(h.Schema!=1 || h.Items.Count==0) return false;
   int version=0;
   foreach(var s in h.Items) {
    if(s.Room!=room || s.Version!=++version || s.First<1 || s.Last<s.First ||
       s.CreatedUtcTicks<=0 || s.UpdatedUtcTicks<s.CreatedUtcTicks || s.UpdatedUtcTicks>DateTime.MaxValue.Ticks ||
       !Enum.IsDefined(typeof(SummaryState),s.State) || !Enum.IsDefined(typeof(SummaryMethod),s.Method) ||
       (s.Method==SummaryMethod.Manual && s.State!=SummaryState.Confirmed && s.State!=SummaryState.Superseded)) return false;
    ValidateText(s.Text);
   }
   long end=0;
   foreach(var s in h.Items.Where(x=>x.State==SummaryState.Confirmed).OrderBy(x=>x.First)) {
    if(s.First<=end) return false;
    end=s.Last;
   }
   return true;
  }
  History LoadHistory(Guid room,bool write) {
   if(Find(Rooms(),room).Archived && write) throw new SummaryError("封存聊天室僅供檢視。");
   string key=SummaryKey(room);
   if(!File.Exists(PathOf(key))) return new History { Schema=1,Items=new List<RoomSummary>() };
   return Read<History>(key,h=>ValidHistory(h,room));
  }
  internal RoomSummary[] Summaries(Guid room) {
   using(Lock()) return LoadHistory(room,false).Items.ToArray();
  }
  // Suggest the earliest uncovered interval, stopping at a physical S2 boundary.
  internal bool NextSummaryRange(Guid room,out long first,out long last) {
   var tail=Recent(room,1).SingleOrDefault();
   first=1;
   last=tail==null?0:tail.Sequence;
   foreach(var s in Summaries(room).Where(x=>x.State==SummaryState.Confirmed).OrderBy(x=>x.First)) {
    if(s.First>first) { last=Math.Min(last,s.First-1); break; }
    first=checked(s.Last+1);
   }
   if(first>last) return false;
   last=Math.Min(last,checked(first+(Capacity-1)-(first-1)%Capacity));
   return true;
  }
  static void Transition(RoomSummary s,SummaryState state) {
   s.State=state;
   s.UpdatedUtcTicks=Math.Max(s.CreatedUtcTicks,DateTime.UtcNow.Ticks);
  }
  static RoomSummary Add(History h,Guid room,long first,long last,string text,SummaryMethod method) {
   ValidateText(text);
   var s=new RoomSummary { Room=room,First=first,Last=last,Version=h.Items.Count+1,Method=method,
    Text=text,CreatedUtcTicks=DateTime.UtcNow.Ticks };
   Transition(s,method==SummaryMethod.Manual?SummaryState.Confirmed:SummaryState.Candidate);
   h.Items.Add(s);
   return s;
  }
  internal RoomSummary GenerateSummary(Guid room,long first,long last,Func<string,string> generate) {
   using(Lock()) LoadHistory(room,true);
   if(first<1 || last<first) throw new SummaryError("序號範圍無效。");
   // Inspect provenance before building any prompt. S2 binds unmarked rows to the room via DPAPI.
   var rows=Query<SummarySource>(room,first,last,0,m=>true);
   string input=SummarySource.Original(room,first,last,rows);
   string text;
   try { text=generate(input); }
   catch(SummaryError) { throw; }
   catch(TimeoutException) { throw new SummaryError("本機模型逾時。"); }
   catch(Exception) { throw new SummaryError("本機摘要生成失敗。"); }
   using(Lock()) {
    var h=LoadHistory(room,true);
    var s=Add(h,room,first,last,text,SummaryMethod.LocalQwen);
    Save(SummaryKey(room),h,h.Items.Count>1);
    return s;
   }
  }

  // A manual edit and its confirmation are one explicit operation.
  internal RoomSummary Review(Guid room,int version,bool confirm,string edit=null) {
   using(Lock()) {
    var h=LoadHistory(room,true);
    var s=h.Items.SingleOrDefault(x=>x.Version==version);
    if(s==null || (!confirm && edit!=null) || (s.State!=SummaryState.Candidate &&
       !(s.State==SummaryState.Confirmed && edit!=null))) throw new SummaryError("請選擇可審核的版本。");
    if(!confirm) Transition(s,SummaryState.Rejected);
    else {
     foreach(var old in h.Items.Where(x=>x.State==SummaryState.Confirmed && x.First<=s.Last && s.First<=x.Last)) {
      if(old.First!=s.First || old.Last!=s.Last) throw new SummaryError("區間與確認版部分重疊，請選相同或不重疊的範圍。");
      if(edit==null && old.Method==SummaryMethod.Manual) throw new SummaryError("人工版優先，請使用修正後確認。");
      Transition(old,SummaryState.Superseded);
     }
     if(edit==null) Transition(s,SummaryState.Confirmed);
     else {
      if(String.IsNullOrWhiteSpace(edit) || edit.Trim()==s.Text.Trim()) throw new SummaryError("請輸入修正內容。");
      if(s.State==SummaryState.Candidate) Transition(s,SummaryState.Superseded);
      s=Add(h,room,s.First,s.Last,edit.Trim(),SummaryMethod.Manual);
     }
    }
    Save(SummaryKey(room),h,true);
    return s;
   }
  }
 }

 internal sealed class SummarySource : RoomMessage {
  public Guid? RoomId {get;set;}
  public bool PrivateModeA {get;set;}
  internal static string Original(Guid id,long first,long last,SummarySource[] rows) {
   int foreign=0,discord=0,privacy=0,unknown=0,gaps=0;
   for(int i=0;i<rows.Length;i++) {
    var r=rows[i];
    if(r.RoomId.HasValue && r.RoomId.Value!=id) foreign++;
    if(r.PrivateModeA) privacy++;
    if(r.Source==RoomSource.Discord) discord++;
    else if(r.Source!=RoomSource.DesktopUser && r.Source!=RoomSource.DesktopAssistant) unknown++;
    if(r.Sequence!=first+i) gaps++;
   }
   if(foreign+discord+privacy+unknown+gaps>0 || first<1 || last<first || rows.LongLength!=last-first+1)
    throw new SummaryError(String.Format("拒絕整段：跨室 {0}，Discord {1}，私人 A {2}，未知 {3}，錯序 {4}，筆數 {5}/{6}",
     foreign,discord,privacy,unknown,gaps,rows.Length,last-first+1));
   var input=new StringBuilder();
   foreach(var r in rows) input.AppendFormat("#{0} {1}：{2}\n",r.Sequence,
    r.Source==RoomSource.DesktopUser?"使用者":"助手",r.Text);
   return input.ToString();
  }
 }

 internal sealed class SummaryReader : IRoomContextReader {
  readonly ChatRoomStore store;
  internal SummaryReader(ChatRoomStore db) { store=db; }
  public ContextItem Summary(Guid room) {
   var items=store.Summaries(room).Where(x=>x.State==SummaryState.Confirmed).OrderBy(x=>x.First).Select(x=>x.Framed);
   string text=String.Join("\n",items);
   return text.Length==0?null:new ContextItem(ContextScope.Room,room,RoomSource.DesktopAssistant,false,text,true);
  }
  public IEnumerable<ContextItem> Memories(Guid room) { yield break; }
 }
}
