using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;

namespace WhaleDesk {
 public class FilePreview:IValueConverter {
  readonly LocalTools tools;public FilePreview(LocalTools t){tools=t;}
  public object Convert(object value,Type type,object parameter,CultureInfo culture){return Load(value as FileHit,tools,160);}
  public object ConvertBack(object value,Type type,object parameter,CultureInfo culture){throw new NotSupportedException();}
  public static BitmapSource Load(FileHit file,LocalTools tools,int width){if(file==null||file.Category!="圖片"||!tools.CanAccess(file.Path))return null;try{using(var stream=new FileStream(file.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=width;img.StreamSource=stream;img.EndInit();img.Freeze();return img;}}catch{return null;}}
  public static FrameworkElement Tile(FileHit file,LocalTools tools,Window owner){var bitmap=Load(file,tools,160);var box=new Border{Width=100,Height=80,Background=new SolidColorBrush(Color.FromRgb(45,64,79)),CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,10,0)};
   if(bitmap!=null){box.Child=new Image{Source=bitmap,Stretch=Stretch.Uniform};box.ToolTip="點一下放大圖片";box.MouseLeftButtonUp+=(s,e)=>Show(file,tools,owner);}else box.Child=new TextBlock{Text=(file.Category=="圖片"?"▧":"▤")+"\n"+file.Category,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.Wheat,FontSize=16};return box;
  }
  public static void Show(FileHit file,LocalTools tools,Window owner){var bitmap=Load(file,tools,1600);if(bitmap==null){MessageBox.Show(owner,"這個檔案目前無法產生圖片預覽，可用「開啟檔案」查看。","圖片預覽");return;}var w=new Window{Title=file.Name+" · 圖片預覽",Width=850,Height=650,Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=new SolidColorBrush(Color.FromRgb(15,24,34))};w.Content=new Image{Source=bitmap,Stretch=Stretch.Uniform,Margin=new Thickness(16)};w.Show();}
  public static DataTemplate Template(LocalTools tools){
   var row=new FrameworkElementFactory(typeof(DockPanel));row.SetValue(FrameworkElement.MarginProperty,new Thickness(4,6,4,6));
   var image=new FrameworkElementFactory(typeof(Image));image.SetValue(FrameworkElement.WidthProperty,88.0);image.SetValue(FrameworkElement.HeightProperty,68.0);image.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,12,0));image.SetValue(DockPanel.DockProperty,Dock.Left);image.SetBinding(Image.SourceProperty,new Binding("."){Converter=new FilePreview(tools)});row.AppendChild(image);
   var stack=new FrameworkElementFactory(typeof(StackPanel));var name=new FrameworkElementFactory(typeof(TextBlock));name.SetValue(TextBlock.FontWeightProperty,FontWeights.Bold);name.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);name.SetBinding(TextBlock.TextProperty,new Binding("DisplayName"));stack.AppendChild(name);
   var path=new FrameworkElementFactory(typeof(TextBlock));path.SetValue(TextBlock.FontSizeProperty,11.0);path.SetValue(TextBlock.ForegroundProperty,Brushes.DimGray);path.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);path.SetBinding(TextBlock.TextProperty,new Binding("Path"));stack.AppendChild(path);row.AppendChild(stack);return new DataTemplate{VisualTree=row};
  }
 }
}
