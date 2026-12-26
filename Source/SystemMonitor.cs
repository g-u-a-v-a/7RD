#define TRACE
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path=System.IO.Path;

namespace WhaleDesk {
 // Called only on the dispatcher. Closing must never block it waiting for a worker.
 internal sealed class CounterLifetime {
  readonly Action release;
  bool reading;
  internal bool Closed{get;private set;}
  internal CounterLifetime(Action release){this.release=release;}
  internal async Task<T> Read<T>(Func<Task<T>> read){
   if(Closed)throw new ObjectDisposedException("SystemMonitor");
   if(reading)throw new InvalidOperationException("Counter read already in progress");
   reading=true;
   try{return await read();}
   finally{reading=false;if(Closed)release();}
  }
  internal void Close(){
   if(Closed)return;
   Closed=true;
   if(!reading)release();
  }
  internal static void Release(IEnumerable<IDisposable> counters){
   bool failed=false;
   foreach(var counter in counters){
    if(counter==null)continue;
    try{counter.Dispose();}catch(Exception){failed=true;}
   }
   if(failed){
    try{Trace.TraceWarning("{0}: {1}","Sunday monitor","counter disposal failed");}catch(Exception){}
   }
  }
 }
 internal struct MonitorCapacity {
  readonly ulong total,available;
  internal MonitorCapacity(ulong total,ulong available){this.total=total;this.available=available;}
  internal static MonitorCapacity Disk(Func<MonitorCapacity> read){
   try{return read();}catch(Exception){return default(MonitorCapacity);}
  }
  bool Valid{get{return total>0&&available<=total;}}
  internal double Percent{get{return Valid?100.0*(total-available)/total:0;}}
  internal string RamText{get{return Valid?((total-available)/1073741824.0).ToString("0.0")+" / "+(total/1073741824.0).ToString("0.0")+" GB":"無法讀取";}}
  internal string DiskText{get{return Valid?"剩餘 "+(available/1073741824.0).ToString("0.0")+" GB":"無法讀取";}}
 }
 internal static class MonitorSamples {
  internal static string Failure(Exception error){
   if(error is UnauthorizedAccessException||error is System.Security.SecurityException)return "監控權限不足，將自動重試";
   if(error is TimeoutException||error is OperationCanceledException)return "監控更新中斷，將自動重試";
   if(error is IOException)return "無法讀取監控資料，將自動重試";
   return "監控更新失敗，將自動重試";
  }
  static bool Valid(double value){return value>=0&&!Double.IsInfinity(value);}
  internal static double Cpu(Func<double> read){
   try{
    double value=read();
    return Valid(value)?Math.Min(100,value):-1;
   }catch(Exception){return -1;}
  }
  internal static string RecordCpu(Queue<double> points,double value,ref bool primed){
   if(!Valid(value)){
    primed=false;
    points.Clear();
    return "無法讀取";
   }
   // A rate counter needs two consecutive samples, including after a gap.
   if(!primed){primed=true;return "採樣中…";}
   points.Enqueue(value);
   while(points.Count>30)points.Dequeue();
   return value.ToString("0.0")+" %";
  }
  internal static double Busiest<T>(IEnumerable<T> counters,Func<T,string> name,Func<T,double> read){
   var usage=new Dictionary<string,double>();
   foreach(var counter in counters){
    try{
     string key=Regex.Replace(name(counter),@"^pid_\d+_","");
     double value=read(counter),previous;
     if(!Valid(value))continue;
     usage.TryGetValue(key,out previous);
     usage[key]=previous+value;
    }catch(Exception){continue;} // A process may exit between enumeration and sampling.
   }
   return usage.Count==0?-1:Math.Min(100,usage.Values.Max());
  }
  internal static double Dedicated<T>(IEnumerable<T> counters,Func<T,double> read,bool complete){
   // The display promises a total across adapters. Never show a partial sum.
   if(!complete)return -1;
   double sum=0;
   bool sampled=false;
   foreach(var counter in counters){
    double value;
    try{value=read(counter);}catch(Exception){return -1;}
    if(!Valid(value))return -1;
    sum+=value;
    sampled=true;
   }
   return sampled&&Valid(sum)?sum:-1;
  }
 }
 public class SystemMonitor:UserControl {
  [StructLayout(LayoutKind.Sequential)]class Memory {public uint length=(uint)Marshal.SizeOf(typeof(Memory));public uint load;public ulong total,available,totalPage,availablePage,totalVirtual,availableVirtual,extended;}
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GlobalMemoryStatusEx([In,Out]Memory memory);
  readonly LocalTools tools;readonly Settings settings;DispatcherTimer timer;bool busy,active;PerformanceCounter cpu;List<PerformanceCounter> gpu=new List<PerformanceCounter>();List<PerformanceCounter> vram=new List<PerformanceCounter>();int sample;
  TextBlock cpuText,ramText,gpuText,diskText,details;ProgressBar cpuBar,ramBar,gpuBar,diskBar;Polyline history;Queue<double> points=new Queue<double>();
  readonly CounterLifetime lifetime;
  public SystemMonitor(LocalTools t,Settings s){tools=t;settings=s;lifetime=new CounterLifetime(ReleaseCounters);var host=new DockPanel();Content=host;
   var page=new ToolPage(host,"系統監控");
   var root=page.Section("資源使用量");
   var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());grid.RowDefinitions.Add(new RowDefinition());grid.RowDefinitions.Add(new RowDefinition());root.Children.Add(grid);
   AddCard(grid,0,0,"CPU",out cpuText,out cpuBar);AddCard(grid,0,1,"記憶體 RAM",out ramText,out ramBar);AddCard(grid,1,0,"GPU",out gpuText,out gpuBar);AddCard(grid,1,1,"系統磁碟",out diskText,out diskBar);
   root=page.Section("CPU 使用率 · 最近約 60 秒");
   var graph=new Canvas{Height=60,Margin=new Thickness(6)};history=new Polyline{StrokeThickness=2};graph.SetResourceReference(Panel.BackgroundProperty,"Canvas");history.SetResourceReference(Polyline.StrokeProperty,"Accent");graph.Width=528;graph.Children.Add(history);
   root.Children.Add(new Viewbox{Child=graph,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxHeight=60});
   details=new TextBlock{Text="正在讀取系統狀態…",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(6,8,6,0),LineHeight=20};details.SetResourceReference(StyleProperty,"Feedback");root.Children.Add(details);
   timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};timer.Tick+=async(a,b)=>await Update();Loaded+=async(a,b)=>{if(lifetime.Closed)return;active=true;timer.Start();await Update();};Unloaded+=(a,b)=>{active=false;timer.Stop();};
  }
  void AddCard(Grid grid,int r,int c,string title,out TextBlock value,out ProgressBar bar){var p=new StackPanel();NightPage.Label(p,title,"Accent");value=new TextBlock{Text="採樣中…",FontSize=18,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,10)};p.Children.Add(value);bar=new ProgressBar{Minimum=0,Maximum=100,Height=5};bar.SetResourceReference(ForegroundProperty,"Accent");bar.SetResourceReference(BackgroundProperty,"Divider");p.Children.Add(bar);var b=new Border{Child=p,CornerRadius=new CornerRadius(12),Padding=new Thickness(14),Margin=new Thickness(6)};b.SetResourceReference(Border.BackgroundProperty,"Canvas");Grid.SetRow(b,r);Grid.SetColumn(b,c);grid.Children.Add(b);}
  bool cpuPrimed;
  void Counters(){
   if(sample%15!=0)return;
   CounterLifetime.Release(gpu.Concat(vram));
   gpu.Clear();vram.Clear();
   try{
    foreach(string name in new PerformanceCounterCategory("GPU Engine").GetInstanceNames())gpu.Add(new PerformanceCounter("GPU Engine","Utilization Percentage",name));
   }catch(Exception){
    // A partial list cannot establish the busiest engine.
    CounterLifetime.Release(gpu);
    gpu.Clear();
   }
   try{
    foreach(string name in new PerformanceCounterCategory("GPU Adapter Memory").GetInstanceNames())vram.Add(new PerformanceCounter("GPU Adapter Memory","Dedicated Usage",name));
    adaptersComplete=true;
   }catch(Exception){adaptersComplete=false;}
  }
  bool adaptersComplete;
  class Snapshot {public double Cpu=-1,Gpu=-1,Vram=-1;public MonitorCapacity Ram,Disk;public double AppMemory;}
  Snapshot Read(){Counters();var result=new Snapshot();
   result.Cpu=MonitorSamples.Cpu(()=>{
    if(cpu==null)cpu=new PerformanceCounter("Processor","% Processor Time","_Total");
    return cpu.NextValue();
   });
   var memory=new Memory();if(GlobalMemoryStatusEx(memory))result.Ram=new MonitorCapacity(memory.total,memory.available);
   result.Gpu=MonitorSamples.Busiest(gpu,c=>c.InstanceName,c=>c.NextValue());
   result.Vram=MonitorSamples.Dedicated(vram,c=>c.NextValue(),adaptersComplete);
   result.Disk=MonitorCapacity.Disk(()=>{
    var drive=new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
    return new MonitorCapacity(checked((ulong)drive.TotalSize),checked((ulong)drive.AvailableFreeSpace));
   });
   using(var process=Process.GetCurrentProcess())result.AppMemory=process.WorkingSet64/1048576.0;sample++;return result;
  }
  async Task Update(){if(busy||!active)return;busy=true;try{var data=await lifetime.Read(()=>Task.Run(()=>Read()));if(!active)return;
    cpuText.Text=MonitorSamples.RecordCpu(points,data.Cpu,ref cpuPrimed);
    cpuBar.Value=points.Count==0?0:data.Cpu;
    history.Points=new PointCollection(points.Select((v,i)=>new Point(i*18,56-v*.5)));
    ramText.Text=data.Ram.RamText;ramBar.Value=data.Ram.Percent;
    gpuText.Text=(data.Gpu<0?"使用率無法讀取":data.Gpu.ToString("0.0")+" %")+"\n專用記憶體 "+(data.Vram<0?"—":(data.Vram/1073741824.0).ToString("0.00")+" GB");gpuBar.Value=Math.Max(0,data.Gpu);
    diskText.Text=data.Disk.DiskText;diskBar.Value=data.Disk.Percent;
    string model=StartupRuntime.Label(await StartupRuntime.Probe(settings.Endpoint,settings.Model,System.Threading.CancellationToken.None),settings.Model);
    if(active)details.Text=model+"\n檔案索引 "+tools.Index.Count+" 筆 · 新檔 "+tools.Index.NewCount+" 筆\nSunday使用 "+data.AppMemory.ToString("0")+" MB · 每約 2 秒更新\nGPU 顯示最忙引擎；專用記憶體合計所有介面卡。";
   }catch(Exception e){if(active)details.Text=MonitorSamples.Failure(e);}finally{busy=false;}}
  public void DisposeCounters(){active=false;timer.Stop();lifetime.Close();}
  void ReleaseCounters(){CounterLifetime.Release(new[]{cpu}.Concat(gpu).Concat(vram));}
 }
}
