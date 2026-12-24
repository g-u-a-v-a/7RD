using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WhaleDesk;

internal static class AppPicker04b {
 static Window window;
 static AppPicker picker;
 static List<AppEntry> apps;
 static int count,calls;
 static AppEntry last;
 static bool denied;
 static AppEntry Entry(string name,string path,string args=""){
  return new AppEntry{Name=name,Path=path,Arguments=args,Id=LocalTools.CatalogId(path,args)};
 }
 static List<AppEntry> Samples(){
  return new List<AppEntry>{
   Entry("Chrome",@"X:\04b-fake\Stable\chrome.exe"),
   Entry("Chrome",@"X:\04b-fake\Beta\chrome.exe"),
   Entry("Discord",@"X:\04b-fake\One\Discord.exe"),
   Entry("Discord",@"X:\04b-fake\Two\Discord.exe"),
   Entry("Editor",@"X:\04b-fake\Editor.exe","--profile=blue"),
   Entry("Editor",@"X:\04b-fake\Editor.exe","--profile=gold"),
   Entry("Editor",@"X:\04b-fake\Editor.exe","--profile=gold"),
   Entry("Long",@"X:\04b-fake\"+new string('L',120)+@"\Reader.exe","--document="+new string('a',170)+"-end"),
   Entry("Solo",@"X:\04b-fake\solo.exe")
  };
 }
 static Task<ToolOutcome> Fake(string id,string name){
  calls++;
  if(denied)return Task.FromResult(new ToolOutcome{Text="模擬唯讀，已拒絕。"});
  last=apps.FirstOrDefault(a=>a.Id==id);
  return Task.FromResult(last==null?new ToolOutcome{Text="ID 失效"}:
   new ToolOutcome{Success=true,LaunchedAppId=id,Text="模擬啟動 · "+AppPicker.Details(last)});
 }
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);count++;
 }
 static void Layout(){
  window.UpdateLayout();window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();
 }
 static void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();}
 static void Press(Button b,Key key){
  b.Focus();b.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,key){
   RoutedEvent=Keyboard.PreviewKeyDownEvent});Layout();
 }
 static bool Hit(Button b){
  b.BringIntoView();Layout();
  var target=window.InputHitTest(b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),window)) as DependencyObject;
  return b.ActualHeight>=32&&target!=null&&(b==target||b.IsAncestorOf(target));
 }
 static IEnumerable<Button> Rows(){return picker.Rows.Children.OfType<Button>().Where(b=>b.Visibility==Visibility.Visible);}
 static Button Row(object tag){return Rows().Single(b=>Equals(b.Tag,tag));}
 static string Label(Button row){return ((TextBlock)row.Content).Text;}
 static void Smoke(){
  Check(Rows().Count()==5&&Label(Row("Chrome")).Contains("2 種")&&Label(Row("Discord")).Contains("2 種"),"same names grouped");
  Check(!picker.Open.IsEnabled&&picker.Selected==null&&Hit(Row("Editor")),"minimum header, no default selection");
  Press(Row("Editor"),Key.Right);
  var header=Row("Editor");var second=Row(apps[5]);
  Check(header.IsKeyboardFocused&&header.FocusVisualStyle!=null&&
   ((Border)header.Template.FindName("Frame",header)).BorderThickness.Left==2,"expand and 2 DIP focus");
  Press(header,Key.Down);
  Check(Row(apps[4]).IsKeyboardFocused&&picker.Selected==null,"arrow focus without selection");
  Check(Hit(second)&&Label(second).Contains("重複 2 筆")&&Label(header).Contains("2 種"),"duplicate folded, second target reachable");
  Check(Label(second).Contains("Editor.exe")&&Label(second).Contains("--profile=gold"),"path and arguments");
  Click(second);
  Check(picker.Selected==apps[5]&&picker.Selection.Text.Contains("--profile=gold")&&Hit(picker.Open),"selected target before launch");
  Click(picker.Open);
  Check(calls==1&&last.Id==apps[5].Id&&last.Arguments=="--profile=gold"&&picker.Feedback.Text.Contains(last.Id),"exact second ID and arguments");
  denied=true;Click(picker.Open);
  Check(picker.Feedback.Text.Contains("拒絕")&&picker.Selected==apps[5]&&picker.Open.IsEnabled,"failure retains retry");
  denied=false;Press(second,Key.Left);
  Check(!picker.Open.IsEnabled&&picker.Selected==null&&calls==2&&Rows().Count()==5,"collapse clears target without launch");
  Click(second);Check(picker.Selected==null,"hidden child cannot select");
  Click(Row("Chrome"));picker.Query.Text="gold";Layout();
  Check(Rows().Count()==3&&Label(Row(apps[5])).Contains("符合")&&!Label(Row(apps[4])).Contains("符合"),"search identifies child");
  picker.Query.Text="Beta";Layout();
  Check(Label(Row(apps[1])).Contains("符合")&&Row(apps[0])!=null,"path search");
  picker.Query.Clear();Layout();
  Check(Row(apps[1])!=null&&Rows().Count()==7,"expansion restored");
  Click(Row(apps[8]));Check(picker.Selected==apps[8],"single row direct selection");
  Click(Row(apps[7]));
  Check(Label(Row(apps[7])).Contains("…")&&picker.Selection.Text.Contains(apps[7].Path)&&
   picker.Selection.Text.Contains(apps[7].Arguments)&&Hit(picker.Open),"long values inspectable");
  picker.Resources["Ink"]=SystemColors.WindowTextBrush;picker.Resources["Canvas"]=SystemColors.WindowBrush;Layout();
  Check(picker.Selection.Foreground==SystemColors.WindowTextBrush&&picker.Background==SystemColors.WindowBrush,"dynamic contrast");
  picker.Query.Text="missing";Check(picker.Rows.Children.OfType<TextBlock>().Single().Text.Contains("清除篩選"),"no matches");
  apps=Samples();apps[1].Name=" chrome ";apps[1].Id=apps[0].Id;
  picker.Query.Clear();Layout();
  Check(!Row(apps[0]).IsEnabled&&!Row(apps[1]).IsEnabled,"conflicting IDs separate and disabled");
  apps=Samples();apps[6].Id="other";picker.Refresh();Click(Row("Editor"));
  Check(Label(Row("Editor")).Contains("3 種"),"different IDs never folded");
  Click(Row(apps[5]));apps.RemoveAt(5);Click(picker.Open);
  Check(last==null&&picker.Feedback.Text.Contains("ID 失效")&&picker.Open.IsEnabled,"stale selected ID never falls back");
  apps.Clear();picker.Refresh();Check(picker.Rows.Children.OfType<TextBlock>().Single().Text.Contains("重新整理"),"empty catalogue");
 }
 static void Policy(){
  var settings=new Settings{LocalToolsEnabled=true,SearchFolders=new List<string>(),AutoStartModel=false};
  using(var tools=new LocalTools(settings)){
   const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
   // Non-executable targets even if a regression were to resolve only one candidate.
   var pair=new List<AppEntry>{Entry("Chrome","invalid-a","--one"),Entry("Chrome","invalid-b","--two")};
   typeof(LocalTools).GetField("apps",flags).SetValue(tools,pair);
   var token=CancellationToken.None;
   var call=QuickCommand.Parse("開啟 Chrome");
   // Bypass experience-triggered refresh, never enumerate installed applications.
   var task=(Task<ToolOutcome>)typeof(LocalTools).GetMethod("ExecuteCore",flags).Invoke(tools,new object[]{call,token});
   var result=task.GetAwaiter().GetResult();
   Check(result.Apps.SequenceEqual(pair)&&result.LaunchedAppId==null,"text still returns both candidates");
   Func<string,ToolOutcome> launch=id=>tools.LaunchSelected(id,ActionOrigin.UserInterface,"Chrome",token).GetAwaiter().GetResult();
   result=launch("stale");
   Check(!result.Success&&result.LaunchedAppId==null&&result.Text.Contains("允許清單"),"stale ID rejected");
   result=launch(pair[1].Id);
   Check(!result.Success&&result.LaunchedAppId==null&&result.Text.Contains("允許清單"),"target rejected");
   settings.LocalToolsEnabled=false;
   Check(launch(pair[1].Id).Text.Contains("停用"),"tools disabled");
   settings.LocalToolsEnabled=true;SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
   bool blocked=false;
   try{launch(pair[1].Id);}catch(UnauthorizedAccessException){blocked=true;}
   Check(blocked,"read only rejected");
  }
 }
 [STAThread] static int Main(string[] args){
  try{
   SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);
   bool preview=args.Length>0;
   string scenario=preview?args[1]:"Minimum";
   apps=Samples();if(scenario=="Empty")apps.Clear();
   denied=scenario=="Denied";
   window=new Window{Title="04b · 合成清單 · 僅模擬啟動",Width=scenario=="Minimum"?700:900,
    Height=scenario=="Minimum"?620:780,MinWidth=700,MinHeight=620};
   var root=NightPage.Create(window);
   var bar=new WrapPanel();DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
   NightPage.Button(bar,"空清單").Click+=delegate{apps.Clear();picker.Refresh();};
   NightPage.Button(bar,"還原合成清單").Click+=delegate{apps=Samples();picker.Query.Clear();picker.Refresh();};
   var block=new CheckBox{Content="模擬拒絕",IsChecked=denied,VerticalAlignment=VerticalAlignment.Center};
   block.SetResourceReference(Control.ForegroundProperty,"Ink");bar.Children.Add(block);
   block.Click+=delegate{denied=block.IsChecked==true;};
   var status=new Toolbox.StatusText{Text="合成資料 · 不會執行程式",Margin=new Thickness(0,12,0,0)};
   root.Children.Add(Toolbox.StatusArea(status));
   root.Margin=new Thickness(20);
   var builders=ToolNavigation.Groups.SelectMany(g=>g.Skip(1)).ToDictionary(n=>n,n=>(Action<Panel>)(p=>{
    if(n!="開啟程式"){NightPage.Label(p,"04b · 此頁無操作");return;}
    picker=new AppPicker(q=>apps.Where(a=>a.Name.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).ToList(),Fake,
     ()=>{picker.Refresh();return Task.FromResult(0);},
     ()=>{apps.Add(Entry("Sample",@"X:\04b-fake\Sample.exe"));picker.Refresh();return Task.FromResult(0);});
    p.Children.Add(picker);picker.Refresh();
   }));
   root.Children.Add(new ToolNavigation(builders));
   if(scenario=="Search")picker.Query.Text="gold";
   if(preview){window.ShowDialog();return 0;}
   window.Show();window.Activate();Layout();Smoke();window.Close();Policy();
   Console.WriteLine(count+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
