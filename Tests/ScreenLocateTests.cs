using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using WhaleDesk;

internal static class ScreenLocateTests {
 static int passed;
 static void Check(bool ok,string description){
  if(!ok)throw new Exception(description);
  passed++;
 }
 static void Group(string name,Action test){
  int before=passed;
  test();
  Console.WriteLine(name+" "+(passed-before)+" passed");
 }
 static void Parse(){
  Check(ScreenLocator.Parse(" {\"x\":0,\"y\":1000} ").Point==new Point(0,1000),"limits");
  Check(ScreenLocator.Parse("```json\n{\"y\":34, \"x\":12}\n```").Point==new Point(12,34),"fence");
  foreach(string s in new[]{null,"","{}","{\"x\":2}","{\"x\":2,\"x\":1}","{\"x\":\"2\",\"y\":1}",
   "{\"x\":0.2,\"y\":1}","{\"x\":01,\"y\":1}","{\"x\":1,\"y\":2} ok","{\"x\":1,\"y\":2,\"z\":3}"})
   Check(ScreenLocator.Parse(s).Failure=="unparseable","invalid "+s);
  foreach(string s in new[]{"{\"x\":-1,\"y\":0}","{\"x\":1,\"y\":1001}","{\"x\":99999999999999,\"y\":0}"})
   Check(ScreenLocator.Parse(s).Failure=="out-of-range","range");
 }
 static void Pixels(){
  foreach(int x in new[]{0,1000})foreach(int y in new[]{0,1000})
   Check(ScreenLocator.Pixel(new Point(x,y),new Size(801,501))==new Point(x*8/10,y/2),"corner");
  Check(ScreenLocator.Pixel(new Point(500,500),new Size(801,501))==new Point(400,250),"center");
 }
 static string Envelope(string text){
  return new JavaScriptSerializer().Serialize(new{choices=new[]{new{message=new{content=text}}}});
 }
 static void Fake(){
  var scene=SyntheticScreen.Cases(1515).First();
  using(var image=scene.Render()){
   byte[] png=SyntheticScreen.Png(image);
   int calls=0;
   string body=null;
   var locator=new ScreenLocator(transport:(request,ct)=>{
    calls++;body=request;
    return Task.FromResult(Envelope("{\"x\":250,\"y\":750}"));
   });
   var r=locator.Locate(png,scene.Target).GetAwaiter().GetResult();
   Check(calls==1&&body.Contains("\"model\":\"qwen3.5-4b-q4\"")&&body.Contains(scene.Target)&&
    body.Contains("data:image/png;base64,"+Convert.ToBase64String(png)),"payload");
   Check(r.Point==new Point(250,750),"reply");
   using(var copy=ScreenLocator.Mark(image,scene.Box,r.Point)){
    Check(copy.GetPixel(200,374).ToArgb()==Color.Magenta.ToArgb(),"cross");
    Check(copy.GetPixel(scene.Box.Left,scene.Box.Top).ToArgb()==Color.Lime.ToArgb(),"box");
   }
   Check(png.SequenceEqual(SyntheticScreen.Png(image)),"unchanged");
   var stalled=new TaskCompletionSource<string>();
   Func<Task<string>,string> failure=t=>new ScreenLocator(transport:(body2,ct)=>t,timeoutMs:50)
    .Locate(png,scene.Target).GetAwaiter().GetResult().Failure;
   Check(failure(stalled.Task)=="timeout","timeout");
   stalled.SetResult(Envelope("{\"x\":1,\"y\":2}"));
   foreach(string invalid in new[]{"bad","null","{}","{\"choices\":[]}","{\"choices\":[null]}","{\"choices\":123}","{\"choices\":[{\"message\":null}]}","{\"choices\":[{\"message\":{\"content\":{}}}]}"})
    Check(failure(Task.FromResult(invalid))=="unparseable","broken envelope "+invalid);
   Check(failure(Task.FromResult(Envelope("unknown")))=="unparseable","broken content");
   Check(failure(Task.FromResult(Envelope("{\"x\":0,\"y\":-2}")))=="out-of-range","negative");
   var offline=new ScreenLocator(transport:(request,ct)=>{throw new HttpRequestException();});
   Check(offline.Locate(png,scene.Target).GetAwaiter().GetResult().Failure=="transport","offline");
  }
 }
 static void Stats(){
  var scene=new SyntheticScreen{Box=new Rectangle(390,240,21,21)};
  Func<int,ScreenMeasurement> row=x=>new ScreenMeasurement(scene,new ScreenLocator.Result(null){Point=new Point(x,500)},1);
  Check(row(488).Status=="hit"&&row(513).Status=="hit"&&row(514).Status=="wrong-element","inclusive bounds");
  var rows=new[]{row(500),row(525),row(550),row(600)}.Concat(new[]{"timeout","unparseable","out-of-range","transport"}
   .Select(s=>new ScreenMeasurement(scene,new ScreenLocator.Result(s),1)));
  string summary=ScreenMeasurement.Summary(rows);
  Check(summary.Contains("框內 1/8")&&summary.Contains("≤25 2/8")&&summary.Contains("≤50 3/8"),summary);
  // Center (400,250) scales to (500.626,501.002). Rounded pixel errors are 0,19,39,79.
  Check(summary.Contains("43.58/36.89 units")&&summary.Contains("34.25/29.00 px"),summary);
  foreach(string s in new[]{"timeout=1","unparseable=1","out-of-range=1","transport=1","wrong-element=3"})
   Check(summary.Contains(s),s);
  Check(ScreenMeasurement.Errors(new double[]{1,10,4})=="5.00/4.00","odd median");
  Check(ScreenMeasurement.Errors(new double[0])=="N/A","no valid points");
 }
 static void Safety(){
  Check(ScreenLocator.Endpoint=="http://127.0.0.1:17872"&&ScreenLocator.Alias=="qwen3.5-4b-q4","constants");
  int calls=0;
  foreach(var url in new[]{"https://example.invalid","http://localhost:17872","http://127.0.0.1:17872@example.invalid",
   "http://127.0.0.1:17871","http://127.0.0.1:17872/other","https://127.0.0.1:17872",ScreenLocator.Endpoint}){
   bool rejected=false;
   try{
    new ScreenLocator(url,url==ScreenLocator.Endpoint?"other":ScreenLocator.Alias,
     (body,ct)=>{calls++;return Task.FromResult("");}).Locate(new byte[0],"").GetAwaiter().GetResult();
   }catch(ArgumentException){rejected=true;}
   Check(rejected&&calls==0,"reject "+url);
  }
  using(var h=ScreenLocator.Handler())Check(!h.UseProxy&&!h.UseCookies&&!h.AllowAutoRedirect,"handler");
  var asm=typeof(ScreenLocator).Assembly;
  string[] allowed={"mscorlib","System","System.Core","System.Drawing","System.Net.Http","System.Web.Extensions"};
  Check(asm.GetReferencedAssemblies().All(a=>allowed.Contains(a.Name)),"framework only");
  Check(!asm.GetTypes().SelectMany(t=>t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance))
   .Any(m=>(m.Attributes&MethodAttributes.PinvokeImpl)!=0),"no native imports");
 }
 static void Screens(){
  var scenes=SyntheticScreen.Cases(SyntheticScreen.Seed).ToArray();
  Check(scenes.Length==36&&scenes.Select(s=>s.Box).SequenceEqual(SyntheticScreen.Cases(1515).Select(s=>s.Box)),"repeat boxes");
  Check(scenes.All(s=>new Rectangle(Point.Empty,SyntheticScreen.Dimensions).Contains(s.Box)),"in bounds");
  Check(scenes.GroupBy(s=>new{s.Kind,s.Scale,s.Density}).Count(g=>g.Count()==2)==18,"coverage");
  Check(scenes.GroupBy(s=>s.Position).Count(g=>g.Count()==9)==4,"positions");
  using(var a=scenes[10].Render())using(var b=scenes[10].Render())
   Check(SyntheticScreen.Png(a).SequenceEqual(SyntheticScreen.Png(b)),"repeat pixels");
 }
 static int Main(string[] args){
  Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
  try{
   if(args.Length==1&&args[0]=="--live")ScreenMeasurement.Live();
   else if(args.Length==0){
    Group("Parse",Parse);Group("Pixels",Pixels);Group("FakeTransportAndMark",Fake);
    Group("Stats",Stats);Group("Safety",Safety);Group("SyntheticScreens",Screens);
    Console.WriteLine(passed+" passed");
   }else throw new ArgumentException();
   return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
