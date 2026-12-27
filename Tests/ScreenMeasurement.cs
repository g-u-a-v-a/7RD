using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using WhaleDesk;

internal sealed class ScreenMeasurement {
 internal SyntheticScreen Scene;
 internal Point? Normal,Pixel;
 internal string Status;
 internal double Pixels,Units;
 internal long Ms;
 static double X(double x){return 1000*x/(SyntheticScreen.Dimensions.Width-1);}
 static double Y(double y){return 1000*y/(SyntheticScreen.Dimensions.Height-1);}
 static double Distance(double x,double y){return Math.Sqrt(x*x+y*y);}
 internal ScreenMeasurement(SyntheticScreen scene,ScreenLocator.Result result,long ms){
  Scene=scene;Ms=ms;Normal=result.Point;Status=result.Failure;
  if(!Normal.HasValue)return;
  var p=Normal.Value;
  var q=ScreenLocator.Pixel(p,SyntheticScreen.Dimensions);
  Pixel=q;
  var b=scene.Box;
  Status=b.Contains(q)?"hit":"wrong-element";
  double cx=(b.Left+b.Right-1)/2.0,cy=(b.Top+b.Bottom-1)/2.0;
  Pixels=Distance(q.X-cx,q.Y-cy);
  Units=Distance(p.X-X(cx),p.Y-Y(cy));
 }
 internal static string[] Outcomes={"hit","timeout","unparseable","out-of-range","wrong-element","transport"};
 internal static string Summary(IEnumerable<ScreenMeasurement> rows){
  var all=rows.ToArray();
  var valid=all.Where(r=>r.Normal.HasValue).ToArray();
  Func<int,string> rate=n=>String.Format("{0}/{1} ({2:P2})",n,all.Length,(double)n/all.Length);
  return "框內 "+rate(all.Count(r=>r.Status=="hit"))+" ≤25 "+rate(valid.Count(r=>r.Units<=25))+
   " ≤50 "+rate(valid.Count(r=>r.Units<=50))+" 平均/中位 (n="+valid.Length+") "+
   Errors(valid.Select(r=>r.Units))+" units, "+Errors(valid.Select(r=>r.Pixels))+" px | "+
   String.Join(" ",Outcomes.Skip(1).Select(s=>s+"="+all.Count(r=>r.Status==s)));
 }
 internal static string Errors(IEnumerable<double> errors){
  var a=errors.OrderBy(v=>v).ToArray();
  int n=a.Length;
  return n==0?"N/A":String.Format("{0:F2}/{1:F2}",a.Average(),(a[(n-1)/2]+a[n/2])/2);
 }
 static string Coord(Point? p){return p.HasValue?p.Value.X+","+p.Value.Y:"—";}
 public override string ToString(){
  var b=Scene.Box;
  return String.Join(" | ",Scene.Id.ToString("00"),"800×500",Scene.Target,Scene.SizeName,Scene.Density,Scene.Position,
   String.Format("{0},{1},{2},{3}",b.Left,b.Top,b.Right-1,b.Bottom-1),
   String.Format("{0:F2},{1:F2},{2:F2},{3:F2}",X(b.Left),Y(b.Top),X(b.Right-1),Y(b.Bottom-1)),
   Coord(Normal),Coord(Pixel),Status,Normal.HasValue?String.Format("{0:F2} / {1:F2}",Units,Pixels):"—",Ms.ToString());
 }
 internal static void Live(){
  var dir=AppDomain.CurrentDomain.BaseDirectory;
  var client=new ScreenLocator();
  var rows=new List<ScreenMeasurement>();
  using(var file=new StreamWriter(Path.Combine(dir,"report.txt"),false,Encoding.UTF8)){
   file.AutoFlush=true;
   Action<string> log=s=>{Console.WriteLine(s);file.WriteLine(s);};
   log(ScreenLocator.Alias+" "+ScreenLocator.Endpoint+"/v1/chat/completions seed="+SyntheticScreen.Seed+" timeout="+ScreenLocator.TimeoutMs+" ms");
   log("框為左上、右下（含端點）。左上 0,0 右下 1000,1000，按寬高各減一換算，四捨六入五成雙。框內依像素，中心歐氏距離依各尺度。比例分母為全部，誤差只計合法點。");
   log("timeout 逾時 | unparseable 回覆格式錯誤 | out-of-range 超出 0–1000 | wrong-element 框外 | transport 連線或 HTTP 失敗");
   log("ID | 畫面 | 目標 | 大小 | 密度 | 位置 | 框 px | 框 units | 回傳 units | 點 px | 結果 | 誤差 units / px | 請求 ms");
   var total=Stopwatch.StartNew();
   foreach(var scene in SyntheticScreen.Cases(SyntheticScreen.Seed)){
    string name=Path.Combine(dir,scene.Id.ToString("00"));
    using(var image=scene.Render()){
     byte[] png=SyntheticScreen.Png(image);
     File.WriteAllBytes(name+".png",png);
     var timer=Stopwatch.StartNew();
     var result=client.Locate(png,scene.Target).GetAwaiter().GetResult();
     var row=new ScreenMeasurement(scene,result,timer.ElapsedMilliseconds);
     rows.Add(row);
     log(row.ToString());
     using(var marked=ScreenLocator.Mark(image,scene.Box,row.Normal))marked.Save(name+"-marked.png",ImageFormat.Png);
    }
   }
   total.Stop();
   log(String.Format("總耗時 {0} ms，平均請求 {1:F2} ms",total.ElapsedMilliseconds,rows.Average(r=>r.Ms)));
   log("全部 "+Summary(rows));
   foreach(var key in new Func<ScreenMeasurement,string>[]{r=>r.Scene.Kind,r=>r.Scene.SizeName,r=>r.Scene.Density,r=>r.Scene.Position})
    foreach(var group in rows.GroupBy(key))log(group.Key+" "+Summary(group));
  }
 }
}
