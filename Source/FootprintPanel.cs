using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal sealed class FootprintPanel:StackPanel {
  readonly FootprintSession session;
  readonly CheckBox toggle,random;
  readonly StackPanel detail=new StackPanel();
  readonly WrapPanel trials=new WrapPanel();
  readonly TextBlock rows,error;
  internal bool Enabled {get{return session.Enabled;}}
  internal FootprintPanel(FootprintSession session){
   this.session=session;
   var card=JournalLayout.Card(this,"窗台足跡 · 試作");
   toggle=InteractionPage.Option(card,"只看不發 · 重開後關閉",session.Enabled);
   error=NightPage.Label(card,"","Warning","Feedback");
   card.Children.Add(detail);
   NightPage.Label(detail,"合成的一天","Accent","Section");
   NightPage.Label(detail,"只在這裡試算，不讀實際活動、不通知、不改聊天。關閉即清除。");
   rows=NightPage.Label(detail,"","Ink");
   random=InteractionPage.Option(detail,"隨機分鐘 · 上午 10–12、下午 14–17、晚上 19–21",session.Randomized);
   NightPage.Label(detail,"低頻試算每窗 10%，一天最多一筆。重複試算沿用同一組抽樣。其他按鈕可預覽命中或略過的情境。");
   detail.Children.Add(trials);
   Add("低頻試算",FootprintTrial.Low);
   Add("模擬命中",FootprintTrial.Hit);
   Add("持續忙線（GPU 90%）",FootprintTrial.Busy);
   Add("休眠錯過",FootprintTrial.Asleep);
   Add("連續拒絕",FootprintTrial.Paused);
   var bar=new WrapPanel();detail.Children.Add(bar);
   JournalLayout.Command(bar,"重置",()=>{session.Reset();Refresh();});
   toggle.Click+=delegate{session.SetEnabled(toggle.IsChecked==true);Refresh();};
   random.Click+=delegate{Show(session.Read(FootprintTrial.None,random.IsChecked));};
   IsVisibleChanged+=delegate{if(IsVisible)Refresh();};
   Refresh();
  }
  void Add(string title,FootprintTrial trial){
   JournalLayout.Command(trials,title,()=>Show(session.Read(trial)));
  }
  internal void Refresh(){Show(session.Read());}
  void Show(string text){
   toggle.IsChecked=session.Enabled;
   random.IsChecked=session.Randomized;
   detail.Visibility=session.Enabled?Visibility.Visible:Visibility.Collapsed;
   trials.IsEnabled=random.IsEnabled=!session.Quiet;
   rows.Text=session.Enabled?text:"";
   error.Text=session.Enabled?"":text;
   error.Visibility=error.Text==""?Visibility.Collapsed:Visibility.Visible;
  }
 }
}
