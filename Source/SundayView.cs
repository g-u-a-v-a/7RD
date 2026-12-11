using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WhaleDesk {
 // A native vector companion: the narrow pearl-and-gold spirit in the supplied first reference.
 public class SundayView:FrameworkElement {
  public double Phase;public bool Busy;public int Happy;
  static readonly Dictionary<string,Geometry> shapes=new Dictionary<string,Geometry>();
  static readonly Brush Gold=Linear("#FFF5D6","#D8AC67","#FFF4D6",25);
  static readonly Brush Feather=Linear("#FFFEF8","#EBE8F8","#AEADCF",35);
  static readonly Brush Tail=Linear("#FFFDF1","#EEEDF9","#B5B4DB",5);
  static readonly Brush Core=Radial("#FFFFFFFF","#D4D2EF","#8088BE");
  static readonly Brush Glow=Radial("#60FFF1CC","#18E3CCB2","#00D0B58A");
  static readonly Brush GoldLight=Brush("#FCE8B4"),White=Brush("#FFFDF5"),FineGold=Brush("#A6D4B77C"),Vein=Brush("#B3FFFFFF");
  static Brush Brush(string color){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(color);b.Freeze();return b;}
  static Brush Linear(string first,string middle,string last,double angle){var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(Math.Sin(angle*Math.PI/180),1)};b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(first),0));b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(middle),.5));b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(last),1));b.Freeze();return b;}
  static Brush Radial(string center,string middle,string edge){var b=new RadialGradientBrush{GradientOrigin=new Point(.37,.28),Center=new Point(.5,.5),RadiusX=.5,RadiusY=.5};b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(center),0));b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(middle),.45));b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(edge),1));b.Freeze();return b;}
  static Geometry Shape(string path){Geometry g;if(!shapes.TryGetValue(path,out g)){g=Geometry.Parse(path);g.Freeze();shapes.Add(path,g);}return g;}
  static void Fill(DrawingContext d,string path,Brush fill){d.DrawGeometry(fill,null,Shape(path));}
  static void Line(DrawingContext d,string path,Brush color,double width){d.DrawGeometry(null,new Pen(color,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},Shape(path));}
  static void Star(DrawingContext d,double x,double y,double size,double opacity){d.PushOpacity(opacity);d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(size,size));Fill(d,"M0,-1 C.12,-.16 .2,-.12 .68,0 C.2,.12 .12,.16 0,1 C-.12,.16 -.2,.12 -.68,0 C-.2,-.12 -.12,-.16 0,-1 Z",Gold);d.Pop();d.Pop();d.Pop();}
  protected override void OnRender(DrawingContext d){d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));d.PushTransform(new ScaleTransform(ActualWidth/200,ActualHeight/280));Paint(d,Phase,Busy,Happy);d.Pop();}
  public static void Paint(DrawingContext d,double phase,bool busy,int happy){
   double bob=Math.Sin(phase*.7)*3,flutter=Math.Sin(phase*.85)*(happy>0?7:3);
   d.PushTransform(new TranslateTransform(0,bob));
   // Fine, tilted halo behind the open diamond crest.
   d.PushTransform(new RotateTransform(-28,102,49));d.DrawEllipse(null,new Pen(FineGold,.85),new Point(102,49),29,11);d.Pop();
   Line(d,"M75,54 C70,36 86,22 103,22",FineGold,.65);
   // One long central plume with a narrow sweeping point, as in the first reference.
   d.PushTransform(new RotateTransform(Math.Sin(phase*.65)*1.5,100,101));
   var plume=Shape("M99,100 C109,119 109,139 102,159 C101,186 106,231 125,258 C103,243 90,214 84,187 C77,155 78,126 99,100 Z");
   d.DrawGeometry(Tail,new Pen(FineGold,.7),plume);d.PushClip(plume);
   Fill(d,"M99,103 C95,132 99,155 96,176 C98,206 109,238 125,258 C104,237 90,207 87,180 C84,147 90,122 99,103 Z",Feather);
   Line(d,"M97,112 C86,158 88,215 118,249",Vein,1.25);
   Line(d,"M91,144 C84,140 82,134 84,127 M92,159 C84,154 81,146 81,141 M94,178 C85,168 82,158 82,152 M97,198 C88,189 85,180 84,173 M101,216 C92,208 90,200 88,192",Vein,.7);
   Line(d,"M99,112 C98,132 95,148 95,167",FineGold,.65);
   d.Pop();d.Pop();
   // Separate wing pivots keep the silhouette readable while drifting.
   d.PushTransform(new RotateTransform(-flutter,98,96));
   d.DrawGeometry(Feather,new Pen(FineGold,.8),Shape("M98,92 C79,92 61,102 46,118 C36,130 33,145 29,157 C45,153 60,143 68,131 C78,116 88,105 98,92 Z"));
   Fill(d,"M94,96 C70,106 50,126 34,151 C43,133 46,120 60,109 C72,101 83,97 94,96 Z",White);
   Line(d,"M93,97 C70,113 55,132 33,153",FineGold,.7);
   Line(d,"M68,116 Q65,107 71,102 M60,125 Q56,117 62,108 M51,134 Q48,125 53,117 M42,143 Q39,135 44,128 M70,116 Q76,117 82,107 M60,125 Q67,125 73,115 M51,134 Q58,134 64,126 M42,143 Q49,143 54,136",Vein,.85);
   d.Pop();
   d.PushTransform(new RotateTransform(flutter,103,96));
   d.DrawGeometry(Feather,new Pen(FineGold,.8),Shape("M102,92 C124,96 147,105 161,121 C172,132 175,141 178,148 C158,149 141,139 130,123 C119,109 108,102 102,92 Z"));
   Fill(d,"M107,97 C129,105 152,122 174,143 C160,121 146,111 126,104 Z",White);
   Line(d,"M108,99 C134,114 153,134 175,145",FineGold,.7);
   Line(d,"M126,110 Q127,103 118,99 M137,118 Q139,112 130,105 M148,127 Q150,120 142,111 M159,137 Q162,130 154,120 M126,110 Q124,116 134,127 M137,118 Q135,125 146,138 M148,127 Q147,134 157,143 M159,137 Q160,143 170,146",Vein,.85);
   d.Pop();
   // Gold joint and fine ribbon stem.
   Fill(d,"M94,76 L103,80 L108,96 L100,111 L92,97 Z",Gold);
   Fill(d,"M98,82 L103,84 L104,95 L99,102 L96,95 Z",White);
   Line(d,"M96,100 C95,113 93,124 96,134",GoldLight,1.1);
   // Pointed open crest, without a face: pearl core framed by a slim gold diamond.
   Fill(d,"M103,23 C103,33 114,36 121,49 C118,61 108,70 101,82 C96,69 84,62 81,50 C84,38 97,34 103,23 Z M103,29 C99,37 89,41 85,50 C88,60 98,70 101,77 C106,67 115,58 118,49 C115,40 105,36 103,29 Z",Gold);
   d.DrawEllipse(Core,new Pen(Brush("#DDF9EDCE"),.8),new Point(101,50),8,10);
   d.DrawEllipse(White,null,new Point(98,46),2,2.6);
   Star(d,103,24,7,.85);Star(d,119,50,4,.7);
   if(busy){for(int i=0;i<3;i++){double t=phase*.8+i*2.094;Star(d,101+35*Math.Cos(t),58+21*Math.Sin(t),i==0?5:3,.55+.35*(.5+.5*Math.Sin(t)));}}
   else {Star(d,58,87,2.5,.30+.22*(.5+.5*Math.Sin(phase)));Star(d,144,176,2,.23+.18*(.5+.5*Math.Sin(phase+1)));}
   if(happy>0){double pulse=Math.Min(1,happy/12.0);Star(d,53,64,5,pulse*.9);Star(d,151,82,7,pulse);Star(d,134,208,4,pulse*.7);}
   d.Pop();
  }
  static BitmapSource Render(int width,int height,bool compact,bool busy,int happy){var v=new DrawingVisual();using(var d=v.RenderOpen()){
    if(compact){d.PushClip(new RectangleGeometry(new Rect(0,0,width,height)));d.PushTransform(new ScaleTransform(width/200.0,height/200.0));d.PushTransform(new TranslateTransform(0,-14));Paint(d,0,false,0);d.Pop();d.Pop();d.Pop();}
    else {d.PushTransform(new ScaleTransform(width/200.0,height/280.0));Paint(d,0,busy,happy);d.Pop();}
   }var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);target.Render(v);target.Freeze();return target;
  }
  static byte[] Png(BitmapSource bitmap){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var s=new MemoryStream()){encoder.Save(s);return s.ToArray();}}
  public static void ExportAssets(string root){string dir=Path.Combine(root,"Assets");Directory.CreateDirectory(dir);
   File.WriteAllBytes(Path.Combine(dir,"Sunday-preview.png"),Png(Render(400,560,false,false,0)));
   File.WriteAllBytes(Path.Combine(dir,"Sunday-thinking.png"),Png(Render(400,560,false,true,0)));
   File.WriteAllBytes(Path.Combine(dir,"Sunday-greeting.png"),Png(Render(400,560,false,false,24)));
   int[] sizes={16,24,32,48,64,128,256};var images=new List<byte[]>();foreach(int size in sizes)images.Add(Png(Render(size,size,true,false,0)));
   using(var stream=File.Create(Path.Combine(root,"WhaleDesk.ico")))using(var writer=new BinaryWriter(stream)){writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);int offset=6+16*sizes.Length;
    for(int i=0;i<sizes.Length;i++){writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)0);writer.Write((byte)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(images[i].Length);writer.Write(offset);offset+=images[i].Length;}
    foreach(var bytes in images)writer.Write(bytes);
   }
  }
 }
}
