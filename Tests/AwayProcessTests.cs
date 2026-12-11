using System;using System.IO;using System.Text;using System.Linq;using System.Threading;using System.Diagnostics;using System.Runtime.InteropServices;using System.Collections.Generic;using WhaleDesk;
class AwayProcessTests {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Startup{public int Size;public string Reserved,Desktop,Title;public uint X,Y,XSize,YSize,XChars,YChars,Fill,Flags;public short Show,Reserved2;public IntPtr ReservedPtr,Input,Output,Error;}
 [StructLayout(LayoutKind.Sequential)]struct PI{public IntPtr Process,Thread;public uint Pid,Tid;}
 [StructLayout(LayoutKind.Sequential)]struct Limits{public long ProcessTime,JobTime;public uint Flags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
 [StructLayout(LayoutKind.Sequential)]struct Io{public ulong A,B,C,D,E,F;}
 [StructLayout(LayoutKind.Sequential)]struct Extended{public Limits Basic;public Io Io;public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,StringBuilder args,IntPtr a,IntPtr b,bool inherit,uint flags,IntPtr environment,string directory,ref Startup startup,out PI info);
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr security,string name);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int cls,ref Extended info,uint length);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool IsProcessInJob(IntPtr process,IntPtr job,out bool result);
 [DllImport("kernel32.dll")]static extern bool TerminateJobObject(IntPtr job,uint exit);
 [DllImport("kernel32.dll")]static extern bool TerminateProcess(IntPtr process,uint exit);
 [DllImport("kernel32.dll")]static extern uint ResumeThread(IntPtr thread);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
 static readonly List<string> log=new List<string>();
 static string Exe{get{return Process.GetCurrentProcess().MainModule.FileName;}}
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);log.Add("PASS: "+label);}
 static string WaitFile(string path){DateTime stop=DateTime.UtcNow.AddSeconds(12);while(!File.Exists(path)){if(DateTime.UtcNow>stop)throw new Exception("Timeout: "+path);Thread.Sleep(50);}return File.ReadAllText(path);}
 static int Mode(string[] args){string root=args[1];if(args[0]=="--child"){
  bool inJob;if(!IsProcessInJob(Process.GetCurrentProcess().Handle,IntPtr.Zero,out inJob))throw new Exception("cannot query child job");
  File.WriteAllText(Path.Combine(root,"child-ready"),inJob?"in-job":"not-in-job");
  DateTime deadline=DateTime.UtcNow.AddSeconds(25);while(!File.Exists(Path.Combine(root,"release"))&&DateTime.UtcNow<deadline)Thread.Sleep(100);return 0;
 }
 try{int pid=args[0]=="--wmiworker"?AwayProcess.StartManaged(Exe,"--child \""+root+"\""):AwayProcess.StartDetached(Exe,"--child \""+root+"\"");File.WriteAllText(Path.Combine(root,"worker-result"),"STARTED:"+pid);}catch(Exception e){File.WriteAllText(Path.Combine(root,"worker-result"),"BLOCKED:"+e.Message);}
 Thread.Sleep(25000);return 0;
 }
 static void Scenario(string root,bool allow,bool managed=false){Directory.CreateDirectory(root);IntPtr job=CreateJobObject(IntPtr.Zero,null);PI worker=new PI();int child=0;
  try{
   var limits=new Extended{Basic=new Limits{Flags=0x2000u|(allow?0x800u:0u)}};
   if(job==IntPtr.Zero||!SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(Extended))))throw new Exception("Cannot create fixture job: "+Marshal.GetLastWin32Error());
   var si=new Startup{Size=Marshal.SizeOf(typeof(Startup))};
   if(!CreateProcess(Exe,new StringBuilder("\""+Exe+"\" "+(managed?"--wmiworker":"--worker")+" \""+root+"\""),IntPtr.Zero,IntPtr.Zero,false,4,IntPtr.Zero,Path.GetDirectoryName(Exe),ref si,out worker))throw new Exception("Cannot create worker");
   if(!AssignProcessToJobObject(job,worker.Process)||ResumeThread(worker.Thread)==UInt32.MaxValue)throw new Exception("Cannot place worker into fixture job");
   string result=WaitFile(Path.Combine(root,"worker-result"));
   if(allow||managed){
    if(!result.StartsWith("STARTED:"))throw new Exception(result);child=Int32.Parse(result.Substring(8));
    Check(WaitFile(Path.Combine(root,"child-ready"))=="not-in-job",(managed?"local WMI":"native")+" launch produces independent child after verifying identity, session and elevation");
    if(!TerminateJobObject(job,1))throw new Exception("Cannot end fixture job");Thread.Sleep(200);
    using(var p=Process.GetProcessById(child))Check(!p.HasExited&&p.MainModule.FileName==Exe,"ending broker job leaves detached child alive");
   }else Check(result.StartsWith("BLOCKED:")&&!File.Exists(Path.Combine(root,"child-ready")),"job policy that forbids detaching blocks launch without fallback or child execution");
  }finally{
   File.WriteAllText(Path.Combine(root,"release"),"done");
   if(worker.Process!=IntPtr.Zero){TerminateProcess(worker.Process,1);CloseHandle(worker.Thread);CloseHandle(worker.Process);}
   if(job!=IntPtr.Zero)CloseHandle(job);
   if(child>0){try{using(var p=Process.GetProcessById(child)){if(p.MainModule.FileName==Exe&&!p.WaitForExit(1500))p.Kill();}}catch(ArgumentException){}}
  }
 }
 static int Main(string[] args){if(args[0].StartsWith("--"))return Mode(args);try{Scenario(Path.Combine(args[0],"allow"),true);Scenario(Path.Combine(args[0],"deny"),false);Scenario(Path.Combine(args[0],"managed"),false,true);bool rejected=false;try{AwayProcess.StartManaged(Path.Combine(args[0],"missing.exe"),"");}catch(IOException){rejected=true;}Check(rejected,"local WMI reports missing program without claiming launch success");}catch(Exception error){log.Add("FAIL: "+error);Environment.ExitCode=1;}File.WriteAllLines(args[1],log);return Environment.ExitCode;}
}
