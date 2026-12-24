using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace WhaleDesk {
 internal sealed partial class SpeechGate {
  // Read transport availability without rechecking or changing the grant.
  internal bool OnlineForReview {get{lock(sync){
   var current=connection==null?null:connection();
   return current!=null&&current.Active;
  }}}
 }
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
   var line=Line(gate.DiscordStatus,14);
   line.SetResourceReference(TextBlock.ForegroundProperty,"Warning");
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
  readonly CheckBox toggle,discord;
  readonly TextBlock status,details,body,empty,delivery,hint,archive,quota;
  readonly StackPanel card;
  readonly Button dismiss;
  readonly WrapPanel actions=new WrapPanel(),editing=new WrapPanel();
  readonly Button notice,approve,reject,edit;
  bool writable;
  SpeechDraft view;
  bool open,changing,approving;
  readonly TextBox editor=new TextBox{IsUndoEnabled=false,SpellCheck={IsEnabled=false},TextWrapping=TextWrapping.Wrap,
   FontSize=18,Padding=new Thickness(10),MaxLength=512,MinHeight=80,ContextMenu=null};
  internal SpeechReviewPanel(SpeechGate gate,Guid desktop,bool fixedText=false){
   this.gate=gate;session=desktop;writable=JournalLayout.CanWrite();
   NightPage.Theme(this);
   var auth=JournalLayout.Card(this,gate.Live?"桌面搭話審核":"發言審核  /  本次授權");
   toggle=InteractionPage.Option(auth,"啟用本次桌面審核",false);
   toggle.Click+=delegate{gate.SetEnabled(toggle.IsChecked==true);Render();};
   if(gate.HasDiscord){
    discord=InteractionPage.Option(auth,"啟用本次 Discord 私訊發言",false);
    auth.Children.Add(ConnectionLine(gate));
    discord.Click+=delegate{gate.SetDiscord(discord.IsChecked==true);Render();};
   }
   hint=NightPage.Label(auth,"");
   var queue=JournalLayout.Card(this,gate.Live?"桌面暫顯  /  僅限本機":gate.HasDiscord?"私訊待審  /  逐則批准":"模擬待審");
   status=NightPage.Label(queue,"","Ink","Feedback");
   status.Focusable=true;
   status.SetResourceReference(FocusVisualStyleProperty,"Ring");
   delivery=NightPage.Label(queue,"","Warning");
   quota=NightPage.Label(queue,"");
   empty=NightPage.Label(queue,"目前沒有待審草稿。");
   notice=JournalLayout.Command(queue,"待審 1 則    ›    開啟審核",()=>{open=true;Render();details.Focus();},"Primary");
   card=JournalLayout.Card(this,"草稿內容");
   details=NightPage.Label(card,"");details.Focusable=true;
   details.SetResourceReference(FocusVisualStyleProperty,"Ring");
   body=NightPage.Label(card,"","Ink");body.FontSize=18;
   System.Windows.Automation.AutomationProperties.SetName(editor,"編輯草稿");
   card.Children.Add(editor);card.Children.Add(actions);card.Children.Add(editing);
   approve=JournalLayout.Command(actions,"批准並模擬送至本機桌面",Approve,"Primary");
   approve.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter)e.Handled=true;};
   if(!fixedText)edit=JournalLayout.Command(actions,"編輯",()=>{if(view==null)return;changing=true;editor.Text=view.Text;Render();editor.Focus();});
   JournalLayout.Command(actions,"收合",()=>{HideDraft();Render();notice.Focus();});
   JournalLayout.Command(editing,"取消編輯",()=>{changing=false;editor.Clear();Render();details.Focus();});
   JournalLayout.Command(editing,"儲存新版，再審核",()=>{
    if(gate.Edit(view,editor.Text)){changing=false;editor.Clear();}
    Render();if(!changing)details.Focus();else status.Focus();
   },"Primary");
   reject=JournalLayout.Command(card,"拒絕",()=>{gate.Reject(view);Render();status.Focus();},"Destructive");
   reject.HorizontalAlignment=HorizontalAlignment.Right;
   archive=NightPage.Label(queue,"","Warning");
   dismiss=JournalLayout.Command(queue,"收起上次草稿",()=>{archive.Text="";Render();status.Focus();});
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
   timer.Tick+=delegate{if(IsVisible)Availability();};
   Loaded+=delegate{writable=JournalLayout.CanWrite();gate.Changed+=OnChange;Render();if(gate.HasDiscord)timer.Start();};
   Unloaded+=delegate{timer.Stop();gate.Changed-=OnChange;HideDraft();archive.Text="";};
   Render();
  }
  void Availability(){
   bool online=gate.HasDiscord&&gate.OnlineForReview;
   toggle.IsEnabled=writable||gate.Enabled;
   if(discord!=null)discord.IsEnabled=gate.Enabled&&(online&&writable||discord.IsChecked==true);
   if(edit!=null)edit.IsEnabled=writable&&view!=null&&!view.GeneratedDiscord;
   approve.IsEnabled=writable&&view!=null&&gate.Enabled&&!approving&&!gate.Sending&&
    (view.Address==null||online&&discord.IsChecked==true);
   hint.Text=!writable?"唯讀或已停止 · 請檢查權限，無法啟用或批准。":!gate.Enabled?"請先啟用本次桌面審核，關閉會清除待審。":
    !gate.HasDiscord?"僅限此桌面，須逐則批准。":
    !online?"請連接指定帳號的 Bot。斷線時不能批准，已撤銷候選不補發。":
    discord.IsChecked!=true?"請另行啟用本次 Discord 發言。舊候選不補發。":"逐則批准，工作階段變更後須重新授權。";
  }
  async void Approve(){
   var shown=view;
   if(shown==null||changing||!open||approving||!approve.IsEnabled)return;
   if(IsLoaded&&IsKeyboardFocusWithin)status.Focus();
   approving=true;
   bool confirmed=false;
   try{
    if(shown.Address==null)gate.Approve(shown,session);
    else confirmed=await gate.ApproveDiscordAsync(shown,session).ConfigureAwait(false);
   }finally{
    Action finish=()=>{
     if(shown.Address!=null&&!confirmed&&IsLoaded&&gate.Pending==null){
      string result=gate.DeliveryStatus??gate.Status;
      archive.Text="上次草稿 · 唯讀，無法重送\n"+shown.Audience+"\n"+shown.Text+"\n"+result+
       (result.Contains("未知")?"\n請先在 Discord 確認收件狀態。":"\n請檢查連線與授權，等待新候選再審。");
     }
     approving=false;Render();
     if(IsLoaded&&IsVisible&&IsKeyboardFocusWithin)status.Focus();
    };
    UpdateView(finish);
   }
  }
  void UpdateView(Action action){
   if(Dispatcher.CheckAccess())action();
   else if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(action);
  }
  void OnChange(){UpdateView(Render);}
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
   if(discord!=null)discord.IsChecked=gate.DiscordEnabled;
   delivery.Text=gate.DeliveryStatus??"";
   delivery.Visibility=delivery.Text==""||delivery.Text==gate.Status?Visibility.Collapsed:Visibility.Visible;
   actions.IsEnabled=reject.IsEnabled=!gate.Sending&&!approving;
   editing.IsEnabled=actions.IsEnabled&&writable;
   status.Text=(gate.HasDiscord&&gate.Status=="已啟用，等待合成草稿"?"桌面審核已啟用，等待候選":gate.Status)+"  ·  提醒 "+gate.Notifications+" 次";
   if(gate.HasDiscord&&gate.Accounting!=null)
    quota.Text="Discord 核銷 "+gate.Accounting.DiscordClaims+" / 3（主動搭話） · 核銷不代表已送達";
   empty.Visibility=current==null&&!gate.Sending?Visibility.Visible:Visibility.Collapsed;
   notice.Visibility=current!=null&&!open?Visibility.Visible:Visibility.Collapsed;
   view=open?current:null;
   Availability();
   dismiss.Visibility=archive.Visibility=archive.Text==""?Visibility.Collapsed:Visibility.Visible;
   ((Border)card.Parent).Visibility=view==null?Visibility.Collapsed:Visibility.Visible;
   if(view==null)return;
   approve.Content=view.Local?"批准並暫時顯示":view.Address==null?"批准並模擬送至本機桌面":"批准並送出 Discord 私訊";
   details.Text=(gate.Sending?"已批准 · 核對中":"待批准")+"\n來源 · "+(view.Local||view.GeneratedDiscord?"主動搭話":SpeechDraft.Source)+"    →    "+view.Audience+"    ·    第 "+view.Version+" 版"+
    "\n建立 "+view.Generated.ToString("MM/dd HH:mm:ss")+"    到期 "+view.Deadline.ToString("MM/dd HH:mm:ss")+"    背景："+view.Background;
   if(view.GeneratedDiscord)details.Text+="\n固定任務狀態，不能修改。";
   if(view.Address!=null)details.Text+="\n僅限本次授權，工作階段變更後須重新啟用。";
   if(view.Address!=null)details.Text+="\n按下批准後，請保持滑鼠靜止且暫停鍵盤操作，直到顯示結果。新輸入會取消傳送。";
   body.Text=view.Text;
   editor.Visibility=editing.Visibility=changing?Visibility.Visible:Visibility.Collapsed;
   reject.Visibility=body.Visibility=actions.Visibility=changing?Visibility.Collapsed:Visibility.Visible;
  }
 }
}
