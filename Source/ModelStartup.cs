#define TRACE
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;

namespace WhaleDesk {
 public class LmsModel {public string identifier{get;set;} public string path{get;set;} public string type{get;set;} public string modelKey{get;set;}}
 public class LmsServer {public bool running{get;set;} public int port{get;set;}}
 public interface IStartupRuntime {
  Task<string> Run(string[] arguments,int timeoutSeconds,CancellationToken token);
  Task StartBackend(CancellationToken token);
  Task<bool> ApiHasModel(string endpoint,string identifier,CancellationToken token);
  Task Delay(int milliseconds,CancellationToken token);
 }
 internal enum LocalStatus { Offline, NotLoaded, Ready, TimedOut, Invalid }
 public class StartupRuntime:IStartupRuntime {
  readonly string cli=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".lmstudio","bin","lms.exe");
  public Task<string> Run(string[] args,int seconds,CancellationToken token){if(!File.Exists(cli))throw new FileNotFoundException("找不到 LM Studio 的 lms.exe，請先啟動或安裝 LM Studio。");return RunProcess(cli,args,seconds,token);}
  // Windows CommandLineToArgvW quoting; no cmd.exe / PowerShell / shell interpolation.
  public static string Quote(string value){if(value==null||value.IndexOf('\0')>=0)throw new ArgumentException("Invalid process argument");var b=new StringBuilder("\"");int slash=0;foreach(char c in value){if(c=='\\'){slash++;continue;}if(c=='\"')b.Append('\\',slash*2+1);else b.Append('\\',slash);b.Append(c);slash=0;}b.Append('\\',slash*2);b.Append('"');return b.ToString();}
  public static async Task<string> RunProcess(string exe,string[] arguments,int seconds,CancellationToken token){
   token.ThrowIfCancellationRequested();
   // Validate CancelAfter's millisecond range before starting a process we cannot time out.
   if(seconds<0||seconds>Int32.MaxValue/1000)throw new ArgumentOutOfRangeException("seconds");
   if(seconds==0)throw new TimeoutException("LM Studio 準備逾時。可按「重新連線」再試。");
   var psi=new ProcessStartInfo(exe,String.Join(" ",arguments.Select(Quote))){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};psi.EnvironmentVariables["NO_COLOR"]="1";
   using(var p=Process.Start(psi))using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
    limit.CancelAfter(seconds*1000);var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();var ended=new TaskCompletionSource<bool>();p.EnableRaisingEvents=true;p.Exited+=(s,e)=>ended.TrySetResult(true);if(p.HasExited)ended.TrySetResult(true);
    var completed=Task.WhenAll(ended.Task,output,errors);try{await Task.WhenAny(completed,Task.Delay(Timeout.Infinite,limit.Token));limit.Token.ThrowIfCancellationRequested();await completed;
     if(p.ExitCode!=0){string detail=errors.Result.Length>0?errors.Result:output.Result;detail=System.Text.RegularExpressions.Regex.Replace(detail,@"\x1B\[[0-?]*[ -/]*[@-~]","").Trim();throw new IOException("LM Studio："+detail.Substring(0,Math.Min(700,detail.Length)));}return output.Result.Trim().TrimStart('\uFEFF');
    }catch(OperationCanceledException){
     ObserveAfterCancellation(completed);
     TryStopCommand(()=>{if(!p.HasExited)p.Kill();});
     if(token.IsCancellationRequested)throw new OperationCanceledException(token);
     throw new TimeoutException("LM Studio 準備逾時。可按「重新連線」再試。");
    }
   }
  }
  internal static void ObserveAfterCancellation(Task completed){
   ConnectionWorker.Observe(completed,"LM Studio command cleanup");
  }
  internal static void TryStopCommand(Action stop){
   try{stop();}
   catch(Exception){
    // Cleanup must not replace the caller's cancellation or timeout.
    try{Trace.TraceWarning("{0}: {1}","LM Studio command","stop failed");}catch(Exception){}
   }
  }
  public async Task StartBackend(CancellationToken token){token.ThrowIfCancellationRequested();string[] candidates={Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"AMD","AI_Bundle","LMStudio","LM Studio","LM Studio.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","LM Studio","LM Studio.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"LM Studio","LM Studio.exe")};string app=candidates.FirstOrDefault(File.Exists);
   if(app!=null){using(var p=Process.Start(new ProcessStartInfo(app,"--run-as-service"){UseShellExecute=false,CreateNoWindow=true})){}return;}
   await Run(new[]{"daemon","up"},60,token);
  }
  public async Task<bool> ApiHasModel(string endpoint,string id,CancellationToken token){
   var state=await Probe(endpoint,id,token);
   if(state==LocalStatus.TimedOut)throw new TimeoutException("LM Studio 本機 API 回應逾時。");
   return state==LocalStatus.Ready;
  }
  internal static async Task<LocalStatus> Probe(string endpoint,string id,CancellationToken token,int milliseconds=4000){
   token.ThrowIfCancellationRequested();
   using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
    timeout.CancelAfter(milliseconds);
    try{
     if(id==LlamaServer.Alias)return await LlamaServer.Inspect(endpoint,timeout.Token)!=null?LocalStatus.Ready:LocalStatus.Offline;
     using(var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}))
     using(var response=await http.GetAsync(LocalClient.Base(endpoint)+"/v1/models",timeout.Token)){
      if(!response.IsSuccessStatusCode)return LocalStatus.Invalid;
      var root=Storage.Json().DeserializeObject(await response.Content.ReadAsStringAsync()) as Dictionary<string,object>;
      token.ThrowIfCancellationRequested();
      object value;
      if(root==null||!root.TryGetValue("data",out value)||!(value is object[]))return LocalStatus.Invalid;
      bool found=false;
      foreach(var item in (object[])value){
       var model=item as Dictionary<string,object>;
       object raw;
       if(model==null||!model.TryGetValue("id",out raw)||String.IsNullOrWhiteSpace(raw as string))return LocalStatus.Invalid;
       if((string)raw==id)found=true;
      }
      return found?LocalStatus.Ready:LocalStatus.NotLoaded;
     }
    }catch(OperationCanceledException){token.ThrowIfCancellationRequested();return LocalStatus.TimedOut;}
    catch(HttpRequestException){token.ThrowIfCancellationRequested();return timeout.IsCancellationRequested?LocalStatus.TimedOut:LocalStatus.Offline;}
    catch(ArgumentException){return LocalStatus.Invalid;}
    catch(InvalidOperationException){return LocalStatus.Invalid;}
   }
  }
  internal static string Label(LocalStatus state,string model){
   switch(state){
    case LocalStatus.Ready:return "● 本機已連線  ·  "+model;
    case LocalStatus.NotLoaded:return "○ 本機服務已連線，模型尚未就緒 · 可按重新連線";
    case LocalStatus.TimedOut:return "○ 本機模型回應逾時 · 請確認服務後重新連線";
    case LocalStatus.Invalid:return "○ 本機 API 回應異常 · 請檢查位址及驗證設定";
    case LocalStatus.Offline:return "○ 本機服務尚未連線 · 可按重新連線啟動模型";
    default:return "○ 本機連線狀態不明 · 請重新連線";
   }
  }
  public class ApiModels {public ApiModel[] data{get;set;}} public class ApiModel {public string id{get;set;}}
  public Task Delay(int milliseconds,CancellationToken token){return Task.Delay(milliseconds,token);}
 }
 public class ModelStartup {
  public const string Identifier="qwen3.5-35b-a3b-q3";
  public const string ModelPath="unsloth/Qwen3.5-35B-A3B-GGUF/Qwen3.5-35B-A3B-Q3_K_M.gguf";
  public const string ExecutorIdentifier="qwen3.5-9b-q4";
  public const string ExecutorPath="unsloth/Qwen3.5-9B-GGUF/Qwen3.5-9B-Q4_K_M.gguf";
  readonly IStartupRuntime runtime;
  public ModelStartup():this(new StartupRuntime()){} public ModelStartup(IStartupRuntime value){runtime=value;}
  static List<LmsModel> ParseModels(string value){var items=Storage.Json().Deserialize<List<LmsModel>>(value);if(items==null||items.Any(m=>m==null))throw new IOException("LM Studio 模型清單格式不正確。");return items;}
  static bool SamePath(string a,string b){return String.Equals((a??"").Replace('\\','/'),b,StringComparison.OrdinalIgnoreCase);}
  internal async Task<LocalStatus> CheckStatus(Settings settings,CancellationToken token){
   token.ThrowIfCancellationRequested();
   try{
    if(settings.Model==LlamaServer.Alias)return await StartupRuntime.Probe(settings.Endpoint,settings.Model,token);
    var listJson=await runtime.Run(new[]{"ps","--json"},12,token);
    token.ThrowIfCancellationRequested();
    List<LmsModel> models;
    try{models=ParseModels(listJson);}
    catch(ArgumentException){token.ThrowIfCancellationRequested();return LocalStatus.Offline;}
    catch(InvalidOperationException){token.ThrowIfCancellationRequested();return LocalStatus.Offline;}
    var state=runtime is StartupRuntime?await StartupRuntime.Probe(settings.Endpoint,settings.Model,token):
     await runtime.ApiHasModel(settings.Endpoint,settings.Model,token)?LocalStatus.Ready:LocalStatus.Offline;
    token.ThrowIfCancellationRequested();
    return state==LocalStatus.Ready&&!models.Any(m=>m.identifier==settings.Model&&(settings.Model!=ExecutorIdentifier||SamePath(m.path,ExecutorPath)))?LocalStatus.NotLoaded:state;
   }catch(OperationCanceledException){token.ThrowIfCancellationRequested();return LocalStatus.TimedOut;}
   catch(TimeoutException){token.ThrowIfCancellationRequested();return LocalStatus.TimedOut;}
   catch(IOException){token.ThrowIfCancellationRequested();return LocalStatus.Offline;}
  }
  public async Task<bool> IsReady(Settings settings,CancellationToken token){return await CheckStatus(settings,token)==LocalStatus.Ready;}
  public async Task Prepare(Settings settings,Action<string> progress,CancellationToken token){
   token.ThrowIfCancellationRequested();
   if(settings.Model==LlamaServer.Alias){
    progress("正在檢查 llama-server · "+LlamaServer.Endpoint);
    await LlamaServer.Ensure(settings.Endpoint,true,token,true);
    progress("模型已就緒，可以聊天");return;
   }
   try{await PrepareCore(settings,progress,token);}
   catch(TaskCanceledException ex){token.ThrowIfCancellationRequested();throw new TimeoutException("LM Studio 準備逾時。可按「重新連線」再試。",ex);}
  }
  async Task PrepareCore(Settings settings,Action<string> progress,CancellationToken token){
   string endpoint=LocalClient.Base(settings.Endpoint),id=settings.Model;string expected=id==ExecutorIdentifier?ExecutorPath:id==Identifier?ModelPath:null;string label=id==ExecutorIdentifier?"Qwen 9B Q4":"Qwen 35B Q3";var uri=new Uri(endpoint);if(String.IsNullOrWhiteSpace(id)||id.Length>200||id.Any(Char.IsControl))throw new IOException("請在設定填入有效的模型識別名稱。");
   if(endpoint==LlamaServer.Endpoint)throw new IOException("LM Studio 請改用原服務位址，例如 http://127.0.0.1:1234。");
   if(uri.Host!="127.0.0.1"&&uri.Host!="localhost")throw new IOException("自動啟動請使用 http://127.0.0.1 加上本機服務連接埠。");
   progress("正在檢查 LM Studio");List<LmsModel> loaded=null;
   try{loaded=ParseModels(await runtime.Run(new[]{"ps","--json"},12,token));}
   catch(OperationCanceledException){throw;}
   catch(FileNotFoundException){throw;}
   catch(Exception){
    token.ThrowIfCancellationRequested();
    try{Trace.TraceWarning("LM Studio startup: initial model check failed");}catch(Exception){}
   }
   if(loaded==null){
    token.ThrowIfCancellationRequested();
    progress("正在啟動 LM Studio");await runtime.StartBackend(token);
    for(int i=0;i<20&&loaded==null;i++){
     token.ThrowIfCancellationRequested();
     try{loaded=ParseModels(await runtime.Run(new[]{"ps","--json"},5,token));}
     catch(OperationCanceledException){throw;}
     catch(Exception){
      token.ThrowIfCancellationRequested();
      if(i==19)throw new IOException("LM Studio 尚未就緒，請開啟 LM Studio 後按「重新連線」。");
     }
     if(loaded==null)await runtime.Delay(1000,token);
    }
   }
   token.ThrowIfCancellationRequested();var selected=loaded.FirstOrDefault(m=>m.identifier==id);
   if(selected==null){
    if(id!=Identifier&&id!=ExecutorIdentifier)throw new IOException("此模型尚未配置自動載入。請先在 LM Studio 載入，或選擇 "+ExecutorIdentifier+" / "+Identifier+"。");
    var existing=loaded.FirstOrDefault(m=>SamePath(m.path,expected));if(existing!=null)throw new IOException("這個模型已用「"+existing.identifier+"」載入。請在設定選擇該名稱，避免重複載入。");
    progress("正在確認 "+label+" 模型檔案");var catalogJson=await runtime.Run(new[]{"ls","--json"},20,token);
    token.ThrowIfCancellationRequested();
    var catalog=ParseModels(catalogJson);var file=catalog.FirstOrDefault(m=>m.type=="llm"&&SamePath(m.path,expected));if(file==null)throw new FileNotFoundException("找不到已下載的 "+label+" 模型。請在 LM Studio 檢查模型資料夾。");
    if(String.IsNullOrWhiteSpace(file.modelKey)||catalog.Count(m=>m.modelKey==file.modelKey)!=1)throw new IOException("模型識別碼對應多個版本，請先在 LM Studio 載入指定的量化版本。");
    progress("正在載入 "+label+"，請稍候");await runtime.Run(new[]{"load",file.modelKey,"--identifier",id,"--context-length",id==ExecutorIdentifier?"8192":"4096","--parallel","1","--gpu",id==ExecutorIdentifier?"0.75":"0.35","--yes"},240,token);
    token.ThrowIfCancellationRequested();
    var loadedJson=await runtime.Run(new[]{"ps","--json"},15,token);
    token.ThrowIfCancellationRequested();
    loaded=ParseModels(loadedJson);selected=loaded.FirstOrDefault(m=>m.identifier==id);
    if(selected==null)throw new IOException("載入指令已結束，但模型尚未就緒。可按「重新連線」檢查。");
   }
   if((id==Identifier||id==ExecutorIdentifier)&&!SamePath(selected.path,expected))throw new IOException("目前模型識別名稱指向不同模型，請在 LM Studio 檢查後再連線。");
   token.ThrowIfCancellationRequested();progress("正在連接本機服務");
   if(!await runtime.ApiHasModel(endpoint,id,token)){
    var statusJson=await runtime.Run(new[]{"server","status","--json"},12,token);
    token.ThrowIfCancellationRequested();
    var status=Storage.Json().Deserialize<LmsServer>(statusJson);if(status==null)throw new IOException("無法確認本機服務狀態。");
    if(!status.running){progress("正在啟動本機 API");await runtime.Run(new[]{"server","start","--bind","127.0.0.1","--port",uri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)},30,token);}
    else if(status.port!=uri.Port)throw new IOException("LM Studio 目前使用連接埠 "+status.port+"，請在設定修改服務位址。");
    bool ready=false;
    for(int i=0;i<10;i++){
     if(i>0)await runtime.Delay(500,token);
     token.ThrowIfCancellationRequested();
     if(await runtime.ApiHasModel(endpoint,id,token)){ready=true;break;}
    }
    token.ThrowIfCancellationRequested();
    if(!ready)throw new IOException("模型已載入，但 API 尚未可用。請檢查 LM Studio 的服務位址或驗證設定，再按「重新連線」。");
   }
   token.ThrowIfCancellationRequested();progress("模型已就緒，可以聊天");
  }
 }
}
