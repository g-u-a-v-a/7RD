using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WhaleDesk {
 public class AnimationSpec {
  public string label{get;set;} public double duration{get;set;} public bool loop{get;set;} public int frames{get;set;} public string path{get;set;}
 }
 public class AnimationManifest {
  public int width{get;set;} public int height{get;set;} public int fps{get;set;} public Dictionary<string,AnimationSpec> states{get;set;}
 }
 public class SpriteAssets {
  public static readonly string[] Modes={"idle","thinking","touch","work","done","error","rest"};
  public AnimationManifest Manifest;public Dictionary<string,BitmapSource[]> Frames=new Dictionary<string,BitmapSource[]>();
  public Int32Rect Crop;public int DecodedWidth,DecodedHeight;public long PixelBytes;
  public static string DirectoryPath{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Assets","SundayV2");}}
  public static BitmapSource Decode(string path,int width){
   // Decode only at desktop resolution, detach from the file/decoder, and freeze for UI-thread use.
   using(var stream=File.OpenRead(path)){var input=new BitmapImage();input.BeginInit();input.CacheOption=BitmapCacheOption.OnLoad;input.StreamSource=stream;input.DecodePixelWidth=width;input.EndInit();
    var converted=new FormatConvertedBitmap(input,PixelFormats.Bgra32,null,0);int stride=converted.PixelWidth*4;byte[] pixels=new byte[stride*converted.PixelHeight];converted.CopyPixels(pixels,stride,0);
    var output=BitmapSource.Create(converted.PixelWidth,converted.PixelHeight,96,96,PixelFormats.Bgra32,null,pixels,stride);output.Freeze();return output;
   }
  }
  public static Int32Rect Bounds(BitmapSource bitmap){int w=bitmap.PixelWidth,h=bitmap.PixelHeight;byte[] pixels=new byte[w*h*4];bitmap.CopyPixels(pixels,w*4,0);int left=w,top=h,right=-1,bottom=-1;
   for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(pixels[(y*w+x)*4+3]>3){left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
   if(right<left)throw new InvalidDataException("動畫影格完全透明。");return new Int32Rect(left,top,right-left+1,bottom-top+1);
  }
  public static AnimationManifest ReadManifest(string root){string file=Path.Combine(root,"manifest.json");if(new FileInfo(file).Length>16384)throw new InvalidDataException("動畫設定檔過大。");var m=new JavaScriptSerializer().Deserialize<AnimationManifest>(File.ReadAllText(file));
   if(m==null||m.width!=512||m.height!=768||m.fps<1||m.fps>60||m.states==null||m.states.Count!=Modes.Length)throw new InvalidDataException("動畫設定不符合 Sunday 素材格式。");
   foreach(string key in Modes){AnimationSpec spec;if(!m.states.TryGetValue(key,out spec)||spec==null||spec.frames<1||spec.frames>200||spec.path!="frames/"+key+"/%04d.png"||Double.IsNaN(spec.duration)||Math.Abs(spec.duration-spec.frames/(double)m.fps)>.001)throw new InvalidDataException("動畫影格、長度或路徑不正確："+key);}
   if(!m.states["idle"].loop||!m.states["thinking"].loop||!m.states["work"].loop||!m.states["rest"].loop||m.states["touch"].loop||m.states["done"].loop||m.states["error"].loop)throw new InvalidDataException("動畫循環設定不正確。");return m;
  }
  public static SpriteAssets Load(string root,int decodeWidth){if(decodeWidth<64||decodeWidth>256)throw new ArgumentOutOfRangeException("decodeWidth");var assets=new SpriteAssets{Manifest=ReadManifest(root)};int left=Int32.MaxValue,top=Int32.MaxValue,right=0,bottom=0;
   foreach(string key in Modes){var spec=assets.Manifest.states[key];var frames=new BitmapSource[spec.frames];for(int i=0;i<frames.Length;i++){
     string path=Path.Combine(root,"frames",key,i.ToString("D4")+".png");if(new FileInfo(path).Length>4*1024*1024)throw new InvalidDataException("動畫影格過大。");var frame=Decode(path,decodeWidth);
     if(frame.PixelWidth!=decodeWidth||frame.PixelHeight!=decodeWidth*3/2)throw new InvalidDataException("動畫影格尺寸不一致。");frames[i]=frame;assets.DecodedWidth=frame.PixelWidth;assets.DecodedHeight=frame.PixelHeight;assets.PixelBytes+=frame.PixelWidth*frame.PixelHeight*4L;
     var bounds=Bounds(frame);left=Math.Min(left,bounds.X);top=Math.Min(top,bounds.Y);right=Math.Max(right,bounds.X+bounds.Width);bottom=Math.Max(bottom,bounds.Y+bounds.Height);
    }assets.Frames[key]=frames;}
   // Use one union crop for ALL states: no changing position or size when the animation changes.
   assets.Crop=new Int32Rect(left,top,right-left,bottom-top);
   foreach(string key in Modes){var frames=assets.Frames[key];for(int i=0;i<frames.Length;i++){var cropped=new CroppedBitmap(frames[i],assets.Crop);cropped.Freeze();frames[i]=cropped;}}
   return assets;
  }
 }
 public class SpriteTimeline {
  readonly AnimationManifest manifest;public string Current{get;private set;} public string Resume{get;private set;} double started;bool begun;
  public SpriteTimeline(AnimationManifest data){manifest=data;Current=Resume="idle";}
  public void Loop(string state,double seconds){if(!manifest.states.ContainsKey(state)||!manifest.states[state].loop)throw new ArgumentException("Invalid loop state");Resume=state;if(!begun||Current!=state){Current=state;started=seconds;begun=true;}}
  public void Once(string state,double seconds){if(!manifest.states.ContainsKey(state)||manifest.states[state].loop)throw new ArgumentException("Invalid one-shot state");Current=state;started=seconds;begun=true;}
  public int Frame(double seconds){var spec=manifest.states[Current];double elapsed=Math.Max(0,seconds-started);if(!spec.loop&&elapsed>=spec.duration){Current=Resume;started=seconds;elapsed=0;spec=manifest.states[Current];}int frame=(int)(elapsed*manifest.fps);return spec.loop?frame%spec.frames:Math.Min(frame,spec.frames-1);}
 }
 public class AnimatedSpirit:FrameworkElement,IDisposable {
  readonly Stopwatch time=Stopwatch.StartNew();readonly DispatcherTimer timer;SpriteTimeline timeline;SpriteAssets assets;BitmapSource poster;string wantedLoop="idle";bool disposed;Task<SpriteAssets> loading;int shown=-1;string shownMode="";
  public event Action AssetsReady;public string Error{get;private set;}
  public double Aspect {get{return assets!=null?(double)assets.Crop.Width/assets.Crop.Height:poster!=null?(double)poster.PixelWidth/poster.PixelHeight:2.0/3;}}
  public string State{get{return timeline==null?wantedLoop:timeline.Current;}}
  public AnimatedSpirit(){Error="";RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
   try{var raw=SpriteAssets.Decode(Path.Combine(SpriteAssets.DirectoryPath,"Sunday.png"),144);var cropped=new CroppedBitmap(raw,SpriteAssets.Bounds(raw));cropped.Freeze();poster=cropped;}catch(Exception e){Error=e.Message;}
   timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1.0/24)};timer.Tick+=(s,e)=>Tick();Loaded+=(s,e)=>StartLoading();IsVisibleChanged+=(s,e)=>{if(disposed)return;if(IsVisible)timer.Start();else timer.Stop();};
  }
  async void StartLoading(){if(loading!=null||disposed)return;loading=Task.Run(()=>SpriteAssets.Load(SpriteAssets.DirectoryPath,144));
   try{var loaded=await loading;if(disposed)return;assets=loaded;timeline=new SpriteTimeline(assets.Manifest);timeline.Loop(wantedLoop,time.Elapsed.TotalSeconds);timer.Interval=TimeSpan.FromSeconds(1.0/assets.Manifest.fps);shown=-1;if(AssetsReady!=null)AssetsReady();InvalidateVisual();}
   catch(Exception e){Error="動畫載入失敗，暫時顯示靜態角色："+e.Message;ToolTip=Error;}
   if(!disposed&&IsVisible)timer.Start();
  }
  public void Loop(string state){wantedLoop=state;if(timeline!=null){timeline.Loop(state,time.Elapsed.TotalSeconds);shown=-1;}InvalidateVisual();}
  public void Once(string state){if(timeline!=null){timeline.Once(state,time.Elapsed.TotalSeconds);shown=-1;InvalidateVisual();}}
  void Tick(){if(disposed||!IsVisible||timeline==null)return;int frame=timeline.Frame(time.Elapsed.TotalSeconds);if(frame!=shown||shownMode!=timeline.Current){shown=frame;shownMode=timeline.Current;InvalidateVisual();}}
  protected override void OnRender(DrawingContext d){d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));BitmapSource bitmap=poster;if(assets!=null&&timeline!=null){int frame=timeline.Frame(time.Elapsed.TotalSeconds);bitmap=assets.Frames[timeline.Current][frame];}if(bitmap==null)return;
   double scale=Math.Min(Math.Max(0,ActualWidth-8)/bitmap.PixelWidth,Math.Max(0,ActualHeight-8)/bitmap.PixelHeight);double width=bitmap.PixelWidth*scale,height=bitmap.PixelHeight*scale;d.DrawImage(bitmap,new Rect((ActualWidth-width)/2,(ActualHeight-height)/2,width,height));
  }
  public void Dispose(){disposed=true;timer.Stop();time.Stop();assets=null;poster=null;}
 }
}
