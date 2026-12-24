using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

class DiaryTests {
 static readonly DateTimeOffset now=new DateTimeOffset(2026,12,15,23,59,59,TimeSpan.FromHours(8));
 const string marker="DiaryFixture-繁體中文🌙";
 static string root {get{return Path.Combine(Storage.Root,"Diary");}}
 static Message Note(string text){return new Message{Role="user",Text=text};}
 static bool Add(string text){return DiaryStore.AddNote(Note(text),now);}
 static List<DiaryEntry> Today(){return DiaryStore.On(now.Date);}
 static void Check(bool ok,string label){
  if(!ok)throw new Exception("FAIL "+label);
  Console.WriteLine("PASS "+label);
 }
 static bool Denied(Action operation){
  try{operation();return false;}
  catch(System.Security.Cryptography.CryptographicException){return true;}
  catch(IOException){return true;}
  catch(UnauthorizedAccessException){return true;}
  catch(OperationCanceledException){return true;}
 }
 static AgentTask Fixture(){
  var task=new AgentTask{Version=1,Id=Guid.NewGuid().ToString("N"),Created=DateTime.UtcNow,
   Goal="整理測試清單",Status="完成",Steps=new List<AgentStep>{
    new AgentStep{Kind="analyze",Argument="fixture",Result="excluded-result",Verified=true,Status="完成"}}};
  SecureFiles.Save(AutonomousTasks.RecordPath(task.Id),task);
  return task;
 }
 static void Tests(){
  Check(!DiaryStore.Enabled&&Denied(()=>Add(marker))&&Today().Count==0&&!Directory.Exists(root),"D01 default off");
  DiaryStore.SetEnabled(true);
  Check(DiaryStore.Enabled&&Add(marker)&&Today().Count==1,"D02 explicit opt-in");
  Check(!Add(" "+marker+" ")&&Today().Count==1,"D03 duplicate event");
  Check(DiaryStore.On(now.Date.AddDays(-1)).Count==0&&Today().Single().Text==marker,"D04 day query");
  Check(DiaryStore.AddNote(Note("隔天"),now.AddSeconds(1))&&Today().Count==1&&
   DiaryStore.On(now.Date.AddDays(1)).Single().Text=="隔天"&&File.Exists(Path.Combine(root,"2026-12-16.dpapi")),"D05 midnight");
  Check(Today().Single().Text==marker,"D06 Unicode");
  Check(Denied(()=>Add(" \r\n ")),"D07 blank");
  Check(Denied(()=>Add(new string('x',1501))),"D08 length");
  Check(Denied(()=>Add("密碼為測試"))&&Denied(()=>Add("token: fake"))&&Today().Count==1,"D09 sensitive");
  Check(Denied(()=>DiaryStore.AddNote(new Message{Role="user",Source="discord",Text="private"},now)),"D10 Discord");
  Check(Denied(()=>DiaryStore.AddNote(new Message{Role="assistant",Source="codex",Text="external"},now))&&
   Denied(()=>DiaryStore.AddNote(new Message{Role="assistant",Text="model"},now)),"D11 external/model");
  SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
  Check(Denied(()=>Add("blocked"))&&Denied(()=>DiaryStore.ClearDay(now.Date))&&Denied(()=>DiaryStore.SetEnabled(false))&&Today().Count==1,"D12 read-only");
  SafetyPolicy.Save(new SafetySettings());
  SafetyPolicy.StopAll();
  Check(Denied(()=>Add("blocked"))&&Denied(()=>DiaryStore.ClearDay(now.Date))&&Today().Count==1,"D13 emergency stop");
  SafetyPolicy.Resume();
  Parallel.For(0,24,i=>Add("parallel-"+(i%12)));
  Check(Today().Select(x=>x.Id).Distinct().Count()==13&&Today().Count==13,"D14 parallel");
  var broken=Path.Combine(root,"2026-12-16.dpapi");
  var truncated=File.ReadAllText(broken).Substring(0,50);
  File.WriteAllText(broken,truncated);
  Check(Denied(()=>DiaryStore.On(now.Date.AddDays(1)))&&Denied(()=>DiaryStore.AddNote(Note("x"),now.AddDays(1)))&&
   Denied(()=>DiaryStore.ClearDay(now.Date.AddDays(1)))&&File.ReadAllText(broken)==truncated,"D15 preserve damaged file");
  using(var process=Process.Start(new ProcessStartInfo(typeof(DiaryTests).Assembly.Location,"--read"){
   UseShellExecute=false,CreateNoWindow=true})){
   Check(process.WaitForExit(15000)&&process.ExitCode==0,"D16 child process reload and dedup");
  }
  var files=new[]{"Chats/fixture.json","memory.json","auto-memory.json"}.Select(x=>Path.Combine(Storage.Root,x)).ToArray();
  foreach(string file in files)SecureFiles.Save(file,"untouched");
  var encrypted=File.ReadAllText(Path.Combine(root,"2026-12-15.dpapi"));
  DiaryStore.ClearDay(now.Date);
  Check(Today().Count==0&&files.All(f=>SecureFiles.Load<string>(f)=="untouched")&&File.ReadAllText(broken)==truncated,"D17 scoped clear");
  var blob=Convert.FromBase64String(SecureFiles.Json().Deserialize<string>(encrypted));
  var clear=System.Security.Cryptography.ProtectedData.Unprotect(blob,System.Text.Encoding.UTF8.GetBytes("Sunday.Diary.v1|2026-12-15"),
   System.Security.Cryptography.DataProtectionScope.CurrentUser);
  Check(System.Text.Encoding.UTF8.GetString(clear).Contains("DiaryFixture")&&!encrypted.Contains("DiaryFixture")&&!encrypted.Contains("parallel-")&&
   Denied(()=>System.Security.Cryptography.ProtectedData.Unprotect(blob,
    null,System.Security.Cryptography.DataProtectionScope.CurrentUser)),"D18 ciphertext and entropy");
 }
 static void TaskTests(){
  var t=Fixture();
  string path=AutonomousTasks.RecordPath(t.Id),preview=DiaryStore.Summary(t);
  t.Steps[0].Verified=false;SecureFiles.Save(path,t);
  Check(Denied(()=>DiaryStore.AddTask(t.Id,preview,now)),"unverified task");
  t.Steps[0].Verified=true;t.Status="未完成";SecureFiles.Save(path,t);
  Check(Denied(()=>DiaryStore.AddTask(t.Id,preview,now)),"incomplete task");
  t.Status="完成";SecureFiles.Save(path,t);
  Check(Denied(()=>DiaryStore.AddTask(t.Id,"different",now)),"changed preview");
  Check(DiaryStore.AddTask(t.Id,preview,now)&&!DiaryStore.AddTask(t.Id,preview,now.AddDays(1))&&
   Today().Single().Text==preview&&!preview.Contains("excluded-result"),"verified task only once across days");
  DiaryStore.SetEnabled(false);
  Check(Denied(()=>Add("off"))&&Today().Count==1,"disabled retains data");
  File.WriteAllText(Path.Combine(root,"enabled.dpapi"),"bad");
  Check(Denied(()=>DiaryStore.SetEnabled(true))&&Denied(()=>Add("x"))&&File.ReadAllText(Path.Combine(root,"enabled.dpapi"))=="bad","damaged setting");
 }
 static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
 static IEnumerable<T> FindControls<T>(DependencyObject parent) where T:DependencyObject{
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var child=VisualTreeHelper.GetChild(parent,i);
   if(child is T)yield return (T)child;
   foreach(var item in FindControls<T>(child))yield return item;
  }
 }
 static void PanelTest(){
  using(var service=new AutoMemoryService(new Settings(),null,false)){
   var window=new Window{Width=600,Height=740,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
   var memory=new MemoryPanel(window,service);
   window.Content=memory;
   var tabs=memory.Children.OfType<TabControl>().Single();
   var tab=tabs.Items.OfType<TabItem>().Single(x=>(string)x.Header=="本機日記");
   tabs.SelectedItem=tab;
   var panel=(DiaryPanel)tab.Content;
   window.Show();
   try{
    window.UpdateLayout();
    Check(panel.IsLoaded&&panel.ActualWidth>0&&panel.ActualHeight>0,"WPF memory tab layout");
    var check=FindControls<CheckBox>(panel).Single();
    var input=FindControls<ComboBox>(panel).Single();
    Func<string,TextBox> field=name=>FindControls<TextBox>(panel).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)==name);
    Func<string,Button> command=name=>FindControls<Button>(panel).Single(x=>name==x.Content as string);
    Check(!input.IsEnabled&&check.IsChecked==false,"WPF default");
    check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var box=field("今天的私人日記");
    box.Text="WPF-fixture";
    Click(command("儲存文字"));
    Click(command("查詢"));
    Check(box.Text==""&&field("當日日記").Text.Contains("WPF-fixture"),"WPF save and query");
    Fixture();Click(command("載入已完成任務"));
    Check(input.Items.Count==1,"WPF task picker");
   }finally{window.Close();}
  }
 }
 static void Use(string name){
  SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name);
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");
 }
 [STAThread] static int Main(string[] args){
  try{
   Use("fixture");
   if(args.Contains("--read"))return DiaryStore.Enabled&&Today().Count==13&&!Add(marker)?0:1;
   if(args.Contains("--preview")){
    Use("preview");
    if(!Directory.Exists(AutonomousTasks.Root))Fixture();
    var window=new Window{Title="Sunday · 隔離日記測試（合成資料）",Width=570,Height=690,Background=Brushes.MidnightBlue};
    window.Content=new ScrollViewer{Content=new DiaryPanel(window)};
    window.ShowDialog();return 0;
   }
   Tests();Use("task-fixture");Directory.CreateDirectory(Storage.Root);DiaryStore.SetEnabled(true);TaskTests();
   Use("panel-fixture");PanelTest();
   return 0;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
