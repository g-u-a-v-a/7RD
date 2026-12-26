using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 internal static class LlamaServer {
  internal const string Alias="qwen3.5-4b-q4", Endpoint="http://127.0.0.1:17872";
  const string Folder=@"C:\Experiments\DSH-Whale\models\qwen35-4b";
  static readonly SemaphoreSlim gate=new SemaphoreSlim(1);
  static readonly object lifetime=new object();
  static Process owned;
  static bool closing;
  const int MaxLaunches=3; // Initial launch plus two recoveries per explicit connection.
  static int attempts;
  static LlamaServer(){
   AppDomain.CurrentDomain.ProcessExit+=delegate{lock(lifetime){closing=true;StopOwned();}};
  }
  internal static string FindBackend(string root){
   if(Directory.Exists(root)){
    var candidates=Directory.GetDirectories(root,"llama.cpp-win-x86_64-vulkan-*")
     .Select(dir=>new{Exe=Path.Combine(dir,"llama-server.exe"),Version=BackendVersion(dir)})
     .Where(x=>File.Exists(x.Exe)).OrderByDescending(x=>x.Version).ThenByDescending(x=>File.GetLastWriteTimeUtc(x.Exe));
    var latest=candidates.FirstOrDefault();
    if(latest!=null)return latest.Exe;
   }
   throw new FileNotFoundException("找不到 Vulkan 版 llama-server.exe，請檢查 LM Studio 後端目錄 "+root);
  }
  static Version BackendVersion(string dir){
   Version v;
   return Version.TryParse(Regex.Match(Path.GetFileName(dir),@"\d+(?:\.\d+){1,3}$").Value,out v)?v:new Version();
  }
  static string FileArgument(string name){
   string path=Path.Combine(Folder,name);
   if(!File.Exists(path))throw new FileNotFoundException("找不到 4B 模型檔案，請確認 "+path);
   return "\""+path+"\"";
  }
  static Process Launch(){
   string exe=FindBackend(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".lmstudio","extensions","backends"));
   string args="-m "+FileArgument("Qwen3.5-4B-Q4_K_M.gguf")+" --mmproj "+FileArgument("mmproj-F16.gguf")+
    " --no-mmproj-offload -ngl 99 -c 32768 -fa on -ctk q8_0 -ctv q8_0 -np 1 --jinja --host 127.0.0.1 --port "+new Uri(Endpoint).Port+" --alias "+Alias;
   lock(lifetime){
    if(closing)throw new OperationCanceledException();
    return owned=Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true});
   }
  }
  internal static void StopOwned(){
   lock(lifetime){
    if(owned==null)return;
    if(!owned.HasExited){
     try{owned.Kill();}catch(InvalidOperationException){if(!owned.HasExited)throw;}
     owned.WaitForExit(1500);
    }
    owned.Dispose();owned=null;
   }
  }
  internal sealed class Props {
   public string model_alias{get;set;}
   public Modalities modalities{get;set;}
   public Generation default_generation_settings{get;set;}
   internal int Context {get{return default_generation_settings==null?0:default_generation_settings.n_ctx;}}
  }
  internal sealed class Generation {public int n_ctx{get;set;}}
  internal sealed class Modalities {public bool vision{get;set;}}
  internal sealed class Health {public string status{get;set;}}
  // Background consumers only inspect an already loaded model. They must never trigger a load.
  internal static object DirectRequest(string instruction,string input,int limit){
   return new{model=Alias,messages=new[]{new{role="system",content=instruction},new{role="user",content=input}},
    reasoning_effort="none",chat_template_kwargs=new{enable_thinking=false},temperature=0,max_tokens=limit,stream=false};
  }
  internal class Completion {
   public sealed class Message {public string content{get;set;}}
   public sealed class Choice {public string finish_reason{get;set;} public Message message{get;set;}}
   public sealed class Usage {public int prompt_tokens{get;set;} public int completion_tokens{get;set;}}
   public string model{get;set;} public Choice[] choices{get;set;} public Usage usage{get;set;}
   internal string Text(){
    var choice=choices!=null&&choices.Length==1?choices[0]:null;
    return model==Alias&&choice!=null&&choice.finish_reason=="stop"&&choice.message!=null&&usage!=null?choice.message.content:null;
   }
  }
  static bool Listening(){
   return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
    .Any(e=>e.Port==new Uri(Endpoint).Port&&(e.Address.Equals(IPAddress.Loopback)||e.Address.Equals(IPAddress.Any)||e.Address.Equals(IPAddress.IPv6Any)));
  }
  static async Task<T> Get<T>(HttpClient http,string path,CancellationToken token){
   using(var response=await http.GetAsync(Endpoint+path,token).ConfigureAwait(false)){
    response.EnsureSuccessStatusCode();
    return Storage.Json().Deserialize<T>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
   }
  }
  internal static async Task<Props> Inspect(string endpoint,CancellationToken token){
   token.ThrowIfCancellationRequested();
   if(LocalClient.Base(endpoint)!=Endpoint)throw new IOException(Alias+" 請使用 "+Endpoint);
   if(!Listening())return null;
   try{
    using(var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false})){
     http.Timeout=TimeSpan.FromSeconds(3);
     http.MaxResponseContentBufferSize=1024*1024;
     var health=await Get<Health>(http,"/health",token).ConfigureAwait(false);
     if(health==null||health.status!="ok")return null;
     var props=await Get<Props>(http,"/props",token).ConfigureAwait(false);
     return props!=null&&props.model_alias==Alias?props:null;
    }
   }catch(OperationCanceledException){token.ThrowIfCancellationRequested();return null;}
   catch(HttpRequestException){return null;}
   catch(ArgumentException){return null;}
   catch(InvalidOperationException){return null;}
  }
  // Recover on demand, before sending a request. Never replay a partial chat or tool call.
  internal static async Task<Props> Ensure(string endpoint,bool auto,CancellationToken token,bool manual=false){
   await gate.WaitAsync(token).ConfigureAwait(false);
   try{
    if(manual)attempts=owned!=null&&!owned.HasExited?1:0;
    var props=await Inspect(endpoint,token).ConfigureAwait(false);
    if(props!=null)return props;
    if(Listening())throw new IOException(Endpoint+" 已被占用或服務未就緒，無法確認健康的 "+Alias+"。請檢查占用程式。");
    if(!auto&&owned==null)throw new IOException("llama-server 尚未啟動，請按「載入模型並連線」。");
    if(owned!=null){
     if(!owned.HasExited)throw new IOException("llama-server 尚未開始監聽，請稍後再試。");
     StopOwned();
    }
    if(attempts>=MaxLaunches)throw new IOException("llama-server 已達重啟上限，請檢查 GPU 記憶體後按「重新連線」。");
    if(attempts>0){
     await Task.Delay(500*attempts,token).ConfigureAwait(false);
     props=await Inspect(endpoint,token).ConfigureAwait(false);
     if(props!=null)return props;
     if(Listening())throw new IOException(Endpoint+" 已被占用，無法重啟 llama-server。");
    }
    token.ThrowIfCancellationRequested();
    var child=Launch();
    attempts++;
    try{
     var watch=Stopwatch.StartNew();
     while(watch.Elapsed<TimeSpan.FromSeconds(120)){
      if(child.HasExited)throw new IOException("llama-server 啟動失敗，結束碼 "+child.ExitCode+"。請檢查連接埠、Vulkan 與模型檔案。");
      props=await Inspect(endpoint,token).ConfigureAwait(false);
      if(props!=null&&!child.HasExited)return props;
      await Task.Delay(300,token).ConfigureAwait(false);
     }
     throw new TimeoutException("llama-server 兩分鐘內未就緒，請檢查 "+Endpoint+" 與 GPU 記憶體。");
    }catch{StopOwned();throw;}
   }finally{gate.Release();}
  }
 }
}
