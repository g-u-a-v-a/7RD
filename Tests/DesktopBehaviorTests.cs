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
  var history=new DiagnosticHistory();
  var time=new DateTime(2026,12,20,7,1,0);
  history.Record(time,LoadState.Missing);
  var panel=ManualDiagnostics.Content(summary,privateValue,text=>{
   if(++calls==1)throw new IOException(privateValue);
   value=text;
  },history);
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
  var toggle=panel.Children.OfType<CheckBox>().Single();
  Check(toggle.IsChecked==false&&history.Display()=="","history defaults off");
  toggle.IsChecked=true;
  Check(history.Enabled&&!history.Display().Contains("07:01:00"),"enabling does not capture earlier probes");
  for(int i=1;i<=6;i++)history.Record(time.AddSeconds(i),LoadState.Timeout);
  var next=ManualDiagnostics.Content(summary,privateValue,text=>value=text,history);
  var nextBody=(TextBlock)next.Children.OfType<ScrollViewer>().Single().Content;
  var nextToggle=next.Children.OfType<CheckBox>().Single();
  Check(nextToggle.IsChecked==true&&!nextBody.Text.Contains("07:01:01")&&Enumerable.Range(2,5).All(i=>nextBody.Text.Contains("07:01:0"+i+"  查詢逾時")),"next dialog shows only five most recent timestamps and states");
  value=null;
  next.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(value==summary&&!value.Contains("07:01:"),"history stays out of clipboard");
  nextToggle.IsChecked=false;
  Check(!history.Enabled&&!nextBody.Text.Contains("07:01:"),"disabling clears displayed history immediately");
  nextToggle.IsChecked=true;
  Check(!history.Display().Contains("07:01:")&&!new DiagnosticHistory().Enabled,"cleared entries cannot return in this or another settings session");
  var midnight=new DateTime(2027,1,1);
  history.Record(midnight.AddSeconds(-1),LoadState.Timeout);
  history.Record(midnight,LoadState.Loaded);
  value=null;
  var crossDay=ManualDiagnostics.Content(summary,privateValue,text=>value=text,history);
  var scroll=crossDay.Children.OfType<ScrollViewer>().Single();
  var dated=(TextBlock)scroll.Content;
  int before=dated.Text.IndexOf("2026-12-31 23:59:59  查詢逾時",StringComparison.Ordinal);
  int after=dated.Text.IndexOf("2027-01-01 00:00:00  已載入",StringComparison.Ordinal);
  Check(before>=0&&after>before&&value==null,"cross-year local entries retain query order without copying");
  var option=crossDay.Children.OfType<CheckBox>().Single();
  var caption=(TextBlock)option.Content;
  caption.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
  double oneLine=caption.DesiredSize.Height;
  caption.Measure(new Size(145,Double.PositiveInfinity));
  Check(caption.DesiredSize.Height>oneLine,"history option wraps at narrow widths");
  crossDay.Measure(new Size(280,300));
  crossDay.Arrange(new Rect(0,0,280,300));
  crossDay.UpdateLayout();
  Check(scroll.ViewportHeight>0&&scroll.ScrollableHeight>0,"small diagnostics panel keeps the local report scrollable");
  crossDay.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(value==summary&&!value.Contains("23:59:59")&&!value.Contains("00:00:00"),"cross-year dates and times stay out of the copied summary");
  option.IsChecked=false;
  Check(!dated.Text.Contains("2026-12-31")&&!dated.Text.Contains("2027-01-01")&&dated.Text.Contains(privateValue),"disabling history removes dates without hiding the local report");
  CheckCopyStates();
 }
 static void CheckCopyStates(){
  const string custom="fixture-model\r\nhttps://example.invalid/private";
  const string local=@"C:\fixture-local\codex.exe";
  var history=new DiagnosticHistory();
  history.Enable(true);
  foreach(LoadState state in Enum.GetValues(typeof(LoadState))){
   history.Record(new DateTime(2026,12,20,21,48,57),state);
   string summary=ManualDiagnostics.Summary(custom,state),copied=null;
   var panel=ManualDiagnostics.Content(summary,local,text=>copied=text,history);
   panel.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(copied==summary&&copied.EndsWith("載入狀態  "+ManualDiagnostics.Label(state),StringComparison.Ordinal)
    &&!copied.Contains("fixture-")&&!copied.Contains("example.invalid")&&!copied.Contains("21:48:57"),
    "clipboard excludes custom model, URL, local path and history for "+state);
  }
  int attempts=0;
  string result=null;
  var builtIn=ManualDiagnostics.Summary(ModelStartup.ExecutorIdentifier,LoadState.Loaded);
  var retry=ManualDiagnostics.Content(builtIn,local,text=>{
   if(++attempts==2)throw new IOException(local);
   result=text;
  },history);
  var button=retry.Children.OfType<Button>().Single();
  var status=retry.Children.OfType<TextBlock>().Single();
  button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(attempts==1&&result==builtIn&&result.Contains(ModelStartup.ExecutorIdentifier)&&status.Text.Contains("已複製"),"approved built-in name survives copy");
  result=null;
  button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(attempts==2&&result==null&&status.Text=="剪貼簿無法使用，請稍後再試。","a failed second copy replaces stale success without leaking a path");
  button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(attempts==3&&result==builtIn&&status.Text.Contains("已複製"),"only explicit retry restores success");
 }
 [STAThread] static void Main(string[] args){
#if DIAGNOSTICS_ONLY
  if(args.Length!=1){Environment.ExitCode=2;return;}
   // Do not create a Host, load settings, or open any windows in this mode.
   try{CopyDiagnostics();}
   catch(Exception error){report.Add("FAIL: "+error);Environment.ExitCode=1;}
   File.WriteAllLines(args[0],report,Encoding.UTF8);
#else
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
#endif
 }
}
