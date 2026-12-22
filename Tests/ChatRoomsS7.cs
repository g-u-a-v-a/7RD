using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal sealed class ChatRoomsS7 : IDiaryProbe {
  static readonly Guid MainRoom=Guid.Empty;
  readonly ChatRoomStore db;
  readonly string path;
  readonly DiaryActivity activity=new DiaryActivity{FullScreen=false,IdleMinutes=0};
  readonly DiaryResources resources=new DiaryResources{AvailablePercent=60,AvailableGiB=10};
  double gpu;
  int calls,minutes;
  volatile bool simulateBusy;
  readonly System.Diagnostics.Stopwatch previewTime=new System.Diagnostics.Stopwatch();
  static int passed;
  static void Check(bool ok,string name){
   if(!ok)throw new Exception("FAIL "+name);
   Console.WriteLine("PASS "+name);passed++;
  }
  public DiaryActivity Activity(){return activity;}
  public DiaryResources Resources(CancellationToken ct){return simulateBusy?new DiaryResources{Cpu=95,AvailableGiB=10,AvailablePercent=50}:resources;}
  public double Gpu(CancellationToken ct){return gpu;}
  DateTimeOffset Now(){return new DateTimeOffset(2026,12,23,10,0,0,TimeSpan.FromHours(8)).AddMinutes(Volatile.Read(ref minutes)+5*(previewTime.ElapsedMilliseconds/12000));}
  ChatRoomsS7(int count=1){
   path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
   db=new ChatRoomStore(path); Seed(MainRoom,count,"楓葉");
  }
  void Seed(Guid id,int n,string name){
   for(int i=0;i<n;i++)db.Append(id,RoomSource.DesktopUser,name+"計畫第 "+(i+1)+" 步，星期三改到星期五。",false);
  }
  string Fake(string input){
   calls++;
   if(input.Contains("楓葉")==input.Contains("雪松"))throw new InvalidDataException();
   return input.Contains("楓葉")?"楓葉改期至星期五":"雪松改期至星期五";
  }
  SummarySchedule Worker(Func<string,string> model=null,int limit=12,int seconds=600){
   return new SummarySchedule(db,this,Now,model??Fake,limit,seconds);
  }
  ScheduleState Step(SummarySchedule w,int delta=5){Interlocked.Add(ref minutes,delta);w.Tick();return w.Snapshot();}
  void Queue(){
   var other=db.Create("合成副室");Seed(other,65,"雪松");
   var archived=db.Create("封存");Seed(archived,1,"雪松");db.Archive(archived,true);
   using(var w=Worker()){
    w.Tick();Check(!w.Snapshot().Enabled && calls==0 && !File.Exists(Path.Combine(path,"summary-schedule.bin")),"default off");
    bool blocked=false;
    try{using(Worker()){}}catch(IOException){blocked=true;}
    Check(blocked,"single owner");
    activity.Chat=true;w.Enable(true);var s=Step(w);
    Check(s.Pending.Count==5 && s.Pending[0].Last==64 && s.Pending[1].Room==other,"round robin and block boundary");
    Check(!s.Pending.Any(p=>p.Room==archived),"archive skipped");
    Check(calls==0 && s.Status=="忙線延後","chat busy");
    Check(Step(w).Pending.Count==5,"scan deduplicated");
   }
   using(var w=Worker()){
    Check(w.Snapshot().Pending.Count==5 && w.Snapshot().Enabled,"restart restores pending");
    activity.Chat=false;
    var s=Step(w);
    Check(calls==1 && s.Pending.Count==4 && s.Completed.Room==MainRoom,"resume with recent keyboard input");
    Check(w.Candidates().Length==1,"candidate status");
    Check(db.Summaries(MainRoom).Single().State==SummaryState.Candidate && new SummaryReader(db).Summary(MainRoom)==null,"D13");
    db.Review(MainRoom,1,false);
    Check(Step(w,1).Attempts==1,"minimum gap");
    Step(w);db.Review(other,1,true);
   }
   using(var w=Worker()){
    for(int i=0;i<5;i++)Step(w);
    Check(calls==5 && w.Snapshot().Pending.Count==0,"no replay after restart");
    Check(db.Summaries(MainRoom).Length==3 && db.Summaries(MainRoom)[0].State==SummaryState.Rejected,"rejected skipped");
    Check(db.Summaries(other).Length==2 && db.Summaries(other)[0].State==SummaryState.Confirmed,"confirmed skipped");
    Check(db.Recent(MainRoom,1).Single().Sequence==129,"original preserved");
    Seed(other,1,"雪松");Check(Step(w).Completed.First==66,"incremental tail");
    w.Enable(false);Seed(other,1,"雪松");Step(w);Check(calls==6,"off stops");
   }
  }
  void Busy(){
   using(var w=Worker()){
    w.Enable(true);activity.FullScreen=true;
    Check(Step(w).Attempts==0,"fullscreen");
    activity.FullScreen=false;resources.Cpu=90;
    Check(Step(w,30).Attempts==0,"cpu");
    resources.Cpu=55;Check(Step(w,30).Attempts==0,"cpu hysteresis");
    resources.Cpu=10;resources.AvailableGiB=1;
    Check(Step(w,30).Attempts==0,"ram");
    resources.AvailableGiB=9;gpu=90;Check(Step(w,30).Attempts==0,"gpu");
    gpu=10;Check(Step(w,30).Attempts==1,"idle resumes");
   }
  }
  void Limits(){
   using(var w=Worker(null,1)){
    w.Enable(true);minutes=13*60;
    Check(Step(w,0).Status=="安靜時段","23:00");
    Check(Step(w,535).Attempts==0,"07:55");
    Check(Step(w).Attempts==1,"08:00");
    Check(Step(w).Status=="每日配額不足" && calls==1,"attempt cap");
    Check(Step(w,1440).Attempts==1 && calls==2,"next day");
   }
   using(var w=Worker(null,12,130)){
    Check(Step(w).Status=="每日配額不足" && calls==2,"seconds cap across restart");
   }
  }
  void Retry(){
   using(var w=Worker(x=>{
    if(++calls==1)throw new SummaryError("未載入");
    if(calls==2)throw new TimeoutException();
    throw new Exception("NEVER-LOG");
   })){
    w.Enable(true);Check(Step(w).Error=="模型未載入","unloaded");
    Check(Step(w).Error=="逾時","timeout after 5");
    Check(Step(w,10).Status=="退避中" && calls==2,"15 minute delay");
    var s=Step(w);
    Check(s.Halted && calls==3 && s.Error=="生成或寫入失敗" && !db.Summaries(MainRoom).Any(),"stop on third, no partial or raw exception");
   }
   using(var w=Worker()){
    Check(Step(w,30).Halted && calls==3,"halt persists");
    w.Enable(true);Check(Step(w).Completed!=null,"manual resume");
   }
  }
  void Marked(int kind){
   string key=MainRoom.ToString("N")+".tail.bin";
   var row=new SummarySource{Id=Guid.NewGuid(),Sequence=1,RoomId=kind==0?Guid.NewGuid():MainRoom,
    PrivateModeA=kind==1,Source=kind==2?RoomSource.Discord:RoomSource.DesktopUser,Text="DENIED",UtcTicks=DateTime.UtcNow.Ticks};
   string body=new JavaScriptSerializer().Serialize(new{Version=1,First=1,Items=new[]{row}});
   File.WriteAllBytes(Path.Combine(path,key),ProtectedData.Protect(Encoding.UTF8.GetBytes(body),
    Encoding.UTF8.GetBytes("Sunday.Rooms/"+key),DataProtectionScope.CurrentUser));
   using(var w=Worker()){
    w.Enable(true);Step(w);
    var s=db.ReadSchedule();
    Check(s.Pending.Count==0 && calls==0 && s.Error=="來源不合規，略過該室" &&
     !new JavaScriptSerializer().Serialize(s).Contains("DENIED") && !db.Summaries(MainRoom).Any(),
     new[]{"foreign room","private A","Discord"}[kind]);
   }
  }
  void Crash(bool after){
   using(var w=Worker(x=>{
    db.BeforePublish=k=>{if(after || k.EndsWith(".summaries.bin")){
     if(!after || k=="summary-schedule.bin")throw new IOException();
    }};
    return Fake(x);
   })){
    w.Enable(true);Step(w);db.BeforePublish=null;
    Check(db.Summaries(MainRoom).Length==(after?1:0),"atomic publish "+after);
   }
   using(var w=Worker()){
    Step(w,20);
    Check(calls==(after?1:2) && db.Summaries(MainRoom).Length==1,"recover "+after);
   }
  }
  void Race(){
   using(var w=Worker(x=>{db.GenerateSummary(MainRoom,1,1,Fake);return "duplicate";})){
    w.Enable(true);Step(w);Check(db.Summaries(MainRoom).Length==1,"manual race");
   }
  }
  void TimerTest(){
   using(var started=new ManualResetEvent(false))
   using(var finish=new ManualResetEvent(false))
   using(var w=Worker(x=>{started.Set();finish.WaitOne(3000);return Fake(x);})){
    w.Enable(true);w.Start(20);
    Check(started.WaitOne(3000) && w.Snapshot().Running,"timer in progress");
    w.Tick();activity.Chat=true;w.Enable(false);finish.Set();
    Check(SpinWait.SpinUntil(()=>!w.Snapshot().Running,3000) && calls==1 && !w.Snapshot().Enabled,"finish current only");
   }
  }
  void Show(SummarySchedule w){
   var s=w.Snapshot();
   Console.WriteLine("{0:HH:mm} {1} | 使用 {2}/3、{3}s | 最近完成 {4} 失敗 {5} {6}",Now(),s.Status,s.Attempts,s.Seconds,s.Completed,s.Failed,s.Error);
   foreach(var j in s.Pending)Console.WriteLine("{0} {1}",s.Running&&j==s.Pending[0]?"進行中":"待處理",j);
   foreach(var item in w.Candidates())Console.WriteLine("{0} #{1}–{2} 候選待確認",item.Room.ToString("N").Substring(0,8),item.First,item.Last);
  }
  void More(){
   using(var w=Worker()){
    w.Enable(true);
    using(File.Open(Path.Combine(path,"store.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
     Check(Step(w).Status.Contains("延後重查"),"store contention");
    }
    Check(Step(w).Pending.Count==7,"bounded batch");
    Check(Step(w).Pending.Count==7,"refill bounded queue");
   }
  }
  void Interrupt(){
   using(var w=Worker(x=>{db.BeforePublish=k=>{throw new IOException();};return Fake(x);})){
    w.Enable(true);Step(w);db.BeforePublish=null;
    Check(db.ReadSchedule().Running && !db.Summaries(MainRoom).Any(),"interruption before publish");
   }
   using(var w=Worker()){
    Check(w.Snapshot().Failures==1 && w.Snapshot().Seconds==130,"interruption charged");
    Check(Step(w).Completed!=null && calls==2,"retry interrupted range");
   }
  }
  void Light(){
   activity.Draft=false;activity.Model=false;activity.RecentChat=false;activity.Jobs=0;
   activity.ApprovalInputChanged=false;
   using(var w=Worker()){
    w.Enable(true);activity.Failure="SYNTHETIC";
    Check(Step(w).Status=="感測失敗延後","probe failed closed");
    activity.Failure=null;resources.Cpu=28;gpu=21;
    Check(Step(w,15).Completed!=null,"light use");
   }
  }
  void Preview(){
   Seed(db.Create("合成副室"),80,"雪松");
   simulateBusy=true;
   Console.WriteLine("每 12 秒自動前進 5 分鐘，輸入 status 查看。00000000 為主室。");
   Console.WriteLine("合成資料／假生成器／初始 CPU 忙線。on 開啟，busy 忙線，idle 解除，step 前進 5 分鐘並掃描，status 查看，off 關閉，q 離開");
   using(var w=Worker(x=>{Thread.Sleep(600);return Fake(x);},3)){
    Show(w);
    bool started=false;
    while(true){
     var cmd=Console.ReadLine();
     if(cmd==null || cmd=="q")return;
     if(cmd=="on"){
      previewTime.Start();w.Enable(true);w.Tick();
      if(!started){w.Start(500);started=true;}
     }
     if(cmd=="off")w.Enable(false);
     if(cmd=="busy" || cmd=="idle"){
      simulateBusy=cmd=="busy";Console.WriteLine(simulateBusy?"CPU 95%":"已解除，待下次檢查");
     }
     if(cmd=="step")Step(w);
     try{Show(w);}catch(IOException){Console.WriteLine("儲存中，請再輸入 status");}
    }
   }
  }
  void Local(){
   using(var w=new SummarySchedule(db,new DiaryIdleProbe(()=>new DiaryActivity()),()=>DateTimeOffset.Now,new RoomQwen().Generate,1)){
    w.Enable(true);w.Tick();var s=w.Snapshot();w.Enable(false);
    Console.WriteLine("本機 Qwen 單段：{0} {1} {2}s",s.Status,s.Error,s.Seconds);
    if(s.Attempts==0 && s.Enabled){Console.WriteLine("延後，未驗證，請稍後重試。");return;}
    Check(s.Completed!=null && db.Summaries(MainRoom).Single().State==SummaryState.Candidate,"local Qwen candidate");
   }
  }
  static int Main(string[] args){
   try{
    if(args[0]=="preview")new ChatRoomsS7(129).Preview();
    else if(args[0]=="Local")new ChatRoomsS7(4).Local();
    else{
     new ChatRoomsS7(129).Queue();new ChatRoomsS7().Busy();new ChatRoomsS7(129).Limits();
     new ChatRoomsS7().Retry();for(int i=0;i<3;i++)new ChatRoomsS7().Marked(i);
     new ChatRoomsS7().Crash(false);new ChatRoomsS7().Crash(true);new ChatRoomsS7().Race();new ChatRoomsS7().TimerTest();
     new ChatRoomsS7(520).More();new ChatRoomsS7().Interrupt();new ChatRoomsS7().Light();
     Console.WriteLine("{0} passed",passed);
    }
    return 0;
   }catch(Exception e){Console.WriteLine(e.Message.StartsWith("FAIL ")?e.Message:e.GetType().Name+" "+e.StackTrace);return 1;}
  }
 }
}
