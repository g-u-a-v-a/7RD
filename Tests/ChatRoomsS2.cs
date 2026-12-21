using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using WhaleDesk;

class ChatRoomsS2 {
 static int passed;
 static readonly Guid MainId=Guid.Empty;
 static readonly string Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture");
 static ChatRoomStore db;
 static void Check(bool ok,string label) {
  if (!ok) throw new Exception(label);
  Console.WriteLine("PASS "+label);
  passed++;
 }
 static void Reject<T>(Action action,string label) where T:Exception {
  try { action(); }
  catch (T e) { Check(!e.Message.Contains("fixture-body"),label); return; }
  throw new Exception(label);
 }
 static RoomMessage Add(Guid id,string text) {
  return db.Append(id,RoomSource.DesktopUser,text,false);
 }
 static string Tail(Guid id) { return Path.Combine(Root,id.ToString("N")+".tail.bin"); }
 static string Snapshot() {
  using(var sha=SHA256.Create())
   return String.Join("|",Directory.GetFiles(Root).OrderBy(p=>p).Select(p=>p+Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(p)))));
 }
 static void Test() {
  var a=db.Create("alpha");
  var b=db.Create("beta");
  db=new ChatRoomStore(Root);
  Check(db.ListRooms(false).Length==3 && db.ListRooms(false)[0].IsMain && db.ListRooms(false).Count(r=>r.IsMain)==1,"unique pinned main");
  Reject<InvalidOperationException>(()=>db.Archive(MainId,true),"main archive blocked");
  db.Rename(a,"new alpha");
  Check(db.ListRooms(false)[1].Name=="new alpha","rename");
  var m=Add(a,"fixture-body 中文\n");
  Add(b,"B");
  Check(db.Recent(b,5).Single().Sequence==1 && db.Range(a,1,2).Single().Text==m.Text,"separate histories");
  var bytes=File.ReadAllBytes(Tail(a));
  Check(!Encoding.UTF8.GetString(bytes).Contains("fixture-body") &&
   Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes,Encoding.UTF8.GetBytes("Sunday.Rooms/"+Path.GetFileName(Tail(a))),DataProtectionScope.CurrentUser)).Contains("fixture-body"),"DPAPI");
  db.Archive(a,true);
  Check(db.ListRooms(true).Single().Id==a && db.ListRooms(false).Length==2,"archive");
  Reject<InvalidOperationException>(()=>Add(a,"x"),"archive read only");
  db.Archive(a,false);
  Check(db.Recent(a,1).Single().Id==m.Id && db.ListRooms(true).Length==0,"restore");
  var before=Snapshot();
  Reject<InvalidOperationException>(()=>db.Append(a,RoomSource.DesktopAssistant,"private",true),"private A");
  Reject<InvalidOperationException>(()=>db.Append(a,RoomSource.Discord,"dm",false),"Discord");
  Reject<InvalidOperationException>(()=>db.Append(a,RoomSource.Unknown,"?",false),"unknown");
  Check(before==Snapshot(),"denials leave all bytes unchanged");
  for(int i=2;i<=64;i++) Add(a,i.ToString());
  var full=File.ReadAllBytes(Tail(a));
  db.BeforePublish=key=>{if(key.EndsWith(".tail.bin")) throw new IOException();};
  Reject<IOException>(()=>Add(a,"65"),"interrupt rollover");
  db=new ChatRoomStore(Root);
  Check(full.SequenceEqual(File.ReadAllBytes(Tail(a))) && db.Recent(a,1)[0].Sequence==64,"old tail intact");
  for(int i=65;i<=131;i++) Add(a,i.ToString());
  var all=db.Range(a,1,200);
  Check(all.Length==131 && all.Select(x=>x.Id).Distinct().Count()==131 && all.Select((x,i)=>x.Sequence==i+1 && x.UtcTicks>0 && x.Source==RoomSource.DesktopUser).All(x=>x),"monotonic retry");
  Check(db.Range(a,64,65).Select(x=>x.Text).SequenceEqual(new[]{"64","65"}) && db.Recent(a,4)[0].Sequence==128,"cross segment");
  File.WriteAllBytes(Tail(b),File.ReadAllBytes(Tail(a)));
  Reject<InvalidDataException>(()=>db.Recent(b,1),"swapped ciphertext");
  Check(db.Recent(a,1)[0].Sequence==131,"broken neighbor isolated");
  string old=Path.Combine(Root,a.ToString("N")+".1.bin");
  File.WriteAllBytes(old,new byte[]{1,2});
  Check(db.Recent(a,50).Length==50,"skip unrelated damage");
  Reject<InvalidDataException>(()=>db.Range(a,1,65),"damaged range reported");
  File.WriteAllBytes(Tail(a),new byte[]{3});
  before=Snapshot();
  Reject<InvalidDataException>(()=>Add(a,"fixture-body"),"damaged tail refused");
  Check(before==Snapshot(),"damage preserved");
  var catalog=Path.Combine(Root,"rooms.bin");
  File.WriteAllBytes(catalog,ProtectedData.Protect(Encoding.UTF8.GetBytes("{\"Version\":2,\"Rooms\":[]}"),
   Encoding.UTF8.GetBytes("Sunday.Rooms/rooms.bin"),DataProtectionScope.CurrentUser));
  before=Snapshot();
  Reject<InvalidDataException>(()=>new ChatRoomStore(Root),"future catalog rejected");
  Check(before==Snapshot(),"catalog preserved");
  Console.WriteLine("PASS_COUNT="+passed);
 }
 static void Measure(string name,Func<int> query,int expected,int reads) {
  int start=db.SegmentReads;
  var timer=new Stopwatch();
  long mem=GC.GetTotalMemory(true);
  timer.Start();
  int n=query();
  timer.Stop();
  long delta=GC.GetTotalMemory(false)-mem;
  Console.WriteLine("{0} n={1} ms={2:F3} managed_delta_bytes={3} segments={4}",name,n,timer.Elapsed.TotalMilliseconds,delta,db.SegmentReads-start);
  Check(n==expected && db.SegmentReads-start==reads,name);
 }
 static void Stress() {
  var timer=Stopwatch.StartNew();
  for(int i=1;i<=10000;i++) Add(MainId,"synthetic-"+i+new string('x',128));
  Console.WriteLine("write_ms="+timer.ElapsedMilliseconds+" segments="+(Directory.GetFiles(Root,"*.bin").Length-1).ToString());
  db=new ChatRoomStore(Root);
  Measure("recent",()=>db.Recent(MainId,50).Count(x=>x.Sequence>=9951),50,2);
  Measure("list",()=>db.ListRooms(false).Length,1,0);
 }
 static void Main(string[] args) {
  db=new ChatRoomStore(Root);
  if(args[0]=="stress") Stress();
  else if(args[0]=="preview") Preview();
  else Test();
 }
 static void Preview() {
  Console.WriteLine("S2 合成沙盒，請勿輸入私人資料。主室編號 0。");
  Console.WriteLine("new 名稱 | rename 編號 名稱 | add 編號 文字 | fill 編號 | archive 編號 | restore 編號 | quit");
  var ids=new System.Collections.Generic.List<Guid>{MainId};
  while(true) {
   foreach(bool archived in new[]{false,true})
    foreach(var room in db.ListRooms(archived)) {
     var rows=db.Recent(room.Id,3);
     long n=rows.Length==0?0:rows.Last().Sequence;
     Console.WriteLine("{0} {1} {2}  訊息 {3}  段 {4}  {5}",ids.IndexOf(room.Id),archived?"封存":"使用中",room.Name,n,(n+63)/64,String.Join(" | ",rows.Select(x=>"#"+x.Sequence+" "+x.Text)));
    }
   Console.Write("> ");
   string line=Console.ReadLine();
   if(line==null || line=="quit") return;
   try {
    if(line.StartsWith("new ")) {ids.Add(db.Create(line.Substring(4)));continue;}
    string[] p=line.Split(new[]{' '},3);
    Guid id=ids[int.Parse(p[1])];
    switch(p[0]) {
     case "rename": db.Rename(id,p[2]); break;
     case "add": Add(id,p[2]); break;
     case "fill": for(int i=1;i<=65;i++) Add(id,"sample-"+i); break;
     case "archive": db.Archive(id,true); break;
     case "restore": db.Archive(id,false); break;
     default: Console.WriteLine("未知指令"); break;
    }
   } catch(InvalidOperationException e) { Console.WriteLine(e.Message); }
     catch(IOException) { Console.WriteLine("儲存失敗"); }
     catch(Exception) { Console.WriteLine("操作失敗，請確認指令"); }
  }
 }
}
