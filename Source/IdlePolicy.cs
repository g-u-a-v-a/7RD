using System;
using System.Threading;

namespace WhaleDesk {
 // Keep the original public diary state field names for encrypted JSON compatibility.
 internal class IdleState {
  public bool GpuKnown,GpuBusy,CpuBusy,RamBusy;
  public int Failures,BusyChecks;
  public long BusySinceUtc;
  internal IdleState Copy(){return (IdleState)MemberwiseClone();}
 }
 internal class IdleDecision {
  public bool Ready,Failed;
  public string Reason,SensorDetail;
  public DiaryActivity Activity;
  public double? Gpu;
 }
 internal enum InputPolicy { RequireIdle, Proactive }
 // Each window represents three independent observations. A single spike
 // cannot block a light workload, and invalid readings never become zeroes.
 internal interface IPressure {string Pressure{get;}}
 internal sealed class SustainedProbe:IDiaryProbe,IPressure {
  readonly IDiaryProbe source;
  readonly Func<CancellationToken,DiaryGpu.Engines> sample;
  public string Pressure {get;private set;}
  readonly bool allowMissingForeground;
  static uint Foreground(bool optional){
   try{return DiaryIdleProbe.ForegroundProcess();}
   catch(System.IO.IOException){if(!optional)throw;return 0;}
  }
  internal static IDiaryProbe For(IDiaryProbe source,bool allowMissingForeground=false){
   if(!(source is DiaryIdleProbe))return source;
   return new SustainedProbe(source,ct=>{
    uint pid=Foreground(allowMissingForeground);
    var e=DiaryGpu.Sample(ct,pid,allowMissingForeground);
    if(pid!=Foreground(allowMissingForeground))e.Foreground3D=0;
    return e;
   },allowMissingForeground);
  }
  internal SustainedProbe(IDiaryProbe source,Func<CancellationToken,DiaryGpu.Engines> gpu,bool allowMissingForeground=false){
   this.source=source;sample=gpu;this.allowMissingForeground=allowMissingForeground;
  }
  public DiaryActivity Activity(){return source.Activity();}
  static double Median(double[] values){
   foreach(double v in values)if(!(v>=0&&v<=100))throw new InvalidOperationException();
   Array.Sort(values);return values[1];
  }
  public DiaryResources Resources(CancellationToken ct){
   var cpu=new double[3];
   var r=new DiaryResources{AvailableGiB=Double.MaxValue,AvailablePercent=100};
   for(int i=0;i<3;i++){
    ct.ThrowIfCancellationRequested();
    var reading=source.Resources(ct);
    if(!(reading.AvailablePercent>=0&&reading.AvailablePercent<=100&&reading.AvailableGiB>=0)||Double.IsInfinity(reading.AvailableGiB))throw new InvalidOperationException();
    cpu[i]=reading.Cpu;
    r.AvailableGiB=Math.Min(r.AvailableGiB,reading.AvailableGiB);
    r.AvailablePercent=Math.Min(r.AvailablePercent,reading.AvailablePercent);
   }
   r.Cpu=Median(cpu);return r;
  }
  public double Gpu(CancellationToken ct){
   var load=new double[3];var memory=new double[3];var game=new double[3];
   uint pid=0;
   for(int i=0;i<3;i++){
    ct.ThrowIfCancellationRequested();
    var e=sample(ct);
    if(e.Foreground==0&&!allowMissingForeground)throw new InvalidOperationException();
    load[i]=e.Peak;memory[i]=e.Vram;
    if(i==0)pid=e.Foreground;
    game[i]=pid!=0&&pid==e.Foreground?e.Foreground3D:0;
   }
   double vram=Median(memory),render=Median(game);
   Pressure=vram>=90?"顯示記憶體壓力過高":render>=40?"視窗化遊戲或前景 3D 持續忙線":null;
   return Median(load);
  }
 }
 internal static class IdlePolicy {
  internal static bool RecentChat(long elapsedTicks){return elapsedTicks<3*TimeSpan.TicksPerMinute;}
  internal static bool RecentDraft(long elapsedTicks){return elapsedTicks<5*TimeSpan.TicksPerMinute;}
  static bool Percent(double value){return value>=0&&value<=100;}
  static string Probe(IdleDecision d,IdleState state,IDiaryProbe probe,CancellationToken ct,InputPolicy input){
   string stage="前景活動";
   try{
    ct.ThrowIfCancellationRequested();
    d.Activity=probe.Activity();
    string busy=d.Activity.Busy(input);
    if(busy!=null){d.Failed=d.Activity.Failure!=null||busy.Contains("失敗");return busy;}
    stage="CPU／RAM";ct.ThrowIfCancellationRequested();
    var r=probe.Resources(ct);
    if(!Percent(r.Cpu)||!Percent(r.AvailablePercent)||!(r.AvailableGiB>=0)||Double.IsInfinity(r.AvailableGiB))
     throw new InvalidOperationException();
    state.CpuBusy=r.Cpu>=75||(state.CpuBusy&&r.Cpu>50);
    state.RamBusy=r.AvailablePercent<15||r.AvailableGiB<2||(state.RamBusy&&(r.AvailablePercent<20||r.AvailableGiB<3));
    if(state.CpuBusy)return "CPU 忙線";
    if(state.RamBusy)return "可用記憶體不足";
    stage="GPU";ct.ThrowIfCancellationRequested();
    double value=probe.Gpu(ct);
    if(!Percent(value))throw new InvalidOperationException();
    d.Gpu=value;
    var round=probe as RoundProbe;
    var window=(round==null?probe:round.Source) as IPressure;
    state.GpuBusy=value>=60||(value>35&&(state.GpuBusy||(!state.GpuKnown&&window==null)));
    state.GpuKnown=true;
    if(window!=null&&window.Pressure!=null)return window.Pressure;
    if(state.GpuBusy)return "GPU 忙線，等待降至 35%";
    stage="前景活動";ct.ThrowIfCancellationRequested();
    d.Activity=probe.Activity();
    busy=d.Activity.Busy(input);
    d.Failed=d.Activity.Failure!=null||(busy!=null&&busy.Contains("失敗"));
    return busy;
   }catch(OperationCanceledException){throw;}
   catch(Exception ex){
    if(stage=="GPU")d.SensorDetail=ex.Message.StartsWith("PDH ",StringComparison.Ordinal)&&ex is System.IO.IOException
     ? "GPU 計數器取樣失敗（"+ex.Message+"）"
     : ex is System.Runtime.InteropServices.COMException?"GPU 顯示卡資訊讀取失敗":"GPU 使用率或顯示記憶體取樣無效";
    d.Failed=true;return stage+"偵測失敗";
   }
  }
  internal static int Evaluate(IdleDecision d,IdleState state,DateTimeOffset now,IDiaryProbe probe,CancellationToken ct,InputPolicy input=InputPolicy.RequireIdle){
   string busy=Probe(d,state,probe,ct,input);
   d.Ready=busy==null;d.Reason=busy??"可執行";
   int minutes=5;
   if(d.Ready){
    state.BusyChecks=state.Failures=0;state.BusySinceUtc=0;
    minutes=15;
   }else{
    if(state.BusySinceUtc==0)state.BusySinceUtc=now.UtcTicks;
    state.BusyChecks++;
    state.Failures=d.Failed?state.Failures+1:0;
    if(state.BusyChecks>=3||d.Gpu>=85)minutes=15;
    if(now.UtcTicks-state.BusySinceUtc>=TimeSpan.TicksPerHour)minutes=30;
    if(d.Failed)minutes=state.Failures==1?15:state.Failures==2?30:60;
   }
   return minutes;
  }
 }
}
