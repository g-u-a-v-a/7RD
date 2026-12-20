using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WhaleDesk;
class TaskEnginePanelTests {
 static IEnumerable<Button> Buttons(DependencyObject root){for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);var b=child as Button;if(b!=null)yield return b;foreach(var item in Buttons(child))yield return item;}}
 [STAThread]static int Main(string[] args){
  SecureFiles.Home=Path.GetFullPath(args[0]);Storage.Root=Path.Combine(SecureFiles.Home,"Data");var log=new List<string>();var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Window owner=null;
  app.Dispatcher.BeginInvoke(new Action(()=>{try{
   owner=new Window{Title="Sunday Codex 核心介面驗證",Width=800,Height=750};var panel=new CodexPanel(owner,new Settings());owner.Content=panel;owner.Show();owner.UpdateLayout();
   var history=(ListBox)typeof(CodexPanel).GetField("history",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(panel);var record=CodexTasks.List().First(x=>!String.IsNullOrEmpty(x.RuntimeTaskId)&&LocalSundayRunStore.Read(x.RuntimeTaskId).State=="completed");history.SelectedItem=((IEnumerable<CodexTaskRecord>)history.ItemsSource).Single(x=>x.Id==record.Id);
   var button=Buttons(panel).Single(b=>Convert.ToString(b.Content)=="查看核心任務紀錄");log.Add("PASS: Codex task history exposes the core task details action");
   bool verified=false;owner.Dispatcher.BeginInvoke(new Action(()=>{var window=Application.Current.Windows.Cast<Window>().FirstOrDefault(w=>w.Title=="7RD // SUNDAY · 任務紀錄");if(window!=null){var text=((TextBox)window.Content).Text;verified=text.Contains("Codex（可選）")&&text.Contains(record.Id)&&text.Contains("已核對回合及結果檔案");window.UpdateLayout();var bmp=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(args[1]+".png"))encoder.Save(f);window.Close();}}));
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(!verified)throw new Exception("Core detail view did not show expected engine and evidence");log.Add("PASS: core detail dialog shows engine identity, native task and verified evidence");
  }catch(Exception e){log.Add("FAIL: "+e);Environment.ExitCode=1;}finally{if(owner!=null)owner.Close();File.WriteAllLines(args[1]+".txt",log);app.Shutdown();}}));app.Run();return Environment.ExitCode;
 }
}
