#define TRACE
using System;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Diagnostics;using System.Collections.Generic;using System.Runtime.InteropServices;
namespace WhaleDesk {
 // Readers must run concurrently with calls that depend on their replies.
 internal static class ConnectionWorker {
  internal static void Observe(Task task,string name){
   task.ContinueWith(failed=>{
    var error=failed.Exception.GetBaseException();
    // Do not log message contents, URLs or process output.
    try{Trace.TraceWarning("{0}: {1}",name,error.GetType().Name);}catch(Exception){}
   },CancellationToken.None,TaskContinuationOptions.OnlyOnFaulted,TaskScheduler.Default);
  }
 }
 public static class CodexJson {
  public static Dictionary<string,object> Map(object v){return v as Dictionary<string,object>??new Dictionary<string,object>();}
  public static object Get(object v,string key){object x;return Map(v).TryGetValue(key,out x)?x:null;}
  public static string Text(object v,string key){return Convert.ToString(Get(v,key));}
  public static object[] Array(object v){return v as object[]??new object[0];}
 }
 public interface ICodexConnection:IDisposable {event Action<string,object> Notification;Task<object> Call(string method,object parameters,CancellationToken token,int seconds=40);}
 public sealed class CodexConnection:ICodexConnection {
  readonly object gate=new object();readonly Dictionary<string,TaskCompletionSource<object>> pending=new Dictionary<string,TaskCompletionSource<object>>();Process process;IntPtr job;int next;bool disposed;
  public event Action<string,object> Notification;public string Version{get;private set;}
  public bool IsAlive{get{try{return !disposed&&process!=null&&!process.HasExited;}catch{return false;}}}
  public static string Home{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sunday","Codex");}}
  // Both WindowsApps and the user registration index supply names, never executable paths.
  internal static IEnumerable<string> PackageNames(IEnumerable<string> names,string architecture){
   string[] supported;
   switch((architecture??"").ToLowerInvariant()){
    case "arm64":supported=new[]{"arm64","neutral","x64","x86"};break;
    case "amd64":case "x64":supported=new[]{"x64","neutral","x86"};break;
    case "x86":supported=new[]{"x86","neutral"};break;
    default:supported=new[]{"neutral"};break;
   }
   var candidates=new List<Tuple<string,System.Version,int>>();
   foreach(var name in names??new string[0]){
    if(String.IsNullOrEmpty(name)||name.Length>128)continue;
    var parts=System.Text.RegularExpressions.Regex.Match(name,@"\AOpenAI\.Codex_([0-9]{1,5}(?:\.[0-9]{1,5}){3})_(x64|arm64|neutral|x86)__[a-z0-9]{13}\z",
      System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    if(!parts.Success)continue;
    System.Version v;int rank=Array.IndexOf(supported,parts.Groups[2].Value.ToLowerInvariant());
    if(rank<0||!System.Version.TryParse(parts.Groups[1].Value,out v)||v.Major>65535||v.Minor>65535||v.Build>65535||v.Revision>65535)continue;
    candidates.Add(Tuple.Create(name,v,rank));
   }
   return candidates.OrderBy(x=>x.Item3).ThenByDescending(x=>x.Item2).Select(x=>x.Item1).Distinct(StringComparer.OrdinalIgnoreCase);
  }
  [DllImport("kernel32.dll",SetLastError=true)]
  static extern bool IsWow64Process2(IntPtr process,out ushort processMachine,out ushort nativeMachine);
  internal static string NativeArchitecture(){
   try{
    ushort machine,native;
    using(var p=Process.GetCurrentProcess()){
     if(IsWow64Process2(p.Handle,out machine,out native)){
      if(native==0xaa64)return "arm64";
      if(native==0x8664)return "x64";
      if(native==0x14c)return "x86";
     }
    }
   }catch(EntryPointNotFoundException){}
   return Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432")??Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
  }
  static bool CollectPackages(List<string> names,Func<IEnumerable<string>> read){
   try{names.AddRange(read());return true;}
   catch(UnauthorizedAccessException){return false;}
   catch(System.Security.SecurityException){return false;}
   catch(IOException){return false;}
  }
  internal static List<string> DiscoverPackages(Func<IEnumerable<string>> registry,Func<IEnumerable<string>> directory){
   var names=new List<string>();
   bool registryRead=CollectPackages(names,registry);
   bool directoryRead=CollectPackages(names,directory);
   if(!registryRead&&!directoryRead){
    try{Trace.TraceWarning("{0}: {1}","Codex CLI search","package sources unavailable");}catch(Exception){}
   }
   return names;
  }
  internal static string InstalledCli(){
   var apps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
   const string packages=@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
   var names=DiscoverPackages(()=>{
    using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(packages)){
     return key==null?new string[0]:key.GetSubKeyNames();
    }
   },()=>Directory.GetDirectories(apps,"OpenAI.Codex_*").Select(d=>Path.GetFileName(d)));
   foreach(string name in PackageNames(names,NativeArchitecture())){
    string f=Path.Combine(apps,name,"app","resources","codex.exe");
    if(File.Exists(f)&&SignedCli(f))return f;
   }
   return null;
  }
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct TrustFile {public uint Size;public string Path;public IntPtr Handle,Subject;}
  [StructLayout(LayoutKind.Sequential)]
  struct TrustData {
   public uint Size;public IntPtr Policy,Sip;public uint Ui,Revocation,Choice;
   public IntPtr File;public uint Action;public IntPtr State,Url;public uint Flags,Context;
  }
  [DllImport("wintrust.dll",ExactSpelling=true)]
  static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData trust);
  internal static bool SignedCli(string file){
   // Changing package publisher IDs must not authorize an unrelated executable.
   var info=new TrustFile{Size=(uint)Marshal.SizeOf(typeof(TrustFile)),Path=file};
   var trust=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),Ui=2,Choice=1,Flags=0x1000};
   var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
   trust.File=Marshal.AllocHGlobal((int)info.Size);
   try{
    Marshal.StructureToPtr(info,trust.File,false);
    if(WinVerifyTrust(new IntPtr(-1),ref action,ref trust)!=0)return false;
    using(var signed=System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file))
    using(var cert=new System.Security.Cryptography.X509Certificates.X509Certificate2(signed)){
     string publisher=cert.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName,false);
     return String.Equals(publisher,"OpenAI OpCo, LLC",StringComparison.OrdinalIgnoreCase)||String.Equals(publisher,"OpenAI, LLC",StringComparison.OrdinalIgnoreCase);
    }
   }catch(System.Security.Cryptography.CryptographicException){return false;}
   finally{Marshal.DestroyStructure(trust.File,typeof(TrustFile));Marshal.FreeHGlobal(trust.File);}
  }
  internal static bool LocalCandidate(string path){
   string root=Path.GetPathRoot(Path.GetFullPath(path));
   return !root.StartsWith(@"\\")&&new DriveInfo(root).DriveType==DriveType.Fixed;
  }
  public static string FindCli(){return FindCli(false);}
  internal static string FindCli(bool localOnly){
   foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
    try{
     string f=Path.Combine(dir.Trim('"'),"codex.exe");
     if(localOnly&&!LocalCandidate(f))return null;
     if(File.Exists(f))return f;
    }catch(Exception){
     try{Trace.TraceWarning("{0}: {1}","Codex CLI search","invalid PATH entry");}catch(Exception){}
    }
   }
   string cli=InstalledCli();if(cli!=null)return cli;
   throw new FileNotFoundException("找不到 Codex CLI；請安裝或更新官方 Codex 桌面程式後重開 Sunday。");
  }
  // Dedicated configuration and OS credential store; never read or copy tokens.
  public static string Configuration(){return "approval_policy = \"never\"\napprovals_reviewer = \"user\"\ndefault_permissions = \"sunday-read\"\ncli_auth_credentials_store = \"keyring\"\nweb_search = \"disabled\"\nproject_doc_max_bytes = 0\n[history]\npersistence = \"none\"\n[shell_environment_policy]\ninherit = \"all\"\nexperimental_use_profile = false\n[features]\napps = false\nplugins = false\nhooks = false\nmemories = false\nshell_snapshot = false\nmulti_agent = false\nmulti_agent_v2 = false\nskip_host_skill_discovery = true\n[windows]\nsandbox = \"mxc\"\n[permissions.sunday-read.filesystem]\n\":minimal\" = \"read\"\n[permissions.sunday-read.filesystem.\":workspace_roots\"]\n\".\" = \"read\"\n[permissions.sunday-read.network]\nenabled = false\n[permissions.sunday-work.filesystem]\n\":minimal\" = \"read\"\n[permissions.sunday-work.filesystem.\":workspace_roots\"]\n\".\" = \"write\"\n\".codex\" = \"deny\"\n\".agents\" = \"deny\"\n\".git\" = \"deny\"\n[permissions.sunday-work.network]\nenabled = false\n";}
  public async Task Start(CancellationToken token){
   token.ThrowIfCancellationRequested();
   lock(gate){
    if(disposed)throw new ObjectDisposedException("CodexConnection");
    if(process!=null)return;
   }
   SecureFiles.NoLinks(Home);Directory.CreateDirectory(Home);string dir=Path.Combine(Home,"Empty");Directory.CreateDirectory(dir);SecureFiles.NoLinks(dir);
   string cfg=Path.Combine(Home,"config.toml");File.WriteAllText(cfg,Configuration(),new UTF8Encoding(false));
   var psi=new ProcessStartInfo(FindCli(),"app-server --stdio"){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
   psi.EnvironmentVariables.Clear();foreach(string key in new[]{"SystemRoot","SystemDrive","WINDIR","ComSpec","PATH","PATHEXT","TEMP","TMP","USERPROFILE","LOCALAPPDATA","APPDATA","ProgramFiles","ProgramFiles(x86)","ProgramData","USERNAME","USERDOMAIN","HOMEDRIVE","HOMEPATH"}){string value=Environment.GetEnvironmentVariable(key);if(value!=null)psi.EnvironmentVariables[key]=value;}psi.EnvironmentVariables["CODEX_HOME"]=Home;
   process=Process.Start(psi);job=CreateJobObject(IntPtr.Zero,null);var info=new JobInfo();info.Basic.LimitFlags=0x2000;int size=Marshal.SizeOf(info);IntPtr data=Marshal.AllocHGlobal(size);
   try{Marshal.StructureToPtr(info,data,false);if(job==IntPtr.Zero||!SetInformationJobObject(job,9,data,(uint)size)||!AssignProcessToJobObject(job,process.Handle))throw new IOException("無法建立 Codex 工作程序生命週期隔離。");}catch{Dispose();throw;}finally{Marshal.FreeHGlobal(data);}
   ConnectionWorker.Observe(Task.Run(()=>ReadLoop()),"Codex stdout");
   ConnectionWorker.Observe(Task.Run(()=>{while(process.StandardError.ReadLine()!=null){} }),"Codex stderr");
   try{var init=await Call("initialize",new{clientInfo=new{name="sunday",title="Sunday",version="0.3.0"},capabilities=new{experimentalApi=true}},token);Version=CodexJson.Text(init,"userAgent");Send(new{method="initialized",@params=new{}});}catch{Dispose();throw;}
  }
  public async Task<object> Call(string method,object parameters,CancellationToken token,int seconds=40){
   token.ThrowIfCancellationRequested();
   // A deadline rejected after Send would leave a request running without a waiter.
   if(seconds<0||seconds>Int32.MaxValue/1000)throw new ArgumentOutOfRangeException("seconds");
   if(seconds==0)throw new TimeoutException("Codex 回應逾時；未自動重試。");
   var waiter=new TaskCompletionSource<object>();string id;
   lock(gate){if(disposed||process==null)throw new IOException("Codex 連線已關閉，請重新連線。");id=(++next).ToString();pending.Add(id,waiter);}
   try{
    Send(new{id=id,method=method,@params=parameters});
    return await WaitForResponse(waiter,token,seconds);
   }finally{lock(gate)pending.Remove(id);}
  }
  internal static async Task<object> WaitForResponse(TaskCompletionSource<object> waiter,CancellationToken token,int seconds){
   using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
    limit.CancelAfter(TimeSpan.FromSeconds(seconds));
    using(limit.Token.Register(()=>waiter.TrySetCanceled())){
     try{return await waiter.Task;}
     catch(TaskCanceledException){
      token.ThrowIfCancellationRequested();
      throw new TimeoutException("Codex 回應逾時；未自動重試。");
     }
    }
   }
  }
  void Send(object value){string line=SecureFiles.Json().Serialize(value);lock(gate){if(disposed)throw new IOException("Codex 連線已關閉。");byte[] bytes=Encoding.UTF8.GetBytes(line+"\n");process.StandardInput.BaseStream.Write(bytes,0,bytes.Length);process.StandardInput.BaseStream.Flush();}}
  void ReadLoop(){try{string line;while((line=process.StandardOutput.ReadLine())!=null){if(line.Length>8*1024*1024)throw new IOException("Codex 訊息超過上限。");Dispatch(SecureFiles.Json().DeserializeObject(line));}}catch(Exception e){Fail(new IOException("Codex 連線中斷："+SecureFiles.Clip(e.Message,180)));}finally{Fail(new IOException("Codex 工作程序已結束。"));}}
  void Dispatch(object message){string method=CodexJson.Text(message,"method");object id=CodexJson.Get(message,"id"),parameters=CodexJson.Get(message,"params");
   if(id!=null&&method.Length>0){Send(DenyRequest(id,method));var notice=Notification;if(notice!=null)notice("sunday/denied",new{method=method});return;}
   if(id!=null){TaskCompletionSource<object> waiter;lock(gate)pending.TryGetValue(Convert.ToString(id),out waiter);if(waiter!=null){object error=CodexJson.Get(message,"error");if(error!=null)waiter.TrySetException(new IOException("Codex："+SecureFiles.Clip(CodexJson.Text(error,"message"),600)));else waiter.TrySetResult(CodexJson.Get(message,"result"));}return;}
   var handler=Notification;if(handler!=null)handler(method,parameters);
  }
  public static object DenyRequest(object id,string method){if(method=="item/commandExecution/requestApproval"||method=="item/fileChange/requestApproval")return new{id=id,result=new{decision="decline"}};if(method=="item/permissions/requestApproval")return new{id=id,result=new{permissions=new{},scope="turn"}};return new{id=id,error=new{code=-32601,message="Sunday does not grant extra permissions or expose external tools."}};}
  void Fail(Exception error){TaskCompletionSource<object>[] all;lock(gate)all=pending.Values.ToArray();foreach(var x in all)x.TrySetException(error);var handler=Notification;if(handler!=null)handler("sunday/disconnected",null);}
  [Flags] internal enum CleanupFailure { None=0,Job=1,ProcessStop=2 }
  internal static CleanupFailure Cleanup(Func<bool> closeJob,Action stopProcess){
   var failures=CleanupFailure.None;
   try{if(!closeJob())failures|=CleanupFailure.Job;}catch(Exception){failures|=CleanupFailure.Job;}
   try{stopProcess();}catch(Exception){failures|=CleanupFailure.ProcessStop;}
   return failures;
  }
  internal static void ReportCleanup(CleanupFailure failures){
   if((failures&CleanupFailure.Job)!=0)CleanupWarning("job close failed");
   if((failures&CleanupFailure.ProcessStop)!=0)CleanupWarning("process stop failed");
  }
  static void CleanupWarning(string reason){
   try{Trace.TraceWarning("{0}: {1}","Codex cleanup",reason);}catch(Exception){}
  }
  public void Dispose(){
   CleanupFailure failures;
   lock(gate){
    if(disposed)return;
    disposed=true;
    failures=Cleanup(()=>job==IntPtr.Zero||CloseHandle(job),()=>{if(process!=null&&!process.HasExited)process.Kill();});
    job=IntPtr.Zero;
   }
   Fail(new IOException("Codex 連線已關閉。"));
   ReportCleanup(failures);
  }
  [StructLayout(LayoutKind.Sequential)]struct BasicLimits{public long User,Job;public uint LimitFlags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
  [StructLayout(LayoutKind.Sequential)]struct IoCounters{public ulong A,B,C,D,E,F;}
  [StructLayout(LayoutKind.Sequential)]struct JobInfo{public BasicLimits Basic;public IoCounters Io;public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr a,string b);
  [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr job,int kind,IntPtr data,uint length);
  [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
 }
}
