using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

internal static class ClockIntegrationTests {
 sealed class Fake:IDiaryProbe {
  public int Samples,Hardware,Reads;
  public double Load=12,Idle=11;
  public double[] Cpu;
  public Action During;
  public bool Chat;
  public DiaryActivity Activity(){Reads++;return new DiaryActivity{IdleMinutes=Idle,FullScreen=false,Chat=Chat};}
  public DiaryResources Resources(CancellationToken ct){var r=ClockLab.Idle().Resources;if(Cpu!=null)r.Cpu=Cpu[Hardware];Hardware++;return r;}
  public double Gpu(CancellationToken ct){Samples++;if(During!=null)During();return Load;}
 }
 static DateTimeOffset noon=DiarySchedulePolicy.Local(DateTime.Today.AddHours(12)),now;
 static TimeSpan elapsed;
 static ProactiveClock Open(){return new ProactiveClock(()=>now,()=>elapsed);}
 static void Advance(double minutes){now=now.AddMinutes(minutes);elapsed+=TimeSpan.FromMinutes(minutes);}
 static void Home(string folder){
  SecureFiles.Home=SecureFiles.Inside(AppDomain.CurrentDomain.BaseDirectory,folder);
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);
  now=noon;elapsed=TimeSpan.Zero;
 }
 static void Fresh(){Home(Guid.NewGuid().ToString("N"));}
 static void Assert(bool ok,string note){if(!ok)throw new Exception(note);}
 static void Poll(ProactiveClock c,IDiaryProbe f){c.Poll(new RoundProbe(f),CancellationToken.None);}
 static ProactiveClock Queue(){
  Fresh();var c=Open();
  Assert(!c.Last.Enabled,"default");
  c.SetEnabled(true);c.Offer(Guid.NewGuid());
  Assert(c.Last.Stage==ClockStage.Waiting,c.Last.Reason);
  return c;
 }
 static void LoadChecks(){
  Action<double[],double[],double,double,string> check=(cpu,gpu,vram,game,expected)=>{
   var f=new Fake{Idle=0,Cpu=cpu};int n=0;
   var p=new SustainedProbe(f,ct=>{
    var e=new DiaryGpu.Engines{Foreground=12,Vram=vram};
    e.Add("pid_12_luid_0_engtype_3D",game);
    e.Add("pid_22_luid_1_engtype_3D",gpu[n++]);
    return e;
   });
   var d=new IdleDecision();
   var round=new RoundProbe(p);
   IdlePolicy.Evaluate(d,new IdleState(),noon,round,CancellationToken.None,InputPolicy.Proactive);
   Assert(d.Ready==(expected=="可執行")&&d.Reason.Contains(expected),expected+" / "+d.Reason);
   Console.WriteLine("PASS load "+expected);
  };
  var light=new[]{9d,98,15};
  check(light,light,45,8,"可執行");
  check(light,new[]{80d,20,85},45,8,"GPU 忙線");
  check(new[]{90d,77,20},light,45,8,"CPU 忙線");
  check(light,light,91,8,"顯示記憶體");
  check(light,light,45,42,"視窗化遊戲");
  check(light,light,Double.NaN,8,"偵測失敗");
  var diary=new IdleDecision();
  IdlePolicy.Evaluate(diary,new IdleState(),noon,new Fake{Idle=4.99},CancellationToken.None);
  Assert(!diary.Ready&&diary.Reason.Contains("5 分鐘"),"diary idle");
  var capacity=new System.Collections.Generic.Dictionary<string,ulong>{{"a",2147483648UL}};
  var usage=new System.Collections.Generic.Dictionary<string,double>{{"a",1073741824}};
  Assert(DiaryGpu.Pressure(capacity,usage)==50,"VRAM ratio");
  usage.Clear();
  try{DiaryGpu.Pressure(capacity,usage);throw new Exception("missing VRAM");}catch(IOException){}
  Console.WriteLine("PASS VRAM matching and diary idle");
 }
 static void Shared(){
  var f=new Fake();
  using(var c=Queue()){
   ClockObservation.Seed(noon);
   using(var timer=new DiarySchedule(f,null,()=>now,c)){
    Assert(SpinWait.SpinUntil(()=>timer.Last!=null&&timer.Last.Ready,5000),"diary timer");
    Assert(f.Samples==1&&f.Hardware==1&&c.Last.Reason.Contains("摘要優先")&&c.Last.Attempts==0,"one sample");
   }
  }
  using(var c=Queue()){
   ClockObservation.Seed(noon);
   f=new Fake{Load=71};
   var round=new RoundProbe(f);
   var d=DiaryStore.Decide(now,round,CancellationToken.None,()=>now);
   c.Poll(round,CancellationToken.None,d.Ready);
   Assert(!d.Ready&&c.Last.GpuValue==71&&f.Samples==1&&f.Hardware==1,"shared busy");
   Advance(5);f.Load=15;Poll(c,f);
   Assert(f.Samples==2&&c.Last.Permit>0,"fresh");
   c.Poll(new RoundProbe(f),CancellationToken.None,true);
   Assert(c.Last.Permit==0&&c.Last.Stage==ClockStage.Waiting,"yield");
   Advance(5);Poll(c,f);f.Chat=true;
   Assert(!c.Reserve(f,CancellationToken.None,c.Last.Candidate,c.Last.Permit)&&c.Last.Attempts==0,"foreground recheck");
  }
  using(var c=Queue()){
   f=new Fake{During=()=>{throw new IOException();}};
   Poll(c,f);Assert(c.Last.Next==now.AddMinutes(15)&&c.Last.Attempts==0,"fail closed");
  }
  using(var c=Queue()){
   f=new Fake{During=()=>c.SetEnabled(false)};
   Poll(c,f);Assert(!c.Last.Enabled&&c.Last.Permit==0,"disabled in flight");
  }
  using(var c=Queue()){
   SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
   f=new Fake();Poll(c,f);
   Assert(f.Reads==0&&c.Last.Stopped,"revoked before sampling");
  }
  using(var c=Queue()){
   f=new Fake{During=()=>Advance(31)};
   Poll(c,f);Assert(c.Last.Stage==ClockStage.Empty,"expiry in flight");
  }
  using(var c=Queue()){
   f=new Fake();
   using(var timer=new DiarySchedule(f,null,()=>now,c)){
    Assert(SpinWait.SpinUntil(()=>c.Last.Permit>0,5000),"clock-only callback");
    Assert(f.Samples==1&&timer.Last.Reason.Contains("關閉"),"independent");
   }
  }
  Console.WriteLine("PASS B02");
 }
 static int Child(string action,string folder,Guid id){
  Home(folder);
  var c=Open();
  if(action=="contend"){
   c.SetEnabled(true);c.Offer(id);Poll(c,new Fake());
   return c.Last.Stopped&&c.Last.Permit==0?0:1;
  }
  c.SetEnabled(true);c.Offer(id);Poll(c,new Fake());
  return c.Reserve(new Fake(),CancellationToken.None,id,c.Last.Permit)?0:2; // intentionally no Dispose
 }
 static void Other(string action,Guid id){
  var info=new ProcessStartInfo(typeof(ClockIntegrationTests).Assembly.Location,
    action+" "+Path.GetFileName(SecureFiles.Home)+" "+id){UseShellExecute=false,CreateNoWindow=true};
  using(var p=Process.Start(info))Assert(p.WaitForExit(10000)&&p.ExitCode==0,action);
 }
 static void Race(){
  using(var c=Queue()){
   var id=c.Last.Candidate;
   Other("contend",id);
   Parallel.Invoke(()=>Poll(c,new Fake()),()=>Poll(c,new Fake()));
   long permit=c.Last.Permit;
   int ok=0;
   Parallel.For(0,2,i=>{if(c.Reserve(new Fake(),CancellationToken.None,id,permit))Interlocked.Increment(ref ok);});
   Assert(permit==1&&ok==1&&c.Last.Attempts==1&&c.Last.Seconds==30,"race");
  }
  using(var c=Open()){
   Assert(c.Last.Enabled&&c.Last.Stage==ClockStage.Empty&&c.Last.Attempts==1,"restart");
   c.SetEnabled(false);c.SetEnabled(true);
   Assert(c.Last.Seconds==30,"toggle");
  }
  Console.WriteLine("PASS B03");
 }
 static void TimeChecks(){
  using(var c=Queue()){
   var f=new Fake();
   Advance(10);c.Recover(true);Poll(c,f);
   Assert(f.Reads==0&&c.Last.Next==now.AddMinutes(5),"wake buffer");
   Advance(5);Poll(c,f);Assert(f.Samples==1&&c.Last.Permit>0,"wake recheck");
   c.Recover(true);Assert(c.Last.Permit==0,"expired grant");
  }
  foreach(int m in new[]{26,30,1440,4320}){
   using(var c=Queue()){
    Advance(m);c.Recover(true);
    Assert(c.Last.Stage==ClockStage.Empty,"no catch-up");
   }
  }
  Fresh();
  using(var c=Open()){
   var f=new Fake();
   using(var timer=new DiarySchedule(f,null,()=>now,c)){
    var handler=typeof(DiarySchedule).GetMethod("PowerChanged",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
    c.SetEnabled(true);
    handler.Invoke(timer,new object[]{null,new Microsoft.Win32.PowerModeChangedEventArgs(Microsoft.Win32.PowerModes.Suspend)});
    c.Offer(Guid.NewGuid());Advance(10);
    handler.Invoke(timer,new object[]{null,new Microsoft.Win32.PowerModeChangedEventArgs(Microsoft.Win32.PowerModes.Resume)});
    Assert(f.Reads==0&&c.Last.Next==now.AddMinutes(5),"system events");
   }
  }
  Console.WriteLine("PASS B04");
  using(var c=Queue()){
   Poll(c,new Fake());now=now.AddSeconds(-1);c.Recover(false);
   Assert(c.Last.Stopped&&c.Last.Permit==0,"rollback");
   c.SetEnabled(true);Assert(!c.Last.Enabled,"not yet trusted");
  }
  using(var c=Queue()){
   Poll(c,new Fake());c.Reserve(new Fake(),CancellationToken.None,c.Last.Candidate,c.Last.Permit);
   now=now.AddDays(1);c.Recover(false);now=noon;c.Recover(false);
   Assert(c.Last.Stopped&&c.Last.Attempts==1,"jump");
   c.SetEnabled(true);Assert(c.Last.Attempts==1,"preserve");
   Advance(1440);c.Recover(false);Assert(c.Last.Attempts==0,"real day");
  }
  Console.WriteLine("PASS B05");
  foreach(int delta in new[]{-1,1}){
   using(var c=Queue()){
    Poll(c,new Fake());c.Reserve(new Fake(),CancellationToken.None,c.Last.Candidate,c.Last.Permit);
    now=now.ToOffset(now.Offset.Add(TimeSpan.FromHours(delta)));c.Recover(false);
    Assert(c.Last.Stopped,"DST");
    c.SetEnabled(true);c.Offer(Guid.NewGuid());
    Assert(c.Last.Stage==ClockStage.Empty&&c.Last.Attempts==1,"UTC interval");
   }
  }
  Console.WriteLine("PASS B06");
 }
 static void Recovery(){
  Fresh();var id=Guid.NewGuid();Other("abandon",id);
  using(var c=Open()){
   Assert(c.Last.Stopped&&c.Last.Seconds==30&&c.Last.Attempts==1,"unclean shutdown");
   c.SetEnabled(true);Advance(60);c.Offer(id);
   Assert(c.Last.Stage==ClockStage.Empty,"dedup");
  }
  var file=new ProactiveClockStore().PathName;
  string hash=SecureFiles.HashFile(file);
  SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
  using(var c=Open())Assert(c.Last.Stopped&&hash==SecureFiles.HashFile(file),"read only");
  SafetyPolicy.Save(new SafetySettings());
  File.WriteAllText(file,"\"AAAA\"");
  using(var c=Open()){
   c.SetEnabled(true);Assert(!c.Last.Enabled&&File.ReadAllText(file)=="\"AAAA\"","corrupt");
  }
  using(var c=Queue()){
   Advance(1);
   c.SetEnabled(false);
  }
  using(var c=Open())Assert(!c.Last.Enabled,"disabled");
  using(var c=Queue()){}
  using(var c=Open())Assert(c.Last.Enabled&&c.Last.Stage==ClockStage.Empty,"no replay");
  using(var c=Queue()){
   var path=new ProactiveClockStore().PathName;
   File.WriteAllText(path,"changed");
   var f=new Fake();Poll(c,f);
   Assert(c.Last.Stopped&&f.Reads==0&&File.ReadAllText(path)=="changed","external revision");
  }
  Console.WriteLine("PASS B07");
  for(int i=0;i<4;i++){
   using(var c=Queue()){
    if(i==1){
     try{Poll(c,new Fake{During=SafetyPolicy.StopAll});}catch(OperationCanceledException){}
    }else{
     if(i>=2)Poll(c,new Fake());
     if(i==3)c.Reserve(new Fake(),CancellationToken.None,c.Last.Candidate,c.Last.Permit);
     SafetyPolicy.StopAll();
    }
    c.SetEnabled(true);
    Assert(c.Last.Stopped&&c.Last.Stage==ClockStage.Empty,"stop");
    SafetyPolicy.Resume();
    Assert(c.Last.Stopped&&!c.Last.Enabled,"no auto resume");
   }
   using(var c=Open()){
    Assert(c.Last.Stopped&&!c.Last.Enabled,"restart halted");
    c.SetEnabled(true);Assert(c.Last.Enabled&&c.Last.Stage==ClockStage.Empty,"manual recovery");
   }
  }
  Console.WriteLine("PASS B08");
  using(var c=Queue()){
   id=c.Last.Candidate;
   file=new ProactiveClockStore().PathName;
   Poll(c,new Fake());
   var data=File.ReadAllText(file);
   Assert(!data.Contains(id.ToString())&&!data.Contains("Attempts"),"ciphertext");
   var record=c.Last.Record(false);
   Assert(record.Candidate==id&&record.NextUtc==c.Last.Next.Value.UtcTicks&&record.Stage==ClockStage.Permitted,"checkpoint");
   Assert(typeof(ClockRecord).GetFields().All(x=>x.FieldType.IsPrimitive||x.FieldType.IsEnum||
     x.FieldType==typeof(Guid)||x.FieldType==typeof(Guid[])),"metadata only");
   string marker="private-note-test-938";
   var probe=new Fake{During=()=>{throw new Exception(marker);}};
   c.Reserve(probe,CancellationToken.None,id,c.Last.Permit);
   Assert(!c.Last.Reason.Contains(marker),"exception redaction");
  }
  foreach(var p in Directory.GetFiles(SecureFiles.Home,"*",SearchOption.AllDirectories))
   Assert(!File.ReadAllText(p).Contains("private-note-test-938"),"no sensitive log");
  Console.WriteLine("PASS B09");
 }
 static void Diagnostics(){
  using(var c=Queue()){
   var f=new Fake{Chat=true};
   Poll(c,f);
   Assert(c.Last.JudgedAt==now&&c.Last.IdleSeconds==660&&f.Hardware==0&&f.Samples==0,"no extra sensors");
   Advance(1);Poll(c,f);
   Assert(c.Last.JudgedAt==noon&&f.Reads==1,"backoff preserves observation");
   Advance(29);Poll(c,f);
   Assert(c.Last.Stage==ClockStage.Empty&&c.Last.Attempts==0&&c.Last.Seconds==0&&f.Reads==1,"expiry");
   var trace=String.Join("",Directory.GetFiles(SecureFiles.Area("Data/Diagnostics")).Select(File.ReadAllText));
   Assert(trace.Contains("clock_deferred")&&trace.Contains("chat")&&trace.Contains("660")&&
    trace.Contains("candidate_discarded")&&trace.Contains("expired"),"defer and expire trace");
  }
  Fresh();
  using(ChannelScope.PrivateQuestion())ProactiveDiagnostics.Write(TraceEvent.task_binding);
  using(ChannelScope.DirectMessage())ProactiveDiagnostics.Write(TraceEvent.task_binding);
  Assert(!Directory.Exists(SecureFiles.Area("Data/Diagnostics")),"isolated channels cannot log desktop events");
  File.WriteAllText(SecureFiles.Area("Data/Diagnostics"),"unavailable");
  using(var c=Open()){
   c.SetEnabled(true);c.Offer(Guid.NewGuid());Poll(c,new Fake{Chat=true});
   Assert(c.Last.Enabled&&c.Last.Stage==ClockStage.Waiting&&c.Last.Attempts==0,"diagnostic failure leaves policy intact");
  }
  Console.WriteLine("PASS P0 clock diagnostics and channel isolation");
 }
 static void Preview(bool show){
  Fresh();
  var watch=Stopwatch.StartNew();
  Func<DateTimeOffset> time=()=>noon+watch.Elapsed;
  var clock=new ProactiveClock(time);
  var probe=new ClockObservation();
  using(var schedule=new DiarySchedule(probe,null,time,clock)){
   var stack=new StackPanel{Margin=new Thickness(12)};
   stack.Children.Add(new TextBlock{Foreground=Brushes.LightBlue,Text="隔離預覽  /  合成中午 12:00 起  /  真實 Windows 訊號  /  無模型",FontSize=15});
   var panel=new ProactiveClockPanel(clock);stack.Children.Add(panel);
   var diary=new Button{Content="一起測試昨日合成日記（僅模擬）",Padding=new Thickness(10)};
   var status=new TextBlock{Foreground=Brushes.White,Margin=new Thickness(8),TextWrapping=TextWrapping.Wrap};
   Action update=()=>status.Text="日記  ·  "+schedule.Last.Reason+"    CPU／RAM "+probe.Cpu+" 次    GPU "+probe.GpuCalls+" 次";
   schedule.Changed+=()=>status.Dispatcher.BeginInvoke(update);
   clock.Changed+=()=>status.Dispatcher.BeginInvoke(update);
   diary.Click+=(a,b)=>{diary.IsEnabled=false;ClockObservation.Seed(time());};
   stack.Children.Add(diary);stack.Children.Add(status);update();
   var window=new Window{Title="Sunday 生物鐘 2B  ·  隔離預覽",Content=new ScrollViewer{Content=stack},Width=650,Height=550,
    Background=new SolidColorBrush(Color.FromRgb(22,30,44)),WindowStartupLocation=WindowStartupLocation.CenterScreen};
   if(show)window.ShowDialog();
   else{
    window.Measure(new Size(650,550));
    Assert(!clock.Last.Enabled&&probe.Activities==0,"preview");
    window.Close();
   }
  }
 }
 [STAThread] public static int Main(string[] args){
  try{
   if(args.Length==3)return Child(args[0],args[1],Guid.Parse(args[2]));
   if(args.Length==1&&args[0]=="--live"){ClockObservation.Live();return 0;}
   if(args.Length==1&&args[0]=="--preview"){Preview(true);return 0;}
   LoadChecks();Shared();Race();TimeChecks();Recovery();Diagnostics();Preview(false);
   Console.WriteLine("PASS preview construction");
   return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
