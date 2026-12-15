using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;
using Clock=WhaleDesk.ProactiveClockPolicy;

sealed class ProactiveClockPreview:Window {
 Clock state=new Clock(ClockLab.Noon);
 readonly CheckBox enabled=new CheckBox{Content="啟用生物鐘模擬",Foreground=Brushes.White,FontSize=16,VerticalAlignment=VerticalAlignment.Center};
 readonly ComboBox signal=new ComboBox{Width=178,FontSize=15,Margin=new Thickness(0,6,12,6),Padding=new Thickness(6),
  ItemsSource=new[]{"空閒","最近輸入","聊天中","全螢幕遊戲","重要任務","GPU 90%","CPU 80%","RAM 不足","偵測失敗"},SelectedIndex=0};
 readonly TextBlock verdict=Text("",20),clock=Text("",16),detail=Text(""),quota=Text(""),hint=Text("",14,"FFDC9B");
 readonly WrapPanel scenarios=new WrapPanel(),controls=new WrapPanel();
 readonly Button stop,offer,advance,consume,finish;
 static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString("#"+hex);}
 static TextBlock Text(string value,int size=15,string color="DAE5F6"){
  return new TextBlock{Text=value,Foreground=ColorOf(color),TextWrapping=TextWrapping.Wrap,
   FontSize=size,LineHeight=size+9,Margin=new Thickness(0,2,0,4)};
 }
 static Border Card(UIElement content){
  return new Border{Child=content,Background=ColorOf("1C2E46"),CornerRadius=new CornerRadius(12),
   Margin=new Thickness(0,6,0,8),Padding=new Thickness(17,12,17,12)};
 }
 Button Add(Panel parent,string label,Action action,string bg="2A4261"){
  var button=new Button{Content=label,Foreground=Brushes.White,Background=ColorOf(bg),FontSize=14,
   BorderThickness=new Thickness(0),Margin=new Thickness(0,4,8,4),Padding=new Thickness(12,8,12,8)};
  button.Click+=(s,e)=>{action();Render();};
  parent.Children.Add(button);return button;
 }
 ClockSignals Signals(){
  var v=ClockLab.Idle();
  switch(signal.SelectedIndex){
   case 1:v.Before.IdleMinutes=1;break;
   case 2:v.Before.Chat=true;break;
   case 3:v.Before.FullScreen=true;break;
   case 4:v.Before.Jobs=1;break;
   case 5:v.Gpu=90;break;
   case 6:v.Resources.Cpu=80;break;
   case 7:v.Resources.AvailableGiB=1;break;
   case 8:v.Gpu=null;break;
  }
  return v;
 }
 void Move(DateTimeOffset now){state=state.Check(now,Signals());}
 void Scenario(Clock start,int mode=0){
  signal.SelectedIndex=mode;
  state=ClockLab.Offer(start);
  Move(state.Now);
 }
 internal ProactiveClockPreview(){
  Title="Sunday  ·  生物鐘 2A  ｜  隔離模擬";
  Width=Math.Min(920,SystemParameters.WorkArea.Width*0.95);
  Height=Math.Min(845,SystemParameters.WorkArea.Height*0.94);
  Background=ColorOf("101B2D");FontFamily=new FontFamily("Microsoft JhengHei UI");
  WindowStartupLocation=WindowStartupLocation.CenterScreen;
  var root=new StackPanel{Margin=new Thickness(24,18,20,20)};
  root.Children.Add(Text("SUNDAY    /    2A     •     隔離模擬",14,"63E4C9"));
  root.Children.Add(Text("生物鐘決策預覽",25,"FFFFFF"));
  root.Children.Add(Text("合成時鐘與訊號，時間只在操作時前進。不讀硬體、不呼叫模型、不生成或傳送訊息。",14));
  var bar=new WrapPanel();root.Children.Add(bar);
  enabled.Margin=new Thickness(0,0,24,0);bar.Children.Add(enabled);
  enabled.Click+=(s,e)=>{state=state.Switch(state.Now,enabled.IsChecked==true);Render();};
  stop=Add(bar,"緊急停止",()=>state=state.Stopped?state.Resume(state.Now):state.EmergencyStop(state.Now),"883F51");
  bar.Children.Add(clock);clock.Margin=new Thickness(12,8,0,0);
  var top=new StackPanel();top.Children.Add(verdict);top.Children.Add(detail);
  root.Children.Add(Card(top));root.Children.Add(Card(quota));
  root.Children.Add(Text("合成情境   ·   點選會換成一組獨立的模擬紀錄",15,"63E4C9"));
  var noon=ClockLab.Noon;
  Add(scenarios,"空閒",()=>Scenario(ClockLab.Start(noon)));
  Add(scenarios,"安靜 23:00",()=>Scenario(ClockLab.Start(noon.AddHours(11))));
  Add(scenarios,"忙線延後",()=>Scenario(ClockLab.Start(noon),3));
  Add(scenarios,"每日額滿",()=>Scenario(ClockLab.Spent(8)));
  Add(scenarios,"候選到期",()=>{Scenario(ClockLab.Start(noon),1);Move(noon.AddMinutes(30));});
  Add(scenarios,"間隔 59:59",()=>{var s=ClockLab.Spent(1);Scenario(s.Check(s.Now.AddSeconds(3599),ClockLab.Idle()));});
  Add(scenarios,"偵測失敗",()=>Scenario(ClockLab.Start(noon),8));
  root.Children.Add(scenarios);
  root.Children.Add(Text("手動推進   ·   訊號變更在下次判定或使用許可時生效",15,"63E4C9"));
  controls.Children.Add(signal);
  offer=Add(controls,"加入候選",()=>{state=ClockLab.Offer(state);Move(state.Now);});
  advance=Add(controls,"到下次檢查",()=>Move(state.Next.Value),"206D68");
  Add(controls,"＋1 秒",()=>Move(state.Now.AddSeconds(1)));
  Add(controls,"＋5 分",()=>Move(state.Now.AddMinutes(5)));
  Add(controls,"＋1 小時",()=>Move(state.Now.AddHours(1)));
  Add(controls,"翌日 08:00",()=>Move(new DateTimeOffset(state.Now.Date.AddDays(1).AddHours(8),state.Now.Offset)));
  root.Children.Add(controls);
  var usage=new WrapPanel();root.Children.Add(usage);
  consume=Add(usage,"模擬使用許可",()=>state=state.Begin(state.Now,state.Candidate,state.Permit,Signals()),"206D68");
  finish=Add(usage,"模擬完成（8 秒）",()=>state=state.Finish(state.Now.AddSeconds(8),state.Candidate,1200,36,32),"206D68");
  root.Children.Add(hint);
  root.Children.Add(Text("安靜 23:00–08:00   ·   間隔 60 分   ·   候選 30 分   ·   許可 30 秒   ·   待批准 15 分\n單次 30 秒、128 token、80 個可見字元。許可不代表批准，這裡沒有發言功能。",13,"A3B7D1"));
  Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  Render();
 }
 static string When(DateTimeOffset? value){return value.HasValue?value.Value.ToString("MM/dd HH:mm:ss"):"無";}
 void Render(){
  var s=state;
  enabled.IsChecked=s.Enabled;enabled.IsEnabled=!s.Stopped;
  stop.Content=s.Stopped?"解除停止":"緊急停止";
  clock.Text="模擬時間   "+s.Now.ToString("yyyy/MM/dd HH:mm:ss");
  scenarios.IsEnabled=controls.IsEnabled=s.Enabled;
  offer.IsEnabled=s.Stage==ClockStage.Empty;
  advance.IsEnabled=s.Next.HasValue;
  consume.IsEnabled=s.Permit>0;finish.IsEnabled=s.Stage==ClockStage.Running;
  verdict.Text=s.Reason;
  verdict.Foreground=ColorOf(s.Permit>0?"63E4C9":"FFDC9B");
  string phase=new[]{"無","排隊中","持有許可","模擬執行","模擬待批准"}[(int)s.Stage];
  string gpu=s.GpuValue.HasValue?s.GpuValue.Value.ToString("0.#")+"%（模擬）":s.GpuRead?"模擬偵測失敗":s.ActivityRead?"前置檢查攔截":"未到取樣時機";
  detail.Text="待辦狀態　"+phase+"　　　候選到期　"+When(s.Expiry)+"\n下次檢查　"+When(s.Next)+
   "　　　最近行動　"+When(s.Last)+"\nGPU　"+gpu+"　　　最早新機會　"+When(s.Earliest);
  quota.Text="今日剩餘　"+(Clock.Limit-s.Attempts)+" / 8 次　　　推論時間剩餘　"+(Clock.DailySeconds-s.Seconds)+
   " / 180 秒（含預扣）\n模擬統計　輸入 "+s.InputTokens+"　輸出 "+s.OutputTokens+" token（無每日硬限）　　呈交 "+s.Reviews+"　發言 "+s.Actions;
  hint.Text=!s.Enabled?"解除停止後仍須明確勾選啟用。":s.Permit>0?"可模擬使用許可，或推進至期限觀察許可失效。":
   s.Stage==ClockStage.Running?"按模擬完成以結算用量，或推進至期限觀察逾時。":
   s.Stage==ClockStage.Review?"不提供批准或發言功能，可推進至待批准期限。":
   s.Stage==ClockStage.Waiting?"試著將訊號改為空閒，再推進到下次檢查。":"不補跑。可用合成情境重新測試。";
 }
 internal static void Smoke(){
  var w=new ProactiveClockPreview{Opacity=0,ShowActivated=false,ShowInTaskbar=false};w.Show();
  Action<Button> click=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  if(w.scenarios.IsEnabled)throw new Exception("default on");
  w.enabled.IsChecked=true;w.enabled.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  foreach(var b in w.scenarios.Children.OfType<Button>())click(b);
  click((Button)w.scenarios.Children[2]);w.signal.SelectedIndex=0;click(w.advance);
  if(!w.consume.IsEnabled)throw new Exception("busy recovery");
  click(w.consume);click(w.finish);
  if(w.state.Stage!=ClockStage.Review)throw new Exception("review");
  click(w.stop);click(w.stop);
  if(w.state.Enabled||w.state.Stopped)throw new Exception("stop latch");
  w.Close();Console.WriteLine("PASS UI preview scenarios and manual transitions");
 }
}
