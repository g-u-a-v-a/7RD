using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using WhaleDesk;

class ChatRoomsS5 {
 static ChatRoomStore store;
 static Guid a=Guid.Empty,b,c;
 static int passed;
 static readonly string Prompt=new string('S',1008);
 static void Check(bool ok,string name) {
  if (!ok) throw new Exception(name);
  Console.WriteLine("PASS "+name);
  passed++;
 }
 static void Deny(Action action,string name) {
  try { action(); } catch (InvalidOperationException) { Check(true,name); return; }
  throw new Exception(name);
 }
 static void Fill(Guid id,string label,int count) {
  for (int i=1;i<=count;i++)
   store.Append(id,i%2==1 ? RoomSource.DesktopUser : RoomSource.DesktopAssistant,
    label+i.ToString("D4")+" 合成訊息 Sunday "+new string('x',56),false);
 }
 sealed class Probe : IRoomContextReader {
  public ContextItem Sample;
  public ContextItem Summary(Guid id) { return Sample; }
  public IEnumerable<ContextItem> Memories(Guid id) { yield return Sample; }
 }
 sealed class Fixed : ITokenCounter {
  public int Count(string text) { return 1; }
 }
 static void Test() {
  var builder=new RoomContextBuilder(store,Prompt);
  Deny(()=>store.Append(a,RoomSource.Discord,"DM",false),"Discord denied");
  Deny(()=>store.Append(a,RoomSource.DesktopUser,"private",true),"private denied");
  Deny(()=>store.Append(a,RoomSource.Unknown,"diary",false),"unknown denied");
  Check(builder.Build(a,8192).Recent.Count==0,"denied writes absent");
  Fill(a,"A",140); Fill(b,"B",30);
  store.Append(c,RoomSource.DesktopUser,String.Concat(Enumerable.Repeat("🌱",5000)),false);
  store.Archive(c,true);
  var large=builder.Build(a,8192);
  var small=builder.Build(a,4096);
  Check(large.Recent.All(m=>m.Text.StartsWith("A")) && large.Recent.Last().Sequence==140,"A isolated");
  Check(builder.Build(b,8192).Recent.All(m=>m.Text.StartsWith("B")) && builder.Build(b,8192).Recent.Count==30,"B isolated");
  Check(large.Recent.Count>small.Recent.Count && small.RecentBudget==2048,"4K versus 8K");
  Check(large.SummaryBudget==1100 && large.MemoryBudget==450 && large.RecentBudget==6144,"empty allocation returned");
  Check(large.Recent.First().Sequence==large.OmittedThrough+1 && large.Recent.Count==140-large.OmittedThrough,"contiguous");
  var archived=builder.Build(c,4096);
  Check(archived.ReadOnly && !large.ReadOnly,"archived status");
  Check(archived.Truncated==1 && archived.Recent.Single().Text.EndsWith(RoomContextBuilder.Marker),"explicit cut");
  Check(store.Recent(c,1).Single().Text.Length==10000,"original intact");
  Check(archived.Total<=4096 && archived.RecentTokens==16+new ByteTokenCounter().Count(archived.Recent.Single().Text),"Unicode cost");
  foreach (int limit in new[]{2048,2065,2074,3072,4096,8192,12288,16384}) {
   var r=builder.Build(a,limit);
   Check(r.Total<=limit && r.ReplyTokens==1024 && r.RecentTokens<=r.RecentBudget &&
    r.RecentTokens==r.Recent.Sum(m=>16+Encoding.UTF8.GetByteCount(m.Text)),"limit "+limit);
  }
  try { builder.Build(a,2047); throw new Exception("overflow"); }
  catch (ArgumentOutOfRangeException) { Check(true,"reject impossible limit"); }
  var probe=new Probe();
  var withReader=new RoomContextBuilder(store,Prompt,null,probe);
  foreach (var item in new[]{
   new ContextItem(ContextScope.Room,b,RoomSource.DesktopUser,false,"x"),
   new ContextItem(ContextScope.Room,a,RoomSource.Discord,false,"x"),
   new ContextItem(ContextScope.DesktopShared,null,RoomSource.DesktopUser,true,"x"),
   new ContextItem(ContextScope.DesktopShared,b,RoomSource.DesktopUser,false,"x"),
   new ContextItem(ContextScope.Unknown,a,RoomSource.Unknown,false,"x")}) {
   probe.Sample=item;
   var r=withReader.Build(a,8192);
   Check(r.Summary==null && r.Memories.Count==0 && r.RecentBudget==6144,"scope rejection "+item.Scope);
  }
  probe.Sample=new ContextItem(ContextScope.DesktopShared,null,RoomSource.DesktopUser,false,"x");
  var shared=withReader.Build(a,8192);
  Check(shared.Summary==null && shared.MemoryTokens==17 && shared.RecentBudget==6127,"shared memory only");
  probe.Sample=new ContextItem(ContextScope.Room,a,RoomSource.DesktopUser,false,"x");
  var local=withReader.Build(a,8192);
  Check(local.SummaryTokens==17 && local.MemoryTokens==17 && local.RecentBudget==6110 && local.Total<=8192,"partial reuse");
  var fixedResult=new RoomContextBuilder(store,Prompt,new Fixed()).Build(a,4096);
  Check(fixedResult.SystemTokens==17 && fixedResult.Recent.Count==140,"replace counter and page");
  Check(new ByteTokenCounter().Count("中英Qwen 9B🌱")==17,"mixed byte bound");
  Check(new ByteTokenCounter().Count("abc123!?")==8 && new ByteTokenCounter().Count("繁體中文")==12,"ASCII and CJK bounds");
  Check(large.Recent.First().Sequence==large.Truncated && large.Recent.First().Text.EndsWith(RoomContextBuilder.Marker),"oldest partial tagged");
  Check(small.SummaryBudget==693 && small.MemoryBudget==283,"scaled targets");
  var tiny=builder.Build(a,2065);
  Check(tiny.Recent.Count==0 && tiny.OmittedThrough==140 && tiny.Truncated==null,"no room for marker");
  Console.WriteLine("PASS_COUNT="+passed);
 }
 static void Show(RoomContext r) {
  Console.WriteLine("唯讀={0}  系統={1}  回覆保留={2}  合計含回覆={3}/{4}",r.ReadOnly,r.SystemTokens,r.ReplyTokens,r.Total,r.Limit);
  Console.WriteLine("使用/額度  近期={0}/{1}  摘要={2}/{3}  記憶={4}/{5}（未用已回撥）",r.RecentTokens,r.RecentBudget,r.SummaryTokens,r.SummaryBudget,r.MemoryTokens,r.MemoryBudget);
  Console.WriteLine("則數={0}  序號={1}–{2}  截斷={3}  省略前 {4} 則  來源標記={5}",r.Recent.Count,r.Recent.First().Sequence,r.Recent.Last().Sequence,r.Truncated.HasValue?r.Truncated.ToString():"無",r.OmittedThrough,String.Join(",",r.Recent.Select(m=>m.Text.Substring(0,1)).Distinct()));
 }
 static void Main(string[] args) {
  store=new ChatRoomStore(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N")));
  b=store.Create("B"); c=store.Create("C");
  var builder=new RoomContextBuilder(store,Prompt);
  if (args[0]=="test") { Test(); return; }
  if (args[0]=="benchmark") {
   Fill(a,"A",1024);
   foreach (int size in new[]{4096,8192,12288,16384}) {
    Show(builder.Build(a,size));
    var times=new List<double>();
    for (int i=0;i<31;i++) {
     var sw=Stopwatch.StartNew();
     builder.Build(a,size);
     sw.Stop(); times.Add(sw.Elapsed.TotalMilliseconds);
    }
    times.Sort();
    Console.WriteLine("median={0:F3} ms p95={1:F3} ms",times[15],times[29]);
   }
   return;
  }
  Fill(a,"A",150); Fill(b,"B",38);
  store.Append(c,RoomSource.DesktopAssistant,new string('C',15000),false);
  store.Archive(c,true);
  string room="A";
  int limit=Int32.Parse(args[1]);
  while (true) {
   Console.WriteLine("\nS5 合成預覽 | 室 "+room);
   Show(builder.Build(room=="A"?a:room=="B"?b:c,limit));
   Console.Write("A 主室 / B 副室 / C 封存長文 / 4 或 8 切換上限 / Q 離開 > ");
   string key=(Console.ReadLine()??"Q").Trim().ToUpperInvariant();
   if (key=="Q") return;
   if (key=="A" || key=="B" || key=="C") room=key;
   if (key=="4" || key=="8") limit=key=="4"?4096:8192;
  }
 }
}
