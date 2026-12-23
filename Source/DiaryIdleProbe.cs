using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace WhaleDesk {
 internal sealed class DiaryActivity {
  public bool Chat,Draft,Model,Locked,RecentChat,ShellBusy;
  public int Jobs;
  public double? IdleMinutes;
  internal bool ApprovalInputChanged;
  internal uint? LastInputTick {get;private set;}
  internal void NoteInput(uint tick){LastInputTick=tick;}
  public bool? FullScreen;
  public string Failure;
  internal DiaryActivity ForApproval(){
   var copy=(DiaryActivity)MemberwiseClone();
   if(copy.IdleMinutes>=0&&copy.IdleMinutes<5)copy.IdleMinutes=5;
   return copy;
  }
  public string Busy(InputPolicy input=InputPolicy.RequireIdle){
   if(Failure!=null)return Failure;
   if(Locked)return "螢幕鎖定或工作階段非使用中";
   if(Chat)return "正在聊天";
   if(Draft)return "正在編輯 Sunday 草稿";
   if(Model)return "模型或工具正在使用";
   if(Jobs>0)return "背景任務排隊或執行中";
   if(RecentChat)return "聊天結束未滿 3 分鐘";
   if(FullScreen==true)return "前景全螢幕";
   if(ShellBusy)return "Windows 忙線、簡報或勿擾狀態";
   if(!FullScreen.HasValue||!IdleMinutes.HasValue||Double.IsNaN(IdleMinutes.Value)||Double.IsInfinity(IdleMinutes.Value)||IdleMinutes.Value<0||Jobs<0)return "活動偵測失敗";
   if(ApprovalInputChanged)return "批准後有新輸入（含滑鼠移動），已取消";
   return input!=InputPolicy.Proactive&&IdleMinutes<5?"最近 5 分鐘有輸入":null;
  }
 }
 internal sealed class DiaryResources {
  public double Cpu,AvailablePercent,AvailableGiB;
 }
 internal interface IDiaryProbe {
  DiaryActivity Activity();
  DiaryResources Resources(CancellationToken token);
  double Gpu(CancellationToken token);
 }
 internal sealed class DiaryIdleProbe:IDiaryProbe {
  readonly Func<DiaryActivity> app;
  public DiaryIdleProbe(Func<DiaryActivity> appState){app=appState;}
  [StructLayout(LayoutKind.Sequential)] struct Input {public uint Size,Tick;}
  [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
  [StructLayout(LayoutKind.Sequential)] struct Monitor {public int Size;public Rect Screen,Work;public uint Flags;}
  [StructLayout(LayoutKind.Sequential)] struct Memory {
   public uint Size,Load;
   public ulong Total,Free,Page,FreePage,Virtual,FreeVirtual,Extended;
  }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input input);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
  internal static uint ForegroundProcess(){
   uint pid;
   if(GetWindowThreadProcessId(GetForegroundWindow(),out pid)==0||pid==0)throw new IOException();
   return pid;
  }
  [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect rect);
  [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref Monitor info);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out Rect rect,int size);
  [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
  [DllImport("wtsapi32.dll",CharSet=CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server,int session,int info,out IntPtr buffer,out int length);
  [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr buffer);
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory data);

  static bool Locked(){
   IntPtr data;int bytes;
   // WTSSessionInfoEx level 1, x64: level, aligned union, session ID, state, flags.
   if(!WTSQuerySessionInformation(IntPtr.Zero,-1,25,out data,out bytes))throw new IOException();
   try{
    if(bytes<20||Marshal.ReadInt32(data)!=1)throw new IOException();
    int flags=Marshal.ReadInt32(data,16);
    if(flags!=0&&flags!=1)throw new IOException();
    return flags==0||Marshal.ReadInt32(data,12)!=0;
   }finally{WTSFreeMemory(data);}
  }
  static bool Full(DiaryActivity activity){
   int state;
   if(SHQueryUserNotificationState(out state)!=0||state<1||state>7)throw new IOException();
   if(state==3)return true; // Exclusive Direct3D
   activity.ShellBusy=state!=5;
   var window=GetForegroundWindow();
   if(window==IntPtr.Zero)throw new IOException();
   if(window==GetShellWindow())return false;
   var monitor=new Monitor{Size=Marshal.SizeOf(typeof(Monitor))};
   Rect rect;
   if(!GetMonitorInfo(MonitorFromWindow(window,2),ref monitor))throw new IOException();
   if(DwmGetWindowAttribute(window,9,out rect,Marshal.SizeOf(typeof(Rect)))!=0&&!GetWindowRect(window,out rect))
    throw new IOException();
   var screen=monitor.Screen;
   return Covers(rect.Left,rect.Top,rect.Right,rect.Bottom,screen.Left,screen.Top,screen.Right,screen.Bottom);
  }
  internal static bool Covers(int l,int t,int r,int b,int left,int top,int right,int bottom){
   return l<=left+2&&t<=top+2&&r>=right-2&&b>=bottom-2;
  }
  internal static int? Seconds(double? minutes){
   return minutes>=0&&minutes<=Int32.MaxValue/60?(int?)Math.Floor(minutes.Value*60+1e-9):null;
  }
  internal static int? WindowsIdle(){
   var value=new DiaryActivity();
   ReadInput(value);
   return Seconds(value.IdleMinutes);
  }
  static void ReadInput(DiaryActivity value){
   var input=new Input{Size=(uint)Marshal.SizeOf(typeof(Input))};
   if(GetLastInputInfo(ref input)){
    value.NoteInput(input.Tick);
    uint ms=unchecked((uint)Environment.TickCount-input.Tick);
    if(ms<=Int32.MaxValue)value.IdleMinutes=ms/60000.0;
   }
  }
  public DiaryActivity Activity(){
   var value=app();
   try{value.Locked=Locked();}catch{value.Failure="鎖定狀態偵測失敗";}
   if(value.Locked)return value;
   ReadInput(value);
   if(!value.IdleMinutes.HasValue)value.Failure="輸入閒置偵測失敗";
   try{value.FullScreen=Full(value);}catch{value.Failure="前景視窗偵測失敗";}
   return value;
  }
  public DiaryResources Resources(CancellationToken token){
   long i,k,u,i2,k2,u2;
   var memory=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
   if(!GetSystemTimes(out i,out k,out u))throw new IOException();
   if(token.WaitHandle.WaitOne(300))token.ThrowIfCancellationRequested();
   if(!GetSystemTimes(out i2,out k2,out u2)||!GlobalMemoryStatusEx(ref memory)||memory.Total==0)throw new IOException();
   long total=k2-k+u2-u;
   if(total<=0||i2<i||i2-i>total)throw new IOException();
   return new DiaryResources{Cpu=100.0*(total-(i2-i))/total,AvailablePercent=100.0*memory.Free/memory.Total,AvailableGiB=memory.Free/1073741824.0};
  }
  public double Gpu(CancellationToken token){return DiaryGpu.Sample(token).Peak;}
 }
}
