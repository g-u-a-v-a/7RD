using System;
using System.Linq;
using System.IO;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WhaleDesk;

internal static class ToolboxNavigationTests {
 static readonly string[] Expected={
  "程式與檔案|開啟程式|程式別名|搜尋檔案|新檔案|搜尋範圍|檔案位置|檔案整理|整理截圖|整理檔案",
  "記憶與互動|記憶|經驗",
  "任務與研究|任務與技能|程式工作區|Codex 協作|知識庫|網路研究|Bilibili 影片",
  "整合|Discord|無人值守","系統與安全|系統監控|權限|備份復原"
 };
 static Window window;
 static ToolNavigation nav;
 static int count;
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS "+name);count++;
 }
 static IEnumerable<T> Find<T>(DependencyObject parent) where T:DependencyObject{
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var child=VisualTreeHelper.GetChild(parent,i);
   if(child is T)yield return (T)child;
   foreach(var item in Find<T>(child))yield return item;
  }
 }
 static Button Row(string name){return Find<Button>(nav).Single(b=>(string)b.Tag==name);}
 static void Layout(){
  window.UpdateLayout();window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();
 }
 static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();}
 static bool Hit(Button button){
  button.BringIntoView();Layout();
  var point=button.TranslatePoint(new Point(button.ActualWidth/2,button.ActualHeight/2),window);
  var target=window.InputHitTest(point) as DependencyObject;
  return button.IsVisible&&button.ActualHeight>=32&&target!=null&&(target==button||button.IsAncestorOf(target));
 }
 static void Synthetic(Panel page,string name){
  if(name=="無人值守")throw new InvalidOperationException("fixture");
  NightPage.Theme(page);
  var stack=new StackPanel();
  NightPage.Label(stack,"合成內容  ·  "+name,"Accent","Section");
  NightPage.Label(stack,"輸入草稿並捲動，再切換分類返回。這裡不會執行工具或儲存資料。");
  stack.Children.Add(new TextBox{Text="未儲存草稿",Margin=new Thickness(0,10,0,10)});
  for(int i=1;i<=40;i++)NightPage.Label(stack,"合成項目 "+i,"Muted","Section");
  page.Children.Add(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Tag="sample"});
 }
 static void Capture(string file){
  var image=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
  image.Render(window);
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
  using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,file)))encoder.Save(stream);
 }
 static void Jump(string page){
  if(nav.Toggle.IsVisible&&Row(nav.Current).IsVisible)Click(nav.Toggle);
  nav.Select(page);
 }
 static void Size(bool small){window.Width=small?430:900;window.Height=small?550:780;}
 [STAThread] public static int Main(string[] args){
  bool preview=args.Contains("--preview");
  string scenario=args.LastOrDefault();
  window=new Window{Title="04a · 合成工具導覽",MinWidth=430,MinHeight=550,FontSize=14,
   Background=new SolidColorBrush(Color.FromRgb(22,25,43)),Foreground=Brushes.White};
  Size(scenario=="Minimum");
  var root=new DockPanel{Margin=new Thickness(20)};window.Content=root;
  var header=new WrapPanel();NightPage.Theme(header);DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  NightPage.Button(header,"寬版").Click+=delegate{Size(false);};
  NightPage.Button(header,"最小尺寸").Click+=delegate{Size(true);};
  var files=NightPage.Button(header,"檔案結果");
  var error=NightPage.Button(header,"頁面不可用");
  var text=new Toolbox.StatusText{Text="合成預覽 · Tab 或上下鍵移動，Enter 選取，Esc 收合。",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Wheat};
  var status=Toolbox.StatusArea(text);root.Children.Add(status);
  var names=Expected.SelectMany(s=>s.Split('|').Skip(1)).ToArray();
  nav=new ToolNavigation(names.ToDictionary(n=>n,n=>new Action<Panel>(p=>Synthetic(p,n))));
  root.Children.Add(nav);
  files.Click+=delegate{Jump("搜尋檔案");};
  error.Click+=delegate{Jump("無人值守");};
  if(scenario=="Unavailable")nav.Select("無人值守");
  if(scenario=="Files")nav.Select("搜尋檔案");
  if(preview){window.ShowDialog();return 0;}
  window.Show();window.Activate();Layout();
  try{
   Check(Expected.SequenceEqual(ToolNavigation.Groups.Select(g=>String.Join("|",g))),"five groups match audit");
   Check(Find<Button>(nav).Where(b=>b.Tag!=null).Select(b=>(string)b.Tag).OrderBy(n=>n)
    .SequenceEqual(Expected.SelectMany(s=>s.Split('|')).OrderBy(n=>n))&&!Find<TabControl>(nav).Any()&&!Find<ComboBox>(nav).Any(),"single navigation");
   Check(nav.Current=="開啟程式"&&!nav.Toggle.IsVisible,"wide default");
   Capture("navigation.png");
   Click(Row("整理檔案"));Check(nav.Current=="整理檔案"&&Hit(Row("整理檔案")),"document plan entry");
   Click(files);Check(nav.Current=="搜尋檔案","file result jump");
   var draft=Find<TextBox>(nav).Single();draft.Text="草稿保留";
   var scroll=Find<ScrollViewer>(nav).Single(v=>(string)v.Tag=="sample");scroll.ScrollToVerticalOffset(115);Layout();
   Click(Row("記憶與互動"));Click(Row("程式與檔案"));
   Check(nav.Current=="搜尋檔案"&&Find<TextBox>(nav).Single()==draft&&draft.Text=="草稿保留"&&scroll.VerticalOffset>0,"restore page draft and scroll");
   var current=Row("搜尋檔案");current.Focus();Layout();
   Check(current.IsKeyboardFocused&&current.FocusVisualStyle!=null,"keyboard focus ring");
   var frame=(Border)current.Template.FindName("Frame",current);
   Check(frame.BorderThickness==new Thickness(2),"two DIP focus");
   var disabled=Row("搜尋範圍");disabled.IsEnabled=false;Layout();
   Check(((Border)disabled.Template.FindName("Frame",disabled)).Opacity<1&&!disabled.Focus(),"disabled row");
   disabled.IsEnabled=true;
   current.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Down){RoutedEvent=Keyboard.PreviewKeyDownEvent});Layout();
   Check(Row("新檔案").IsKeyboardFocused,"down moves focus");
   var menu=(DockPanel)nav.Toggle.Parent;
   var accent=menu.Resources["Accent"];var raised=menu.Resources["Raised"];var ink=menu.Resources["Ink"];
   menu.Resources["Ink"]=SystemColors.WindowTextBrush;
   menu.Resources["Accent"]=SystemColors.WindowTextBrush;menu.Resources["Raised"]=SystemColors.WindowBrush;Layout();
   Check(current.Foreground==SystemColors.WindowTextBrush&&current.Background==SystemColors.WindowBrush&&current.Content.ToString().Contains("✓"),"dynamic contrast and check");
   menu.Resources["Accent"]=accent;menu.Resources["Raised"]=raised;menu.Resources["Ink"]=ink;
   text.Text=new string('測',1200);Layout();
   Check(status.ScrollableHeight>0&&status.ActualHeight<=92&&nav.ActualHeight>300,"long status scrolls");
   status.ScrollToEnd();Layout();Check(status.VerticalOffset>0,"scroll to end");
   text.Text=new string('新',1200);Layout();Check(status.VerticalOffset==0,"status reset");
   window.Width=700;window.Height=620;Layout();
   Check(Hit(nav.Toggle)&&nav.Toggle.Content.ToString().Contains("搜尋檔案")&&draft.IsVisible,"production minimum");
   Click(nav.Toggle);
   var selected=Row("搜尋檔案");
   Check(selected.IsKeyboardFocused&&Hit(selected),"open at current page");
   selected.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window),0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});Layout();
   Check(nav.Toggle.IsKeyboardFocused&&!selected.IsVisible&&draft.IsVisible,"escape restores selector");
   Size(true);Layout();
   Check(window.ActualWidth==430&&window.ActualHeight==550&&Hit(nav.Toggle)&&Hit(error),"430x550 header and selector");
   text.Text="合成預覽 · Tab 或上下鍵移動，Enter 選取，Esc 收合。";Layout();
   foreach(string group in Expected){
    var items=group.Split('|');
    foreach(string page in items.Skip(1)){
     Click(nav.Toggle);
     var category=Row(items[0]);
     Check(Hit(category),"category hit "+items[0]);
     Click(category);
     var row=Row(page);
     if(page=="開啟程式")Capture("minimum.png");
     Check(Hit(row),"page hit "+page);
     Click(row);
     Check(nav.Current==page&&AutomationProperties.GetItemStatus(row)=="目前頁面"&&AutomationProperties.GetItemStatus(category)=="目前分類"
      &&nav.Toggle.Content.ToString().Contains(page)&&!row.IsVisible,"selected "+page);
    }
   }
   Click(error);text.Text="其他訊息";Layout();
   Check(Find<TextBlock>(nav).Any(t=>t.IsVisible&&t.Text.Contains("無法載入")&&t.Text.Contains("重新開啟")),"persistent failure and next step");
   Click(files);Check(Find<TextBox>(nav).Single()==draft,"other pages usable after error");
   Size(false);Layout();
   Check(!nav.Toggle.IsVisible&&Hit(Row("搜尋檔案"))&&draft.IsVisible,"wide again");
   Console.WriteLine(count+" passed");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
  finally{window.Close();}
 }
}
