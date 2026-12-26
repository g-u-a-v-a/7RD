using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WhaleDesk {
 internal sealed class Interaction03d : IDisposable {
  readonly FakeDiscord api=new FakeDiscord();
  readonly FakeActivity probe=new FakeActivity();
  readonly ProactiveClock clock;
  readonly SpeechGate gate;
  DesktopConversation service;
  readonly DateTimeOffset start;
  int minutes;
  bool online;
  DateTimeOffset Now(){return start.AddMinutes(minutes);}
  TimeSpan Elapsed(){return TimeSpan.FromMinutes(minutes);}
  readonly StackPanel page;
  static readonly string[] scenarios={
   "Minimum  最小尺寸 · Discord","Offline  未連線","Connected  已連線","Invalidated  授權失效",
   "Empty  空佇列","Draft  待審私訊","Failed  批准後假傳送失敗","Unknown  批准後遺失回執",
   "Desktop  桌面搭話待審","Cooldown  配額與拒絕冷卻","Quiet  安靜時段",
   "Idle  空閒許可","Busy  GPU 忙線","ProbeFailure  偵測失敗","ReadOnly  唯讀審核"
  };
  internal StackPanel Page {get{return page;}}
  internal Interaction03d(string scenario){
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   Directory.CreateDirectory(Storage.Root);
   start=new DateTimeOffset(2026,12,17,scenario=="Quiet"?23:12,0,0,TimeSpan.FromHours(8));
   clock=new ProactiveClock(Now,Elapsed);
   gate=new SpeechGate(Guid.NewGuid(),Now,Elapsed);
   online=scenario!="Offline"&&scenario!="Minimum";
   var session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",CancellationToken.None,()=>online,null,api);
   gate.AttachDiscord(clock,probe,()=>online?session:null);
   if(scenario=="Invalidated"||scenario=="Draft"||scenario=="Failed"||scenario=="Unknown"){
    clock.SetEnabled(true);gate.SetEnabled(true);
    if(!gate.SetDiscord(true))throw new Exception(gate.Status);
    api.Code=scenario=="Failed"?403:200;api.Lost=scenario=="Unknown";
    if(!gate.QueueGenerated(session,SpeechFixture.Prepare(clock),"任務完成，需要協助嗎？",24,120))throw new Exception(gate.Status);
    if(scenario=="Invalidated"){
     session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",CancellationToken.None,()=>online,null,api);
     gate.Recheck();
    }
   }
   switch(scenario){
    case "Offline":case "Minimum":case "Connected":case "Invalidated":
     page=new DiscordPanel(null,gate,true,online?"已連線":"尚未連線",on=>online=on);break;
    case "Idle":case "Busy":case "ProbeFailure":
     clock.SetEnabled(true);clock.Offer(Guid.NewGuid());
     probe.Load=scenario=="Busy"?95:scenario=="ProbeFailure"?Double.NaN:5;
     clock.Poll(new RoundProbe(probe),CancellationToken.None);
     page=new ProactiveClockPanel(clock,Now);break;
    case "Quiet":case "Cooldown":case "Desktop":
     clock.SetEnabled(true);
     if(scenario=="Cooldown"){
      var history=new ConversationHistory();history.Record("denied",Now());history.Save();
      var run=SpeechFixture.Prepare(clock);
      clock.Settle(run,run.Finish(Now(),run.Candidate,50,10,0));
     }
     service=new DesktopConversation(clock,probe,(input,reserve,ct,usage)=>{
      reserve();usage(120,20);
      return Task.FromResult(SecureFiles.Json().Serialize(new{decision="speak",text="桌面任務完成，還需要協助嗎？",sourceIds=new[]{"S1"}}));
     },()=>true,Now,Elapsed);
     service.ConnectRemote(gate);service.Gate.SetEnabled(true);service.Configure(true,true,false,true);
     if(scenario=="Desktop"){
      if(!service.TaskCompleted("synthetic"))throw new Exception(service.Status);
      clock.Poll(new RoundProbe(probe),CancellationToken.None);service.Tick();
     }
     page=new ConversationPanel(service);break;
    default:
     if(scenario=="ReadOnly")SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
     page=new SpeechReviewPanel(gate,gate.Desktop);break;
   }
  }
  void Advance(){
   minutes+=15;gate.Recheck();
   if(service!=null){service.Gate.Recheck();service.Tick();}
   clock.Poll(new RoundProbe(probe),CancellationToken.None);
  }
  public void Dispose(){
   if(service!=null)service.Dispose();
   gate.Dispose();clock.Dispose();api.Dispose();
  }
  static Window WindowFor(string scenario){
   bool small=scenario=="Minimum";
   var window=new Window{Title="03d · 僅合成資料與假傳送",Width=small?430:650,Height=small?550:750,MinWidth=430,MinHeight=550};
   var root=NightPage.Create(window);
   var tools=new StackPanel();DockPanel.SetDock(tools,Dock.Top);root.Children.Add(tools);
   NightPage.Label(tools,"隔離預覽 · 不會送出訊息，請勿輸入真實憑證","Warning");
   var picker=new ComboBox{ItemsSource=scenarios,Margin=new Thickness(4),MinHeight=30};
   tools.Children.Add(picker);
   var row=new WrapPanel();tools.Children.Add(row);
   var scroll=JournalLayout.Scroll(null);root.Children.Add(scroll);
   Interaction03d test=null;
   Action reset=()=>{
    if(test!=null&&test.gate.Sending)return;
    scroll.Content=null;
    if(test!=null)test.Dispose();
    var key=((string)picker.SelectedItem).Split(' ')[0];
    if(key=="Minimum"){window.Width=430;window.Height=550;}
    test=new Interaction03d(key);scroll.Content=test.page;scroll.ScrollToTop();
   };
   JournalLayout.Command(row,"重設情境",reset);
   JournalLayout.Command(row,"前進 15 分鐘",()=>test.Advance());
   picker.SelectionChanged+=delegate{reset();};
   picker.SelectedItem=scenarios.Single(x=>x.StartsWith(scenario+" ",StringComparison.OrdinalIgnoreCase));
   window.Closed+=delegate{test.Dispose();};
   return window;
  }
  static int passed;
  static void Check(bool ok,string label){
   if(!ok)throw new Exception("FAIL "+label);
   Console.WriteLine("PASS "+label);passed++;
  }
  static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject{
   foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){
    if(child is T)yield return (T)child;
    foreach(var item in Find<T>(child))yield return item;
   }
  }
  static void Layout(Window w){
   w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));w.UpdateLayout();
  }
  bool Has(string text){return Find<TextBlock>(page).Any(t=>t.Text.Contains(text)&&t.IsVisible);}
  Button ButtonFor(string title){return Find<Button>(page).Single(b=>b.Content.ToString().StartsWith(title));}
  static void Hit(Window w,Control b){
   b.Focus();b.BringIntoView();Layout(w);
   var pt=b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),w);
   var hit=w.InputHitTest(pt) as DependencyObject;
   Check(hit!=null&&(b==hit||b.IsAncestorOf(hit)),"430 hit "+b.GetType().Name);
   Check(b.FocusVisualStyle!=null&&b.IsKeyboardFocused,"keyboard ring");
  }
  void Click(Window w,string label){
   var b=ButtonFor(label);Hit(w,b);
   if(!b.IsEnabled)throw new Exception(label);
   b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(w);
  }
  void Smoke(string key){
   var w=new Window{Width=430,Height=550,FontSize=14,Content=JournalLayout.Scroll(page)};
   w.Show();w.Activate();Layout(w);
   try{
    var ink=page.FindResource("Ink");
    page.Resources["Ink"]=SystemColors.WindowTextBrush;Layout(w);
    Check(Find<TextBlock>(page).Any(x=>x.Foreground==SystemColors.WindowTextBrush),"dynamic contrast "+key);
    page.Resources["Ink"]=ink;
    Check(((ScrollViewer)w.Content).ScrollableWidth==0,"single column "+key);
    if(page is DiscordPanel){
     Check(Has("工作階段授權")&&Has("桌面權限")&&Has("指定帳號與登入"),"Discord sections");
     if(key=="Invalidated")Check(Has("已失效")&&gate.Pending==null,"session loss");
     else if(key=="Connected"){Check(Has("已連線"),"connected");Click(w,"中斷連線");Check(Has("未連線"),"disconnect");}
     else{
      var p=Find<PasswordBox>(page).Single();Hit(w,p);p.Password="fixture-only";
      Check(p.PasswordChar!='\0'&&!Has("fixture-only")&&Has("未連線"),"masked");
      Click(w,"連線並允許私訊回覆");Check(online&&Has("已連線")&&p.Password=="","fake start");
     }
    }else if(page is ProactiveClockPanel){
     Check(Has("一次性許可")&&Has("上次判定")&&Has("CPU／RAM")&&Has("VRAM"),"signals");
     Check(key=="Idle"?Has("可執行"):Has("延後")&&Has(key=="Busy"?"GPU 忙線":"偵測失敗")&&clock.Last.Next.HasValue,key);
     Hit(w,Find<CheckBox>(page).First());
    }else if(page is ConversationPanel){
     Check(Has("觸發來源")&&Has("通道")&&Has("冷卻與暫停"),"conversation sections");
     Check(Has("Discord 核銷")&&Has("推論秒數")&&Find<ProgressBar>(page).Count()==4,"quota");
     Hit(w,Find<CheckBox>(page).First());
     if(key=="Quiet")Check(Has("安靜時段中"),"quiet");
     if(key=="Cooldown")Check(Has("冷卻至")&&Has("1 / 8"),"cooldown");
     if(key=="Desktop"){
      for(int i=0;i<150&&service.Gate.Pending==null;i++){Thread.Sleep(20);Layout(w);}
      Check(service.Gate.Pending!=null&&gate.Pending==null,"distinct queues");
      Click(w,"待審");Click(w,"編輯");Click(w,"取消編輯");Click(w,"批准並暫時顯示");
      Check(api.Messages==0&&Has("僅本機暫時顯示"),"local display only");
     }
    }else if(key=="Empty"||key=="ReadOnly"){
     Check(Has("目前沒有待審")&&!ButtonFor("批准").IsEnabled&&!Find<CheckBox>(page).Last().IsEnabled,"empty and disabled");
     if(key=="ReadOnly")Check(Has("唯讀")&&!Find<CheckBox>(page).First().IsEnabled,"read only");
    }else{
     Check(!Has("草稿內容")&&!Has(FakeDiscord.Owner)&&!ButtonFor("批准").IsVisible,"closed draft private");
     Click(w,"待審");
     Check(Has("到期")&&Has("建立")&&Has(FakeDiscord.Owner)&&Has("待批准"),"draft details");
     if(key=="Reject"){Click(w,"拒絕");Check(Has("已拒絕")&&api.Messages==0,"reject");}
     else if(key=="BusyCancel"){
      probe.Signal.Chat=true;Click(w,"批准並送出 Discord 私訊");
      Check(api.Messages==0&&Has("忙線")&&Has("唯讀，無法重送"),"safe cancellation");
     }
     else if(key=="Expired"){Advance();Layout(w);Check(Has("逾時")&&api.Messages==0,"expiry");}
     else if(key=="Revoked"){
      gate.SetDiscord(false);Layout(w);
      Check(!ButtonFor("批准").IsEnabled&&Has("撤銷")&&api.Messages==0,"revocation");
     }else{
      var approve=ButtonFor("批准並送出 Discord 私訊");
      Click(w,"批准並送出 Discord 私訊");
      approve.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      for(int i=0;i<150&&(gate.Sending||gate.Pending!=null);i++){Thread.Sleep(20);Layout(w);}
      Layout(w);
      Check(api.Messages==1&&gate.Pending==null&&Has("核銷 1 / 3"),"single fake claim");
      Check(Has(key=="Failed"?"拒絕傳送":key=="Unknown"?"結果未知":"已確認建立"),key);
      if(key!="Draft"){
       Check(Has("唯讀，無法重送")&&Has(DiscordConversation.Fact),"retained snapshot");
       Click(w,"收起上次草稿");Check(!Has(DiscordConversation.Fact),"dismiss snapshot");
      }
     }
    }
   }finally{w.Close();}
  }
  [STAThread] public static int Main(string[] args){
   try{
    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
    if(args.Length>0){WindowFor(args[1]).ShowDialog();return 0;}
    Check(!DiscordPanel.Connection("失敗 https://private/fixture-only").Contains("private"),"masked error");
    Check(DiscordPanel.Connection("連線中斷").StartsWith("重連中")&&DiscordPanel.Connection("連線中").StartsWith("連線中"),"retry");
    foreach(var scenario in scenarios.Concat(new[]{"Reject","Expired","Revoked","BusyCancel"})){
     string key=scenario.Split(' ')[0];
     using(var lab=new Interaction03d(scenario.Contains(" ")?key:"Draft"))lab.Smoke(key);
    }
    var preview=WindowFor("Minimum");preview.Show();Layout(preview);
    Check(preview.Width==430&&Find<DiscordPanel>(preview).Any(),"preview minimum");
    var picker=Find<ComboBox>(preview).Single();
    foreach(string key in new[]{"Failed","Cooldown","Busy","Invalidated"}){
     picker.SelectedItem=scenarios.Single(s=>s.StartsWith(key+" "));Layout(preview);
     Check(Find<StackPanel>(preview).Any(p=>p is DiscordPanel||p is ConversationPanel||p is ProactiveClockPanel||p is SpeechReviewPanel),"preview switch "+key);
    }
    preview.Close();Console.WriteLine(passed+" passed");return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
 }
}
