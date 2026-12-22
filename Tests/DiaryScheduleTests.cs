using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

class DiaryScheduleTests {
 sealed class Signals:IDiaryProbe {
  public DiaryActivity A=new DiaryActivity{IdleMinutes=12,FullScreen=false};
  public DiaryResources R=new DiaryResources{AvailableGiB=6,AvailablePercent=40,Cpu=12};
  public double Load=18;
  public int Cheap,Hardware,Samples;
  public Action Sampling;
  public DiaryActivity Activity(){Cheap++;return A;}
  public DiaryResources Resources(CancellationToken ct){Hardware++;return R;}
  public double Gpu(CancellationToken ct){Samples++;if(Sampling!=null)Sampling();return Load;}
 }
 static DateTimeOffset noon=DiarySchedulePolicy.Local(DateTime.Today.AddHours(12));
 static string target=DiarySchedulePolicy.Day(noon.Date.AddDays(-1));
 static void Isolate(){
  SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"synthetic-"+Guid.NewGuid().ToString("N"));
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");
  Directory.CreateDirectory(Storage.Root);
  DiaryStore.SetEnabled(true);
 }
 static void Seed(){
  DiaryStore.AddNote(new Message{Role="user",Text="synthetic-only 昨天整理了一份清單。"},noon.AddDays(-1));
 }
 static DiaryScheduleState Fresh(){return new DiaryScheduleState{Enabled=true,BudgetDay=DiarySchedulePolicy.Day(noon.Date)};}
 static DiaryDecision Decide(Signals f,DiaryScheduleState state=null,DateTimeOffset? when=null,DiaryView source=null){
  var s=state??Fresh();var now=when??noon;
  var d=DiarySchedulePolicy.Plan(s,now,source??DiaryStore.View(now.Date.AddDays(-1)));
  DiarySchedulePolicy.Evaluate(d,s,now,f,CancellationToken.None);
  return d;
 }
 static DiaryDecision RealStore(Signals f){
  return DiaryStore.Decide(noon,f,CancellationToken.None,()=>noon);
 }
 static void Check(bool ok,string label){
  if(!ok)throw new Exception("FAIL "+label);
  Console.WriteLine("PASS "+label);
 }
 static void SummaryFixture(string status,bool edited){
  var view=DiaryStore.View(noon.Date.AddDays(-1));
  var summary=new DiarySummary{Day=target,Version=1,Status=status,Model="fixture",SourceDigest=view.Digest,UserEdited=edited,
   GeneratedAt=noon.ToString("o"),Items=new[]{new SummaryItem{Text="fixture",SourceEventIds=new[]{view.Events[0].Id}}}};
  var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(SecureFiles.Json().Serialize(summary)),
   Encoding.UTF8.GetBytes("Sunday.Diary.v1|Summaries/"+target),DataProtectionScope.CurrentUser);
  SecureFiles.Save(Path.Combine(Storage.Root,"Diary","Summaries",target+".dpapi"),Convert.ToBase64String(bytes));
 }
 static void Preview(bool smoke=false){
  Seed();
  using(var service=new DiarySchedule(smoke?(IDiaryProbe)new Signals():new DiaryIdleProbe(()=>new DiaryActivity()))){
   var window=new Window{Title="Sunday · 1B-2A 隔離預覽（不執行推論）",Width=640,Height=690,MinWidth=480,MinHeight=450,
    Background=new SolidColorBrush(Color.FromRgb(22,25,43)),WindowStartupLocation=WindowStartupLocation.CenterScreen};
   var tabs=new TabControl{Margin=new Thickness(12),Background=window.Background};
   var live=new StackPanel();
   live.Children.Add(new TextBlock{Text="昨天已有合成事件。此頁讀取 Windows 訊號，不連接正式版。聊天與任務數僅限本預覽程序。勾選後可切到其他視窗，等待下一次檢查再回來看結果。",Foreground=Brushes.LightGray,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(16,12,16,0)});
   live.Children.Add(new DiarySchedulePanel(service));
   tabs.Items.Add(new TabItem{Header="實際偵測",Content=new ScrollViewer{Content=live}});
   var scenarios=new StackPanel();
   var sample=new DiarySchedulePanel(null);
   var menu=new ComboBox{Margin=new Thickness(16),Padding=new Thickness(8),ItemsSource=new[]{
    "合成 · 空閒","合成 · 全螢幕遊戲","合成 · 正在輸入","合成 · 重要任務","合成 · GPU 82%","合成 · 偵測失敗",
    "合成 · 23:00 安靜時段","合成 · 請求額度用盡","合成 · 正在聊天","合成 · RAM 不足","合成 · 螢幕鎖定","合成 · 隔日到期"}};
   menu.SelectionChanged+=(sender,e)=>{
    var f=new Signals();var s=Fresh();var time=noon;
    switch(menu.SelectedIndex){
     case 1:f.A.FullScreen=true;break;
     case 2:f.A.IdleMinutes=1;break;
     case 3:f.A.Jobs=2;break;
     case 4:f.Load=82;break;
     case 5:f.Load=Double.NaN;break;
     case 6:time=time.AddHours(11);break;
     case 7:s.Requests=3;break;
     case 8:f.A.Chat=true;break;
     case 9:f.R.AvailableGiB=1;break;
     case 10:f.A.Locked=true;break;
     case 11:s.Pending=target;time=time.AddDays(1);break;
    }
    sample.Display(Decide(f,s,time));
   };
   scenarios.Children.Add(menu);
   scenarios.Children.Add(new TextBlock{Text="此頁使用合成訊號與中午 12:00 的測試時鐘，不寫入實際排程。",Margin=new Thickness(16,0,16,0),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray});
   scenarios.Children.Add(sample);menu.SelectedIndex=0;
   tabs.Items.Add(new TabItem{Header="合成情境",Content=new ScrollViewer{Content=scenarios}});
   window.Content=tabs;
   if(!smoke){window.ShowDialog();return;}
   window.ShowActivated=false;window.ShowInTaskbar=false;window.Opacity=0;
   window.Show();
   try{
    window.UpdateLayout();
    Check(live.IsLoaded&&live.ActualWidth>0&&live.ActualHeight>0,"WPF live tab");
    tabs.SelectedIndex=1;
    window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
    var card=(StackPanel)sample.Children.OfType<Border>().Single().Child;
    var heading=card.Children.OfType<TextBlock>().First();
    for(int i=0;i<menu.Items.Count;i++){
     menu.SelectedIndex=i;window.UpdateLayout();
     if(heading.Text.StartsWith("可執行")!=(i==0))throw new Exception("Scenario "+i+" "+heading.Text);
    }
    Check(menu.Items.Count==12&&sample.IsLoaded&&sample.ActualWidth>0,"WPF 12 simulation scenarios");
   }finally{window.Close();}
  }
 }
 [STAThread] static int Main(string[] args){
  try{
   Console.OutputEncoding=new UTF8Encoding(false);Isolate();
   if(args.Contains("--preview"))Preview();else if(args.Contains("--measure"))Measure();else Tests();
   return 0;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }

 static void Measure(){
  Seed();DiaryStore.EnableSimulation(true);
  using(var p=System.Diagnostics.Process.GetCurrentProcess()){
   GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
   long memory=p.PrivateMemorySize64;var cpu=p.TotalProcessorTime;
   var watch=System.Diagnostics.Stopwatch.StartNew();
   using(var service=new DiarySchedule(new DiaryIdleProbe(()=>new DiaryActivity()))){
    Thread.Sleep(65000);
    p.Refresh();
    var d=service.Last;
    Console.WriteLine("reason={0}, pending={1}, GPU={2}, next={3}",d.Reason,d.Pending,d.Gpu,d.Next);
    Console.WriteLine("elapsed={0:F2}s cpu={1:F1}ms normalized={2:F5}% privateDelta={3:F2}MiB logicalCPU={4}",watch.Elapsed.TotalSeconds,
     (p.TotalProcessorTime-cpu).TotalMilliseconds,100*(p.TotalProcessorTime-cpu).TotalSeconds/watch.Elapsed.TotalSeconds/Environment.ProcessorCount,
     (p.PrivateMemorySize64-memory)/1048576.0,Environment.ProcessorCount);
   }
  }
 }
 static void Tests(){
  var f=new Signals();
  Check(!DiaryStore.Schedule().Enabled,"A01 disabled by default");
  using(var off=new DiarySchedule(f)){
   Thread.Sleep(100);
   Check(f.Cheap==0&&f.Samples==0&&!off.Last.Next.HasValue,"A02 no worker or GPU");
  }
  DiaryStore.EnableSimulation(true);
  DiaryStore.AddNote(new Message{Role="user",Text="today"},noon);
  DiaryStore.AddNote(new Message{Role="user",Text="older"},noon.AddDays(-2));
  Check(RealStore(f).Pending==null&&f.Cheap==0,"A04 no yesterday, zero probes");
  Seed();
  var d=RealStore(f);
  Check(d.Ready&&d.Pending==target&&DiaryStore.Schedule().Pending==target,"A03 only yesterday");
  Check(RealStore(f).Ready&&DiaryStore.Schedule().Pending==target&&DiaryStore.View(noon.Date.AddDays(-1)).Summary==null,"C09 one date, no inference");
  SummaryFixture("Generated",false);
  f=new Signals();
  Check(RealStore(f).Pending==null&&f.Cheap==0,"A05 valid summary skipped");
  SummaryFixture("Confirmed",false);
  Check(RealStore(f).Pending==null,"D06 confirmed");
  SummaryFixture("UserEdited",true);
  DiaryStore.AddNote(new Message{Role="user",Text="changed"},noon.AddDays(-1));
  Check(RealStore(f).Pending==null&&DiaryStore.View(noon.Date.AddDays(-1)).Protected,"D06 stale edited");
  DiaryStore.ClearSummary(DiaryStore.View(noon.Date.AddDays(-1)));
  Check(RealStore(f).Pending==null&&DiaryStore.Schedule().Reason.Contains("清除")&&f.Cheap==0,"D07 clear survives reload");
  Isolate();Seed();DiaryStore.EnableSimulation(true);
  f=new Signals();
  Check(!Decide(f,null,noon.AddHours(11)).Ready&&!Decide(f,null,noon.AddHours(-12)).Ready&&
   !Decide(f,null,noon.AddHours(-4).AddSeconds(-1)).Ready&&f.Cheap==0&&Decide(f,null,noon.AddHours(-4)).Ready,"A06 quiet boundaries");
  var s=Fresh();s.Successes=1;
  Check(!Decide(f,s).Ready,"A07 success cap");
  s=Fresh();s.Requests=3;
  Check(!Decide(f,s).Ready,"A08 request cap");
  s=Fresh();s.Seconds=180;
  Check(!Decide(f,s).Ready,"A08 time cap");
  s=Fresh();s.LastRequestUtc=noon.UtcTicks-TimeSpan.TicksPerMinute*14;
  Check(!Decide(f,s).Ready&&Decide(f,s,noon.AddMinutes(1)).Ready,"A08 request interval");
  s=Fresh();s.Requests=3;
  var path=Path.Combine(Storage.Root,"Diary","auto-summary-state.dpapi");
  var cipher=ProtectedData.Protect(Encoding.UTF8.GetBytes(SecureFiles.Json().Serialize(s)),
   Encoding.UTF8.GetBytes("Sunday.Diary.v1|auto-summary-state"),DataProtectionScope.CurrentUser);
  SecureFiles.Save(path,Convert.ToBase64String(cipher));
  Check(!RealStore(f).Ready&&DiaryStore.Schedule().Requests==3,"A09 persisted cap");
  Check(!Decide(f,s,noon.AddDays(-1)).Ready&&s.Requests==3&&s.BudgetDay==DiarySchedulePolicy.Day(noon.Date),"A10 clock rollback");
  Isolate();Seed();DiaryStore.EnableSimulation(true);
  f=new Signals();f.A.FullScreen=true;
  Check(!Decide(f).Ready&&f.Hardware==0,"B01 fullscreen");
  Check(DiaryIdleProbe.Covers(-1920,0,0,1080,-1920,0,0,1080)&&!DiaryIdleProbe.Covers(0,0,1920,1040,0,0,1920,1080),"B02 borderless and maximized");
  f=new Signals();s=Fresh();f.Load=60;
  Check(!Decide(f,s).Ready,"B03 GPU threshold");
  f.Load=45;bool held=!Decide(f,s).Ready;f.Load=35;bool freed=Decide(f,s).Ready;f.Load=48;
  Check(held&&freed&&Decide(f,s).Ready&&!Decide(f).Ready,"B04 GPU hysteresis");
  f=new Signals();f.R.Cpu=75;s=Fresh();
  Check(!Decide(f,s).Ready&&f.Samples==0,"B05 CPU");
  f.R.Cpu=55;held=!Decide(f,s).Ready;f.R.Cpu=50;
  Check(held&&Decide(f,s).Ready,"B05 recovery");
  f=new Signals();f.R.AvailableGiB=1.99;held=!Decide(f).Ready;
  f.R.AvailableGiB=6;f.R.AvailablePercent=14;
  Check(held&&!Decide(f).Ready&&f.Samples==0,"B06 RAM");
  f=new Signals();f.A.IdleMinutes=299.0/60;
  held=!Decide(f).Ready&&f.Hardware==0;
  f.A.IdleMinutes=5;
  Check(held&&Decide(f).Ready,"B07 diary 299 blocked, 300 ready");
  f=new Signals();f.A.IdleMinutes=4.99;
  Check(!Decide(f).Ready&&f.Hardware==0,"B07 input");
  f.A.IdleMinutes=5;f.A.Draft=true;
  Check(!Decide(f).Ready&&f.Hardware==0,"B08 draft");
  f.A.Draft=false;f.A.Failure="鎖定狀態偵測失敗";
  Check(Decide(f).Failed&&f.Samples==0,"B09 signal failed");
  f.A.Failure=null;f.A.ShellBusy=true;
  Check(!Decide(f).Ready&&f.Samples==0,"B01 shell presentation busy");
  f.A.ShellBusy=false;f.A.Locked=true;
  Check(!Decide(f).Ready&&f.Samples==0,"B10 lock skips GPU");
  f=new Signals();f.Sampling=()=>{throw new IOException("fixture exception");};
  Check(RealStore(f).Failed&&DiaryStore.Schedule().Reason=="GPU偵測失敗","B09 sensor error reason persisted");
  f=new Signals();f.Load=Double.NaN;s=Fresh();
  Check(Decide(f,s).Next==noon.AddMinutes(15)&&Decide(f,s).Next==noon.AddMinutes(30)&&Decide(f,s).Next==noon.AddMinutes(60),"D02 probe failure backoff");
  f=new Signals();f.A.Chat=true;
  Check(!Decide(f).Ready,"C01 chat blocks admission");
  f.A.Chat=false;f.Sampling=()=>f.A.Draft=true;
  Check(!Decide(f).Ready,"C02 input during probe");
  f=new Signals();f.Sampling=()=>f.A.Jobs=1;
  Check(!Decide(f).Ready,"C03 task during probe");
  f=new Signals();f.A.Model=true;
  Check(!Decide(f).Ready&&f.Samples==0,"C04/C05 model busy");
  f=new Signals();f.A.RecentChat=true;
  Check(!Decide(f).Ready,"C01 post-chat grace");
  f=new Signals();f.A.Jobs=1;
  Check(!RealStore(f).Ready&&f.Samples==0&&DiaryStore.Schedule().Requests==0&&DiaryStore.Schedule().Seconds==0,"D01 busy costs zero");
  s=Fresh();Decide(f,s);Decide(f,s);
  Check(Decide(f,s).Next==noon.AddMinutes(15)&&Decide(f,s,noon.AddHours(1)).Next==noon.AddMinutes(90),"D02 persistent load backoff");
  Check(!Decide(f,s,noon.AddDays(1)).Ready&&s.Pending==null,"D08 expires, no backlog");
  s=Fresh();Decide(f,s);
  Check(Decide(f,s,noon.AddDays(4)).Pending==null,"C08 resume after several days");
  f=new Signals();f.Sampling=()=>DiaryStore.AddNote(new Message{Role="user",Text="source revision"},noon.AddDays(-1));
  bool blocked=false;
  try{RealStore(f);}catch(IOException){blocked=true;}
  Check(blocked,"D05 changing source rejects decision");
  f=new Signals();
  blocked=false;
  try{DiaryStore.Decide(noon,f,CancellationToken.None,()=>noon.AddDays(1));}catch(IOException){blocked=true;}
  Check(blocked,"C08 crossing day during sample");
  f.Sampling=()=>RealStore(new Signals());
  blocked=false;
  try{RealStore(f);}catch(IOException){blocked=true;}
  Check(blocked&&DiaryStore.Schedule().Pending==target,"C09 competing snapshots cannot overwrite");
  f=new Signals();f.Sampling=()=>DiaryStore.EnableSimulation(false);blocked=false;
  try{RealStore(f);}catch(IOException){blocked=true;}
  Check(blocked&&!DiaryStore.Schedule().Enabled&&DiaryStore.Schedule().Pending==null,"C07 disabled mid-probe");
  f=new Signals();DiaryStore.EnableSimulation(true);
  using(var service=new DiarySchedule(f)){
   SafetyPolicy.StopAll();
   Check(service.Last.Reason.Contains("緊急停止")&&!service.Last.Next.HasValue,"C06 emergency stop");
   SafetyPolicy.Resume();
   Check(!service.Last.Next.HasValue,"C06 no automatic emergency resume");
  }
  Check(!File.ReadAllText(path).Contains("synthetic-only")&&!File.ReadAllText(path).Contains(target),"D10 encrypted metadata");

  File.WriteAllText(path,"broken");
  using(var damaged=new DiarySchedule(f)){
   Check(!damaged.Last.Next.HasValue&&File.ReadAllText(path)=="broken","D09 corrupt state fails closed");
  }
  Isolate();Preview(true);
 }
}
