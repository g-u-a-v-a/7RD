using System;using System.IO;using System.Text;using System.Runtime.InteropServices;using System.ComponentModel;using System.Diagnostics;using System.Management;using System.Security.Principal;
namespace WhaleDesk {
 public static class AwayProcess {
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Startup {
   public int Size;public string Reserved,Desktop,Title;public uint X,Y,XSize,YSize,XChars,YChars,Fill,Flags;public short Show,Reserved2;public IntPtr ReservedPtr,Input,Output,Error;
  }
  [StructLayout(LayoutKind.Sequential)]struct ProcessInfo {public IntPtr Process,Thread;public uint Pid,Tid;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,StringBuilder command,IntPtr processSecurity,IntPtr threadSecurity,bool inherit,uint flags,IntPtr environment,string directory,ref Startup startup,out ProcessInfo info);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool IsProcessInJob(IntPtr process,IntPtr job,out bool result);
  [DllImport("kernel32.dll",SetLastError=true)]static extern uint ResumeThread(IntPtr thread);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool TerminateProcess(IntPtr process,uint exit);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenThread(uint access,bool inherit,uint id);
  [DllImport("kernel32.dll",SetLastError=true)]static extern uint GetProcessIdOfThread(IntPtr thread);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder image,ref int size);
  [DllImport("advapi32.dll",SetLastError=true)]static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
  [DllImport("advapi32.dll",SetLastError=true)]static extern bool GetTokenInformation(IntPtr token,int type,out int elevation,int size,out int needed);
  static int Elevation(IntPtr process){IntPtr token;if(!OpenProcessToken(process,8,out token))throw new Win32Exception(Marshal.GetLastWin32Error());try{int value,size;if(!GetTokenInformation(token,20,out value,4,out size))throw new Win32Exception(Marshal.GetLastWin32Error());return value;}finally{CloseHandle(token);}}
  public static void Launch(AwayConfig config,string gameId="zzz"){AwayPolicy.Validate(config,true,gameId);StartManaged(config.Launcher,AwayGames.Get(gameId).Arguments);}
  // Local WMI creates the process outside the scheduled caller's job. It still uses
  // the caller's identity; verify identity, elevation, session and image while suspended.
  public static int StartManaged(string executable,string arguments){
   var scope=new ManagementScope(@"\\.\root\cimv2",new ConnectionOptions{Impersonation=ImpersonationLevel.Impersonate,Authentication=AuthenticationLevel.PacketPrivacy,EnablePrivileges=true});scope.Connect();
   uint pid;
   using(var processClass=new ManagementClass(scope,new ManagementPath("Win32_Process"),null))
   using(var startupClass=new ManagementClass(scope,new ManagementPath("Win32_ProcessStartup"),null))
   using(var startup=startupClass.CreateInstance())
   using(var input=processClass.GetMethodParameters("Create")){
    startup["CreateFlags"]=0x01000004u;startup["ShowWindow"]=(ushort)1;startup["WinstationDesktop"]=@"WinSta0\Default";
    input["CommandLine"]=SecureFiles.Quote(executable)+" "+arguments;input["CurrentDirectory"]=Path.GetDirectoryName(executable);input["ProcessStartupInformation"]=startup;
    using(var result=processClass.InvokeMethod("Create",input,new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(20)})){
     uint status=Convert.ToUInt32(result["ReturnValue"]);if(status!=0)throw new IOException("Windows本機程序建立失敗，狀態碼："+status+"；沒有重試或點擊。");pid=Convert.ToUInt32(result["ProcessId"]);
    }
   }
   IntPtr handle=OpenProcess(0x1001,false,pid),thread=IntPtr.Zero,token=IntPtr.Zero;bool resumed=false;
   if(handle==IntPtr.Zero)throw new IOException("新程序已建立但無法核對（PID "+pid+"），未恢復其執行。");
   try{
    bool inJob;if(!IsProcessInJob(handle,IntPtr.Zero,out inJob)||inJob)throw new IOException("新啟動器未能獨立於工作物件，已停止。");
    int length=32768;var image=new StringBuilder(length);if(!QueryFullProcessImageName(handle,0,image,ref length)||!image.ToString().Equals(executable,StringComparison.OrdinalIgnoreCase))throw new IOException("新程序路徑不符。");
    if(!OpenProcessToken(handle,8,out token))throw new Win32Exception(Marshal.GetLastWin32Error());
    using(var identity=new WindowsIdentity(token))if(identity.User.Value!=WindowsIdentity.GetCurrent().User.Value)throw new IOException("新程序帳戶不符。");
    using(var current=Process.GetCurrentProcess())using(var child=Process.GetProcessById((int)pid)){
     if(child.SessionId!=current.SessionId||Elevation(handle)!=Elevation(current.Handle))throw new IOException("新程序工作階段或權限不符，已停止。");
     if(child.Threads.Count!=1)throw new IOException("新程序尚未執行前的執行緒狀態不符。");
     thread=OpenThread(0x802,false,(uint)child.Threads[0].Id);
     if(thread==IntPtr.Zero||GetProcessIdOfThread(thread)!=pid)throw new IOException("無法核對新程序的執行緒。");
     if(ResumeThread(thread)==UInt32.MaxValue)throw new Win32Exception(Marshal.GetLastWin32Error());resumed=true;return (int)pid;
    }
   }finally{if(!resumed)TerminateProcess(handle,1);if(token!=IntPtr.Zero)CloseHandle(token);if(thread!=IntPtr.Zero)CloseHandle(thread);CloseHandle(handle);}
  }
  // Only Launch is wired to the broker. The process is checked while suspended so an
  // unsupported job policy cannot silently tie the game lifetime to the scheduled helper.
  public static int StartDetached(string executable,string arguments){
   var start=new Startup{Size=Marshal.SizeOf(typeof(Startup))};ProcessInfo info;
   if(!CreateProcess(executable,new StringBuilder("\""+executable+"\" "+arguments),IntPtr.Zero,IntPtr.Zero,false,0x01000004,IntPtr.Zero,Path.GetDirectoryName(executable),ref start,out info))
    throw new IOException("無法建立獨立啟動器，沒有改用會隨執行器終止的啟動方式。",new Win32Exception(Marshal.GetLastWin32Error()));
   bool resumed=false;
   try{
    bool inJob;if(!IsProcessInJob(info.Process,IntPtr.Zero,out inJob))throw new Win32Exception(Marshal.GetLastWin32Error());
    if(inJob)throw new IOException("啟動器仍受工作物件管理，已停止尚未執行的程序。");
    if(ResumeThread(info.Thread)==UInt32.MaxValue)throw new Win32Exception(Marshal.GetLastWin32Error());
    resumed=true;return checked((int)info.Pid);
   }finally{
    if(!resumed)TerminateProcess(info.Process,1);
    CloseHandle(info.Thread);CloseHandle(info.Process);
   }
  }
 }
}
