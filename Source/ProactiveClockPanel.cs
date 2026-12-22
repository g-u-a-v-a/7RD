using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class ProactiveClockPanel:StackPanel {
  static TextBlock Line(string text,double size){
   return new TextBlock{Text=text,Foreground=Brushes.Gainsboro,FontSize=size,LineHeight=size+10,TextWrapping=TextWrapping.Wrap};
  }
  static string Stamp(DateTimeOffset? t){return t.HasValue?t.Value.ToString("MM/dd HH:mm:ss"):"—";}
  internal static string Idle(int? seconds){
   return seconds.HasValue?(seconds.Value/60).ToString("00")+" 分 "+(seconds.Value%60).ToString("00")+" 秒":"—";
  }
  internal static string Timing(ProactiveClockPolicy s){
   return "上次判定  "+Stamp(s.JudgedAt)+"    當時閒置  "+Idle(s.IdleSeconds)+
    "\n下次檢查  "+Stamp(s.Stage==ClockStage.Waiting?s.Next:null)+"    候選到期  "+Stamp(s.Expiry)+
    (s.Stage==ClockStage.Waiting||!s.Next.HasValue?"":"\n目前階段截止  "+Stamp(s.Next));
  }
  internal ProactiveClockPanel(ProactiveClock clock){
   Margin=new Thickness(18);
   Children.Add(Line("生物鐘  ·  本機時機檢查",21));
   Children.Add(Line("只判斷空閒與核發 30 秒許可。未批准發言，不呼叫模型、不產生內容、不傳送訊息。",14));
   var toggle=new CheckBox{Content="啟用生物鐘",Foreground=Brushes.White,Margin=new Thickness(0,18,0,12)};
   var offer=new Button{Content="排入一次檢查",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,0,12)};
   var reason=Line("",18);
   var detail=Line("",14);
   var live=Line("",15);
   var rejected=Line("",14);
   Children.Add(toggle);Children.Add(offer);Children.Add(reason);Children.Add(live);Children.Add(detail);Children.Add(rejected);
   Children.Add(Line("安靜時段 23:00–08:00。最近 5 分鐘有輸入會延後，候選最多等 30 分鐘。重啟不補跑。",13));
   Action render=()=>{
    var s=clock.Last;
    toggle.IsChecked=s.Enabled;
    offer.IsEnabled=s.Enabled&&s.Stage==ClockStage.Empty;
    reason.Text=s.Reason;
    detail.Text=Timing(s)+
     "    GPU  "+(s.GpuValue.HasValue?s.GpuValue.Value.ToString("0.0")+"%":s.GpuRead?"取樣失敗":"略過")+
     "\n剩餘  "+(ProactiveClockPolicy.Limit-s.Attempts)+" 次  /  "+(ProactiveClockPolicy.DailySeconds-s.Seconds)+" 秒"+
     "    最近行動  "+Stamp(s.Last);
   };
   Action changed=()=>Dispatcher.BeginInvoke(render);
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
   Action update=()=>{
    if(!IsLoaded||!IsVisible)return;
    var window=Window.GetWindow(this);
    if(window!=null&&window.WindowState==WindowState.Minimized)return;
    live.Text="Windows 目前閒置  "+Idle(DiaryIdleProbe.WindowsIdle())+"    門檻  05 分 00 秒";
    rejected.Text="最近一次候選未建立原因  "+ProactiveDiagnostics.Label(clock.LastRejection);
   };
   timer.Tick+=(a,b)=>update();
   IsVisibleChanged+=(a,b)=>{if(IsVisible&&IsLoaded){update();timer.Start();}else timer.Stop();};
   Loaded+=(a,b)=>{clock.Changed+=changed;render();if(IsVisible){update();timer.Start();}};
   Unloaded+=(a,b)=>{timer.Stop();clock.Changed-=changed;};
   toggle.Click+=(a,b)=>{clock.SetEnabled(toggle.IsChecked==true);render();};
   offer.Click+=(a,b)=>{clock.Offer(Guid.NewGuid());render();};
   render();
  }
 }
}
