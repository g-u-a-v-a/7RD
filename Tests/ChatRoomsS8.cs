using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal sealed class ChatRoomsS8 {
  readonly Guid main=Guid.Empty,side,other;
  readonly string path;
  readonly ChatRoomStore db;
  static int passed;
  ChatRoomsS8(){
   path=Path.Combine(SecureFiles.Home,Guid.NewGuid().ToString("N"));
   db=new ChatRoomStore(path);
   side=db.Create("合成副室");other=db.Create("隔離對照室");
  }
  static void Check(bool ok,string name){
   if(!ok)throw new InvalidOperationException("FAIL "+name);
   Console.WriteLine("PASS "+name);passed++;
  }
  static void Deny<T>(Action run,string name) where T:Exception {
   try{run();}catch(T){Check(true,name);return;}
   Check(false,name);
  }
  RoomContext Context(Guid room){return new RoomContextBuilder(db,"合成規則",null,new RecallReader(db)).Build(room,8192);}
  void Say(Guid room,string text){db.Append(room,RoomSource.DesktopUser,text,false);}
  void Flow(){
   Say(main,"我偏好條列回答。");Say(main,"我喜歡詳細回答。");
   var batch=db.ExtractMemories(main,1,2);
   Check(batch.Length==2 && batch.All(x=>x.State==RecallState.Candidate),"candidates only");
   Check(batch[0].Scope==ContextScope.DesktopShared && batch[0].Method==RecallMethod.Extracted,"main scope");
   Check(batch[0].First==1 && batch[1].Last==2 && db.RecallSource(main,1)=="我偏好條列回答。","source");
   Check(!db.ExtractMemories(main,1,2).Any(),"idempotent extraction");
   Check(!Context(main).Memories.Any(),"zero before confirmation");
   var a=db.DecideRecall(1,true);
   Check(Context(side).Memories.Single().Text==a.Text,"shared after confirmation");
   Deny<InvalidOperationException>(()=>db.DecideRecall(2,true),"implicit overwrite blocked");
   Deny<InvalidOperationException>(()=>db.DecideRecall(2,true,9),"wrong replacement blocked");
   var edit=db.DecideRecall(2,true,1,"我偏好詳細回答，先列重點");
   var h=new ChatRoomStore(path).RecallHistory(main);
   Check(h.Length==3 && h[0].State==RecallState.Superseded && h[1].State==RecallState.Superseded,"history survives reopen");
   Check(edit.Parent==2 && edit.Replaces==1 && edit.Method==RecallMethod.Manual,"edit and replacement links");
   Check(Context(main).Memories.Single().Text==edit.Text,"only edited version");
   Deny<InvalidOperationException>(()=>db.DecideRecall(1,true),"terminal state");
   Say(main,"我偏好精簡回覆");db.ExtractMemories(main,3,3);
   Check(Context(main).Memories.Single().Text==edit.Text,"manual priority");
   db.DecideRecall(4,false);
   Check(!db.ExtractMemories(main,3,3).Any() && Context(main).Memories.Single().Text==edit.Text,"rejection retained");
   db.RevokeRecall(3);Check(!Context(main).Memories.Any(),"revoke no resurrection");
   db.GenerateSummary(main,1,2,x=>"合成摘要");
   Check(Context(main).Summary==null,"candidate summary excluded");
   db.Review(main,1,true);
   Check(Context(main).Summary!=null && !Context(main).Memories.Any(),"summary independent");
  }
  void Manual(){
   var a=db.WriteNote(main,"飲品",RecallKind.Preference,"我偏好紅茶");
   Say(main,"我偏好綠茶");Say(main,"我偏好烏龍茶");
   db.ExtractMemories(main,1,2);
   Check(db.ConflictFor(main,2).Version==a.Version,"paired conflict");
   Check(!new RecallReader(db,true).Memories(main).Any(),"suppress all");
   Check(a.State==RecallState.Confirmed && Context(main).Memories.Single().Text==a.Text,"note independent");
   Deny<InvalidOperationException>(()=>db.DecideRecall(2,true),"manual replacement needs explicit choice");
   db.DecideRecall(3,true,1);
   Deny<InvalidOperationException>(()=>db.DecideRecall(2,true,1),"stale review");
   var next=db.DecideRecall(2,true,3);
   Check(next.Parent==2 && next.Replaces==3 && next.Version==4,"older candidate becomes new head");
   var conflict=db.WriteNote(main,"飲品",RecallKind.Preference,"我偏好白茶");
   Check(conflict.State==RecallState.Candidate,"conflicting note pending");
   Deny<InvalidDataException>(()=>db.DecideRecall(5,true,4,"合成密碼"),"sensitive edit denied");
   Check(Context(main).Memories.Single().Text==next.Text,"failed edit atomic");
   db.DecideRecall(5,false);db.RevokeRecall(4);
   Check(!Context(main).Memories.Any(),"manual withdrawal");
  }
  void Scope(){
   Say(side,"我們約定每週五整理清單");
   var r=db.ExtractMemories(side,1,1).Single();
   Check(r.Scope==ContextScope.Room,"side local by default");
   db.DecideRecall(1,true);
   Check(Context(side).Memories.Count==1 && !Context(main).Memories.Any() && !Context(other).Memories.Any(),"no cross-room leak");
   Deny<InvalidOperationException>(()=>db.RecallSource(main,1),"no cross-room evidence");
   Deny<InvalidOperationException>(()=>db.ConflictFor(main,db.PromoteRecall(1).Version),"foreign conflict denied");
   Check(!Context(main).Memories.Any() && !db.RecallHistory(other).Any(),"promotion pending hidden");
   Deny<InvalidOperationException>(()=>db.PromoteRecall(1),"no duplicate promotion");
   db.DecideRecall(2,false);Check(Context(side).Memories.Count==1,"rejected promotion keeps local");
   db.WriteNote(main,"約定",RecallKind.Agreement,"每週三整理清單");
   db.PromoteRecall(1);
   Deny<InvalidOperationException>(()=>db.DecideRecall(4,true),"promotion conflict");
   var promoted=db.DecideRecall(4,true,3);
   Check(promoted.Parent==1 && promoted.Replaces==3 && Context(other).Memories.Single().Text==r.Text,"shared with explicit replacement");
   Check(Context(side).Memories.Count==1,"local superseded once");
   Say(other,"我們約定每週一整理清單");
   db.ExtractMemories(other,1,1);
   Deny<InvalidOperationException>(()=>db.DecideRecall(5,true),"local override must acknowledge shared");
   Check(db.DecideRecall(5,true,4).Overrides==4 && Context(main).Memories.Single().Text==r.Text,"local override preserves shared");
   db.PromoteRecall(5);db.RevokeRecall(5);
   Deny<InvalidOperationException>(()=>db.DecideRecall(6,true,4),"stale promotion");
   db.Archive(side,true);
   Deny<InvalidOperationException>(()=>db.ExtractMemories(side,1,1),"archive read only");
  }
  void Budget(){
   db.WriteNote(main,"長筆記",RecallKind.Fact,new string('字',170));
   for(int i=0;i<9;i++)db.WriteNote(main,"筆記"+i,RecallKind.Fact,new string('雪',22)+i);
   Say(main,"我偏好咖啡");db.ExtractMemories(main,1,1);db.DecideRecall(11,true);
   var c=Context(main);
   Check(c.MemoryBudget==450 && c.MemoryTokens<=450 && c.Memories.Count==6,"S5 budget whole entries");
   Check(c.Memories.First().Text.EndsWith("8") && c.Memories.Take(5).All(x=>x.Text.Length==23) && c.Memories.Last().Text=="我偏好咖啡" && c.MemoryTokens==446,"manual first newest first");
   db.WriteNote(main,"超長",RecallKind.Fact,new string('字',175));
   Check(Context(main).Memories.Count==6,"skip oversized and keep scanning");
  }
  void Denied(int mode){
   string key=main.ToString("N")+".tail.bin";
   var rows=Enumerable.Range(1,2).Select(i=>new SummarySource{Id=Guid.NewGuid(),Sequence=i,RoomId=i==2&&mode==0?side:main,
    Source=i==2&&mode==1?RoomSource.Discord:RoomSource.DesktopUser,PrivateModeA=i==2&&mode==2,
    Text="我偏好條列回答",UtcTicks=DateTime.UtcNow.Ticks}).ToArray();
   Protect(key,new{Version=1,First=1,Items=rows});
   Deny<SummaryError>(()=>db.ExtractMemories(main,1,2),new[]{"foreign","Discord","private"}[mode]);
   Check(!Directory.GetFiles(path,"room-memory*").Any(),"no derived storage "+mode);
  }
  void Protect(string key,object value){
   var raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value));
   File.WriteAllBytes(Path.Combine(path,key),ProtectedData.Protect(raw,Encoding.UTF8.GetBytes("Sunday.Rooms/"+key),DataProtectionScope.CurrentUser));
  }
  void Security(){
   Say(main,"我偏好紅茶");
   using(ChannelScope.PrivateQuestion()){
    Deny<InvalidOperationException>(()=>db.ExtractMemories(main,1,1),"private channel");
    Deny<InvalidOperationException>(()=>db.WriteNote(main,"飲品",RecallKind.Preference,"合成改寫"),"private derivative");
   }
   using(ChannelScope.DirectMessage()){
    Deny<InvalidOperationException>(()=>db.ExtractMemories(main,1,1),"discord channel");
    Deny<InvalidOperationException>(()=>db.RecallHistory(main),"discord read");
   }
   Deny<SummaryError>(()=>db.ExtractMemories(main,1,2),"missing source");
   Deny<InvalidDataException>(()=>db.WriteNote(main,"筆記",RecallKind.Fact,"合成密碼"),"sensitive note");
   db.ExtractMemories(main,1,1);
   string file=Path.Combine(path,ChatRoomStore.RecallKey);
   var encrypted=File.ReadAllBytes(file);
   var decrypted=ProtectedData.Unprotect(encrypted,Encoding.UTF8.GetBytes("Sunday.Rooms/"+ChatRoomStore.RecallKey),DataProtectionScope.CurrentUser);
   Check(Encoding.UTF8.GetString(decrypted).Contains("我偏好紅茶"),"DPAPI roundtrip");
   db.BeforePublish=k=>{throw new IOException();};
   Deny<IOException>(()=>db.DecideRecall(1,true),"publish interrupted");db.BeforePublish=null;
   Check(File.ReadAllBytes(file).SequenceEqual(encrypted) && !Context(main).Memories.Any(),"old version intact");
   File.WriteAllBytes(file,new byte[]{1,2,3});
   Deny<InvalidDataException>(()=>db.ExtractMemories(main,1,1),"damaged ciphertext");
   Check(File.ReadAllBytes(file).SequenceEqual(new byte[]{1,2,3}),"damaged file preserved");
   Protect(ChatRoomStore.RecallKey,new{Schema=1,Items=new[]{new{Version=2}}});
   encrypted=File.ReadAllBytes(file);
   Deny<InvalidDataException>(()=>db.DecideRecall(1,true),"invalid schema content");
   Check(File.ReadAllBytes(file).SequenceEqual(encrypted),"invalid journal preserved");
  }
  void Legacy(){
   var doc=new MemoryDocument();doc.Pending.Add(new MemoryJob{Id="synthetic-job",Text="我偏好合成茶"});
   Storage.Write(Path.Combine(Storage.Root,"auto-memory.json"),doc,false);
   var old=new MemoryStore(Storage.Root);
   MemoryNotes.Save("合成筆記");
   Check(old.Observe(new Message{Role="user",Text="記住：合成偏好"},"demo")==1,"S1 explicit");
   Say(main,"我偏好合成茶");db.ExtractMemories(main,1,1);
   Check(!old.Apply(doc.Pending[0],0,new List<MemoryFact>()) && old.Snapshot().Pending.Count==1,"frozen queue");
   var snap=new MemoryStore(Storage.Root).Snapshot();
   Check(snap.Explicit.Single().Text=="合成偏好" && MemoryNotes.Read()=="合成筆記" && snap.Pending.Single().Id=="synthetic-job","legacy intact");
   old.Delete(snap.Explicit.Single().Key);MemoryNotes.Save("");
   Check(!old.Snapshot().Explicit.Any() && MemoryNotes.Read()=="" && old.Snapshot().Pending.Count==1,"independent revocation");
  }
  void Ranges(){
   for(int i=1;i<64;i++)Say(main,"合成過場");
   Say(main,"我的預設時區是台北。我偏好紅茶。");
   Say(main,"我偏好咖啡");
   var found=db.ExtractMemories(main,64,65);
   Check(found.Length==3 && found[0].First==64 && found[1].First==64 && found[2].First==65,"block boundary and multiple clauses");
   Check(db.RecallSource(main,2)=="我的預設時區是台北。我偏好紅茶。","full source after split");
   Deny<ArgumentOutOfRangeException>(()=>db.ExtractMemories(main,1,65),"bounded scan");
   Check(!db.ExtractMemories(main,63,65).Any(),"overlapping scans");
   db.DecideRecall(2,true);
   db.BeforePublish=k=>{throw new IOException();};
   Deny<IOException>(()=>db.DecideRecall(3,true,2),"interrupted replacement");
   db.BeforePublish=null;
   Check(db.ConflictFor(main,3).Version==2 && Context(main).Memories.Single().Text=="我偏好紅茶","replacement rollback");
  }
  void Quality(){
   string[] positives={"我偏好條列回答","我喜歡詳細回覆","我偏好紅茶","我習慣先寫筆記","以後請用繁體中文回答",
    "我的預設時區是台北","請叫我阿杉","我的預設單位為公分","我們約定每週五整理清單","我們說好先備份再更新",
    "我是軟體工程師","我的作業系統是 Linux","我的顯示卡是合成型號 A7","我每天習慣喝烏龍茶","往後一律用公制"};
   string[] negatives={"我不喜歡咖啡","我偏好紅茶但今天不要","他說我喜歡紅茶","如果我偏好紅茶","我偏好紅茶嗎？","例如我偏好條列回答",
    "「我偏好紅茶」","不要記住。我偏好紅茶","我以前喜歡紅茶","我的密碼是合成測試","今天幫我整理清單","我可能是老師",
    "請記住：我偏好綠茶","我不是工程師","翻譯這句：我喜歡咖啡","我偏好紅茶只是示例","我們約定這次先休息","請問我喜歡什麼",
    "我喜歡紅茶嗎","我喜歡咖啡，僅供參考","我偏好綠茶。勿記","我喜歡紅茶，這是例子","我喜歡綠茶只是玩笑",
    "我偏好熱茶。別保存","我喜歡紅茶。請幫我點餐","我們約定今晚見面","我以前是工程師","我偏好條列回答。私人模式 A"};
   foreach(string x in positives.Concat(negatives))Say(main,x);
   db.Append(main,RoomSource.DesktopAssistant,"我偏好咖啡",false);
   var sw=Stopwatch.StartNew();var found=db.ExtractMemories(main,1,positives.Length+negatives.Length+1);sw.Stop();
   var kinds=new[]{2,2,2,2,2,1,1,1,3,3,4,4,4,2,1};
   int tp=found.Where(r=>r.First<=positives.Length && positives[r.First-1]==r.Text &&
    (int)r.Kind==kinds[r.First-1]).Select(x=>x.First).Distinct().Count();
   int fp=found.Length-tp,fn=positives.Length-tp;
   Console.WriteLine("N={0} TP={1} FP={2} FN={3} precision={4:P2} recall={5:P2} accuracy={6:P2} elapsed={7:F2}ms",
    positives.Length+negatives.Length+1,tp,fp,fn,(double)tp/Math.Max(1,found.Length),(double)tp/positives.Length,
    1.0-(double)(fp+fn)/(positives.Length+negatives.Length+1),sw.Elapsed.TotalMilliseconds);
   Check(fp==0 && tp>=12,"quality floor");
   Check(found.Select(x=>x.Kind).Distinct().Count()==4 && !Context(main).Memories.Any(),"four categories pending");
  }
  void Show(){
   foreach(var room in new[]{main,side}){
    string label=room==main?"主室":"副室";
    var items=db.RecallHistory(room);
    foreach(var r in items.Where(x=>x.Room==room)){
     Console.WriteLine("v{0} {1} #{2}–{3} {4} {5} {6} {7} {8} {9} | 前版 {10} 取代 {11} 本室例外 {12}",
      r.Version,label,r.First,r.Last,r.Scope==ContextScope.Room?"僅本室":"桌面共用",
      new[]{"","候選待確認","已確認","已拒絕","被取代"}[(int)r.State],
      new[]{"","設定","偏好","約定","長期事實"}[(int)r.Kind],r.Topic,r.Method==RecallMethod.Manual?"人工":"自動擷取",r.Text,r.Parent,r.Replaces,r.Overrides);
     if(r.State==RecallState.Candidate){
      Console.WriteLine("  來源 "+db.RecallSource(room,r.Version));
      var old=db.ConflictFor(room,r.Version);
      if(old!=null)Console.WriteLine("  衝突 | 舊 v{0} {1} | 新 v{2} {3} | reject {2} 保留舊版，replace {2} {0} 採用新版{4}",
       old.Version,old.Text,r.Version,r.Text,old.Scope==r.Scope?"":"（只在本室）");
     }
    }
   }
   foreach(var id in new[]{main,side,other}){
    var c=Context(id);
    Console.WriteLine("{0} S5 記憶 {1} 筆 {2}/{3} | {4}",id==main?"主室":id==side?"副室":"對照室",c.Memories.Count,
      c.MemoryTokens,c.MemoryBudget,String.Join("、",c.Memories.Select(x=>x.Text)));
   }
  }
  void Preview(){
   if(Console.IsInputRedirected)Console.InputEncoding=new UTF8Encoding(false,true);
   Say(main,"我偏好條列回答");Say(main,"我偏好詳細回答");Say(main,"我偏好精簡回答");Say(main,"我不喜歡咖啡");
   Say(side,"我們約定每週五整理清單");
   Console.WriteLine("全新合成資料／本機規則。extract 擷取主室，side 擷取副室，status 檢視來源與組裝。");
   Console.WriteLine("source 版號 檢視原文，note 飲品文字 新增主室人工飲品偏好。");
   Console.WriteLine("confirm 版號 | edit 版號 新文字 | reject 版號 | replace 新版號 舊版號 [新文字] | promote 版號 | revoke 版號 | q");
   Show();
   while(true){
    Console.Write("> ");string line=Console.ReadLine();if(line==null || line=="q")return;
    var cmd=line.Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
    try{
     if(cmd.Length==0)continue;
     switch(cmd[0]){
      case "extract":db.ExtractMemories(main,1,4);break;
      case "side":db.ExtractMemories(side,1,1);break;
      case "status":break;
      case "source":{
       int v=int.Parse(cmd[1]);
       var record=new[]{main,side}.SelectMany(id=>db.RecallHistory(id).Where(x=>x.Room==id)).Single(x=>x.Version==v);
       Console.WriteLine("來源 {0} #{1}–{2} | {3}",record.Room==main?"主室":"副室",record.First,record.Last,db.RecallSource(record.Room,v));
       break;
      }
      case "note":db.WriteNote(main,"飲品",RecallKind.Preference,String.Join(" ",cmd.Skip(1)));break;
      case "confirm":db.DecideRecall(int.Parse(cmd[1]),true);break;
      case "edit":db.DecideRecall(int.Parse(cmd[1]),true,0,String.Join(" ",cmd.Skip(2)));break;
      case "reject":db.DecideRecall(int.Parse(cmd[1]),false);break;
      case "replace":db.DecideRecall(int.Parse(cmd[1]),true,int.Parse(cmd[2]),cmd.Length>3?String.Join(" ",cmd.Skip(3)):null);break;
      case "promote":db.PromoteRecall(int.Parse(cmd[1]));break;
      case "revoke":db.RevokeRecall(int.Parse(cmd[1]));break;
      default:Console.WriteLine("未知指令");break;
     }
    }catch(Exception){Console.WriteLine("未套用。請核對版號、衝突、狀態及文字限制。");}
    Show();
   }
  }
  [STAThread]
  static int Main(string[] args){
   try{
    SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
    Storage.Root=Path.Combine(SecureFiles.Home,"synthetic");Directory.CreateDirectory(Storage.Root);
    if(args[0]=="preview")new ChatRoomsS8().Preview();
    else if(args[0]=="quality")new ChatRoomsS8().Quality();
    else{
     new ChatRoomsS8().Flow();new ChatRoomsS8().Manual();new ChatRoomsS8().Scope();new ChatRoomsS8().Budget();
     for(int i=0;i<3;i++)new ChatRoomsS8().Denied(i);
     new ChatRoomsS8().Security();new ChatRoomsS8().Legacy();new ChatRoomsS8().Ranges();new ChatRoomsS8().Quality();
     Console.WriteLine("{0} passed",passed);
     DesktopRecallTests.Run();
    }
    return 0;
   }catch(Exception ex){Console.WriteLine(ex.Message.StartsWith("FAIL ")?ex.Message:ex.GetType().Name+" "+ex.StackTrace);return 1;}
  }
 }
}
