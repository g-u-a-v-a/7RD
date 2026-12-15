using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using WhaleDesk;

internal sealed class ClockObservation:IDiaryProbe {
 readonly DiaryIdleProbe real=new DiaryIdleProbe(()=>new DiaryActivity());
 public int Activities,Cpu,GpuCalls;
 public double? Idle,Peak;
 public long GpuMs;
 public DiaryActivity Activity(){
  Activities++;
  var a=real.Activity();Idle=a.IdleMinutes;return a;
 }
 public DiaryResources Resources(CancellationToken t){Cpu++;return real.Resources(t);}
 public double Gpu(CancellationToken t){
  GpuCalls++;
  var w=Stopwatch.StartNew();
  try{Peak=real.Gpu(t);return Peak.Value;}finally{GpuMs+=w.ElapsedMilliseconds;}
 }
 internal static void Seed(DateTimeOffset now){
  DiaryStore.SetEnabled(true);
  DiaryStore.AddNote(new Message{Role="user",Text="合成測試清單"},now.AddDays(-1));
  DiaryStore.EnableSimulation(true);
 }
 public static void Live(){
  foreach(bool daylight in new[]{false,true}){
   var w=Stopwatch.StartNew();
   var start=daylight?DiarySchedulePolicy.Local(DateTime.Today.AddHours(12)):DateTimeOffset.Now;
   Func<DateTimeOffset> now=()=>start+w.Elapsed;
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(SecureFiles.Home);
   var probe=new ClockObservation();
   var clock=new ProactiveClock(now);
   clock.SetEnabled(true);clock.Offer(Guid.NewGuid());
   using(var timer=new DiarySchedule(probe,null,now,clock)){
    var until=w.Elapsed+TimeSpan.FromSeconds(12);
    while(w.Elapsed<until&&clock.Last.Stage==ClockStage.Waiting&&clock.Last.Next<=now())Thread.Sleep(20);
    Console.WriteLine("{0} {1:HH:mm:ss} {2} idle={3:F2} GPU={4:F2} samples={5}/{6}/{7} gpuMs={8} totalMs={9}",
      daylight?"daylight":"local",start,clock.Last.Reason,probe.Idle,probe.Peak,probe.Activities,probe.Cpu,probe.GpuCalls,probe.GpuMs,w.ElapsedMilliseconds);
   }
  }
 }
 public static void Main(string[] args){
  var watch=Stopwatch.StartNew();
  string mode=args[0];
  if(mode!="off"&&mode!="empty"&&mode!="dual")throw new ArgumentException();
  SecureFiles.Home=Path.Combine(SecureFiles.Home,mode);
  Directory.CreateDirectory(SecureFiles.Home);
  var start=DiarySchedulePolicy.Local(DateTime.Today.AddHours(12));
  Func<DateTimeOffset> now=()=>start+watch.Elapsed;
  var probe=new ClockObservation();
  var clock=new ProactiveClock(now);
  if(mode!="off")clock.SetEnabled(true);
  if(mode=="dual")Seed(now());
  using(var signal=new AutoResetEvent(false))
  using(var proc=Process.GetCurrentProcess()){
   clock.Changed+=()=>signal.Set();
   GC.Collect();proc.Refresh();
   var baseline=proc.PrivateMemorySize64;
   long peak=baseline;
   var cpu=proc.TotalProcessorTime;
   var duration=Stopwatch.StartNew();
   if(mode=="dual")clock.Offer(Guid.NewGuid());
   var previous=clock.Last;
   int seconds=int.Parse(args[1]);
   using(var schedule=new DiarySchedule(probe,null,now,clock)){
    do{
     signal.WaitOne(Math.Max(1,(int)Math.Min(60000,(seconds-duration.Elapsed.TotalSeconds)*1000)));
     var state=clock.Last;
     if(previous!=state){
      Console.WriteLine("{0:F2}s {1} diary={2} idle={3:F2} gpu={4:F2} samples={5}/{6}/{7} gpuMs={8}",
       duration.Elapsed.TotalSeconds,state.Reason,schedule.Last.Reason,probe.Idle,probe.Peak,probe.Activities,probe.Cpu,probe.GpuCalls,probe.GpuMs);
      previous=state;
     }
     proc.Refresh();peak=Math.Max(peak,proc.PrivateMemorySize64);
    }while(duration.Elapsed.TotalSeconds<seconds);
    Console.WriteLine("{0} {1:F2}s cpu={2:F5}% privateDelta={3:F3}MiB peakDelta={4:F3}MiB reads={5}/{6}/{7} diary={8} clock={9}",
     mode,duration.Elapsed.TotalSeconds,100*(proc.TotalProcessorTime-cpu).TotalSeconds/duration.Elapsed.TotalSeconds/Environment.ProcessorCount,
     (proc.PrivateMemorySize64-baseline)/1048576d,(peak-baseline)/1048576d,probe.Activities,probe.Cpu,probe.GpuCalls,schedule.Last.Reason,clock.Last.Reason);
   }
  }
 }
}
