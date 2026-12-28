using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace WhaleDesk {
 internal sealed class CloudTrialWindow : ConnectionPage {
  internal readonly CheckBox OptIn=new CheckBox();
  internal readonly ComboBox Target=new ComboBox();
  internal readonly TextBox Topic,Code,PreviewText;
  internal readonly Button Preview,Confirm,Send,Cancel;
  internal readonly TextBlock Status;
  readonly CloudTrial trial;
  readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  static TextBox Field(Panel panel,string name,int height,bool readOnly=false){
   NightPage.Label(panel,name,"Ink");
   var box=new TextBox{Height=height,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
    IsReadOnly=readOnly,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxLength=8192,
    Margin=new Thickness(0,4,0,10)};
   AutomationProperties.SetName(box,name);
   panel.Children.Add(box);return box;
  }
  internal CloudTrialWindow(CloudTrial session):base("程式碼問答 · 雲端試作"){
   trial=session;
   var input=Card(LeftPane,"本機模擬 · 不連網");
   Toggle(OptIn,"本次視窗允許模擬傳送");input.Children.Add(OptIn);
   NightPage.Label(input,"僅填公開範例。請勿貼入對話、記憶、路徑或金鑰。","Warning");
   Target.SetResourceReference(StyleProperty,"ToolPicker");
   Target.ItemsSource=Enum.GetValues(typeof(TrialProvider));Target.SelectedIndex=0;
   Target.Margin=new Thickness(0,8,0,8);
   AutomationProperties.SetName(Target,"模擬端點");input.Children.Add(Target);
   Topic=Field(input,"公開問題（必填）",68);
   Code=Field(input,"程式碼（選填）",112);
   Preview=NightPage.Button(input,"產生預覽");
   var review=Card(RightPane,"逐字預覽 · JSON");
   NightPage.Label(review,"兩分鐘內完成兩次確認。修改內容或切換端點需重新預覽。");
   PreviewText=Field(review,"將送至本機假端點的內容",176,true);
   Confirm=NightPage.Button(review,"1　確認內容可公開");
   var actions=new WrapPanel();review.Children.Add(actions);
   Cancel=NightPage.Button(actions,"取消");
   Send=NightPage.Button(actions,"2　確認模擬送出","Primary");
   NightPage.Label(review,"傳送紀錄存於 Data\\CloudTrial，每筆 JSON 僅留時間、任務、雜湊、模擬端點與結果。");
   Status=NightPage.Label(Footer,"","Muted","Feedback");
   NightPage.Button(Footer,"關閉").Click+=delegate{Close();};
   OptIn.Checked+=delegate{Switch();};OptIn.Unchecked+=delegate{Switch();};
   Topic.TextChanged+=delegate{Edited();};Code.TextChanged+=delegate{Edited();};
   Target.SelectionChanged+=delegate{Edited();};
   Preview.Click+=delegate{
    if(!Preview.IsEnabled)return;
    Reset("請填公開問題。每欄限 8192 字元，請移除路徑、反斜線與方向控制字元，除號兩側需留空白。");
    var fields=new Dictionary<string,object>{{CloudRoute.Topic,Topic.Text}};
    if(!String.IsNullOrWhiteSpace(Code.Text))fields.Add(CloudRoute.Code,Code.Text);
    try{PreviewText.Text=trial.Preview((TrialProvider)Target.SelectedItem,CloudRoute.TaskName,fields);}
    catch(ArgumentException){return;}
    Confirm.IsEnabled=Cancel.IsEnabled=true;
    Status.Text="請核對內容與模擬端點 · "+Target.SelectedItem;
    timer.Start();PreviewText.Focus();PreviewText.ScrollToHome();
   };
   Confirm.Click+=delegate{
    if(!Confirm.IsEnabled)return;
    if(!trial.Confirm()){Reset("預覽已逾時，未送出。");return;}
    Confirm.IsEnabled=false;Send.IsEnabled=true;
    Status.Text="已確認內容，尚未送出。";
   };
   Cancel.Click+=delegate{Reset("已取消，未送出。");};
   Send.Click+=delegate{
    if(!Send.IsEnabled)return;
    try{Reset(trial.Send());}
    catch(InvalidOperationException){Reset("確認失效，未送出。");}
    catch(Exception){Reset("無法完成紀錄，請先檢查本機紀錄再重試。");}
   };
   timer.Tick+=delegate{if(!trial.Active())Reset("預覽已逾時，未送出。");};
   Closed+=delegate{timer.Stop();trial.Enable(false);};
   Switch();
  }
  void Switch(){
   bool enabled=OptIn.IsChecked==true;
   trial.Enable(enabled);
   Topic.IsEnabled=Code.IsEnabled=Target.IsEnabled=Preview.IsEnabled=enabled;
   Reset(enabled?"請輸入公開問題。":"模擬傳送已關閉。");
  }
  void Edited(){
   if(Cancel.IsEnabled)Reset("內容已變更，請重新預覽。");
  }
  void Reset(string message){
   timer.Stop();trial.Cancel();PreviewText.Clear();
   Confirm.IsEnabled=Send.IsEnabled=Cancel.IsEnabled=false;
   Status.Text=message;
  }
 }
}
