using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace WhaleDesk {
 public class SandboxResult {
  public string Id{get;set;} public int ExitCode{get;set;} public string Output{get;set;} public string Error{get;set;} public string Directory{get;set;} public bool Isolated{get;set;} public double Seconds{get;set;} public string StopReason{get;set;}
 }
 // No non-isolated fallback. Every child is created suspended, inspected, assigned to a Job, then resumed.
 public class SandboxRunner {
  public static string Runtime{get{return SecureFiles.Area("Runtime/Python");}}
  public static string Runs{get{return SecureFiles.Area("SandboxRuns");}}
  public const long MemoryBytes=512L*1024*1024,DiskBytes=32L*1024*1024;
  static readonly SemaphoreSlim one=new SemaphoreSlim(1,1);
  public async Task<SandboxResult> Run(string code,IDictionary<string,string> inputs,CancellationToken token,int seconds=30){
   if(String.IsNullOrWhiteSpace(code)||code.Length>60000)throw new IOException("程式必須介於 1～60,000 字。");if(seconds<1||seconds>60)throw new ArgumentOutOfRangeException("seconds");
   await one.WaitAsync(token);try{return await Task.Run(()=>RunCore(code,inputs,token,seconds),token);}finally{one.Release();}
  }
  public static void Cleanup(SandboxResult result){if(result==null)return;Guid id;if(!Guid.TryParseExact(result.Id,"N",out id))return;try{if(String.Equals(SecureFiles.Inside(Runs,result.Id),Path.GetFullPath(result.Directory),StringComparison.OrdinalIgnoreCase))SecureFiles.DeleteTree(Runs,result.Id);}catch(IOException){}catch(UnauthorizedAccessException){}}
  static void Check(bool ok,string step){if(!ok)throw new Win32Exception(Marshal.GetLastWin32Error(),"隔離執行無法啟動（"+step+"）；未改用一般程序。");}
  static void Grant(string path,SecurityIdentifier sid,FileSystemRights rights,bool remove){var acl=Directory.GetAccessControl(path);var rule=new FileSystemAccessRule(sid,rights,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow);if(remove)acl.RemoveAccessRuleSpecific(rule);else acl.AddAccessRule(rule);Directory.SetAccessControl(path,acl);}
  static long Size(string root){if(!Directory.Exists(root))return 0;long total=0;foreach(string f in SecureFiles.Files(root,1024)){total+=new FileInfo(f).Length;if(total>DiskBytes)return total;}return total;}
  static string ReadBounded(string path){using(var reader=new StreamReader(path,Encoding.UTF8,true)){var chars=new char[16000];int n=reader.ReadBlock(chars,0,chars.Length);return new string(chars,0,n)+(reader.Peek()>=0?"\n（輸出已截短）":"");}}
  SandboxResult RunCore(string code,IDictionary<string,string> inputs,CancellationToken token,int seconds){
   token.ThrowIfCancellationRequested();SecureFiles.NoLinks(Runtime);string exe=Path.Combine(Runtime,"python.exe");if(!File.Exists(exe))throw new IOException("找不到隨 Sunday 安裝的隔離 Python。");
   string id=Guid.NewGuid().ToString("N"),profile="Sunday.Run."+id;Directory.CreateDirectory(Runs);string dir=SecureFiles.Inside(Runs,id);Directory.CreateDirectory(dir);Directory.CreateDirectory(Path.Combine(dir,"input"));Directory.CreateDirectory(Path.Combine(dir,"out"));Directory.CreateDirectory(Path.Combine(dir,"temp"));
   File.WriteAllText(Path.Combine(dir,"main.py"),code,new UTF8Encoding(false));long imported=0;
   if(inputs!=null)foreach(var pair in inputs){string dest=SecureFiles.Inside(Path.Combine(dir,"input"),pair.Key);SecureFiles.NoLinks(pair.Value);if(!File.Exists(pair.Value)||(imported+=new FileInfo(pair.Value).Length)>20*1024*1024)throw new IOException("輸入檔案上限為 20 MB。");Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(pair.Value,dest);}
   IntPtr sid=IntPtr.Zero,attrs=IntPtr.Zero,capsMemory=IntPtr.Zero,handleMemory=IntPtr.Zero,environment=IntPtr.Zero,job=IntPtr.Zero,tokenHandle=IntPtr.Zero;var pi=new ProcessInfo();var handles=new List<IntPtr>();SecurityIdentifier identity=null;bool profileCreated=false,runtimeGranted=false;string profileDir="";var watch=Stopwatch.StartNew();
   try{
    int hr=CreateAppContainerProfile(profile,profile,"Sunday isolated task",IntPtr.Zero,0,out sid);if(hr!=0)Marshal.ThrowExceptionForHR(hr);profileCreated=true;identity=new SecurityIdentifier(sid);
    IntPtr folder;hr=GetAppContainerFolderPath(identity.Value,out folder);if(hr!=0)Marshal.ThrowExceptionForHR(hr);try{profileDir=Marshal.PtrToStringUni(folder);}finally{Marshal.FreeCoTaskMem(folder);}
    Grant(Runtime,identity,FileSystemRights.ReadAndExecute,false);runtimeGranted=true;Grant(dir,identity,FileSystemRights.Modify,false);
    // Handles are pre-opened by the broker and inherited through an explicit allowlist only.
    var sa=new SecurityAttributes{Length=Marshal.SizeOf(typeof(SecurityAttributes)),Inherit=true};
    IntPtr stdout=CreateFile(Path.Combine(dir,"stdout.txt"),0x40000000,3,ref sa,2,0x80,IntPtr.Zero),stderr=CreateFile(Path.Combine(dir,"stderr.txt"),0x40000000,3,ref sa,2,0x80,IntPtr.Zero),stdin=CreateFile("NUL",0x80000000,3,ref sa,3,0x80,IntPtr.Zero);
    handles.Add(stdout);handles.Add(stderr);handles.Add(stdin);foreach(IntPtr h in handles)Check(h!=new IntPtr(-1),"output handles");
    IntPtr length=IntPtr.Zero;InitializeProcThreadAttributeList(IntPtr.Zero,2,0,ref length);attrs=Marshal.AllocHGlobal(length);Check(InitializeProcThreadAttributeList(attrs,2,0,ref length),"attributes");
    var caps=new SecurityCapabilities{Sid=sid,Capabilities=IntPtr.Zero,Count=0};capsMemory=Marshal.AllocHGlobal(Marshal.SizeOf(caps));Marshal.StructureToPtr(caps,capsMemory,false);Check(UpdateProcThreadAttribute(attrs,0,new IntPtr(0x20009),capsMemory,new IntPtr(Marshal.SizeOf(caps)),IntPtr.Zero,IntPtr.Zero),"AppContainer");
    handleMemory=Marshal.AllocHGlobal(IntPtr.Size*3);for(int i=0;i<3;i++)Marshal.WriteIntPtr(handleMemory,i*IntPtr.Size,handles[i]);Check(UpdateProcThreadAttribute(attrs,0,new IntPtr(0x20002),handleMemory,new IntPtr(IntPtr.Size*3),IntPtr.Zero,IntPtr.Zero),"handle allowlist");
    var env=new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"SystemRoot",Environment.GetFolderPath(Environment.SpecialFolder.Windows)},{"TEMP",Path.Combine(dir,"temp")},{"TMP",Path.Combine(dir,"temp")},{"LOCALAPPDATA",profileDir},{"PATH",Runtime},{"PYTHONIOENCODING","utf-8"}};
    environment=Marshal.StringToHGlobalUni(String.Join("\0",env.Select(p=>p.Key+"="+p.Value))+"\0\0");
    var si=new StartupInfoEx();si.Startup.cb=Marshal.SizeOf(si);si.Startup.Flags=0x100;si.Startup.StdOut=stdout;si.Startup.StdErr=stderr;si.Startup.StdIn=stdin;si.Attributes=attrs;
    var command=new StringBuilder(SecureFiles.Quote(exe)+" -I -X utf8 -B "+SecureFiles.Quote(Path.Combine(dir,"main.py")));
    Check(CreateProcess(exe,command,IntPtr.Zero,IntPtr.Zero,true,0x00080000|0x00000400|0x08000000|0x4,environment,dir,ref si,out pi),"CreateProcess");
    Check(OpenProcessToken(pi.Process,8,out tokenHandle),"inspect token");int isContainer,returned;Check(GetTokenInformation(tokenHandle,29,out isContainer,4,out returned)&&isContainer==1,"verify AppContainer token");
    job=CreateJobObject(IntPtr.Zero,null);Check(job!=IntPtr.Zero,"Job");var limits=new ExtendedLimits{Basic=new BasicLimits{Flags=0x2000|0x100|0x200|0x8,ActiveProcesses=1},ProcessMemory=new UIntPtr((ulong)MemoryBytes),JobMemory=new UIntPtr((ulong)MemoryBytes)};SetJob(job,9,limits);SetJob(job,4,(uint)0xff);SetJob(job,15,new CpuLimits{Flags=1|4,Rate=2500});Check(AssignProcessToJobObject(job,pi.Process),"assign Job");
    token.ThrowIfCancellationRequested();Check(ResumeThread(pi.Thread)!=0xffffffff,"resume");string stopped="";
    while(WaitForSingleObject(pi.Process,100)==258){
     if(token.IsCancellationRequested){TerminateJobObject(job,1223);throw new OperationCanceledException(token);}
     if(watch.Elapsed.TotalSeconds>seconds){stopped="執行超過 "+seconds+" 秒，已停止。";TerminateJobObject(job,1460);break;}
     try{if(Size(dir)+Size(profileDir)>DiskBytes){stopped="產生的檔案超過本次容量上限，已停止。";TerminateJobObject(job,1816);break;}}catch(IOException){stopped="產生的檔案不符合隔離規則，已停止。";TerminateJobObject(job,1816);break;}
    }
    WaitForSingleObject(pi.Process,5000);if(stopped.Length==0)try{if(Size(dir)+Size(profileDir)>DiskBytes)stopped="產生的檔案超過本次容量上限，未接受輸出。";}catch(IOException){stopped="產生的檔案不符合隔離規則，未接受輸出。";}uint exit;Check(GetExitCodeProcess(pi.Process,out exit),"exit status");foreach(IntPtr h in handles)CloseHandle(h);handles.Clear();
    return new SandboxResult{Id=id,Directory=dir,ExitCode=unchecked((int)exit),Output=ReadBounded(Path.Combine(dir,"stdout.txt")),Error=ReadBounded(Path.Combine(dir,"stderr.txt")),Seconds=watch.Elapsed.TotalSeconds,Isolated=true,StopReason=stopped};
   }finally{
    if(job!=IntPtr.Zero){TerminateJobObject(job,1);CloseHandle(job);}else if(pi.Process!=IntPtr.Zero)TerminateProcess(pi.Process,1);
    if(pi.Process!=IntPtr.Zero){WaitForSingleObject(pi.Process,5000);CloseHandle(pi.Process);}if(pi.Thread!=IntPtr.Zero)CloseHandle(pi.Thread);if(tokenHandle!=IntPtr.Zero)CloseHandle(tokenHandle);foreach(IntPtr h in handles)if(h!=new IntPtr(-1))CloseHandle(h);
    if(attrs!=IntPtr.Zero){DeleteProcThreadAttributeList(attrs);Marshal.FreeHGlobal(attrs);}foreach(IntPtr p in new[]{capsMemory,handleMemory,environment})if(p!=IntPtr.Zero)Marshal.FreeHGlobal(p);
    if(runtimeGranted)try{Grant(Runtime,identity,FileSystemRights.ReadAndExecute,true);}catch{}if(identity!=null)try{Grant(dir,identity,FileSystemRights.Modify,true);}catch{}
    if(sid!=IntPtr.Zero)FreeSid(sid);if(profileCreated)DeleteAppContainerProfile(profile);
   }
  }
  static void SetJob<T>(IntPtr job,int type,T value){IntPtr p=Marshal.AllocHGlobal(Marshal.SizeOf(value));try{Marshal.StructureToPtr(value,p,false);Check(SetInformationJobObject(job,type,p,(uint)Marshal.SizeOf(value)),"Job limits");}finally{Marshal.FreeHGlobal(p);}}
  [StructLayout(LayoutKind.Sequential)]struct SecurityAttributes{public int Length;public IntPtr Descriptor;[MarshalAs(UnmanagedType.Bool)]public bool Inherit;}
  [StructLayout(LayoutKind.Sequential)]struct SecurityCapabilities{public IntPtr Sid,Capabilities;public int Count,Reserved;}
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct StartupInfo{public int cb;public string Reserved,Desktop,Title;public int X,Y,Width,Height,XChars,YChars,Fill,Flags;public short Show,ReservedSize;public IntPtr Reserved2,StdIn,StdOut,StdErr;}
  [StructLayout(LayoutKind.Sequential)]struct StartupInfoEx{public StartupInfo Startup;public IntPtr Attributes;}
  [StructLayout(LayoutKind.Sequential)]struct ProcessInfo{public IntPtr Process,Thread;public int Pid,Tid;}
  [StructLayout(LayoutKind.Sequential)]struct BasicLimits{public long ProcessTime,JobTime;public uint Flags;public UIntPtr MinWorking,MaxWorking;public uint ActiveProcesses;public UIntPtr Affinity;public uint Priority,Scheduling;}
  [StructLayout(LayoutKind.Sequential)]struct IoCounters{public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;}
  [StructLayout(LayoutKind.Sequential)]struct ExtendedLimits{public BasicLimits Basic;public IoCounters Io;public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;}
  [StructLayout(LayoutKind.Sequential)]struct CpuLimits{public uint Flags,Rate;}
  [DllImport("userenv.dll",CharSet=CharSet.Unicode)]static extern int CreateAppContainerProfile(string name,string display,string description,IntPtr capabilities,uint count,out IntPtr sid);
  [DllImport("userenv.dll",CharSet=CharSet.Unicode)]static extern int DeleteAppContainerProfile(string name);
  [DllImport("userenv.dll",CharSet=CharSet.Unicode)]static extern int GetAppContainerFolderPath(string sid,out IntPtr folder);
  [DllImport("advapi32.dll")]static extern IntPtr FreeSid(IntPtr sid);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool UpdateProcThreadAttribute(IntPtr list,uint flags,IntPtr attribute,IntPtr value,IntPtr size,IntPtr previous,IntPtr returned);
  [DllImport("kernel32.dll")]static extern void DeleteProcThreadAttributeList(IntPtr list);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateProcessW")]static extern bool CreateProcess(string app,StringBuilder command,IntPtr processAttributes,IntPtr threadAttributes,bool inherit,uint flags,IntPtr environment,string directory,ref StartupInfoEx startup,out ProcessInfo process);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateFileW")]static extern IntPtr CreateFile(string path,uint access,uint share,ref SecurityAttributes attributes,uint disposition,uint flags,IntPtr template);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr attributes,string name);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int type,IntPtr information,uint length);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
  [DllImport("kernel32.dll")]static extern bool TerminateJobObject(IntPtr job,uint code);
  [DllImport("kernel32.dll")]static extern bool TerminateProcess(IntPtr process,uint code);
  [DllImport("kernel32.dll")]static extern uint ResumeThread(IntPtr thread);
  [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetExitCodeProcess(IntPtr process,out uint code);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  [DllImport("advapi32.dll",SetLastError=true)]static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
  [DllImport("advapi32.dll",SetLastError=true)]static extern bool GetTokenInformation(IntPtr token,int type,out int information,int size,out int returned);
 }
}
