using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using WhaleDesk;

class ChatRoomsS6 {
 static readonly string[] facts={
  "展覽代號是青岬。","會場定在松塔館。","開幕日期定為 6 月 18 日。","預算上限為 48000 元。",
  "決定採用紙本票。","不開放現場售票。","志工共 27 人。","尚未核准加班。",
  "小禾負責追蹤保險。","保險報價尚未收到。","取消接駁車。","備用電池需要 36 顆。"
 };
 static readonly string[] chat={"早安，繼續吧。","好，請說。","先核對進度。","我在聽。","再看下一項。","請繼續。","稍等一下。","好的。","回來了。","歡迎回來。","接著討論。","嗯。","先休息。","好。","繼續。","收到。"};
 internal static void Seed(ChatRoomStore db,Guid id,bool other) {
  for(int i=0;i<96;i++) {
   string text=i%8==2 ? (other?"藍湖讀書會只討論散文。":facts[i/8]) : chat[i%chat.Length];
   db.Append(id,i%2==0?RoomSource.DesktopUser:RoomSource.DesktopAssistant,text,false);
  }
 }
 static void Show(RoomSummary s) {
  Console.WriteLine("v{0} #{1}–{2} {3} {4}｜{5} 字，含來源與框架估算 {6}/{7} tokens {8}",
   s.Version,s.First,s.Last,new[]{"","候選","已確認","已取代","已拒絕"}[(int)s.State],
   s.Method==SummaryMethod.Manual?"人工修正":"本機 Qwen",s.Text.Count(c=>!Char.IsLowSurrogate(c)),s.Estimate,
   RoomContextBuilder.SummaryTarget,s.Estimate>RoomContextBuilder.SummaryTarget?"【超額】":"");
  Console.WriteLine(s.Text);
 }
 static void Context(ChatRoomStore db,Guid id) {
  var c=new RoomContextBuilder(db,new string('S',1008),null,new SummaryReader(db)).Build(id,8192);
  Console.WriteLine("S5｜系統 {0}，摘要 {1}/{2}，記憶 {3}/{4}，近期 {5}/{6}，回覆 {7}，合計 {8}/{9} {10}",
   c.SystemTokens,c.SummaryTokens,c.SummaryBudget,c.MemoryTokens,c.MemoryBudget,c.RecentTokens,c.RecentBudget,
   c.ReplyTokens,c.Total,c.Limit,c.SummaryTruncated?"【摘要截斷】":"");
  if(c.Summary!=null) Console.WriteLine(c.Summary.Text);
 }
 static void Generate(ChatRoomStore db,RoomQwen q,Guid id,long first,long last) {
  Console.WriteLine("讀取合成原文 #{0}–{1}，等待本機 Qwen…",first,last);
  var timer=Stopwatch.StartNew();
  var s=db.GenerateSummary(id,first,last,q.Generate);
  timer.Stop();
  Show(s);
  Console.WriteLine("生成耗時（含讀寫與檢查） {0} ms",timer.ElapsedMilliseconds);
 }
 static void Loop(ChatRoomStore db,RoomQwen q,Guid a,Guid b) {
  Guid id=a;
  for(;;) {
   Console.WriteLine("\n合成室 {0}｜A 青岬 / B 藍湖｜分段 1–64、65–96",id==a?"A":"B");
   long from,to;
   bool available=db.NextSummaryRange(id,out from,out to);
   Console.WriteLine("A/B 選室　G [起 迄] 生成（{0}）　L 歷史　S 組裝　Q 結束",
    available?"預設 "+from+"–"+to:"全室已確認");
   Console.Write("O 版本 看原文　C 版本 確認　E 版本 修正後確認　R 版本 重新生成　X 版本 拒絕\n> ");
   string line=Console.ReadLine();
   if(line==null) return;
   string[] p=line.Trim().ToUpperInvariant().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
   if(p.Length==0) continue;
   try {
    if(p.Length==1) {
     switch(p[0]) {
      case "A": id=a;continue;
      case "B": id=b;continue;
      case "Q": return;
      case "L": foreach(var x in db.Summaries(id)) Show(x); continue;
      case "S": Context(db,id);continue;
      case "G":
       if(!available) throw new SummaryError("已涵蓋全部原文，重新生成請用 R 版本。");
       Generate(db,q,id,from,to);continue;
     }
    }
    int first,last;
    if(p.Length==3 && p[0]=="G" && Int32.TryParse(p[1],out first) && Int32.TryParse(p[2],out last) && first>=1 && last>=first && last<=96) {
     Generate(db,q,id,first,last);continue;
    }
    int version;
    if(p.Length!=2 || !Int32.TryParse(p[1],out version)) throw new SummaryError("請依選單輸入，例如 G 1 96 或 C 1。");
    var s=db.Summaries(id).SingleOrDefault(x=>x.Version==version);
    if(s==null) throw new SummaryError("本室查無該版本。");
    switch(p[0]) {
     case "O": foreach(var m in db.Range(id,s.First,s.Last)) Console.WriteLine("#{0} {1} {2}",m.Sequence,m.Source,m.Text);break;
     case "C": Show(db.Review(id,version,true));Context(db,id);break;
     case "X": Show(db.Review(id,version,false));break;
     case "R": Generate(db,q,id,s.First,s.Last);break;
     case "E":
      Show(s);
      Console.Write("僅限合成文字，輸入完整修正版（單行），空白取消 > ");
      string edit=Console.ReadLine();
      if(String.IsNullOrWhiteSpace(edit)) break;
      Console.WriteLine(edit);
      Console.Write("輸入 YES 確認生效 > ");
      if(Console.ReadLine()=="YES") { Show(db.Review(id,version,true,edit));Context(db,id); }
      break;
     default: throw new SummaryError("查無指令。");
    }
   } catch(SummaryError e) { Console.WriteLine(e.Message); }
  }
 }
 static int Main(string[] args) {
  Console.OutputEncoding=Encoding.UTF8;
  string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
  try {
   if(args[0]=="test") { SummaryTests.Run(path);return 0; }
   var q=new RoomQwen();
   Console.WriteLine(q.Check());
   var db=new ChatRoomStore(path);
   Guid a=Guid.Empty,b=db.Create("藍湖");
   Seed(db,a,false);Seed(db,b,true);
   if(args[0]=="quality") {
    foreach(var m in db.Range(a,1,96)) Console.WriteLine("#{0} {1} {2}",m.Sequence,m.Source,m.Text);
    Generate(db,q,a,1,96);
    for(int i=0;i<facts.Length;i++) Console.WriteLine("[ ] #{0} {1}",3+i*8,facts[i]);
    Console.WriteLine("[ ] 逐句反查額外陳述、數字、否定與未決狀態。");
   } else if(args[0]=="preview") Loop(db,q,a,b);
   else return 1;
   return 0;
  } catch(SummaryError e) { Console.Error.WriteLine(e.Message); }
  catch(Exception e) {
   if(args[0]=="test") Console.Error.WriteLine(e);
   else Console.Error.WriteLine("隔離資料讀寫失敗，保留原檔，請檢查測試目錄。");
  }
  return 1;
 }
}
