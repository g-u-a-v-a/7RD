using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WhaleDesk {
 internal sealed class ScreenshotPreview {
  internal const int Edge=768, Capacity=8;
  readonly Queue<KeyValuePair<ScreenshotItem,BitmapSource>> cache=new Queue<KeyValuePair<ScreenshotItem,BitmapSource>>();
  readonly Image image=new Image{Stretch=Stretch.Uniform};
  readonly Button open=new Button{Height=240,Visibility=Visibility.Collapsed,ToolTip="開啟原圖"};
  TextBlock notice;
  Settings settings;
  ScreenshotItem selected;
  string root;
  int version;
  bool loading;
  readonly Func<string,ScreenshotItem,BitmapSource> decode;
  internal ScreenshotPreview(Func<string,ScreenshotItem,BitmapSource> decoder=null){
   decode=decoder??Decode;
  }
  internal int Decodes {get;private set;}
  internal int Cached {get{return cache.Count;}}
  internal BitmapSource Current {get{return image.Source as BitmapSource;}}

  internal void Attach(Panel parent,Settings options=null){
   settings=options;
   notice=NightPage.Label(parent,"","Ink");
   open.Content=image;
   open.Click+=Open;
   parent.Children.Add(open);
  }
  internal void Reset(){
   cache.Clear();
   Select(null,null);
  }
  internal void Select(string folder,ScreenshotItem item){
   version++;
   root=folder;
   selected=item;
   image.Source=null;
   open.Visibility=Visibility.Collapsed;
   notice.Text="";
   if(item==null)return;
   var hit=cache.FirstOrDefault(pair=>pair.Key==item).Value;
   if(hit!=null){Show(hit);return;}
   if(item.Dimensions=="尺寸讀不到"){Show(null);return;}
   notice.Text="正在載入預覽…";
   if(!loading)Load();
  }
  void Show(BitmapSource bitmap){
   image.Source=bitmap;
   open.Visibility=bitmap==null?Visibility.Collapsed:Visibility.Visible;
   notice.Text=bitmap==null?"⚠ 無法預覽，圖片可能損壞、已變更或無法讀取。":"預覽　"+selected.Name;
  }
  // One worker at a time. Intermediate selections never form a decode queue.
  async void Load(){
   loading=true;
   try{
    while(selected!=null&&Current==null&&selected.Dimensions!="尺寸讀不到"){
     int request=version;
     await Task.Delay(80);
     if(version!=request)continue;
     var item=selected;
     string folder=root;
     Decodes++;
     var bitmap=await Task.Run(()=>decode(folder,item));
     if(version!=request)continue;
     if(bitmap!=null){
      if(cache.Count==Capacity)cache.Dequeue();
      cache.Enqueue(new KeyValuePair<ScreenshotItem,BitmapSource>(item,bitmap));
     }
     Show(bitmap);
     break;
    }
   }finally{loading=false;}
  }
  static string LocalPath(string folder,ScreenshotItem item){
   ChannelScope.DesktopRead();
   ScreenshotPlan.LocalRoot(folder);
   string path=SecureFiles.Inside(folder,item.Relative);
   ScreenshotPlan.LocalRoot(Path.GetDirectoryName(path));
   var file=new FileInfo(path);
   if(FileHit.Kind(path)!="圖片"||(file.Attributes&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0||
      file.Length!=item.Bytes||file.LastWriteTime!=item.Modified)throw new IOException();
   return path;
  }
  internal static BitmapSource Decode(string folder,ScreenshotItem item){
   try{
    string path=LocalPath(folder,item);
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
     if(item.FileId!=null&&SecureFiles.FileIdentity(stream)!=item.FileId)return null;
     var size=item.Dimensions.Split('×');
     int width=int.Parse(size[0]),height=int.Parse(size[1]);
     double scale=Math.Min(1.0,(double)Edge/Math.Max(width,height));
     var bitmap=new BitmapImage();
     bitmap.BeginInit();
     bitmap.StreamSource=stream;
     bitmap.CacheOption=BitmapCacheOption.OnLoad;
     bitmap.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
     bitmap.DecodePixelWidth=Math.Max(1,(int)Math.Round(width*scale));
     bitmap.DecodePixelHeight=Math.Max(1,(int)Math.Round(height*scale));
     bitmap.EndInit();
     // Detach cached pixels from the decoder, file stream and source pixel format.
     var pixels=new FormatConvertedBitmap(bitmap,PixelFormats.Pbgra32,null,0);
     int stride=pixels.PixelWidth*4;
     var data=new byte[stride*pixels.PixelHeight];
     pixels.CopyPixels(data,stride,0);
     var result=BitmapSource.Create(pixels.PixelWidth,pixels.PixelHeight,96,96,PixelFormats.Pbgra32,null,data,stride);
     result.Freeze();
     return result;
    }
   }catch(Exception){return null;}
  }
  internal static ProcessStartInfo Original(string folder,ScreenshotItem item){
   SafetyPolicy.Demand("launch",ActionOrigin.UserInterface);
   string path=LocalPath(folder,item);
   using(var file=File.OpenRead(path)){
    if(item.FileId!=null&&SecureFiles.FileIdentity(file)!=item.FileId)throw new IOException();
   }
   return new ProcessStartInfo(path){UseShellExecute=true};
  }
  async void Open(object sender,RoutedEventArgs e){
   var item=selected;
   string folder=root;
   int request=version;
   if(item==null||Current==null)return;
   if(settings!=null&&!settings.LocalToolsEnabled){notice.Text="本機工具已關閉，無法開啟原圖。";return;}
   try{
    await Task.Run(()=>{using(Process.Start(Original(folder,item))){}});
   }catch(UnauthorizedAccessException){
    if(request==version)notice.Text="⚠ 權限不足或目前為唯讀模式，無法開啟原圖。";
   }catch(Exception){
    if(request==version)notice.Text="⚠ 無法開啟原圖，請確認檔案與預設檢視器。";
   }
  }
 }
}
