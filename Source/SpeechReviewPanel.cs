using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace WhaleDesk {
 internal sealed class SpeechReviewPanel:StackPanel {
  static SolidColorBrush Paint(string hex){return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);}
  internal static TextBlock Line(string text,double size,string color="#E2EBF5"){
   return new TextBlock{Text=text,FontSize=size,Foreground=Paint(color),TextWrapping=TextWrapping.Wrap,
    Margin=new Thickness(0,4,0,6),LineHeight=size+8};
  }
  internal static Button ButtonFor(string title,Action click,bool primary=false){
   var b=new Button{Content=title,Padding=new Thickness(15,8,15,8),Margin=new Thickness(0,5,9,5),
    FontSize=14,Background=Paint(primary?"#85E3D1":"#DDE7F3"),Foreground=Paint("#13243B"),
    IsDefault=false,BorderThickness=new Thickness(0)};
   b.Click+=(s,e)=>click();return b;
  }
  internal static TextBlock ConnectionLine(SpeechGate gate){
   var line=Line(gate.DiscordStatus,14,"#F6CC83");
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
   Action refresh=()=>line.Text=gate.DiscordStatus;
   Action changed=()=>line.Dispatcher.BeginInvoke(refresh);
   timer.Tick+=(s,e)=>{if(line.IsVisible)refresh();};
   line.Loaded+=(s,e)=>{gate.Changed+=changed;refresh();timer.Start();};
   line.Unloaded+=(s,e)=>{timer.Stop();gate.Changed-=changed;};
   return line;
  }
  readonly SpeechGate gate;
  readonly Guid session;
  readonly CheckBox toggle=new CheckBox{Content="啟用本次桌面審核",Foreground=Brushes.White,FontSize=16,Margin=new Thickness(0,12,0,12)};
  readonly TextBlock status=Line("",15,"#91E8D9"),details=Line("",14,"#BDD1EA"),body=Line("",19);
  readonly TextBox editor=new TextBox{IsUndoEnabled=false,SpellCheck={IsEnabled=false},TextWrapping=TextWrapping.Wrap,
   FontSize=18,Padding=new Thickness(10),MaxLength=512,MinHeight=80,ContextMenu=null};
  readonly StackPanel card=new StackPanel{Margin=new Thickness(16)};
  readonly WrapPanel actions=new WrapPanel(),editing=new WrapPanel();
  readonly Button notice,approve;
  readonly CheckBox discord=new CheckBox{Content="啟用本次 Discord 私訊發言（須逐則批准）",Foreground=Brushes.White,FontSize=15,Margin=new Thickness(0,2,0,10)};
  readonly TextBlock delivery=Line("",14,"#F6CC83");
  SpeechDraft view;
  bool open,changing;
  internal SpeechReviewPanel(SpeechGate gate,Guid desktop,bool fixedText=false){
   this.gate=gate;session=desktop;
   Children.Add(toggle);
   if(gate.HasDiscord){
    Children.Add(discord);
    Children.Add(ConnectionLine(gate));
    discord.Click+=(s,e)=>{gate.SetDiscord(discord.IsChecked==true);Render();};
    Children.Add(delivery);
   }
   Children.Add(status);
   notice=ButtonFor("",()=>{open=true;Render();});
   notice.HorizontalAlignment=HorizontalAlignment.Left;Children.Add(notice);
   var frame=new Border{Background=Paint("#203249"),CornerRadius=new CornerRadius(10),Child=card,Margin=new Thickness(0,6,0,4)};
   Children.Add(frame);
   card.Children.Add(details);card.Children.Add(body);card.Children.Add(editor);
   card.Children.Add(actions);card.Children.Add(editing);
   actions.Children.Add(ButtonFor("拒絕",()=>{gate.Reject(view);Render();}));
   if(!fixedText)actions.Children.Add(ButtonFor("編輯",()=>{if(view==null)return;changing=true;editor.Text=view.Text;Render();editor.Focus();}));
   actions.Children.Add(ButtonFor("收合",()=>{HideDraft();Render();}));
   approve=ButtonFor("批准並模擬送至本機桌面",Approve,true);
   approve.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter)e.Handled=true;};
   actions.Children.Add(approve);
   editing.Children.Add(ButtonFor("取消編輯",()=>{changing=false;editor.Clear();Render();}));
   editing.Children.Add(ButtonFor("儲存新版，再審核",()=>{
    if(gate.Edit(view,editor.Text)){changing=false;editor.Clear();}
    Render();
   },true));
   toggle.Click+=(s,e)=>{gate.SetEnabled(toggle.IsChecked==true);Render();};
   Loaded+=(s,e)=>{gate.Changed+=OnChange;Render();};
   Unloaded+=(s,e)=>{gate.Changed-=OnChange;HideDraft();};
   Render();
  }
  async void Approve(){
   var shown=view;
   if(shown==null||changing||!open)return;
   if(shown.Address==null)gate.Approve(shown,session);
   else await gate.ApproveDiscordAsync(shown,session).ConfigureAwait(false);
   OnChange();
  }
  void OnChange(){
   if(Dispatcher.CheckAccess())Render();
   else if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(Render));
  }
  void HideDraft(){
   view=null;open=changing=false;
   body.Text=details.Text="";editor.Clear();
   ((Border)card.Parent).Visibility=Visibility.Collapsed;
  }
  internal void Render(){
   var current=gate.Pending;
   if(current==null||view!=null&&current.Id!=view.Id)HideDraft();
   if(current!=view&&changing){changing=false;editor.Clear();}
   toggle.IsChecked=gate.Enabled;
   discord.IsChecked=gate.DiscordEnabled;
   discord.IsEnabled=gate.Enabled;
   delivery.Text=gate.DeliveryStatus??"";
   delivery.Visibility=delivery.Text==""||delivery.Text==gate.Status?Visibility.Collapsed:Visibility.Visible;
   actions.IsEnabled=editing.IsEnabled=!gate.Sending;
   status.Text=gate.Status+(gate.HasDiscord?"":(gate.Live?"    ·    顯示 ":"    ·    模擬送出 ")+gate.Simulations+" 次")+"    ·    提醒 "+gate.Notifications+" 次";
   notice.Content="待審 1 則    ›    開啟審核";
   notice.Visibility=current!=null&&!open?Visibility.Visible:Visibility.Collapsed;
   if(!open||current==null)return;
   view=current;
   ((Border)card.Parent).Visibility=Visibility.Visible;
   approve.Content=view.Local?"批准並暫時顯示":view.Address==null?"批准並模擬送至本機桌面":"批准並送出 Discord 私訊";
   details.Text=(view.Local||view.GeneratedDiscord?"主動搭話":SpeechDraft.Source)+"    →    "+view.Audience+"    ·    第 "+view.Version+" 版"+
    "\n生成 "+view.Generated.ToString("HH:mm:ss")+"    截止 "+view.Deadline.ToString("HH:mm:ss")+"    背景："+view.Background;
   if(view.Address!=null)details.Text+="\n按下批准後，請保持滑鼠靜止且暫停鍵盤操作，直到顯示結果。新輸入會取消傳送。";
   body.Text=view.Text;
   editor.Visibility=editing.Visibility=changing?Visibility.Visible:Visibility.Collapsed;
   body.Visibility=actions.Visibility=changing?Visibility.Collapsed:Visibility.Visible;
  }
 }
}
