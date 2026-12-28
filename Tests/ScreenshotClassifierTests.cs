using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Brushes=System.Drawing.Brushes;
using Color=System.Drawing.Color;
using WhaleDesk;

internal static class ScreenshotClassifierTests {
 sealed class ChatFixture:ISundayModel,ISundayTools,ISundayRunStore {
  public async Task<ModelReply> Plan(Settings s,Conversation c,object[] tools,Action<string,string> delta,CancellationToken ct){
   await Task.Yield();
   delta("text","收到"+c.Messages.Last().Text);
   return new ModelReply{Finish="stop",Calls=new List<ToolCall>()};
  }
  public Task<ModelReply> Continue(Settings s,Conversation c,ToolCall call,ToolOutcome o,object[] tools,Action<string,string> delta,CancellationToken ct){throw new NotSupportedException();}
  public Task<ModelReply> Ground(Settings s,ToolOutcome o,Action<string,string> delta,CancellationToken ct){throw new NotSupportedException();}
  public Task<string> Ask(Settings s,ToolOutcome o,CancellationToken ct){throw new NotSupportedException();}
  public object[] Offered(string text,bool pending){return null;}
  public Task<ToolOutcome> Execute(ToolCall call,Conversation c,Message m,OperationHelp h,CancellationToken ct){throw new NotSupportedException();}
  public Task Verify(ToolOutcome o,CancellationToken ct){throw new NotSupportedException();}
  public void SaveConversation(Conversation c){}
  public void SaveRun(SundayRun run){}
 }
 static int passed;
 static readonly string[] expected={"遊戲","聊天","文件"};
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);passed++;
 }
 internal static string[] Snapshot(string root){
  return Directory.GetFileSystemEntries(root,"*",SearchOption.AllDirectories).Concat(new[]{root}).OrderBy(p=>p)
   .Select(p=>p+" "+File.GetLastWriteTimeUtc(p).Ticks+" "+(Directory.Exists(p)?"":SecureFiles.HashFile(p))).ToArray();
 }
 internal static void Draw(string path,int kind){
  using(var pic=new Bitmap(1080,720))
  using(var g=Graphics.FromImage(pic))
  using(var title=new Font("Arial",24, System.Drawing.FontStyle.Bold))
  using(var text=new Font("Arial",16)){
   g.Clear(Color.WhiteSmoke);
   if(kind==0){
    g.Clear(Color.SkyBlue);
    g.FillRectangle(Brushes.ForestGreen,0,610,1080,110);
    g.FillRectangle(Brushes.SaddleBrown,0,640,1080,80);
    g.DrawString("HP",title,Brushes.DarkRed,30,20);
    g.FillRectangle(Brushes.Red,100,25,210,30);
    g.DrawString("LEVEL 03       SCORE 002450       TIME  01:45",title,Brushes.Navy,340,20);
    for(int i=0;i<3;i++){
     int x=330+i*245,y=480-i*105;
     g.FillRectangle(Brushes.Sienna,x,y,175,35);
     for(int j=0;j<3;j++){
      g.FillEllipse(Brushes.Gold,x+10+j*52,y-75,32,44);
      g.DrawEllipse(Pens.OrangeRed,x+10+j*52,y-75,32,44);
     }
    }
    g.FillRectangle(Brushes.Blue,175,530,56,80);
    g.FillRectangle(Brushes.Bisque,175,475,56,55);
    g.FillRectangle(Brushes.Purple,165,460,80,22);
    g.FillRectangle(Brushes.Black,213,490,10,10);
    g.FillRectangle(Brushes.Gray,960,350,8,260);
    g.FillRectangle(Brushes.Red,968,350,80,60);
   }else if(kind==1){
    g.FillRectangle(Brushes.MidnightBlue,0,0,1080,85);
    g.DrawString("Messages    /    Alex   (online)",title,Brushes.White,36,22);
    int y=110;
    foreach(string line in new[]{"Hi!  Are you free today?","Yes! Want to get lunch?","How about noon?","Sounds good! See you there."}){
     bool left=y%240==110;
     int x=left?100:505;
     g.FillEllipse(left?Brushes.Gray:Brushes.Teal,left?20:990,y,62,62);
     g.FillRectangle(left?Brushes.LightGray:Brushes.LightGreen,x,y,465,84);
     g.DrawString(line,text,Brushes.Black,x+20,y+10);
     g.DrawString("10:32",text,Brushes.Gray,x+390,y+50);
     y+=120;
    }
    g.FillRectangle(Brushes.White,30,620,1000,70);
    g.DrawString("Type a message ...",text,Brushes.Gray,60,640);
    g.DrawString("Send",title,Brushes.Blue,900,635);
   }else{
    g.Clear(Color.LightGray);
    g.FillRectangle(Brushes.White,125,0,830,720);
    g.DrawString("Quarterly Project Report",title,Brushes.Black,210,65);
    g.DrawLine(Pens.Black,210,122,865,122);
    for(int i=0;i<3;i++){
     g.DrawString((i+1)+". "+new[]{"Overview","Methods","Results"}[i],title,Brushes.Black,210,145+i*160);
     g.DrawString("The research team reviewed the quarterly survey results.\nThe following section summarizes the project milestones\nand key recommendations for the next reporting period.",text,Brushes.Black,210,195+i*160);
    }
    g.DrawString("Page 1 of 6",text,Brushes.Gray,470,665);
   }
   pic.Save(path,System.Drawing.Imaging.ImageFormat.Png);
  }
  File.SetLastWriteTime(path,new DateTime(2026,11,2,13,0,0));
 }
 sealed class Probe:IDiaryProbe {
  public bool Busy,Fault;
  public DiaryActivity Activity(){return new DiaryActivity{FullScreen=false,IdleMinutes=0};}
  public DiaryResources Resources(CancellationToken token){return new DiaryResources{Cpu=Busy?95:10,AvailableGiB=8,AvailablePercent=60};}
  public double Gpu(CancellationToken token){if(Fault)throw new IOException("PDH C0000BB8");return 1;}
 }
 static string Run(ScreenshotPlan plan,Func<string,CancellationToken,Task<string>> send,int timeout=30000,
  Settings settings=null,CancellationToken cancel=default(CancellationToken),Probe probe=null){
  return new ScreenshotClassifier(settings??new Settings(),send,timeout,probe??new Probe()).Run(plan,cancel,s=>{}).GetAwaiter().GetResult();
 }
 static void Live(ScreenshotPlan plan){
  var watch=System.Diagnostics.Stopwatch.StartNew();
  Console.WriteLine(new ScreenshotClassifier(new Settings()).Run(plan,CancellationToken.None,Console.WriteLine).GetAwaiter().GetResult());
  int correct=0,classified=0;
  for(int i=0;i<3;i++){
   var item=plan.Items[i];
   if(item.Failure==null)classified++;
   if(item.Category==expected[i])correct++;
   Console.WriteLine(item.Name+" expected "+expected[i]+" actual "+(item.Failure==null?item.Category:"未分類")+" "+item.Reason);
  }
  Console.WriteLine("Live classified "+classified+"/3, correct "+correct+"/3, elapsed "+watch.Elapsed);
 }
 [STAThread] static int Main(string[] args){
  try{
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"isolated");
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   string root=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"images")).FullName;
   for(int i=0;i<3;i++)Draw(Path.Combine(root,i+".png"),i);
   var before=Snapshot(root);
   var plan=ScreenshotPlan.Scan(root,false,CancellationToken.None);
   if(args.Contains("--live"))Live(plan);
   else{Test(plan);Batch(plan);}
   Check(before.SequenceEqual(Snapshot(root))&&!Directory.Exists(SecureFiles.Home),"read-only paths, UTC ticks, SHA-256 and no app storage");
   if(!args.Contains("--live"))Page(root);
   Console.WriteLine(passed+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
 static void Batch(ScreenshotPlan plan){
  var items=plan.Items;
  items[0].Suggest("遊戲","低",cached:true);
  items[1].Suggest(failure:"測試失敗");
  items[2].Suggest("文件","低");
  items[2].Choice="其他";
  items[0].Selected=items[1].Selected=true;
  items[2].Selected=false;
  var prior=items.Select(i=>i.Detail).ToArray();
  plan.ApplyBatch("聊天",false);
  Check(items[0].Target==@"整理後\聊天\2026-11\0.png"&&items[1].Target==@"整理後\聊天\2026-11\1.png"&&
   items[2].Detail==prior[2]&&!items[2].Selected,"batch updates both checked paths and leaves unchecked low row untouched");
  foreach(var invalid in new[]{null,"","照片","文件 ",@"..\聊天","待確認"}){
   bool refused=false;
   try{plan.ApplyBatch(invalid,false);}catch(ArgumentException){refused=true;}
   Check(refused&&items.Take(2).All(i=>i.Choice=="聊天")&&plan.CanUndoBatch,"reject batch without losing undo ["+invalid+"]");
  }
  plan.ApplyBatch("聊天",false);
  items[1].Selected=false;
  plan.UndoBatch();
  Check(prior.SequenceEqual(items.Select(i=>i.Detail))&&!items[1].Selected&&!plan.CanUndoBatch,
   "undo after no-op restores cached prediction and failure regardless of later check changes");
  items[1].Selected=items[2].Selected=true;
  plan.ApplyBatch("網頁",true);
  Check(items[1].Detail==prior[1]&&items[1].Selected&&items.Where(i=>i.LowConfidence).All(i=>i.Choice=="網頁"),
   "filtered batch updates both low rows only");
  plan.ApplyBatch("未分類",true);
  Check(items[0].Target==@"整理後\2026-11\0.png"&&items[2].Target==@"整理後\2026-11\2.png",
   "batch unclassified restores month suggestions");
  items[0].Choice="文件";
  plan.UndoBatch();
  Check(items[0].Choice=="文件"&&items[2].Choice=="網頁"&&!plan.CanUndoBatch,
   "only latest batch undone and newer individual edit preserved");
 }
 static void Test(ScreenshotPlan plan){
  var items=plan.Items;
  var noPid=new SustainedProbe(new Probe(),ct=>new DiaryGpu.Engines{Foreground=0,Peak=21,Vram=30,Foreground3D=99},true);
  Check(noPid.Gpu(CancellationToken.None)==21&&noPid.Pressure==null,"missing foreground uses valid aggregate load only");
  var pressure=new SustainedProbe(new Probe(),ct=>new DiaryGpu.Engines{Foreground=0,Peak=70,Vram=96},true);
  Check(pressure.Gpu(CancellationToken.None)==70&&pressure.Pressure.Contains("記憶體"),"missing foreground preserves VRAM guard");
  var sensor=new Probe{Fault=true};
  var worker=new ScreenshotClassifier(new Settings(),(body,ct)=>Task.FromResult("聊天|高"),pressure:sensor);
  var notices=new List<string>();
  for(int i=0;i<5;i++){
   sensor.Fault=i<4;
   var prediction=worker.Predict(plan.Root,items[0],CancellationToken.None,notices.Add,null).GetAwaiter().GetResult();
   if(prediction.Category!="聊天")throw new Exception("sensor blocked manual inference");
  }
  Check(notices.Count(s=>s.Contains("PDH C0000BB8")&&s.Contains("2 秒")&&s.Contains("自動重測"))==3&&
   notices.Count(s=>s.Contains("已達延遲上限"))==1&&notices.Count(s=>s.Contains("PDH"))==4,"manual sampling failure delay capped at three, next probe recovers");
  items[1].Selected=true;
  int calls=0;
  bool clean=true;
  var summary=Run(plan,(body,ct)=>{
   clean&=body.Contains("data:image/png;base64,")&&body.Contains(LlamaServer.Alias)&&!body.Contains(".png")&&!body.Contains(plan.Root);
   return Task.FromResult(expected[calls++]+"|高");
  });
  Check(calls==3&&clean&&summary.Contains("成功 3 張")&&items.Count(i=>i.Selected)==1,"all images, no file names, selection unchanged");
  for(int i=0;i<3;i++)Check(items[i].Target==Path.Combine("整理後",expected[i],"2026-11",items[i].Relative)&&
   items[i].Category==expected[i]&&items[i].Detail.Contains("模型信心：高"),"category, target and confidence "+i);
  calls=0;
  summary=Run(plan,(body,ct)=>Task.FromResult(new[]{"遊戲","照片|高","文件|低|extra"}[calls++]));
  Check(items.All(i=>i.Target==Path.Combine("整理後","2026-11",i.Relative)&&i.Detail.Contains("未分類"))&&
   summary.Contains("回覆格式或類別無效 3 張"),"malformed and unknown labels revert to month on rerun");
  calls=0;
  summary=Run(plan,(body,ct)=>{calls++;throw new System.Net.Http.HttpRequestException();});
  Check(calls==3&&items.All(i=>i.Category=="2026-11"&&i.Detail.Contains("未分類"))&&summary.Contains("成功 0 張")&&
   summary.Contains("未分類 3 張")&&summary.Contains("本機 4B 未就緒或無法看圖 3 張"),"offline batch continues and counts reasons");
  var stalled=new TaskCompletionSource<string>();
  calls=0;
  summary=Run(plan,(body,ct)=>++calls==1?stalled.Task:Task.FromResult("網頁|中"),1000);
  stalled.SetResult("聊天|高");
  Check(summary.Contains("逾時 1 張")&&items[0].Category=="2026-11"&&items.Skip(1).All(i=>i.Category=="網頁"&&i.Detail.Contains("模型信心：中")),
   "timeout even with uncooperative transport, late reply ignored, later rows classified");
  calls=0;
  using(var stop=new CancellationTokenSource()){
   summary=Run(plan,(body,ct)=>{if(++calls==2)stop.Cancel();return Task.FromResult("其他|低");},cancel:stop.Token);
  }
  Check(calls==2&&summary.Contains("已取消 2 張")&&summary.Contains("成功 1 張")&&items[0].Category=="其他"&&
   items.Skip(1).All(i=>i.Category=="2026-11"&&i.Detail.Contains("未分類"))&&items[1].Selected,"cancel retains completed only, resets remaining and preserves checkboxes");
  calls=0;
  foreach(string endpoint in new[]{"https://example.invalid","http://127.0.0.1:17872@example.invalid","http://127.0.0.1:1234",LlamaServer.Endpoint}){
   var config=new Settings{Endpoint=endpoint,Model=endpoint==LlamaServer.Endpoint?"other":LlamaServer.Alias};
   summary=Run(plan,(body,ct)=>{calls++;return Task.FromResult("遊戲|高");},settings:config);
   Check(calls==0&&summary.Contains("拒絕分類")&&items[0].Category=="其他","reject before transport "+endpoint);
  }
  summary=Run(plan,(body,ct)=>{calls++;return Task.FromResult("遊戲|高");},150,probe:new Probe{Busy=true});
  Check(calls==0&&summary.Contains("逾時 3 張"),"sustained CPU pressure defers requests within deadline");
  var changed=new Settings();
  summary=Run(plan,(body,ct)=>{
   calls++;changed.Endpoint="https://example.invalid";return Task.FromResult("遊戲|高");
  },settings:changed);
  Check(calls==1&&summary.Contains("模型設定已變更 2 張"),"changed endpoint stops further image requests");
  summary=Run(plan,(body,ct)=>Task.FromResult(@"..\外部|高"));
  Check(items.All(i=>i.Failure!=null&&i.Category=="2026-11"),"path-like model text never enters a target");
  var item=items[0];
  item.Suggest("遊戲","低",cached:true);
  foreach(string invalid in new[]{null,"","照片","待確認","文件 ",@"..\聊天",@"文件\2026-11"}){
   bool rejected=false;
   try{item.Choice=invalid;}catch(ArgumentException){rejected=true;}
   Check(rejected&&item.Target==@"整理後\遊戲\2026-11\0.png"&&item.Choice=="遊戲","reject manual label ["+invalid+"] without mutation");
  }
  item.Choice="未分類";
  var remaining=ScreenshotPlan.Scan(plan.Root,false,CancellationToken.None).Items[0];
  remaining.Suggest("遊戲","低",cached:true);
  remaining.KeepSuggestion(item);
  Check(remaining.Target==@"整理後\2026-11\0.png"&&remaining.LowConfidence&&remaining.Detail.Contains("手動"),
   "manual month fallback survives partial move refresh over cached prediction");
  remaining.Suggest("聊天","中");
  Check(!remaining.LowConfidence&&!remaining.Detail.Contains("手動")&&remaining.Choice=="聊天","new prediction resets manual suggestion and low flag");
 }
 internal static IEnumerable<T> Find<T>(DependencyObject parent) where T:DependencyObject{
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var child=VisualTreeHelper.GetChild(parent,i);
   if(child is T)yield return (T)child;
   foreach(var element in Find<T>(child))yield return element;
  }
 }
 static void Page(string root){
  string sub=Directory.CreateDirectory(Path.Combine(root,"sub")).FullName;
  File.Copy(Path.Combine(root,"0.png"),Path.Combine(sub,"0.png"));
  File.WriteAllText(Path.Combine(sub,"bad.png"),"bad");
  var before=Snapshot(root);
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
  var host=new DockPanel();
  bool approve=false,stall=false;
  int lowAt=-1;
  TaskCompletionSource<string> next=null;
  int prompts=0,calls=0;
  var worker=new ScreenshotClassifier(new Settings(),async (body,ct)=>{
   var reply=next;
   Interlocked.Increment(ref calls);
   if(reply!=null)return await reply.Task;
   if(stall)await Task.Delay(10000,ct);
   return calls==lowAt?"聊天|低":"聊天|高";
  },pressure:new Probe());
  bool moveBlocked=false;
  var page=new ScreenshotPage(host,CancellationToken.None,m=>{
   prompts++;
   moveBlocked=!Find<Button>(host).Single(b=>Object.Equals(b.Content,"內容分類")).IsEnabled&&
    Find<TextBlock>(host).Any(t=>t.Text.Contains("搬移中，暫停盤點、分類"));
   return approve;
  },classifier:worker);
  var chat=new Button{Content="傳送"};
  var owner=new Window{Content=chat,ShowInTaskbar=false,Width=200,Height=120};
  owner.Show();
  var pet=new Window{ShowInTaskbar=false,Width=50,Height=50};pet.Show();
  var other=new Button{Content="測試工具"};
  var nav=new ToolNavigation(new Dictionary<string,Action<System.Windows.Controls.Panel>>{
   {ScreenshotPage.Title,p=>p.Children.Add(host)},{"搜尋檔案",p=>p.Children.Add(other)}
  });
  nav.Select(ScreenshotPage.Title);
  var window=new Window{Owner=owner,Content=nav,Width=580,Height=700,ShowInTaskbar=false};
  bool restore=false;
  Action collapse=()=>restore|=ToolboxVisibility.HideAll(owner,window,pet);
  ToolboxVisibility.Attach(window,()=>page.Occupied,collapse);
  ToolboxVisibility.Attach(owner,()=>page.Running,collapse);
  try{
   ToolboxVisibility.Show(window);
   Action layout=()=>{window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();};
   layout();
   Func<string,Button> button=name=>Find<Button>(host).Single(b=>Object.Equals(b.Content,name));
   Action<string> click=name=>{button(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));layout();};
   Action<Func<bool>> wait=ready=>{
    var timer=System.Diagnostics.Stopwatch.StartNew();
    while(!ready()&&timer.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
    if(!ready())throw new Exception("UI wait timed out");
   };
   Action<string> run=name=>{click(name);wait(()=>button("開始盤點").IsEnabled);};
   var list=Find<ListBox>(host).Single();
   var batch=Find<ComboBox>(host).Single(c=>System.Windows.Automation.AutomationProperties.GetName(c)=="批次類別");
   Check(!batch.IsEnabled&&batch.SelectedIndex==-1&&!button("套用至勾選項目").IsEnabled&&!button("復原批次改類別").IsEnabled,
    "batch starts inactive with no default target");
   Func<ScreenshotItem> nested=()=>list.Items.Cast<ScreenshotItem>().Single(i=>i.Relative==@"sub\0.png");
   Check(!button("內容分類").IsEnabled,"classification unavailable before scan");
   page.Choose(root);
   Find<CheckBox>(host).Single().IsChecked=true;
   button("開始盤點").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(!button("開始盤點").IsEnabled&&Find<TextBlock>(host).Any(t=>t.Text.Contains("暫停重複盤點")),"scan blocks repeated scan with reason");
   wait(()=>button("開始盤點").IsEnabled);
   Check(calls==0&&button("內容分類").IsEnabled&&list.Items.Count==5,"scan never invokes classifier");
   stall=true;
   click("內容分類");
   wait(()=>calls==1);
   Check(button("取消分類").IsEnabled&&!button("執行搬移").IsEnabled&&!button("開始盤點").IsEnabled&&
    Find<TextBlock>(host).Any(t=>t.Text.Contains("0/5")&&t.Text.Contains("0.png")),"progress and cancellation available, concurrent changes blocked");
   run("取消分類");
   Check(list.Items.Cast<ScreenshotItem>().All(i=>i.Detail.Contains("未分類")),"UI cancellation leaves consistent rows");
   stall=false;
   var firstReply=next=new TaskCompletionSource<string>();
   click("內容分類");wait(()=>calls==2);
   bool chatSent=false,used=false;
   var fake=new ChatFixture();
   var runtime=new SundayRuntime(fake,fake,fake);
   chat.Click+=async delegate{
    var conversation=new Conversation();
    var chatRun=await runtime.Run(new Settings(),conversation,new Message{Role="user",Text="測試訊息"},null,CancellationToken.None);
    chatSent=chatRun.State=="completed"&&conversation.Messages.Last().Text=="收到測試訊息";
   };
   other.Click+=delegate{used=true;};
   chat.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   nav.Select("搜尋檔案");layout();
   other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   wait(()=>chatSent);
   Check(owner.IsEnabled&&chat.IsEnabled&&other.IsVisible&&used&&page.Running,"modeless owner sends fake chat and another tool operates during inference");
   nav.Select(ScreenshotPage.Title);layout();
   Check(Find<TextBlock>(host).Any(t=>t.Text.Contains("暫停盤點、搬移"))&&!button("復原上一批").IsEnabled,"conflicting actions explain why disabled");
   window.WindowState=WindowState.Minimized;layout();
   Check(!window.IsVisible&&page.Running,"minimize hides tools without ending inference");
   Check(!owner.IsVisible&&!pet.IsVisible,"minimize clears chat and pet during inference");
   next=new TaskCompletionSource<string>();
   firstReply.SetResult("聊天|高");wait(()=>calls==3);
   pet.Show();ToolboxVisibility.Show(owner);
   if(restore)ToolboxVisibility.Show(window);layout();
   Check(owner.IsVisible&&pet.IsVisible&&window.IsVisible,"tray restores group");
   owner.Close();layout();
   Check(!owner.IsVisible&&!window.IsVisible&&!pet.IsVisible&&page.Running,"chat close collapses group");
   pet.Show();ToolboxVisibility.Show(owner);ToolboxVisibility.Show(window);layout();
   Check(window.IsVisible&&page.Progress.Contains("1/5")&&calls==3&&button("取消分類").IsEnabled,"hidden work advances and reopen retains count without resubmission");
   run("取消分類");next.SetResult("文件|低");
   Check(list.Items.Cast<ScreenshotItem>().First().Category=="聊天"&&list.Items.Cast<ScreenshotItem>().Skip(1).First().Category=="2026-11","reopened cancel keeps completed rows and month fallback");
   next=new TaskCompletionSource<string>();
   click("內容分類");wait(()=>calls==4);
   window.Close();layout();
   Check(!window.IsVisible&&page.Running,"close during inference behaves like hide");
   Check(!owner.IsVisible&&!pet.IsVisible,"tools close collapses group");
   page.Cancel();wait(()=>!page.Running);
   next.SetResult("文件|低");next=null;
   ToolboxVisibility.Show(window);layout();
   Check(page.Progress.Contains("已取消")&&button("開始盤點").IsEnabled,"tray cancellation while hidden survives reopen");
   run("內容分類");
   Check(nested().Target==@"整理後\聊天\2026-11\sub\0.png"&&nested().Detail.Contains("重複組")&&
    list.Items.Cast<ScreenshotItem>().Any(i=>i.Category=="待確認"&&i.Detail.Contains("未分類")),"nested path, duplicate warning and damaged fallback");
   click("清除分類");
   Check(nested().Target==@"整理後\2026-11\sub\0.png"&&!nested().Detail.Contains("4B")&&!button("清除分類").IsEnabled,"clear restores month and drops confidence");
   run("內容分類");run("開始盤點");
   Check(nested().Category=="2026-11"&&!nested().Detail.Contains("4B"),"rescan discards old classification");
   lowAt=calls+4;
   run("內容分類");
   Func<string> summary=()=>Find<TextBlock>(host).Single(t=>t.Text.StartsWith("全體盤點")).Text;
   Check(summary().Contains("聊天 4")&&summary().Contains("未分類 1")&&summary().Contains("原判定低信心 1 張"),
    "classification refreshes summary");
   var entry=nested();
   var hidden=(ScreenshotItem)list.Items[0];
   hidden.Selected=true;
   click("只看低信心");
   Check(list.Items.Count==1&&nested()==entry&&entry.LowConfidence,"low confidence filter excludes high and damaged rows");
   Check(summary().Contains("全體盤點共 5 張")&&summary().Contains("可見項目（只看低信心）")&&summary().Contains("聊天 1")&&
    summary().Contains("未分類 0")&&summary().Contains("已勾選 0 張")&&summary().Contains("預估搬移 0 B"),
    "visible summary excludes hidden check and retains inventory total");
   var picker=Find<ComboBox>(list).Single();
   Check(!picker.IsEditable&&picker.Items.Cast<string>().SequenceEqual(new[]{"遊戲","聊天","文件","網頁","其他","未分類"})&&
    (string)picker.SelectedItem=="聊天","row picker shows prediction and only six fixed choices");
   picker.SelectedItem="文件";layout();
   Check(summary().Contains("聊天 0 · 文件 1")&&summary().Contains("原判定低信心 1 張"),"manual edit recounts without changing confidence");
   Check(entry.Target==@"整理後\文件\2026-11\sub\0.png"&&Find<TextBlock>(list).Any(t=>t.Text.Contains(entry.Target)&&
    t.Text.Contains("手動")&&t.Text.Contains("信心：低")&&t.Text.Contains("重複組"))&&!entry.Selected,"manual change updates bound target, retains original confidence and warnings");
   picker.SelectedItem="未分類";layout();
   Check(summary().Contains("文件 0")&&summary().Contains("未分類 1"),"manual reset recounts unclassified");
   Check(entry.Target==@"整理後\2026-11\sub\0.png"&&entry.Choice=="未分類"&&list.Items.Count==1,"unclassified restores month and keeps reviewed row visible");
   picker.SelectedItem="網頁";layout();
   click("全選");click("全不選");
   Check(hidden.Selected&&!entry.Selected,"filtered selection does not modify hidden checks");
   batch.SelectedItem="其他";layout();
   Check(!button("套用至勾選項目").IsEnabled,"hidden check alone cannot enable batch");
   click("全選");click("套用至勾選項目");
   Check(summary().Contains("網頁 0 · 其他 1")&&summary().Contains("已勾選 1 張")&&
    summary().Contains("預估搬移 "+entry.Bytes.ToString("N0")+" B"),"filtered batch recounts visible category and bytes");
   Check(hidden.Choice=="聊天"&&hidden.Selected&&entry.Selected&&(string)Find<ComboBox>(list).Single().SelectedItem=="其他"&&
    Find<TextBlock>(list).Any(t=>t.Text.Contains(@"整理後\其他\2026-11\sub\0.png")),"filtered batch refreshes picker and path immediately");
   click("復原批次改類別");
   Check(summary().Contains("網頁 1 · 其他 0"),"undo refreshes category totals");
   Check(entry.Choice=="網頁"&&entry.LowConfidence&&!button("復原批次改類別").IsEnabled,"batch undo restores manual override in filtered view");
   click("顯示全部");
   Check(summary().Contains("全部項目")&&summary().Contains("聊天 3")&&summary().Contains("已勾選 2 張")&&
    summary().Contains("預估搬移 "+(entry.Bytes+hidden.Bytes).ToString("N0")+" B"),"show all restores hidden counts and bytes");
   Check(list.Items.Count==5&&nested().Choice=="網頁"&&hidden.Selected,"show all keeps overrides and checks");
   click("只看低信心");click("全選");
   batch.SelectedItem="網頁";layout();
   Check(!button("套用至勾選項目").IsEnabled,"unchanged selection disables apply");
   batch.SelectedItem="文件";click("套用至勾選項目");
   Check(entry.Target==@"整理後\文件\2026-11\sub\0.png"&&before.SequenceEqual(Snapshot(root))&&!Directory.Exists(Storage.Root),
    "editing and filtering write neither files nor journal");
   run("執行搬移");
   Check(moveBlocked,"move preview disables classification with reason");
   Check(prompts==1&&before.SequenceEqual(Snapshot(root))&&!Directory.Exists(Storage.Root),"declined classified preview has no side effects");
   approve=true;
   run("執行搬移");
   var last=ScreenshotMove.Last();
   Check(!button("復原批次改類別").IsEnabled&&batch.SelectedIndex==-1,"new plan after move forgets batch and target");
   Check(prompts==2&&last.Entries.Single().Target==entry.Target&&SecureFiles.HashFile(Path.Combine(root,entry.Target))==entry.Digest&&
    !File.Exists(Path.Combine(root,entry.Relative)),"confirmed classified move uses journal and selected nested path");
   run("復原上一批");
   Check(prompts==3&&ScreenshotMove.Last()==null&&SecureFiles.HashFile(Path.Combine(root,entry.Relative))==entry.Digest&&
    !File.Exists(Path.Combine(root,entry.Target)),"confirmed undo restores classified image and hash");
   var forged=ScreenshotPlan.Scan(root,true,CancellationToken.None);
   var first=forged.Items.First();
   first.Selected=true;
   foreach(string prefix in new[]{@"整理後\照片",@"整理後\聊天",@"整理後\照片\2026-11",@"整理後\聊天\2026-99",@"整理後\聊天\2026-11\extra",@"整理後\聊天\2026-11\.."}){
    first.Target=Path.Combine(prefix,first.Relative);
    Check(ScreenshotMove.Run(ScreenshotBatch.Prepare(forged),false).Failed==1&&File.Exists(Path.Combine(root,first.Relative)),
     "reject forged target "+prefix);
   }
   File.AppendAllText(Path.Combine(root,first.Relative),"changed");
   int sent=0;
   var result=Task.Run(()=>Run(forged,(body,ct)=>{sent++;return Task.FromResult("文件|高");})).GetAwaiter().GetResult();
   Check(first.Failure!=null&&sent==3&&result.Contains("已變更 1 張"),"changed image skipped before transport");
   page.Choose(sub);
   Check(!button("內容分類").IsEnabled&&list.Items.Count==0,"changing folders clears classification scope");
  }finally{page.Cancel();window.Close();owner.Close();pet.Close();}
 }
}
