using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WhaleDesk {
 internal interface ITokenCounter {
  int Count(string value);
 }

 // Byte fallback upper bound for raw byte-level BPE, excluding template framing.
 internal sealed class ByteTokenCounter : ITokenCounter {
  static readonly Encoding Utf8 = new UTF8Encoding(false,true);
  public int Count(string value) { return Utf8.GetByteCount(value); }
 }

 internal enum ContextScope { Unknown, Room, DesktopShared }
 internal sealed class ContextItem {
  public readonly ContextScope Scope;
  public readonly Guid? Room;
  public readonly RoomSource Source;
  public readonly bool PrivateModeA;
  public readonly string Text;
  public readonly bool AllowTruncation;
  public ContextItem(ContextScope scope,Guid? room,RoomSource source,bool privateModeA,string text,bool allowTruncation=false) {
   Scope=scope; Room=room; Source=source; PrivateModeA=privateModeA; Text=text; AllowTruncation=allowTruncation;
  }
 }
 internal interface IRoomContextReader {
  ContextItem Summary(Guid room);
  IEnumerable<ContextItem> Memories(Guid room);
 }
 internal sealed class EmptyContextReader : IRoomContextReader {
  public ContextItem Summary(Guid room) { return null; }
  public IEnumerable<ContextItem> Memories(Guid room) { yield break; }
 }

 internal sealed class RoomContext {
  public Guid Room;
  public bool ReadOnly;
  public string SystemPrompt;
  public int Limit,SystemTokens,RecentBudget,RecentTokens,SummaryBudget,SummaryTokens,MemoryBudget,MemoryTokens,ReplyTokens;
  public ContextItem Summary;
  public bool SummaryTruncated;
  public readonly List<ContextItem> Memories=new List<ContextItem>();
  public readonly List<RoomMessage> Recent=new List<RoomMessage>();
  public long? Truncated;
  public long OmittedThrough;
  public int Total { get { return SystemTokens+RecentTokens+SummaryTokens+MemoryTokens+ReplyTokens; } }
 }

 internal sealed class RoomContextBuilder {
  internal const int Frame=16, Reply=1024, RecentTarget=1700, SummaryTarget=1100, MemoryTarget=450;
  internal const string Marker="[截斷]";
  readonly ChatRoomStore store;
  readonly ITokenCounter counter;
  readonly IRoomContextReader reader;
  readonly string prompt;

  internal RoomContextBuilder(ChatRoomStore store,string systemPrompt,ITokenCounter counter=null,IRoomContextReader reader=null) {
   this.store=store;
   prompt=systemPrompt;
   this.counter=counter ?? new ByteTokenCounter();
   this.reader=reader ?? new EmptyContextReader();
  }

  int Cost(string text) {
   int n=counter.Count(text);
   if (n<0) throw new InvalidOperationException("Invalid token estimate");
   return checked(n+Frame);
  }
  static bool Desktop(RoomSource source) {
   return source==RoomSource.DesktopUser || source==RoomSource.DesktopAssistant;
  }
  static bool Allowed(ContextItem item,Guid id,bool shared) {
   if (item==null || item.PrivateModeA || !Desktop(item.Source) || String.IsNullOrWhiteSpace(item.Text)) return false;
   return (item.Scope==ContextScope.Room && item.Room==id) ||
          (shared && item.Scope==ContextScope.DesktopShared && !item.Room.HasValue);
  }

  internal RoomContext Build(Guid id,int limit) {
   var result=new RoomContext { Room=id,Limit=limit,SystemPrompt=prompt,SystemTokens=Cost(prompt),ReplyTokens=Reply };
   if (limit<Reply || limit-Reply<result.SystemTokens) throw new ArgumentOutOfRangeException("limit");
   int available=limit-Reply-result.SystemTokens;
   int scale=Math.Min(available,RecentTarget+SummaryTarget+MemoryTarget);
   result.SummaryBudget=scale*SummaryTarget/(RecentTarget+SummaryTarget+MemoryTarget);
   result.MemoryBudget=scale*MemoryTarget/(RecentTarget+SummaryTarget+MemoryTarget);
   var summary=reader.Summary(id);
   if (Allowed(summary,id,false)) {
    int cost=Cost(summary.Text);
    if (cost>result.SummaryBudget && summary.AllowTruncation) {
     result.SummaryTruncated=true;
     string prefix=Fit(summary.Text,result.SummaryBudget);
     if (prefix!=null) {
      summary=new ContextItem(summary.Scope,summary.Room,summary.Source,false,prefix);
      cost=Cost(prefix);
     }
    }
    if (cost<=result.SummaryBudget) { result.Summary=summary; result.SummaryTokens=cost; }
   }
   AddMemories(result,reader.Memories(id));
   result.RecentBudget=available-result.SummaryTokens-result.MemoryTokens;
   return AddRecent(result,id);
  }

  internal void AddMemories(RoomContext result,IEnumerable<ContextItem> items) {
   Guid id=result.Room;
   foreach (var item in items) {
    if (!Allowed(item,id,true)) continue;
    int cost=Cost(item.Text);
    if (cost>result.MemoryBudget-result.MemoryTokens) continue;
    result.Memories.Add(item);
    result.MemoryTokens+=cost;
   }
  }

  RoomContext AddRecent(RoomContext result,Guid id) {
   int remaining=result.RecentBudget;
   var batch=store.Recent(id,ChatRoomStore.Capacity);
   bool full=false;
   while (batch.Length>0) {
    for (int i=batch.Length-1;i>=0;i--) {
     var m=batch[i];
     if (!Desktop(m.Source)) throw new InvalidOperationException("Invalid room source");
     int cost=Cost(m.Text);
     if (cost>remaining) {
      string prefix=Fit(m.Text,remaining);
      if (prefix==null) { result.OmittedThrough=m.Sequence; full=true; break; }
      m.Text=prefix; // S2 returns detached records
      result.Truncated=m.Sequence;
      cost=Cost(prefix);
     }
     remaining-=cost;
     result.Recent.Add(m);
     result.OmittedThrough=m.Sequence-1;
     if (result.Truncated.HasValue || remaining<=Frame) { full=true; break; }
    }
    long end=batch[0].Sequence-1;
    if (end==0 || full) break;
    batch=store.Range(id,Math.Max(1,end-ChatRoomStore.Capacity+1),end);
   }
   result.Recent.Reverse();
   result.RecentTokens=result.RecentBudget-remaining;
   result.ReadOnly=store.ListRooms(true).Any(r=>r.Id==id);
   return result;
  }

  string Fit(string text,int budget) {
   int lo=1,hi=text.Length-1;
   string best=null;
   while (lo<=hi) {
    int mid=(lo+hi)/2;
    int length=Char.IsHighSurrogate(text[mid-1]) ? mid+1 : mid;
    string candidate=text.Substring(0,length)+Marker;
    if (length<text.Length && Cost(candidate)<=budget) { best=candidate; lo=length+1; }
    else hi=mid-1;
   }
   return best;
  }
 }
}
