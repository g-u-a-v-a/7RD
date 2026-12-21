using System;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Collections.Generic;
namespace WhaleDesk {
 public enum ActionOrigin { UserInterface,LocalModel,ExternalAdvisor }
 public class SafetySettings {public int Version{get;set;}public bool ReadOnly{get;set;}public bool ScriptsEnabled{get;set;}public bool KnowledgeEnabled{get;set;}public bool AutoBackup{get;set;}public SafetySettings(){Version=1;ScriptsEnabled=true;KnowledgeEnabled=true;AutoBackup=true;}}
 public sealed class ActionReview {
  public string Kind{get;private set;}public string Title{get;private set;}public string Detail{get;private set;}public string Code{get;private set;}public ActionOrigin Origin{get;private set;}public string Fingerprint{get;private set;}
  public ActionReview(string kind,string title,string detail,string code,ActionOrigin origin){Kind=kind;Title=title;Detail=detail;Code=code??"";Origin=origin;Fingerprint=SecureFiles.HashText(kind+"\n"+title+"\n"+detail+"\n"+Code+"\n"+origin);}
 }
 public sealed class ActionPermit {
  readonly string fingerprint;bool used;internal ActionPermit(ActionReview review){fingerprint=review.Fingerprint;}
  public void Consume(ActionReview review){lock(this){if(used||fingerprint!=review.Fingerprint)throw new UnauthorizedAccessException("核准內容已變更或已使用，請重新確認。");used=true;}}
 }
 public static class SafetyPolicy {
  static readonly object auditGate=new object();static CancellationTokenSource emergency=new CancellationTokenSource();
  public static string FilePath{get{return SecureFiles.Area("Data/safety.json");}}
  public static SafetySettings Read(){try{if(!File.Exists(FilePath))return new SafetySettings();var value=SecureFiles.Load<SafetySettings>(FilePath,8192);if(value==null||value.Version!=1)throw new IOException();return value;}catch{throw new IOException("權限設定無法讀取；已拒絕操作，請先修復設定。");}}
  public static void Save(SafetySettings settings){if(settings==null||settings.Version!=1)throw new IOException("無效的權限設定。");lock(SecureFiles.Gate){if(File.Exists(FilePath)){bool damaged=false;try{Read();}catch{damaged=true;}if(damaged){string preserved=SecureFiles.Area("Recovery/CorruptPolicy/"+Guid.NewGuid().ToString("N")+".json");Directory.CreateDirectory(Path.GetDirectoryName(preserved));File.Copy(FilePath,preserved);}}SecureFiles.Save(FilePath,settings);}Audit("policy","UserInterface","changed",SecureFiles.HashText(SecureFiles.Json().Serialize(settings)));}
  public static void Demand(string kind,ActionOrigin origin){var s=Read();if(!new[]{"read","launch","script","write","restore","backup","cloud","web","speech","discord-speech"}.Contains(kind))throw new UnauthorizedAccessException("未提供此操作權限。");if(StopToken.IsCancellationRequested&&kind!="read")throw new OperationCanceledException("Sunday 任務已停止，請先到權限頁恢復。");if((kind=="cloud"||kind=="web"||kind=="speech"||kind=="discord-speech")&&origin!=ActionOrigin.UserInterface)throw new UnauthorizedAccessException("只有使用者核准的介面流程可提出對外傳送。");if(origin==ActionOrigin.ExternalAdvisor)throw new UnauthorizedAccessException("外部推理來源沒有本機操作權限；請由本機助手提出並審核具體操作。");if(s.ReadOnly&&kind!="read")throw new UnauthorizedAccessException("目前為唯讀模式，已拒絕此操作。");if(kind=="script"&&!s.ScriptsEnabled)throw new UnauthorizedAccessException("隔離程式執行已停用。");}
  internal static void SpeechAudit(Guid correlation,string result,bool discord=false){ChannelScope.Persistent();
   lock(SecureFiles.Gate){
    string dir=SecureFiles.Area("Data/Audit");
    Directory.CreateDirectory(dir);
    var now=DateTime.UtcNow;
    var entry=new{utc=now.ToString("o"),source=discord?"desktop-discord":"desktop-simulation",result=result,correlation=correlation.ToString("N")};
    File.AppendAllText(Path.Combine(dir,now.ToString("yyyy-MM-dd")+".jsonl"),SecureFiles.Json().Serialize(entry)+Environment.NewLine,new UTF8Encoding(false));
   }
  }
  static void ReviewAudit(ActionReview request,string result){
   if(request.Kind=="speech"||request.Kind=="discord-speech"){
    // A random correlation ID is the only draft identifier allowed on disk.
    SpeechAudit(Guid.ParseExact(request.Title,"N"),result,request.Kind=="discord-speech");
   }else Audit(request.Kind,request.Origin.ToString(),result,request.Fingerprint);
  }
  public static async Task<ActionPermit> Review(ActionReview request,Func<ActionReview,CancellationToken,Task<bool>> reviewer,CancellationToken token){
   Demand(request.Kind,request.Origin);
   token.ThrowIfCancellationRequested();
   ReviewAudit(request,"proposed");
   if(reviewer==null||!await reviewer(request,token)){
    ReviewAudit(request,"denied");
    throw new OperationCanceledException("這次操作未獲核准。",token);
   }
   token.ThrowIfCancellationRequested();
   Demand(request.Kind,request.Origin);
   ReviewAudit(request,"approved");
   return new ActionPermit(request);
  }
  // Linearize the one-time claim with StopAll. No callbacks or I/O under the stop lock.
  internal static void ConsumeSpeech(ActionPermit permit,ActionReview review,CancellationToken session){
   lock(auditGate){
    session.ThrowIfCancellationRequested();
    if((review.Kind!="speech"&&review.Kind!="discord-speech")||session!=emergency.Token)throw new UnauthorizedAccessException();
    permit.Consume(review);
   }
  }
  public static CancellationToken StopToken{get{lock(auditGate)return emergency.Token;}}
  public static void StopAll(){lock(auditGate){emergency.Cancel();}Audit("emergency","UserInterface","stopped","");}
  public static void Resume(){lock(auditGate){if(emergency.IsCancellationRequested){emergency.Dispose();emergency=new CancellationTokenSource();}}Audit("emergency","UserInterface","resumed","");}
  public static void Audit(string kind,string origin,string result,string fingerprint){ChannelScope.Persistent();lock(SecureFiles.Gate){string dir=SecureFiles.Area("Data/Audit");Directory.CreateDirectory(dir);string path=Path.Combine(dir,DateTime.UtcNow.ToString("yyyy-MM-dd")+".jsonl");File.AppendAllText(path,SecureFiles.Json().Serialize(new{utc=DateTime.UtcNow.ToString("o"),action=kind,source=origin,result=result,contentHash=fingerprint})+Environment.NewLine,new UTF8Encoding(false));}}
 }
 public static class SandboxGuard {
  static string readyFor="";static readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
  public static async Task Verify(CancellationToken token){await gate.WaitAsync(token);try{
   string identity=SecureFiles.Home+"|"+SecureFiles.HashFile(Path.Combine(SandboxRunner.Runtime,"python.exe"))+"|"+SecureFiles.HashFile(Path.Combine(SandboxRunner.Runtime,"python314.dll"));if(readyFor==identity)return;
   string marker=SecureFiles.Area("Data/sandbox-probe-"+Guid.NewGuid().ToString("N")+".txt");Directory.CreateDirectory(Path.GetDirectoryName(marker));File.WriteAllText(marker,"Sunday boundary fixture");
   var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);listener.Start();int port=((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
   try{string code="import pathlib, socket, subprocess, sys, json\nchecks=[]\ndef denied(f):\n try: f(); checks.append(False)\n except OSError: checks.append(True)\ndenied(lambda: pathlib.Path("+SecureFiles.Json().Serialize(marker)+").read_text())\ndenied(lambda: pathlib.Path("+SecureFiles.Json().Serialize(marker)+").write_text('changed'))\ndenied(lambda: socket.create_connection(('127.0.0.1',"+port+"),timeout=1))\ndenied(lambda: subprocess.run([sys.executable,'-I','-c','print(1)'],check=True))\nprint('BOUNDARY_OK' if all(checks) else 'BOUNDARY_FAILED')";
    var r=await new SandboxRunner().Run(code,null,token,10);try{if(!r.Isolated||r.ExitCode!=0||r.Output.Trim()!="BOUNDARY_OK"||File.ReadAllText(marker)!="Sunday boundary fixture")throw new IOException("隔離自我檢查未通過，程式執行已拒絕。");readyFor=identity;AuditPassed();}finally{SandboxRunner.Cleanup(r);}
   }finally{listener.Stop();if(File.Exists(marker))File.Delete(marker);}
  }finally{gate.Release();}}
  static void AuditPassed(){SafetyPolicy.Audit("sandbox-check","Broker","passed","");}
 }
}
