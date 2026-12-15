using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using WhaleDesk;

class DiaryGpuBench {
 static DiaryGpu.Engines Managed(){
  var counters=new List<PerformanceCounter>();
  try{
   foreach(string name in new PerformanceCounterCategory("GPU Engine").GetInstanceNames()){
    var counter=new PerformanceCounter("GPU Engine","Utilization Percentage",name);
    counters.Add(counter);counter.NextValue();
   }
   Thread.Sleep(1000);
   var engines=new DiaryGpu.Engines();
   foreach(var counter in counters)engines.Add(counter.InstanceName,counter.NextValue());
   if(engines.Count==0)throw new Exception("No samples");
   return engines;
  }finally{foreach(var counter in counters)counter.Dispose();}
 }
 // Diagnostic only. Simulate an eligible day and time each real sensor, even if the desktop is busy.
 static int Observe(){
  var probe=new DiaryIdleProbe(()=>new DiaryActivity());
  using(var p=Process.GetCurrentProcess()){
   GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
   long memory=p.PrivateMemorySize64;var cpu=p.TotalProcessorTime;var watch=Stopwatch.StartNew();
   for(int i=0;i<2;i++){
    if(i!=0)Thread.Sleep(300000);
    var a=probe.Activity();
    var r=probe.Resources(CancellationToken.None);
    var sw=Stopwatch.StartNew();var gpu=probe.Gpu(CancellationToken.None);sw.Stop();
    p.Refresh();
    Console.WriteLine("Probe {0} status={1} idleMin={2:F1} full={3} cpu={4:F1}% ramFree={5:F1}GiB GPU={6:F1}% GPUms={7} privateDelta={8:F2}MiB",
     i,a.Busy()??"ready",a.IdleMinutes,a.FullScreen,r.Cpu,r.AvailableGiB,gpu,sw.ElapsedMilliseconds,(p.PrivateMemorySize64-memory)/1048576.0);
   }
   p.Refresh();
   Console.WriteLine("elapsed={0:F2}s cpu={1:F1}ms normalized={2:F5}% privateDelta={3:F2}MiB logicalCPU={4}",watch.Elapsed.TotalSeconds,
    (p.TotalProcessorTime-cpu).TotalMilliseconds,100*(p.TotalProcessorTime-cpu).TotalSeconds/watch.Elapsed.TotalSeconds/Environment.ProcessorCount,
    (p.PrivateMemorySize64-memory)/1048576.0,Environment.ProcessorCount);
  }
  return 0;
 }
 static int Main(string[] args){
  Console.OutputEncoding=new System.Text.UTF8Encoding(false);
  if(args[0]=="observe")return Observe();
  bool pdh=args[0]=="pdh";
  using(var p=Process.GetCurrentProcess()){
   for(int i=0;i<4;i++){
    GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
    p.Refresh();long initial=p.PrivateMemorySize64;var cpu=p.TotalProcessorTime;
    var elapsed=Stopwatch.StartNew();
    try{
     var result=pdh?DiaryGpu.Sample(CancellationToken.None):Managed();
     elapsed.Stop();p.Refresh();
     Console.WriteLine("{0} {1} n={2} wall={3}ms cpu={4:F1}ms private={5:F2}MiB peak={6:F1}%",args[0],i,result.Count,elapsed.ElapsedMilliseconds,(p.TotalProcessorTime-cpu).TotalMilliseconds,(p.PrivateMemorySize64-initial)/1048576.0,result.Peak);
    }catch(Exception ex){Console.WriteLine(ex);return 1;}
   }
  }
  return 0;
 }
}
