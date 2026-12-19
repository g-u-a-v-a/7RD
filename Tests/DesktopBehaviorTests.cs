using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WhaleDesk;

// Runs our real WPF window methods against isolated data; no external app automation.
class DesktopBehaviorTests {
 static List<string> report=new List<string>();
 static void Check(bool yes,string label){if(!yes)throw new Exception(label);report.Add("PASS: "+label);}
 static void CopyDiagnostics(){
  const string privateValue="fixture-token";
  var summary=ManualDiagnostics.Summary(privateValue,LoadState.Loaded);
  int calls=0;string value=null;
  var panel=ManualDiagnostics.Content(summary,privateValue,text=>{
   if(++calls==1)throw new IOException(privateValue);
   value=text;
  });
  var copy=panel.Children.OfType<Button>().Single();
  var status=panel.Children.OfType<TextBlock>().Single();
    status.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
    double singleLine=status.DesiredSize.Height;
    status.Measure(new Size(150,Double.PositiveInfinity));
    Check(status.DesiredSize.Height>singleLine,"narrow diagnostics wrap the clipboard privacy notice");
  var body=panel.Children.OfType<ScrollViewer>().Single().Content as TextBlock;
  Check(calls==0&&body.Text.Contains(privateValue)&&!summary.Contains(privateValue),"manual report is visible but cannot copy local fields via text selection");
  copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(calls==1&&value==null&&status.Text.Contains("無法使用")&&!status.Text.Contains(privateValue),"busy clipboard reports a fixed message");
  copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(calls==2&&value==summary&&status.Text.Contains("已複製"),"retry writes only the approved summary");
 }
 [STAThread] static void Main(string[] args){
  Storage.Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TestData-"+Guid.NewGuid().ToString("N"));
  Storage.SaveSettings(new Settings{AutoStartModel=false,Endpoint="http://127.0.0.1:1",SearchFolders=new List<string>(),PetX=20,PetY=20});
  var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Host host=null;
  application.Dispatcher.BeginInvoke(new Action(async()=>{
   try{
    CopyDiagnostics();
    host=new Host();host.Start(true);
    Check(host.Pet.IsVisible&&!host.Chat.Window.IsVisible,"login mode displays pet without opening chat");
    var connection=(TextBlock)host.Chat.Window.FindName("ConnectionText");string initial=connection.Text;
    for(int i=0;i<100&&connection.Text==initial;i++)await Task.Delay(100);
    Check(connection.Text!=initial&&!host.Chat.Window.IsVisible,"hidden chat still performs initialization without becoming visible");
    host.ToggleChat();Check(host.Chat.Window.IsVisible,"first pet toggle opens chat");
    var input=(TextBox)host.Chat.Window.FindName("Input");input.Text="unsent fixture draft";var same=host.Chat.Window;
    host.ToggleChat();Check(!host.Chat.Window.IsVisible&&host.Pet.IsVisible,"second pet toggle hides only the chat");
    host.ToggleChat();Check(host.Chat.Window.IsVisible&&Object.ReferenceEquals(same,host.Chat.Window)&&input.Text=="unsent fixture draft","reopening preserves the same conversation window and unsent draft");
    var dialog=new Window{Owner=host.Chat.Window,Width=180,Height=100,Title="Sunday isolated modal test"};
    dialog.Loaded+=(s,e)=>dialog.Dispatcher.BeginInvoke(new Action(()=>{try{host.ToggleChat();Check(host.Chat.Window.IsVisible&&dialog.IsVisible,"pet click during a modal dialog keeps the dialog and owner accessible");}catch(Exception ex){report.Add("FAIL: "+ex.Message);Environment.ExitCode=1;}finally{dialog.Close();}}));
    dialog.ShowDialog();host.ToggleChat();host.ShowChat();Check(host.Chat.Window.IsVisible,"hotkey and tray show action remains available after toggling");
   }catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}
   finally{if(host!=null){host.Quitting=true;host.Chat.Cancel();host.Pet.Stop();host.Dispose();host.Chat.Window.Close();host.Pet.Close();}File.WriteAllLines(args[0],report,Encoding.UTF8);application.Shutdown();}
  }));application.Run();
 }
}
