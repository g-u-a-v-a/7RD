using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

internal sealed class SyntheticScreen {
 internal const int Seed=1515;
 internal static readonly Size Dimensions=new Size(800,500);
 internal int Id,Cell,Scale;
 internal string Kind,Label,Density,Position;
 internal Rectangle Box;
 internal string Target {get{return "請定位「"+Label+"」"+Kind;}}
 internal string SizeName {get{return new[]{"小","中","大"}[Scale];}}
 static readonly string[] kinds={"按鈕","圖示","文字框"};
 static readonly string[][] labels={
  new[]{"儲存","Save","取消","返回","Reset","Help","Next","開啟","關閉","Run","Stop"},
  new[]{"+","★","×","✓","▲","▼","●","◆","■","◀","▶"},
  new[]{"搜尋","Search","帳號","姓名","Email","City","地址","作者","Name","Title","日期"}
 };
 static Rectangle Bounds(int cell,string kind,int scale){
  int h=new[]{32,46,66}[scale],w=kind=="圖示"?h:new[]{80,108,144}[scale];
  return new Rectangle(80+160*(cell%5)-w/2,50+100*(cell/5)-h/2,w,h);
 }
 internal static IEnumerable<SyntheticScreen> Cases(int seed){
  var rng=new Random(seed);
  for(int i=0;i<36;i++){
   int k=i%3,s=i/3%3,group=i/9;
   int pos=(i%9+group)%4;
   int cell=pos==0?new[]{0,4,20,24}[i/4%4]:
    pos==1?new[]{2,10,14,22}[i/4%4]:pos==2?12:new[]{6,7,8,11,13,16,17,18}[rng.Next(8)];
   yield return new SyntheticScreen{Id=i+1,Cell=cell,Kind=kinds[k],Scale=s,
    Label=labels[k][group/2],Density=group%2==0?"稀疏":"密集",
    Position=new[]{"角落","邊緣","中央","隨機格點"}[pos],Box=Bounds(cell,kinds[k],s)};
  }
 }
 // NightPage.xaml Canvas, Raised, Surface, Stroke, Ink and Accent.
 static void Draw(Graphics g,Rectangle r,string kind,string label){
  bool input=kind=="文字框",icon=kind=="圖示";
  using(var fill=new SolidBrush(ColorTranslator.FromHtml(input?"#1C2136":"#292F48")))
  using(var border=new Pen(ColorTranslator.FromHtml(input?"#8996B6":"#39405C")))
  using(var ink=new SolidBrush(ColorTranslator.FromHtml(icon?"#F3CB87":"#F5F0EA")))
  using(var font=new Font(icon?"Segoe UI Symbol":"Microsoft JhengHei UI",icon?r.Height*.62f:16,GraphicsUnit.Pixel))
  using(var format=new StringFormat{Alignment=input?StringAlignment.Near:StringAlignment.Center,LineAlignment=StringAlignment.Center}){
   g.FillRectangle(fill,r);
   g.DrawRectangle(border,r.X,r.Y,r.Width-1,r.Height-1);
   if(input)r.Inflate(-7,0);
   g.DrawString(label,font,ink,r,format);
  }
 }
 internal Bitmap Render(){
  var image=new Bitmap(Dimensions.Width,Dimensions.Height);
  using(var g=Graphics.FromImage(image)){
   g.Clear(ColorTranslator.FromHtml("#131729"));
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   var rng=new Random(Seed+Id);
   int n=0;
   foreach(int cell in Enumerable.Range(0,25).Where(c=>c!=Cell).OrderBy(c=>rng.Next()).Take(Density=="稀疏"?4:24)){
    int k=n%3;
    Draw(g,Bounds(cell,kinds[k],rng.Next(3)),kinds[k],labels[k][2+n/3]);
    n++;
   }
   Draw(g,Box,Kind,Label);
  }
  return image;
 }
 internal static byte[] Png(Bitmap image){
  using(var buffer=new MemoryStream()){
   image.Save(buffer,ImageFormat.Png);
   return buffer.ToArray();
  }
 }
}
