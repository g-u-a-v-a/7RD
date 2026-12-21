using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using WhaleDesk;

class ChatRoomsS4 {
 const string Body="S4-fixture-only-";
 static Guid Id(int i) { return new Guid(i,0,0,new byte[8]); }
 static long Time(int i) { return new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc).Ticks-i; }
 static string Tree(string path) { return ChatRoomMigration.Tree(path); }
 class Fixture {
  internal string Root,Chats,Rooms,Digest;
  internal LegacyEvidence Proof=new LegacyEvidence { Main=Id(1) };
  internal ChatRoomMigration Engine() { return new ChatRoomMigration(Root,Proof,Digest); }
  internal Fixture() {
   Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   Chats=Path.Combine(Root,"Chats");
   Rooms=Path.Combine(Root,"Rooms");
   Directory.CreateDirectory(Chats);
   var store=new ChatRoomStore(Rooms);
   store.Create("既有副室");
   Add(1,65); Add(2,2); Add(3,2); Add(4,1); Add(5,1); Add(6,1); Add(7,1); Add(8,2); Add(9,1);
   File.WriteAllText(Path.Combine(Chats,"broken.json"),"{");
   Directory.CreateDirectory(Path.Combine(Chats,"nested"));
   File.WriteAllText(Path.Combine(Chats,"nested","extra.tmp"),"synthetic");
   File.WriteAllText(Path.Combine(Chats,"old.json.bak"),"synthetic");
   Digest=Tree(Chats);
  }
  void Add(int n,int count) {
   var list=new List<object>();
   for(int i=1;i<=count;i++) {
    var id=Id(n==8?1:i);
    string key=LegacyEvidence.Key(Id(n),id);
    if(n!=4) Proof.Origins[key]=n==8 || i%2==1 ? RoomSource.DesktopUser : RoomSource.DesktopAssistant;
    if(n!=5) Proof.Times[key]=Time(i);
    list.Add(new {
     Id=id.ToString("N"), Role=n==8 || i%2==1?"user":"assistant",
     Source=n==3 && i==2?"discord":null,
     Text=n==6?new string('x',32769):n==7?null:Body+n+"-"+i,
     Incomplete=false, LaunchProcessId=0, ImageId=n==9?Id(100).ToString("N"):null
    });
   }
   var chat=new { Id=Id(n).ToString("N"), Title="合成 "+n, Updated=new DateTime(2026,1,2), Messages=list };
   File.WriteAllText(Path.Combine(Chats,chat.Id+".json"),new JavaScriptSerializer().Serialize(chat));
  }
 }
 static int passed;
 static void Check(bool value,string label) {
  if(!value) throw new Exception("FAIL "+label);
  Console.WriteLine("PASS "+label); passed++;
 }
 static bool Fails(Action action) {
  try { action(); return false; } catch(IOException) { return true; } catch(InvalidDataException) { return true; }
 }
 static void Tests() {
  var f=new Fixture();
  var e=f.Engine();
  string all=Tree(f.Root), before=Tree(f.Rooms);
  var report=e.DryRun();
  Console.WriteLine(report);
  Check(Tree(f.Root)==all,"dry-run tree unchanged");
  Check(!report.ToString().Contains(Body) && !report.ToString().Contains("合成"),"no content");
  Check(report.Files==10 && report.Chats==9 && report.Messages==76,"inventory");
  Check(report.DiscordChats==1 && report.DiscordMessages==2,"mixed Discord excluded entirely");
  Check(report.Unknown==1 && report.MissingTime==1,"missing evidence held");
  Check(report.Damaged==2 && report.Duplicates==1 && report.TooLong==1 && report.Unsupported==1,"anomaly counts");
  Check(report.HeldChats==6 && report.HeldMessages==7 && report.Eligible==67 && report.Segments==3,"whole room hold");
  Check(Fails(()=>e.Execute(report,false)) && Tree(f.Root)==all,"confirmation");
  f.Proof.PrivateModeA=true;
  Check(e.DryRun().Blocked && Fails(()=>e.Execute(report,true)) && Tree(f.Root)==all,"private A zero persistence");
  f.Proof.PrivateModeA=false;
  f.Proof.Main=Id(4);
  Check(e.DryRun().Blocked && Fails(()=>e.Execute(report,true)),"no inferred main");
  f.Proof.Main=Id(1);
  f.Proof.Times[LegacyEvidence.Key(Id(1),Id(1))]++;
  Check(Fails(()=>e.Execute(report,true)) && Tree(f.Rooms)==before,"stale evidence");
  f.Proof.Times[LegacyEvidence.Key(Id(1),Id(1))]--;
  e.Checkpoint=point=>{
   if(point=="before-target-backup") Directory.CreateDirectory(Path.Combine(f.Root,"pending","target-copy"));
  };
  Check(Fails(()=>e.Execute(report,true)) && Tree(f.Rooms)==before,"backup failure abort");
  e.Checkpoint=point=>{
   if(point=="before-verify") File.WriteAllBytes(Path.Combine(f.Rooms,Guid.Empty.ToString("N")+".1.bin"),new byte[]{1});
  };
  Check(Fails(()=>e.Execute(report,true)) && Tree(f.Rooms)==before && Tree(f.Chats)==f.Digest,"corrupt frozen block auto rollback");
  e.Checkpoint=null;
  Check(e.Execute(report,true)==67,"import");
  var store=new ChatRoomStore(f.Rooms);
  var rooms=store.ListRooms(false);
  Check(rooms.Length==3 && rooms[1].Name=="既有副室" && rooms[2].Name=="合成 2","preserve target and title");
  var main=store.Range(Guid.Empty,1,100);
  Check(main.Length==65 && main.Select((m,i)=>m.Sequence==i+1 && m.Id==Id(i+1) &&
    m.UtcTicks==Time(i+1) && m.Text==Body+"1-"+(i+1) &&
    m.Source==(i%2==0?RoomSource.DesktopUser:RoomSource.DesktopAssistant)).All(x=>x),"ordered cross-segment ids timestamps origins");
  Check(store.Range(rooms[2].Id,1,2).First().Id==main.First().Id,"same id distinct source");
  string journal=Path.Combine(f.Root,"committed");
  var record=File.ReadAllLines(Path.Combine(journal,"backup"));
  Check(Tree(Path.Combine(journal,record[0]))==record[1] && record[1]==f.Digest &&
   Tree(Path.Combine(journal,record[2]))==record[3] && record[3]==before,"complete verified backups");
  var after=Tree(f.Root);
  Check(f.Engine().Execute(e.DryRun(),true)==0 && Tree(f.Root)==after,"reopen no duplicate");
  Check(Fails(()=>e.Rollback(false)) && Tree(f.Root)==after,"rollback confirmation");
  e.Rollback(true);
  Check(Tree(f.Rooms)==before && Tree(f.Chats)==f.Digest,"exact rollback");
  Check(e.Execute(e.DryRun(),true)==67,"restart after rollback");
  store.Create("後續變更");
  Check(Fails(()=>e.Rollback(true)) && store.ListRooms(false).Length==4,"protect subsequent writes");
  var current=e.DryRun();
  File.AppendAllText(Path.Combine(f.Chats,"old.json.bak"),"changed");
  Check(Fails(()=>e.Execute(current,true)),"changed source blocked");
  var occupied=new Fixture();
  var other=occupied.Engine();
  var stale=other.DryRun();
  new ChatRoomStore(occupied.Rooms).Append(Guid.Empty,RoomSource.DesktopUser,Body,false);
  string occupiedHash=Tree(occupied.Rooms);
  Check(Fails(()=>other.Execute(stale,true)) && !Directory.Exists(Path.Combine(occupied.Root,"pending")),"changed target");
  Check(Fails(()=>other.Execute(other.DryRun(),true)) && Tree(occupied.Rooms)==occupiedHash,"occupied main");
  var privateFixture=new Fixture();
  var privateFile=Path.Combine(privateFixture.Chats,Id(3).ToString("N")+".json");
  File.WriteAllText(privateFile,"{\"PrivateModeA\":true,\"Messages\":[]}");
  privateFixture.Digest=Tree(privateFixture.Chats);
  var denied=privateFixture.Engine();
  var intact=Tree(privateFixture.Root);
  Check(denied.DryRun().Blocked && Fails(()=>denied.Execute(denied.DryRun(),true)) &&
   Tree(privateFixture.Root)==intact,"private marker blocks entire backup");
  foreach(string phase in new[]{"between-renames","before-verify"}) {
   string crashRoot;
   var start=new ProcessStartInfo(typeof(ChatRoomsS4).Assembly.Location,phase) {
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
   };
   using(var child=Process.Start(start)) {
    var folder=child.StandardOutput.ReadLine().TrimStart('\uFEFF');
    Guid crashId;
    Check(Guid.TryParseExact(folder,"N",out crashId),"child fixture");
    crashRoot=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+folder);
    child.WaitForExit();
    Check(child.ExitCode==42 && Directory.Exists(Path.Combine(crashRoot,"pending","original")),"process exit "+phase);
   }
   var restarted=new ChatRoomMigration(crashRoot,f.Proof,f.Digest);
   Check(restarted.Execute(restarted.DryRun(),true)==67 && restarted.Execute(restarted.DryRun(),true)==0,"recover "+phase);
  }
  Console.WriteLine("S4 passed: "+passed);
 }
 static void Preview() {
  var f=new Fixture();
  var e=f.Engine();
  string before=Tree(f.Rooms);
  Console.WriteLine("S4 合成預覽 ｜ 無正式資料連線\n"+f.Root);
  while(true) {
   var r=e.DryRun();
   Console.WriteLine("\n唯讀預覽\n"+r+"\n輸入 IMPORT 確認匯入或重跑，輸入 ROLLBACK 確認還原，Enter 離開");
   var input=Console.ReadLine();
   if(String.IsNullOrEmpty(input)) return;
   if(input=="IMPORT") {
    int added=e.Execute(r,true);
    Console.WriteLine("逐室筆數、序號與全數雜湊驗證通過，新增 "+added+" 則，已核對 "+r.Eligible+" 則");
   } else if(input=="ROLLBACK") {
    if(!Directory.Exists(Path.Combine(f.Root,"committed"))) { Console.WriteLine("尚未匯入"); continue; }
    e.Rollback(true);
    Console.WriteLine(Tree(f.Rooms)==before && Tree(f.Chats)==f.Digest?"已還原，雙目錄雜湊相符":"還原核對失敗");
   }
  }
 }
 static int Main(string[] args) {
  Console.OutputEncoding=Encoding.UTF8;
  try {
   if(args[0]=="preview") Preview();
   else if(args[0]=="test") Tests();
   else if(args[0]=="between-renames" || args[0]=="before-verify") {
    var f=new Fixture();
    Console.WriteLine(Path.GetFileName(f.Root).Substring("fixture-".Length));
    Console.Out.Flush();
    var e=f.Engine();
    e.Checkpoint=point=>{ if(point==args[0]) Environment.Exit(42); };
    e.Execute(e.DryRun(),true);
   }
   return 0;
  } catch(Exception ex) {
   Console.WriteLine(ex.Message.StartsWith("FAIL ") || ex.Message.StartsWith("S4 ")?ex.Message:"S4 已停止");
   return 1;
  }
 }
}
