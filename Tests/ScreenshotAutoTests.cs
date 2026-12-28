using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WhaleDesk;

internal static class ScreenshotAutoTests {
 sealed class Probe:IDiaryProbe {
  public bool Chat,Heavy,Fault;
  public int Reads;
  public double Minutes=10;
  public DiaryActivity Activity(){Reads++;return new DiaryActivity{FullScreen=false,IdleMinutes=Minutes,Chat=Chat};}
  public DiaryResources Resources(CancellationToken token){return new DiaryResources{Cpu=Heavy?92:5,AvailableGiB=8,AvailablePercent=55};}
  public double Gpu(CancellationToken token){if(Fault)throw new IOException("PDH item C0000BC6");return 5;}
 }
 static int passed,calls;
 static readonly Probe probe=new Probe();
 static DateTimeOffset now=DateTimeOffset.UtcNow;
 static string root,other,cache;
 static readonly Settings config=new Settings();
 static Func<string,CancellationToken,Task<string>> send=(body,ct)=>Task.FromResult("網頁|中");
 static Task<string> Fake(string body,CancellationToken token){
  Interlocked.Increment(ref calls);
  return send(body,token);
 }
 static ScreenshotAuto Start(bool live=false,int timeout=30000,bool timer=false){
  return new ScreenshotAuto(new ScreenshotClassifier(config,live?null:(Func<string,CancellationToken,Task<string>>)Fake,timeout,probe),
   probe,()=>now,timer);
 }
 static void Step(ScreenshotAuto service,int seconds=0){
  now=now.AddSeconds(seconds);
  service.Step().GetAwaiter().GetResult();
 }
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);passed++;
 }
 static ScreenshotPlan Scan(string dir,ScreenshotAuto service){
  return ScreenshotPlan.Scan(dir,false,CancellationToken.None,auto:service);
 }
 static void Manual(ScreenshotPlan plan,ScreenshotAuto service){
  new ScreenshotClassifier(config,Fake,pressure:probe).Run(plan,CancellationToken.None,s=>{},service).GetAwaiter().GetResult();
 }
 static void Draw(string dir,string name,int kind){ScreenshotClassifierTests.Draw(Path.Combine(dir,name+".png"),kind);}
 static string[] Snapshot(string path){return ScreenshotClassifierTests.Snapshot(path);}
 [STAThread] static int Main(string[] args){
  try{
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"isolated");
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   cache=Path.Combine(Storage.Root,"ScreenshotClassifyCache.json");
   root=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"images")).FullName;
   if(args.Contains("--live"))Live();
   else Test();
   Console.WriteLine(passed+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
 static void Live(){
  string[] expected={"遊戲","聊天","文件"};
  for(int i=0;i<3;i++)Draw(root,i.ToString(),i);
  var before=Snapshot(root);
  using(var service=Start(true)){
   service.Configure(root,true);
   for(int i=0;i<3;i++){
    Step(service,120);
    Console.WriteLine(service.Status);
   }
  }
  using(var service=Start(true)){
   var plan=Scan(root,service);
   foreach(var item in plan.Items)Console.WriteLine(item.Name+" expected "+expected[int.Parse(item.Name.Substring(0,1))]+" actual "+item.Reason);
   Check(plan.Items.All(i=>i.Reason.Contains("快取"))&&File.Exists(cache),"three real 4B results persisted after restart");
  }
  Check(before.SequenceEqual(Snapshot(root)),"synthetic images unchanged");
 }
 static void Test(){
  other=Directory.CreateDirectory(root+"-other").FullName;
  Draw(root,"a",0);Draw(root,"b",1);Draw(other,"c",2);
  File.Copy(Path.Combine(root,"a.png"),Path.Combine(root,"alias.png"));
  File.WriteAllText(Path.Combine(root,"bad.png"),"broken");
  foreach(var sub in new[]{"整理後","sub"})Draw(Directory.CreateDirectory(Path.Combine(root,sub)).FullName,"inside",2);
  var before=Snapshot(root);
  var outside=Snapshot(other);
  using(var s=Start()){
   Step(s);
   Check(!s.Enabled&&probe.Reads==0&&calls==0&&!Directory.Exists(Storage.Root),"default off, no probes, scans, requests or writes");
   foreach(var path in new[]{Path.GetPathRoot(root),@"\\server\share\images"}){
    bool refused=false;
    try{s.Configure(path,true);}catch(IOException){refused=true;}
    Check(refused&&!s.Enabled,"reject "+path);
   }
   s.Configure(root,false);Step(s);
   Check(probe.Reads==0&&!File.Exists(cache)&&s.Status.Contains("尚未盤點"),"selecting a folder alone starts nothing");
   s.Configure(root,true);
   probe.Minutes=4;Step(s);probe.Minutes=10;
   Check(calls==0&&s.Status.Contains("5 分鐘"),"recent input pauses");
   probe.Heavy=true;Step(s,30);probe.Heavy=false;
   Check(calls==0&&s.Status.Contains("CPU"),"heavy CPU pauses");
   probe.Chat=true;Step(s,30);probe.Chat=false;
   Check(calls==0&&s.Status.Contains("聊天"),"chat pauses before scan");
   Step(s,30);
   Check(calls==1&&File.Exists(cache)&&s.Status.Contains("已分類 2 · 待分類 1 · 略過 1"),"one inference, two copies, broken skipped, no nested or organized images");
   var json=File.ReadAllText(cache);
   Check(json.Contains(SecureFiles.HashFile(Path.Combine(root,"a.png")))&&json.Contains("UtcTicks")&&json.Length<300&&
    !json.Contains(".png")&&!json.Contains("base64")&&!json.Contains(root),"hash key and metadata only");
   Step(s,2);
   Check(calls==1,"spacing between single requests");
   probe.Chat=true;Step(s,1);probe.Chat=false;
   Check(calls==1,"chat interrupts queue between images");
   s.Configure(root,false);Step(s,300);
   Check(calls==1&&!s.Enabled,"off prevents next image");
  }
  using(var s=Start()){
   Check(!s.Enabled&&s.Folder==root,"disabled choice persisted");
   var p=Scan(root,s);
   Check(p.Items[0].Target==@"整理後\網頁\2026-11\a.png"&&p.Items[0].Reason.Contains("快取")&&p.Items[0].Reason.Contains("信心：中"),"plan applies cache with confidence and month");
   var stored=File.ReadAllText(cache);
   Manual(p,s);
   Check(calls==2&&p.Items[2].Reason.Contains("即時")&&stored==File.ReadAllText(cache),"manual only misses and no writes while off");
   s.Configure(root,true);
  }
  using(var s=Start(timer:true)){
   Check(s.Enabled&&s.Folder==root&&SpinWait.SpinUntil(()=>s.Status.Contains("已分類 3 · 待分類 0"),8000)&&calls==3,
    "startup timer resumes only missing image");
   var p=Scan(root,s);
   foreach(var i in p.Items)i.Suggest();
   Check(p.Items[0].Category=="2026-11","clear suggestions only");
   Manual(p,s);
   Check(calls==3&&p.Items.Take(3).All(i=>i.Reason.Contains("快取")),"manual reapplies cache, zero requests");
   s.Configure(other,true);
   Check(!s.Status.Contains(root+"\n")&&s.Status.Contains("尚未盤點"),"new folder resets counts");
   Step(s);
   Check(calls==4&&s.Status.Contains("已分類 1 · 待分類 0"),"only new folder counted");
   s.Clear();
   Check(s.Status.Contains("已分類 0 · 待分類 1")&&File.ReadAllText(cache)=="{}","atomic clear resets counts");
   Step(s);
   Check(calls==5&&s.Status.Contains("已分類 1"),"can classify again");
   Step(s,299);Check(calls==5,"no early rescan");
  }
  Check(before.SequenceEqual(Snapshot(root))&&outside.SequenceEqual(Snapshot(other)),"names, directories, UTC timestamps and SHA-256 unchanged");
  Draw(other,"c",1);
  using(var s=Start()){
   Step(s);
   Check(calls==6&&Scan(other,s).Items[0].Reason.Contains("快取"),"new content under same name and timestamp");
   s.Clear();
   send=(b,t)=>{throw new System.Net.Http.HttpRequestException();};
   Step(s);Step(s,119);
   Check(calls==7&&File.ReadAllText(cache)=="{}"&&s.Status.Contains("未就緒"),"offline no writes, two-minute backoff");
   send=(b,t)=>Task.FromResult("invalid");
   Step(s,1);
   Check(calls==8&&File.ReadAllText(cache)=="{}"&&s.Status.Contains("格式"),"invalid reply not cached");
   send=(b,t)=>Task.FromResult("聊天|低");
   Step(s,120);
   Check(calls==9&&Scan(other,s).Items[0].Category=="聊天","recovery after backoff");
   Draw(other,"new",2);
   Step(s,299);Check(calls==9,"new file waits for scheduled scan");
   Step(s,1);Check(calls==10&&s.Status.Contains("已分類 2"),"new file picked up at five minutes");
  }
  File.WriteAllText(cache,"{corrupt");
  using(var s=Start()){
   Step(s);
   Check(calls==11&&s.Status.Contains("空快取")&&s.Status.Contains("已分類 1"),"corruption falls back to empty and recovers");
   s.Clear();
   config.Endpoint="https://example.invalid";Step(s);
   config.Endpoint=LlamaServer.Endpoint;config.Model="other";Step(s,120);
   Check(calls==11&&File.ReadAllText(cache)=="{}","wrong endpoint or model never sent");
   config.Model=LlamaServer.Alias;
  }
  using(var s=Start(timeout:500)){
   send=(b,t)=>new TaskCompletionSource<string>().Task;
   Step(s);
   Check(calls==12&&s.Status.Contains("逾時")&&File.ReadAllText(cache)=="{}","timeout ignored");
  }
  using(var s=Start()){
   foreach(var action in new Action[]{()=>s.Configure(other,false),()=>s.Configure(root,true),s.Clear,BackgroundInference.Interrupt}){
    s.Configure(other,true);
    var started=new ManualResetEventSlim();
    var late=new TaskCompletionSource<string>();
    send=(b,t)=>{started.Set();return late.Task;};
    var work=s.Step();
    Check(started.Wait(5000)&&s.Status.Contains("正在分類"),"single active request visible");
    action();late.SetResult("文件|高");
    Check(work.Wait(5000)&&File.ReadAllText(cache)=="{}","cancel, switch, clear or foreground drops late result");
   }
   send=(b,t)=>Task.FromResult("文件|高");
   Step(s,30);
   Check(s.Status.Contains("已分類 1"),"resume after foreground interruption");
   s.Clear();
   var submitted=new ManualResetEventSlim();
   var reply=new TaskCompletionSource<string>();
   send=(b,t)=>{submitted.Set();return reply.Task;};
   var inFlight=s.Step();
   Check(submitted.Wait(5000),"image submitted before external move");
   var preview=Scan(other,s);
   var first=preview.Items.First();
   string moved=Directory.CreateDirectory(Path.Combine(other,"整理後")).FullName;
   File.Move(Path.Combine(other,first.Name),Path.Combine(moved,first.Name));
   reply.SetResult("文件|高");
   inFlight.GetAwaiter().GetResult();
   Check(s.Apply(first)&&first.Category=="文件","concurrent inventory and move preserve in-flight hash result");
   send=(b,t)=>Task.FromResult("遊戲|高");
   Step(s,3);Step(s,300);
   Check(s.Status.Contains("已分類 1 · 待分類 0"),"organized file absent on rescan");
   s.Clear();
   Draw(other,"x",0);Draw(other,"y",1);
   Step(s,300);
   File.Move(Path.Combine(other,"x.png"),Path.Combine(moved,"x.png"));
   int sent=calls;
   Step(s,3);
   Check(sent==calls&&s.Status.Contains("重新盤點"),"missing queued path invalidates batch without a model call");
   File.Move(Path.Combine(other,"y.png"),Path.Combine(moved,"y.png"));
   Step(s,30);
   Check(sent==calls&&s.Status.Contains("已分類 1 · 待分類 0"),"refresh after batch move counts remaining files only");
   probe.Fault=true;
   Step(s,300);
   foreach(int seconds in new[]{30,60,120,240,300,300}){
    int reads=probe.Reads;
    Step(s,seconds-1);
    Check(probe.Reads==reads&&s.Status.Contains("PDH item C0000BC6")&&s.Status.Contains("，"+seconds+" 秒後自動重測"),"automatic failure pauses for "+seconds+" seconds");
    Step(s,1);
   }
   probe.Fault=false;
   Step(s,300);
   string progress;bool canCancel;
   Check(s.TryProgress(out progress,out canCancel)&&progress.Contains("1/1")&&progress.Contains("等待下次盤點")&&canCancel,"auto progress recovers without resending completed items");
   s.Clear();
   var blocked=new TaskCompletionSource<string>();
   var startedAuto=new ManualResetEventSlim();
   send=(b,t)=>{startedAuto.Set();return blocked.Task;};
   var automatic=s.Step();
   Check(startedAuto.Wait(5000)&&s.TryProgress(out progress,out canCancel)&&progress.Contains("0/1")&&!progress.Contains(".png"),"auto tray status omits private file names");
   s.CancelAutomatic();blocked.SetResult("網頁|高");
   automatic.GetAwaiter().GetResult();
   sent=calls;
   Step(s,600);
   Check(calls==sent&&s.Status.Contains("已取消")&&File.ReadAllText(cache)=="{}","cancel in-flight automatic request and suppress restart");
   send=(b,t)=>Task.FromResult("遊戲|高");
   s.Configure(other,true);Step(s);
   Page(s);
  }
 }
 static void Page(ScreenshotAuto service){
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
  var host=new DockPanel();
  int prompts=0;
  bool allow=false;
  var worker=new ScreenshotClassifier(config,Fake,pressure:probe);
  var page=new ScreenshotPage(host,CancellationToken.None,m=>{prompts++;return allow;},config,worker,service);
  var window=new Window{Content=host,Width=580,Height=700,ShowInTaskbar=false};
  try{
   ToolboxVisibility.Attach(window,()=>page.Occupied||service.KeepWindow);
   ToolboxVisibility.Show(window);
   Action layout=()=>{window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();};
   layout();
   var toggle=ScreenshotClassifierTests.Find<CheckBox>(host).Single(c=>Object.Equals(c.Content,"空閒自動分類"));
   Func<string,Button> button=name=>ScreenshotClassifierTests.Find<Button>(host).Single(b=>Object.Equals(b.Content,name));
   Action<string> click=name=>{
    button(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var watch=System.Diagnostics.Stopwatch.StartNew();
    do{Thread.Sleep(10);layout();}while(!button("開始盤點").IsEnabled&&watch.ElapsedMilliseconds<5000);
    if(!button("開始盤點").IsEnabled)throw new TimeoutException(name);
   };
   page.Choose(other);
   click("開始盤點");
   var item=ScreenshotClassifierTests.Find<ListBox>(host).Single().Items.Cast<ScreenshotItem>().Single();
   Check(toggle.IsChecked==true&&item.Reason.Contains("快取")&&button("清除分類").IsEnabled&&prompts==0,"tool page shows persisted toggle and cached plan without prompts");
   var original=item.Choice;
   var priorCache=File.ReadAllText(cache);
   item.Choice="文件";
   Check(item.Choice!=original&&File.ReadAllText(cache)==priorCache,"editing a cached suggestion leaves persisted cache unchanged");
   click("全選");
   var batch=ScreenshotClassifierTests.Find<ComboBox>(host).Single(c=>System.Windows.Automation.AutomationProperties.GetName(c)=="批次類別");
   var stamp=File.GetLastWriteTimeUtc(cache);
   batch.SelectedItem="未分類";click("套用至勾選項目");
   Check(item.Choice=="未分類"&&File.ReadAllText(cache)==priorCache&&File.GetLastWriteTimeUtc(cache)==stamp,"batch leaves cache untouched");
   click("復原批次改類別");
   Check(item.Choice=="文件"&&File.ReadAllText(cache)==priorCache&&File.GetLastWriteTimeUtc(cache)==stamp,"undo restores override without rewriting cache");
   click("套用至勾選項目");
   click("清除分類");
   Check(!button("復原批次改類別").IsEnabled,"clear drops batch undo");
   Check(item.Category=="2026-11"&&!button("清除分類").IsEnabled,"tool page restores month only");
   int count=calls;
   click("內容分類");
   Check(count==calls&&item.Reason.Contains("快取")&&item.Choice==original,"tool page manual cache hit restores original prediction");
   click("清除快取");
   Check(prompts==1&&service.Status.Contains("已分類 1"),"declining cache clear preserves entries");
   allow=true;click("清除快取");
   Check(prompts==2&&service.Status.Contains("已分類 0")&&item.Reason.Contains("快取"),"confirmed clear preserves current plan");
   click("內容分類");
   Check(calls==count+1&&item.Reason.Contains("即時")&&service.Status.Contains("已分類 1"),"manual miss fills enabled cache");
   service.Configure(root,true);service.Clear();
   count=calls;
   Task.Run(()=>Step(service)).GetAwaiter().GetResult();
   window.WindowState=WindowState.Minimized;layout();
   Check(!window.IsVisible&&service.Status.Contains("2/3"),"auto inventory remains active when minimized");
   Task.Run(()=>Step(service,3)).GetAwaiter().GetResult();
   ToolboxVisibility.Show(window);layout();
   Check(calls==count+2&&ScreenshotClassifierTests.Find<TextBlock>(host).Any(t=>t.Text.Contains("3/3")&&t.Text.Contains("等待下次盤點")),"auto progress refreshes on reopen with no duplicate requests");
   window.Hide();
   service.Clear();
   var submitted=new ManualResetEventSlim();
   var late=new TaskCompletionSource<string>();
   send=(b,t)=>{submitted.Set();return late.Task;};
   var work=Task.Run(()=>service.Step());
   if(!submitted.Wait(5000))throw new TimeoutException("automatic request");
   ToolboxVisibility.Show(window);layout();
   Check(!button("執行搬移").IsEnabled&&button("取消自動分類").IsEnabled&&
    ScreenshotClassifierTests.Find<TextBlock>(host).Any(t=>t.Text.Contains("暫停手動盤點")),"auto classification explains blocked manual operations after reopening");
   window.Close();layout();
   Check(!window.IsVisible&&!work.IsCompleted&&service.KeepWindow,"close keeps automatic request alive");
   ToolboxVisibility.Show(window);layout();
   button("取消自動分類").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   late.SetResult("遊戲|高");
   work.GetAwaiter().GetResult();
   window.Hide();ToolboxVisibility.Show(window);layout();
   Check(service.Status.Contains("已取消")&&!button("取消自動分類").IsEnabled,"reopened page cancels automatic classification");
   toggle.IsChecked=false;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(!service.Enabled&&prompts==2,"tool page switch stops service, no unsolicited confirmation");
  }finally{window.Close();}
 }
}
