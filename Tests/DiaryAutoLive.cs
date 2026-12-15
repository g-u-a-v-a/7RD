using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WhaleDesk;

partial class DiaryAutomaticTests {
 // Keep only monotonic timestamps of status signals. Never print or persist raw LM logs.
 sealed class Markers:IDisposable {
  readonly List<Process> readers=new List<Process>();
  public long Trigger;
  public Markers(Stopwatch sw){
   foreach(string src in new[]{"server","runtime"}){
    var start=new ProcessStartInfo("lms.exe","log stream --source "+src+" --json"){
     CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
    var p=new Process{StartInfo=start};
    p.OutputDataReceived+=(s,e)=>{
     if(e.Data==null||Trigger==0)return;
     string line=e.Data.ToLowerInvariant();
     foreach(var tag in new[]{"slot release","stop processing","all slots are idle","client disconnected","canceled","cancelled","aborted","stop prediction","task canceled","stopping generation","finished processing","cancel task","prediction stopped","disconnected","generation stopped","generation finished"})
      if(line.Contains(tag)){Console.WriteLine("LM {0} {1} +{2}ms",src,tag,sw.ElapsedMilliseconds-Trigger);break;}
    };
    p.Start();readers.Add(p);p.BeginOutputReadLine();p.BeginErrorReadLine();
   }
  }
  public void Dispose(){
   foreach(var p in readers){try{if(!p.HasExited)p.Kill();p.WaitForExit(2000);}finally{p.Dispose();}}
  }
 }
 static void Live(){
  var w=new Window{Opacity=0,ShowInTaskbar=false,ShowActivated=false,Width=480,Height=320};
  Exception error=null;
  w.Loaded+=async(s,e)=>{
   try{await Task.Run(()=>Measure(w.Dispatcher));}
   catch(Exception ex){error=ex;}finally{w.Close();}
  };
  w.ShowDialog();
  if(error!=null)throw error;
 }
 static void Latencies(string name,List<double> values){
  if(values.Count==0)return;
  var sorted=values.OrderBy(x=>x).ToArray();
  Console.WriteLine("{0} dispatcher n={1} median={2:F2}ms p95={3:F2}ms max={4:F2}ms",name,values.Count,
   sorted[sorted.Length/2],sorted[(int)((sorted.Length-1)*0.95)],sorted.Last());
 }
 static void Measure(Dispatcher dispatcher){
  var llama=Process.GetProcessesByName("llama-server").Single();
  string prefix="pid_"+llama.Id+"_";
  var counters=new PerformanceCounterCategory("GPU Engine").GetInstanceNames().Where(x=>x.StartsWith(prefix))
   .Select(x=>new PerformanceCounter("GPU Engine","Utilization Percentage",x)).ToArray();
  if(counters.Length==0)throw new Exception("No llama-server GPU counters");
  var sw=Stopwatch.StartNew();
  try{
   using(var markers=new Markers(sw))
   using(var memory=new AutoMemoryService(new Settings(),null,false)){
    var baseline=new List<double>();var active=new List<double>();
    Func<List<double>,double> point=list=>{
     Thread.Sleep(100);
     var latency=Stopwatch.StartNew();
     dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.Input);
     list.Add(latency.Elapsed.TotalMilliseconds);
     return counters.Max(x=>(double)x.NextValue());
    };
    double idle=0;
    for(int n=0;n<20;n++)idle=Math.Max(idle,point(baseline));
    Console.WriteLine("llama GPU baseline max={0:F1}%",idle);
    if(idle>15)throw new Exception("Model busy");
    Isolate();
    var probe=new Probe();
    using(var scheduler=Service(probe)){
     long done=0;
     scheduler.Changed+=()=>{if(scheduler.Last.Next.HasValue)Interlocked.Exchange(ref done,sw.ElapsedMilliseconds);};
     DiaryStore.SetSchedule(true,true);
     double peak=0;int n=0;
     while(n++<65&&Interlocked.Read(ref done)==0){
      double gpu=point(active);peak=Math.Max(peak,gpu);
      if(n>=25&&gpu>20)break;
     }
     Console.WriteLine("before cancel GPU peak={0:F1}%",peak);
     if(peak<20||done!=0)throw new Exception("Unable to establish in-flight model request");
     long foreground=0;
     dispatcher.Invoke(new Action(()=>{
      markers.Trigger=sw.ElapsedMilliseconds;
      memory.Foreground().GetAwaiter().GetResult();
      foreground=sw.ElapsedMilliseconds-markers.Trigger;
     }),DispatcherPriority.Input);
     int low=0;long release=-1;
     for(int j=0;j<220;j++){
      double gpu=point(active);
      if(j<6)Console.WriteLine("GPU +{0}ms {1:F1}%",sw.ElapsedMilliseconds-markers.Trigger,gpu);
      if(gpu<5){if(low++==0)release=sw.ElapsedMilliseconds-markers.Trigger;}else{low=0;release=-1;}
      if(low>=8&&done!=0&&j>=19)break;
     }
     Console.WriteLine("foreground_ms={0} client_settled_ms={1} GPU_low_ms={2} sustained_samples={3}",foreground,done-markers.Trigger,release,low);
     Check(done!=0&&DiaryStore.View(Day).Status=="Missing"&&DiaryStore.Schedule().Requests==1,"live cancel, no summary");
     if(low<8)throw new Exception("GPU not idle");
    }
    markers.Trigger=0;
    Isolate();
    using(var scheduler=Service(new Probe())){
     var start=sw.ElapsedMilliseconds;
     DiaryStore.SetSchedule(true,true);
     while(sw.ElapsedMilliseconds-start<97000&&!scheduler.Last.Next.HasValue)point(active);
     var v=DiaryStore.View(Day);
     var state=DiaryStore.Schedule();
     Console.WriteLine("live elapsed={0}ms requests={1} successes={2} seconds={3} status={4}",sw.ElapsedMilliseconds-start,state.Requests,state.Successes,state.Seconds,state.Reason);
     Check(v.Status=="Generated"&&state.Successes==1&&state.Requests==1,"live automatic save");
     foreach(var item in v.Summary.Items)Console.WriteLine(item.Text);
    }
    Latencies("baseline",baseline);Latencies("active + cancel",active);
   }
  }finally{foreach(var counter in counters)counter.Dispose();llama.Dispose();}
 }
}
