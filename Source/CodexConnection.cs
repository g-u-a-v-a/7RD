using System;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Diagnostics;using System.Collections.Generic;using System.Runtime.InteropServices;
namespace WhaleDesk {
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
  public static string FindCli(){
   foreach(string dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){try{string f=Path.Combine(dir.Trim('"'),"codex.exe");if(File.Exists(f))return f;}catch{}}
   string apps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
   try{foreach(string dir in Directory.GetDirectories(apps,"OpenAI.Codex_*_x64__*").OrderByDescending(x=>x)){string f=Path.Combine(dir,"app","resources","codex.exe");if(File.Exists(f))return f;}}catch{}
   // Standard desktop users cannot enumerate WindowsApps, even when Codex is installed.
   // Use registered package names to probe the same installation without changing permissions.
   try{using(var packages=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")){
    if(packages!=null)foreach(string name in packages.GetSubKeyNames().Where(n=>System.Text.RegularExpressions.Regex.IsMatch(n,@"^OpenAI\.Codex_\d+\.\d+\.\d+\.\d+_x64__2p2nqsd0c76g0$")).OrderByDescending(n=>System.Version.Parse(n.Split('_')[1]))){string f=Path.Combine(apps,name,"app","resources","codex.exe");if(File.Exists(f))return f;}
   }}catch{}
   throw new FileNotFoundException("找不到 Codex CLI；請安裝或更新官方 Codex 桌面程式後重開 Sunday。");
  }
  // Dedicated configuration and OS credential store; never read or copy tokens.
  public static string Configuration(){return "approval_policy = \"never\"\napprovals_reviewer = \"user\"\ndefault_permissions = \"sunday-read\"\ncli_auth_credentials_store = \"keyring\"\nweb_search = \"disabled\"\nproject_doc_max_bytes = 0\n[history]\npersistence = \"none\"\n[shell_environment_policy]\ninherit = \"all\"\nexperimental_use_profile = false\n[features]\napps = false\nplugins = false\nhooks = false\nmemories = false\nshell_snapshot = false\nmulti_agent = false\nmulti_agent_v2 = false\nskip_host_skill_discovery = true\n[windows]\nsandbox = \"mxc\"\n[permissions.sunday-read.filesystem]\n\":minimal\" = \"read\"\n[permissions.sunday-read.filesystem.\":workspace_roots\"]\n\".\" = \"read\"\n[permissions.sunday-read.network]\nenabled = false\n[permissions.sunday-work.filesystem]\n\":minimal\" = \"read\"\n[permissions.sunday-work.filesystem.\":workspace_roots\"]\n\".\" = \"write\"\n\".codex\" = \"deny\"\n\".agents\" = \"deny\"\n\".git\" = \"deny\"\n[permissions.sunday-work.network]\nenabled = false\n";}
  public async Task Start(CancellationToken token){
   if(process!=null)return;SecureFiles.NoLinks(Home);Directory.CreateDirectory(Home);string dir=Path.Combine(Home,"Empty");Directory.CreateDirectory(dir);SecureFiles.NoLinks(dir);
   string cfg=Path.Combine(Home,"config.toml");File.WriteAllText(cfg,Configuration(),new UTF8Encoding(false));
   var psi=new ProcessStartInfo(FindCli(),"app-server --stdio"){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
   psi.EnvironmentVariables.Clear();foreach(string key in new[]{"SystemRoot","SystemDrive","WINDIR","ComSpec","PATH","PATHEXT","TEMP","TMP","USERPROFILE","LOCALAPPDATA","APPDATA","ProgramFiles","ProgramFiles(x86)","ProgramData","USERNAME","USERDOMAIN","HOMEDRIVE","HOMEPATH"}){string value=Environment.GetEnvironmentVariable(key);if(value!=null)psi.EnvironmentVariables[key]=value;}psi.EnvironmentVariables["CODEX_HOME"]=Home;
   process=Process.Start(psi);job=CreateJobObject(IntPtr.Zero,null);var info=new JobInfo();info.Basic.LimitFlags=0x2000;int size=Marshal.SizeOf(info);IntPtr data=Marshal.AllocHGlobal(size);
   try{Marshal.StructureToPtr(info,data,false);if(job==IntPtr.Zero||!SetInformationJobObject(job,9,data,(uint)size)||!AssignProcessToJobObject(job,process.Handle))throw new IOException("無法建立 Codex 工作程序生命週期隔離。");}catch{Dispose();throw;}finally{Marshal.FreeHGlobal(data);}
   Task.Run(()=>ReadLoop());Task.Run(()=>{try{while(process.StandardError.ReadLine()!=null){} }catch{}});
   try{var init=await Call("initialize",new{clientInfo=new{name="sunday",title="Sunday",version="0.3.0"},capabilities=new{experimentalApi=true}},token);Version=CodexJson.Text(init,"userAgent");Send(new{method="initialized",@params=new{}});}catch{Dispose();throw;}
  }
  public async Task<object> Call(string method,object parameters,CancellationToken token,int seconds=40){
   token.ThrowIfCancellationRequested();var waiter=new TaskCompletionSource<object>();string id;
   lock(gate){if(disposed||process==null)throw new IOException("Codex 連線已關閉，請重新連線。");id=(++next).ToString();pending.Add(id,waiter);}
   try{Send(new{id=id,method=method,@params=parameters});using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){limit.CancelAfter(TimeSpan.FromSeconds(seconds));using(limit.Token.Register(()=>waiter.TrySetCanceled())){try{return await waiter.Task;}catch(TaskCanceledException){token.ThrowIfCancellationRequested();throw new TimeoutException("Codex 回應逾時；未自動重試。");}}}}finally{lock(gate)pending.Remove(id);}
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
  public void Dispose(){lock(gate){if(disposed)return;disposed=true;try{if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}}catch{}try{if(process!=null&&!process.HasExited)process.Kill();}catch{}}Fail(new IOException("Codex 連線已關閉。"));}
  [StructLayout(LayoutKind.Sequential)]struct BasicLimits{public long User,Job;public uint LimitFlags;public UIntPtr Min,Max;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
  [StructLayout(LayoutKind.Sequential)]struct IoCounters{public ulong A,B,C,D,E,F;}
  [StructLayout(LayoutKind.Sequential)]struct JobInfo{public BasicLimits Basic;public IoCounters Io;public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr a,string b);
  [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr job,int kind,IntPtr data,uint length);
  [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
 }
}
