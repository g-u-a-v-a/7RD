using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class DiarySchedulePanel:StackPanel {
  readonly CheckBox enabled=new CheckBox{Content="啟用空閒模擬",Foreground=Brushes.White,Margin=new Thickness(0,12,0,10)};
  readonly TextBlock decision=Line("",19),details=Line("",14),note=Line("",12);
  static TextBlock Line(string text,double size){
   return new TextBlock{Text=text,Foreground=Brushes.Gainsboro,FontSize=size,LineHeight=size+10,TextWrapping=TextWrapping.Wrap};
  }
  internal DiarySchedulePanel(DiarySchedule service){
   Margin=new Thickness(16);
   Children.Add(Line("每日摘要  ·  模擬決策",21));
   Children.Add(Line("只判斷執行時機，不會呼叫 Qwen、產生摘要或消耗配額。",13));
   if(service!=null){
    Children.Add(enabled);
    enabled.Click+=(s,e)=>{
     try{DiaryStore.EnableSimulation(enabled.IsChecked==true);note.Text="";}
     catch(Exception ex){note.Text=ex.Message;enabled.IsChecked=false;}
    };
    Action changed=()=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(()=>Display(service.Last)));};
    Loaded+=(s,e)=>{
     service.Changed+=changed;
     try{enabled.IsChecked=DiaryStore.Schedule().Enabled;}
     catch{enabled.IsEnabled=false;note.Text="設定無法讀取，保留原檔。";}
     Display(service.Last);
    };
    Unloaded+=(s,e)=>service.Changed-=changed;
   }
   var card=new StackPanel();
   card.Children.Add(decision);card.Children.Add(details);
   Children.Add(new Border{Child=card,Background=new SolidColorBrush(Color.FromRgb(32,42,63)),CornerRadius=new CornerRadius(8),Padding=new Thickness(16),Margin=new Thickness(0,10,0,10)});
   Children.Add(Line("安靜時段 23:00–08:00　·　只排昨日，午夜到期\n輸入閒置至少 5 分鐘。前景忙線時略過 GPU 取樣。",12));
   Children.Add(note);
  }
  internal void Display(DiaryDecision d){
   if(d==null)return;
   decision.Foreground=d.Ready?Brushes.Aquamarine:Brushes.Wheat;
   decision.Text=d.Ready?"可執行  ·  僅模擬":(d.Next.HasValue?"延後  ·  ":"")+d.Reason;
   var a=d.Activity;
   string idle=a!=null&&a.IdleMinutes.HasValue?a.IdleMinutes.Value.ToString("0.0")+" 分鐘":"未取樣";
   string full=a!=null&&a.FullScreen.HasValue?(a.FullScreen.Value?"是":"否"):"未取樣";
   details.Text=(d.Checked.HasValue?"上次判定　　"+d.Checked.Value.ToLocalTime().ToString("MM/dd HH:mm:ss")+"\n":"")+"待整理日期　"+(d.Pending??"無")+"\n使用者閒置　"+idle+"\n前景全螢幕　"+full+
    "\n背景任務　　"+(a==null?"未取樣":a.Jobs.ToString())+
    "\nGPU　　　　"+(d.Gpu.HasValue?d.Gpu.Value.ToString("0.0")+"%":"略過 · "+(d.GpuSkip??d.Reason))+
    "\n下次檢查　　"+(d.Next.HasValue?d.Next.Value.ToLocalTime().ToString("MM/dd HH:mm:ss"):"未排程")+
    "\n每日配額　　成功 "+d.Successes+"/1　請求 "+d.Requests+"/3";
  }
 }
}
