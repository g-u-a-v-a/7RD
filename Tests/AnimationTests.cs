using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WhaleDesk;

class AnimationTests {
 static List<string> log=new List<string>();
 static void Check(bool condition,string description){if(!condition)throw new Exception(description);log.Add("PASS: "+description);}
 [STAThread] static int Main(string[] args){try{
  var watch=Stopwatch.StartNew();var assets=SpriteAssets.Load(args[0],144);watch.Stop();
  Check(assets.Frames.Count==7&&assets.Frames.Values.Sum(a=>a.Length)==396,"All 7 states / 396 real PNG frames decode");
  Check(assets.Frames.Values.SelectMany(a=>a).All(f=>f.IsFrozen),"Every frame is frozen for background decoding / UI rendering");
  Check(assets.Frames.Values.SelectMany(a=>a).All(f=>f.PixelWidth==assets.Crop.Width&&f.PixelHeight==assets.Crop.Height),"One common crop keeps all states anchored at identical dimensions");
  Check(assets.PixelBytes<50L*1024*1024,"Decoded pixel storage below 50 MiB (not full-size 512x768 frames)");
  foreach(var mode in SpriteAssets.Modes){var spec=assets.Manifest.states[mode];var t=new SpriteTimeline(assets.Manifest);if(spec.loop)t.Loop(mode,10);else t.Once(mode,10);
   for(int i=0;i<spec.frames;i++)if(t.Frame(10+(i+.5)/24)!=i||t.Current!=mode)throw new Exception("Frame timing "+mode+" "+i);
   Check(true,mode+": all frame positions at 24 FPS");
   int next=t.Frame(10+spec.duration+.001);Check(next==0&&t.Current==(spec.loop?mode:"idle"),mode+": correct loop / one-shot completion");
   byte[] first=new byte[assets.Crop.Width*assets.Crop.Height*4],last=new byte[first.Length];assets.Frames[mode][0].CopyPixels(first,assets.Crop.Width*4,0);bool changed=false;
   foreach(var frame in assets.Frames[mode].Skip(1)){frame.CopyPixels(last,assets.Crop.Width*4,0);if(!first.SequenceEqual(last)){changed=true;break;}}
   Check(changed,mode+": frame content actually animates");
  }
  foreach(string resume in new[]{"idle","thinking","work","rest"}){var t=new SpriteTimeline(assets.Manifest);t.Loop(resume,20);t.Once("touch",21);t.Frame(21.8);Check(t.Current==resume,"Touch returns to "+resume);}
  var flow=new SpriteTimeline(assets.Manifest);flow.Loop("thinking",0);flow.Once("touch",1);flow.Loop("work",1.1);flow.Frame(2);Check(flow.Current=="work","New work interrupts transient touch");flow.Loop("idle",3);flow.Once("done",3);flow.Frame(4.1);Check(flow.Current=="idle","Successful task returns to idle");flow.Loop("thinking",5);flow.Loop("idle",6);flow.Once("error",6);flow.Frame(6.8);Check(flow.Current=="idle","Failed task returns to idle");flow.Loop("thinking",7);flow.Loop("idle",8);Check(flow.Current=="idle","Cancelled task can return to idle without success animation");
  bool rejected=false;try{flow.Loop("done",10);}catch(ArgumentException){rejected=true;}Check(rejected,"Invalid loop use rejected");
  double height=1.5*48,width=height*assets.Crop.Width/assets.Crop.Height;Check(height==72&&width>20&&width<200,"48-unit desktop icon maps to 72-unit visible sprite envelope");
  var visual=new DrawingVisual();using(var d=visual.RenderOpen()){d.DrawRectangle(new SolidColorBrush(Color.FromRgb(25,28,45)),null,new Rect(0,0,840,230));int i=0;foreach(string mode in SpriteAssets.Modes){d.DrawImage(assets.Frames[mode][0],new Rect(i*120+(120-width*2)/2,18,width*2,height*2));d.DrawText(new FormattedText(assets.Manifest.states[mode].label,CultureInfo.GetCultureInfo("zh-TW"),FlowDirection.LeftToRight,new Typeface("Microsoft JhengHei"),16,Brushes.White),new Point(i*120+42,181));i++;}}
  var render=new RenderTargetBitmap(840,230,96,96,PixelFormats.Pbgra32);render.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(render));using(var stream=File.Create(args[2]))encoder.Save(stream);
  log.Add("DETAIL: union crop="+assets.Crop+", decoded bytes="+assets.PixelBytes+", load seconds="+watch.Elapsed.TotalSeconds.ToString("0.00")+", visible envelope="+width.ToString("0.0")+"x72 logical pixels");
  File.WriteAllLines(args[1],log);Console.WriteLine(String.Join(Environment.NewLine,log));return 0;
 }catch(Exception e){log.Add("FAIL: "+e);File.WriteAllLines(args[1],log);Console.WriteLine(e);return 1;}}
}
