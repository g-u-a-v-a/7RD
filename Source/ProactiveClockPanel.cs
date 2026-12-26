using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal static class InteractionPage {
  internal static CheckBox Option(Panel parent,string title,bool value){
   var box=new CheckBox{Content=title,Margin=new Thickness(4,7,4,7),IsChecked=value};
   JournalLayout.Check(box);
   Action show=()=>((TextBlock)box.Content).Text=(box.IsChecked==true?"開  ·  ":"關  ·  ")+title;
   box.Checked+=delegate{show();};box.Unchecked+=delegate{show();};show();
   box.PreviewMouseLeftButtonDown+=(o,e)=>{if(e.ClickCount>1)e.Handled=true;};
   parent.Children.Add(box);return box;
  }
  static Action<int> Meter(Panel card,string name,int max){
   var text=NightPage.Label(card,"","Ink");
   var bar=new ProgressBar{Maximum=max,Height=6,Margin=new Thickness(0,4,0,10),BorderThickness=new Thickness(0)};
   bar.SetResourceReference(Control.ForegroundProperty,"Accent");
   bar.SetResourceReference(Control.BackgroundProperty,"Raised");
   System.Windows.Automation.AutomationProperties.SetName(bar,name);
   card.Children.Add(bar);
   return n=>{bar.Value=n;text.Text=name+"  "+n+" / "+max+(n>=max?"  ·  已滿，換日後重算":"");};
  }
  internal static Action<ProactiveClockPolicy,DateTimeOffset> Budget(Panel parent){
   var card=JournalLayout.Card(parent,"今日用量");
   var attempts=Meter(card,"生成",ProactiveClockPolicy.Limit);
   var reviews=Meter(card,"桌面呈交",4);
   var claims=Meter(card,"Discord 核銷",3);
   var seconds=Meter(card,"推論秒數",ProactiveClockPolicy.DailySeconds);
   var interval=NightPage.Label(card,"");
   return (p,now)=>{
    attempts(p.Attempts);reviews(p.DesktopReviews);claims(p.DiscordClaims);seconds(p.Seconds);
    var next=p.LastDiscordUtc==0?DateTimeOffset.MinValue:new DateTimeOffset(p.LastDiscordUtc,TimeSpan.Zero).ToOffset(now.Offset).AddHours(3);
    interval.Text="額度日期 "+p.Now.ToString("MM/dd")+" · 核銷不代表已送達。"+
     (p.Earliest>now?"\n行動間隔至 "+p.Earliest.Value.ToString("MM/dd HH:mm:ss"):"")+
     (p.LastDiscordUtc>0&&next>now?"\nDiscord 冷卻至 "+next.ToString("MM/dd HH:mm:ss"):"");
   };
  }
  internal static string Phase(ProactiveClockPolicy s){
   if(s.Stage==ClockStage.Running)return "執行中 · 已預扣推論秒數";
   if(s.Stage==ClockStage.Review)return "等待逐則批准 · "+(s.Reason.Contains("Discord")?"Discord 私訊":"桌面");
   if(s.Reason=="模擬記帳完成，未傳送")return "本輪已記帳 · 顯示結果請見桌面審核";
   if(s.Reason=="模擬拒絕，已丟棄")return "本輪已結束 · 未發言，詳見審核結果";
   return s.Reason;
  }
  internal static string Quiet(DateTimeOffset now){
   return (now.Hour>=23||now.Hour<8?"安靜時段中 · 08:00 後重新判定":"目前非安靜時段")+"（23:00–08:00）";
  }
 }
 internal sealed class ProactiveClockPanel:StackPanel {
  static string Stamp(DateTimeOffset? t){return t.HasValue?t.Value.ToString("MM/dd HH:mm:ss"):"—";}
  internal static string Idle(int? seconds){
   return seconds.HasValue?(seconds.Value/60).ToString("00")+" 分 "+(seconds.Value%60).ToString("00")+" 秒":"—";
  }
  internal static string Timing(ProactiveClockPolicy s){
   return "上次判定  "+Stamp(s.JudgedAt)+"\n當時閒置（僅供參考）  "+Idle(s.IdleSeconds)+
    "\n下次檢查  "+Stamp(s.Stage==ClockStage.Waiting?s.Next:null)+"\n候選到期  "+Stamp(s.Expiry)+
    (s.Stage==ClockStage.Waiting||!s.Next.HasValue?"":"\n目前階段截止  "+Stamp(s.Next));
  }
  internal ProactiveClockPanel(ProactiveClock clock,Func<DateTimeOffset> simulatedTime=null){
   NightPage.Theme(this);
   var card=JournalLayout.Card(this,"生物鐘  /  本機時機檢查");
   var reason=NightPage.Label(card,"","Accent","Feedback");
   var quiet=NightPage.Label(card,"","Ink");
   var toggle=InteractionPage.Option(card,"啟用生物鐘",false);
   NightPage.Label(card,"一次性許可有效 30 秒，仍須逐則批准發言。排入檢查本身不會呼叫模型或傳送訊息。");
   var offer=JournalLayout.Command(card,"排入一次檢查",()=>clock.Offer(Guid.NewGuid()),"Primary");
   var detail=NightPage.Label(card,"","Ink");
   var rejected=NightPage.Label(card,"");
   var signals=JournalLayout.Card(this,"忙線判定");
   var live=NightPage.Label(signals,"","Ink");
   var sample=NightPage.Label(signals,"","Ink","Feedback");
   NightPage.Label(signals,"一般鍵鼠操作不擋生成。聊天、全螢幕、模型使用中或持續重負載會延後。偵測失敗保守延後，候選最多等 30 分鐘，重啟不補跑。");
   var budget=InteractionPage.Budget(this);
   bool allowed=false;
   Action render=()=>{
    var s=clock.Last;
    var now=simulatedTime==null?DateTimeOffset.Now:simulatedTime();
    bool writable=allowed&&!s.Reason.Contains("無法安全讀寫")&&!SafetyPolicy.StopToken.IsCancellationRequested;
    toggle.IsChecked=s.Enabled;toggle.IsEnabled=writable;
    offer.IsEnabled=writable&&s.Enabled&&s.Stage==ClockStage.Empty;
    reason.Text=InteractionPage.Phase(s);
    quiet.Text=InteractionPage.Quiet(now);
    detail.Text=Timing(s)+"\n最近行動  "+Stamp(s.Last)+
     (offer.IsEnabled?"":!writable?"\n請檢查寫入權限或解除停止。":s.Enabled?"\n已有候選，請等待本輪結束。":"\n請先啟用生物鐘。");
    sample.Text="聊天／全螢幕  ·  "+(s.Deferred==TraceReason.chat||s.Deferred==TraceReason.fullscreen||s.Deferred==TraceReason.recent_chat?"忙線":
     s.Deferred==TraceReason.foreground_failed||s.Deferred==TraceReason.input_failed?"偵測失敗":s.ResourcesRead?"初檢通過":s.ActivityRead?"已檢查":"無本輪資料")+
     "\nCPU／RAM  ·  "+(s.Deferred==TraceReason.resources_failed?"偵測失敗":s.Deferred==TraceReason.cpu||s.Deferred==TraceReason.ram?"忙線":s.GpuRead?"通過":s.ResourcesRead?"已嘗試取樣":"未取樣")+
     "\nGPU  ·  "+(s.GpuValue.HasValue?s.GpuValue.Value.ToString("0.0")+"%":s.GpuRead?"取樣失敗":"未取樣")+
     "\nVRAM／前景 3D  ·  "+(s.Reason.Contains("顯示記憶體")||s.Reason.Contains("3D")?"壓力過高":"未保留個別數值");
    rejected.Text=clock.LastRejection==TraceReason.none?"":"最近一次候選未建立原因  "+ProactiveDiagnostics.Label(clock.LastRejection);
    budget(s,now);
   };
   Action changed=()=>Dispatcher.BeginInvoke(render);
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
   Action update=()=>{
    if(!IsLoaded||!IsVisible)return;
    var window=Window.GetWindow(this);
    if(window!=null&&window.WindowState==WindowState.Minimized)return;
    live.Text=simulatedTime==null?"Windows 目前閒置  "+Idle(DiaryIdleProbe.WindowsIdle())+"  ·  僅供參考":"合成取樣 · 未讀取 Windows 活動";
    render();
   };
   timer.Tick+=(a,b)=>update();
   IsVisibleChanged+=(a,b)=>{if(IsVisible&&IsLoaded){update();timer.Start();}else timer.Stop();};
   Loaded+=(a,b)=>{allowed=JournalLayout.CanWrite();clock.Changed+=changed;render();if(IsVisible){update();timer.Start();}};
   Unloaded+=(a,b)=>{timer.Stop();clock.Changed-=changed;};
   toggle.Click+=(a,b)=>{clock.SetEnabled(toggle.IsChecked==true);render();};
   render();
  }
 }
}
