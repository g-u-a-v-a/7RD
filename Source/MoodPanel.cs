using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal sealed class MoodPanel:StackPanel {
  readonly MoodSession session;
  readonly CheckBox toggle;
  readonly StackPanel detail=new StackPanel();
  readonly TextBlock label,values,score,feedback;

  internal MoodPanel(MoodSession session){
   this.session=session;
   var card=JournalLayout.Card(this,"模擬語氣");
   toggle=InteractionPage.Option(card,"只看不發 · 重開後關閉",session.Enabled);
   card.Children.Add(detail);
   label=NightPage.Label(detail,"","Accent","Section");
   values=NightPage.Label(detail,"","Ink");
   score=NightPage.Label(detail,"","Ink");
   NightPage.Label(detail,"只看不發，分數再高也不提案、不通知、不改聊天回覆。");
   NightPage.Label(detail,"只計入原本已排入桌面搭話的完成任務。也可以用下方按鈕試算，每類 30 分鐘限一次。");
   var row=new WrapPanel();
   detail.Children.Add(row);
   Add(row,"模擬任務完成",MoodChange.Task);
   Add(row,"柔和些",MoodChange.Softer);
   Add(row,"輕快些",MoodChange.Brighter);
   Add(row,"放慢",MoodChange.Slower);
   JournalLayout.Command(row,"重置",()=>{session.Reset();Refresh();});
   feedback=NightPage.Label(detail,"","Accent");
   toggle.Click+=delegate{session.SetEnabled(toggle.IsChecked==true);Refresh();};
   IsVisibleChanged+=delegate{if(IsVisible)Refresh();};
   Refresh();
  }
  void Add(Panel row,string title,MoodChange change){
   JournalLayout.Command(row,title,()=>Show(session.Simulate(change)));
  }
  internal void Refresh(){
   toggle.IsChecked=session.Enabled;
   detail.Visibility=session.Enabled?Visibility.Visible:Visibility.Collapsed;
   Show(session.Read());
  }
  void Show(MoodView view){
   if(view==null){
    label.Text=session.Enabled?"目前無法試算，請重置後再試。":"";
    values.Text=score.Text=feedback.Text="";
    return;
   }
   label.Text=view.Label;
   values.Text=String.Format(CultureInfo.InvariantCulture,
    "明快度 V  {0:F2}    活躍度 A  {1:F2}    最近變化 · {2}",view.V,view.A,view.Last);
   score.Text="分享欲試算  "+view.Score.ToString("F2",CultureInfo.InvariantCulture)+
    (view.Recent?"  ·  10 分鐘內有合格事件":"  ·  10 分鐘內無合格事件");
   feedback.Text=view.Quiet?"安靜時段（23:00–08:00）只回復，按鈕試算也不累積。":
    view.Throttled?"同類變化未滿 30 分鐘，這次不計入。":"";
  }
 }
}
