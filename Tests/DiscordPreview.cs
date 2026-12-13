using System;
using System.Windows;
using System.Windows.Media;
using WhaleDesk;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
public class DiscordPreview {
 [STAThread] public static void Main(){
  if(Environment.GetCommandLineArgs().Length>1)
   SecureFiles.Home=Environment.GetCommandLineArgs()[1];
  var window=new Window{
   Title="Sunday · Discord 連線測試 v2（關閉即離線）",
   Width=570,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterScreen,
   Background=new SolidColorBrush(Color.FromRgb(30,36,50)),Content=new DiscordPanel(new Settings(),true)
  };
  var title=window.Title;
  var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  timer.Tick+=(s,e)=>window.Title=title+" · "+(DiscordBot.Status.StartsWith("已連線")?"已連線":DiscordBot.Status);
  timer.Start();
  window.Closed+=(s,e)=>{timer.Stop();DiscordBot.Stop();};
  new Application().Run(window);
 }
}
