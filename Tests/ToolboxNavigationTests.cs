using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WhaleDesk;

internal static class ToolboxNavigationTests {
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS "+name);
 }
 [STAThread] public static void Main(){
  var root=new DockPanel{Background=new SolidColorBrush(Color.FromRgb(22,25,43))};
  var pages=new TabControl{Background=Brushes.Transparent};
  var content=new CheckBox{Content="合成開關",Foreground=Brushes.White};
  foreach(string label in "開啟程式 搜尋檔案 新檔案 索引 記憶 程式別名 檔案位置 經驗 系統監控 權限 程式工作區 備份復原 知識庫 Codex協作 任務與技能 網路研究 Bilibili影片 檔案整理 無人值守 Discord".Split(' '))
   pages.Items.Add(new TabItem{Header=label,Content=new TextBlock{Text=label}});
  ((TabItem)pages.Items[19]).Content=content;
  pages.SelectedIndex=0;
  var bar=(StackPanel)Toolbox.Navigation(pages);
  var jump=(ComboBox)bar.Children[1];
  DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
  var text=new Toolbox.StatusText{Text=new string('測',1200),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Wheat};
  var status=Toolbox.StatusArea(text);root.Children.Add(status);root.Children.Add(pages);
  Action layout=()=>{root.Measure(new Size(660,500));root.Arrange(new Rect(0,0,660,500));root.UpdateLayout();};
  layout();
  Check(jump.Items.Count==20&&jump.SelectedIndex==0,"all tabs in order");
  pages.SelectedIndex=1;Check((string)jump.SelectedItem=="搜尋檔案","programmatic file jump");
  jump.SelectedIndex=19;layout();
  Check(pages.SelectedContent==content&&content.IsChecked==false,"last tab preserves control");
  Check(status.ScrollableHeight>0&&status.ActualHeight<=92&&pages.ActualHeight>300,"long status scrolls");
  status.ScrollToEnd();layout();Check(status.VerticalOffset>0,"scroll to end");
  text.Text=new string('新',1200);layout();
  Check(status.VerticalOffset==0&&bar.DesiredSize.Width<340,"compact navigation and reset");
  text.Text="合成預覽";layout();
  var bitmap=new RenderTargetBitmap(660,500,96,96,PixelFormats.Pbgra32);bitmap.Render(root);
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"navigation.png")))encoder.Save(file);
 }
}
