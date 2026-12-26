using System;using System.IO;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Media;
namespace WhaleDesk {
 public partial class ChatWindow {
  void LaunchActions(Message message){if(message.LaunchEvidence==null||!LaunchFlow.Continuable(message.LaunchEvidence))return;var panel=new StackPanel{Margin=new Thickness(10,0,20,10)};FillLaunchActions(panel,message.LaunchEvidence,()=>{current.PendingLaunchMessageId=message.Id;Save();SendSelection("再檢查啟動狀態");});messages.Children.Add(panel);}
  void FillLaunchActions(Panel panel,LaunchEvidence evidence,Action check){NightPage.Label(panel,LaunchFlow.Notice(evidence),"Accent");var bar=new WrapPanel();bar.Children.Add(ResultButton("再檢查啟動",check));if(evidence.IsLauncher&&evidence.GameRequested&&String.IsNullOrEmpty(evidence.AwayRunId)){var configure=ResultButton("設定遊戲驗證",()=>{});configure.Click+=async(s,e)=>{var dialog=new Microsoft.Win32.OpenFileDialog{Title="選擇遊戲主程式（只核對視窗，不會啟動）",Filter="遊戲程式|*.exe",CheckFileExists=true};if(dialog.ShowDialog(Window)!=true)return;configure.IsEnabled=false;try{await Task.Run(()=>LaunchFlow.SetGame(evidence,dialog.FileName));Notice("已設定遊戲主程式驗證。請在啟動器按開始遊戲後，再檢查啟動狀態。");}catch(Exception ex){Notice(ex.Message);}finally{configure.IsEnabled=!busy;}};bar.Children.Add(configure);}panel.Children.Add(bar);}
 }
}
