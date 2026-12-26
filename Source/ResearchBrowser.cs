#define TRACE
using System;using System.IO;using System.Linq;using System.Text;using System.Net;using System.Net.Http;using System.Net.WebSockets;using System.Threading;using System.Threading.Tasks;using System.Diagnostics;using System.Collections.Generic;using System.Runtime.InteropServices;
namespace WhaleDesk {
 public class WebLink {public string Title{get;set;}public string Url{get;set;}public override string ToString(){return Title+"\n"+Url;}}
 public class WebPage {public string Url{get;set;}public string Title{get;set;}public string Text{get;set;}public List<WebLink> Links{get;set;}public DateTime Retrieved{get;set;}public byte[] Screenshot{get;set;}public string EvidenceHash{get;set;}}
 public static class PublicWeb {
  public static Uri Url(string input){Uri u;if(input==null||input.Length>2500||!Uri.TryCreate(input,UriKind.Absolute,out u)||!(u.Scheme=="https"||u.Scheme=="http")||!u.IsDefaultPort||u.UserInfo.Length>0||u.HostNameType==UriHostNameType.Unknown||u.Host.IndexOf('.')<0||u.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".localhost",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".internal",StringComparison.OrdinalIgnoreCase))throw new IOException("只允許公開網站的標準 HTTP／HTTPS 網址。");IPAddress ip;if(IPAddress.TryParse(u.Host.Trim('[',']'),out ip)&&!PublicAddress(ip))throw new IOException("不允許存取本機或私人網路。");return u;}
  public static bool PublicAddress(IPAddress ip){if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();byte[] b=ip.GetAddressBytes();if(b.Length!=4)return b.Length==16&&(b[0]&0xe0)==0x20&&!(b[0]==0x20&&b[1]==1&&b[2]==0x0d&&b[3]==0xb8);return !(b[0]==0||b[0]==10||b[0]==127||b[0]>=224||b[0]==169&&b[1]==254||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&(b[1]==168||b[1]==0||b[1]==2)||b[0]==100&&b[1]>=64&&b[1]<=127||b[0]==198&&(b[1]==18||b[1]==19||b[1]==51)||b[0]==203&&b[1]==0&&b[2]==113);}
  public static async Task Check(string input,CancellationToken token){Uri uri=Url(input);token.ThrowIfCancellationRequested();var lookup=Dns.GetHostAddressesAsync(uri.DnsSafeHost);await Task.WhenAny(lookup,Task.Delay(6000,token));token.ThrowIfCancellationRequested();if(!lookup.IsCompleted)throw new IOException("網址 DNS 查詢逾時。");var addresses=await lookup;if(addresses.Length==0||addresses.Any(x=>!PublicAddress(x)))throw new IOException("網站解析到私人或保留網路，已拒絕。");}
  public static string SearchUrl(string query){if(String.IsNullOrWhiteSpace(query)||query.Length>300)throw new IOException("搜尋詞請限制在 1–300 字。");CodexTasks.CheckSecrets(query);return "https://www.google.com/search?q="+Uri.EscapeDataString(query)+"&hl=zh-TW";}
  public static string Parameter(Uri url,string name){foreach(string item in url.Query.TrimStart('?').Split('&')){var parts=item.Split(new[]{'='},2);if(Uri.UnescapeDataString(parts[0])==name)return parts.Length==2?Uri.UnescapeDataString(parts[1].Replace("+"," ")):"";}return "";}
  public static bool GoogleScriptPage(string value){Uri u;return Uri.TryCreate(value,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&(u.Host=="www.google.com"||u.Host=="google.com")&&(u.AbsolutePath=="/search"||u.AbsolutePath=="/httpservice/retry/enablejs");}
  public static bool IsGoogleSearch(string value){return GoogleScriptPage(value)&&new Uri(value).AbsolutePath=="/search";}
  public static string SearchQuery(string value){if(!IsGoogleSearch(value))throw new IOException("不是 Sunday 的 Google 搜尋網址。");string query=Parameter(new Uri(value),"q");SearchUrl(query);return query;}
  public static bool SearchSource(string value){try{Uri u=Url(value);return !new[]{"google.com","www.google.com","accounts.google.com","consent.google.com","support.google.com","policies.google.com","maps.google.com","www.googleadservices.com"}.Contains(u.Host)&&!u.Host.EndsWith(".googleadservices.com",StringComparison.OrdinalIgnoreCase);}catch{return false;}}
  public static void CheckSearch(WebPage page,string query){var tokens=new List<string>();foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(query??"",@"[A-Za-z0-9]{2,}|[\u4e00-\u9fff]{2,}")){string word=m.Value.ToLowerInvariant();if(new[]{"the","and","for","with","how","what","official","documentation","查詢","搜尋","請問"}.Contains(word))continue;if(word.Any(c=>c>127)&&word.Length>2){for(int i=0;i<word.Length-1;i++)tokens.Add(word.Substring(i,2));}else tokens.Add(word);}if(page.Links==null||page.Links.Count==0)throw new IOException("搜尋服務沒有回傳可讀結果，可能需要驗證或暫時限制。");if(tokens.Count==0)throw new IOException("請使用具體關鍵詞搜尋。");var relevant=page.Links.Where(x=>SearchSource(x.Url)&&tokens.Any(w=>((x.Title??"")+" "+Uri.UnescapeDataString(x.Url)).IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)).ToList();if(relevant.Count==0)throw new IOException("搜尋服務回傳的結果未包含查詢關鍵詞，已停止採用。請換關鍵詞或直接開啟已知來源網址。");page.Links=relevant;}
  public static string Unwrap(string value){try{var u=new Uri(value);if((u.Host=="www.google.com"||u.Host=="google.com")&&u.AbsolutePath=="/url"){string target=Parameter(u,"url");if(target.Length==0)target=Parameter(u,"q");return Url(target).AbsoluteUri;}if((u.Host.Equals("bing.com",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".bing.com",StringComparison.OrdinalIgnoreCase))&&u.AbsolutePath=="/ck/a"){string part=u.Query.TrimStart('?').Split('&').FirstOrDefault(x=>x.StartsWith("u="));if(part!=null){string b=Uri.UnescapeDataString(part.Substring(2));if(b.StartsWith("a1")){b=b.Substring(2).Replace('-','+').Replace('_','/');b=b.PadRight((b.Length+3)/4*4,'=');return Url(Encoding.UTF8.GetString(Convert.FromBase64String(b))).AbsoluteUri;}}}}catch{}return value;}
 }
 public sealed class ResearchBrowser:IDisposable {
  ClientWebSocket socket;Process process;IntPtr job;string profile;int next;readonly SemaphoreSlim writer=new SemaphoreSlim(1,1);readonly object gate=new object();readonly Dictionary<int,TaskCompletionSource<object>> requests=new Dictionary<int,TaskCompletionSource<object>>();readonly CancellationTokenSource life=new CancellationTokenSource();bool disposed;bool googleScripts;string mainFrame="";int documentStatus;string networkError="";
  bool jobAssigned;
  readonly string profileRoot;
  readonly TaskCompletionSource<bool> cleanup=new TaskCompletionSource<bool>();
  public Task<bool> Cleanup {get{return cleanup.Task;}}
  public ResearchBrowser():this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sunday/BrowserRuns")){}
  internal ResearchBrowser(string root){profileRoot=Path.GetFullPath(root);}
  public async Task Start(CancellationToken token){
   try{
    lock(gate){
     if(disposed)throw new ObjectDisposedException("ResearchBrowser");
     if(socket!=null)return;
     string edge=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Microsoft/Edge/Application/msedge.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Microsoft/Edge/Application/msedge.exe")}.FirstOrDefault(File.Exists);if(edge==null)throw new IOException("需要已安裝的 Microsoft Edge。");
     profile=SecureFiles.Inside(profileRoot,Guid.NewGuid().ToString("N"));
     Directory.CreateDirectory(profile);
     string[] args={"--headless=new","--disable-gpu","--no-first-run","--disable-extensions","--disable-sync","--disable-background-networking","--remote-debugging-address=127.0.0.1","--remote-debugging-port=0","--user-data-dir="+profile,"--window-size=1200,800","about:blank"};
     process=Process.Start(new ProcessStartInfo(edge,String.Join(" ",args.Select(SecureFiles.Quote))){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
     job=CreateJobObject(IntPtr.Zero,null);var info=new JobInfo();info.Basic.Flags=0x2000;IntPtr mem=Marshal.AllocHGlobal(Marshal.SizeOf(info));
     try{
      Marshal.StructureToPtr(info,mem,false);
      if(job==IntPtr.Zero||!SetInformationJobObject(job,9,mem,(uint)Marshal.SizeOf(info))||!AssignProcessToJobObject(job,process.Handle))throw new IOException("無法建立獨立瀏覽器程序群組。");
      jobAssigned=true;
     }finally{Marshal.FreeHGlobal(mem);}
    }
   string portfile=Path.Combine(profile,"DevToolsActivePort");for(int i=0;i<60&&!File.Exists(portfile);i++)await Task.Delay(100,token);if(!File.Exists(portfile))throw new IOException("Sunday 瀏覽器啟動逾時。");int port;if(!Int32.TryParse(File.ReadAllLines(portfile)[0],out port)||port<1024||port>65535)throw new IOException("瀏覽器連線埠無效。");object[] pages;using(var http=new HttpClient(new HttpClientHandler{UseProxy=false})){http.Timeout=TimeSpan.FromSeconds(5);pages=CodexJson.Array(SecureFiles.Json().DeserializeObject(await http.GetStringAsync("http://127.0.0.1:"+port+"/json/list")));}var page=pages.FirstOrDefault(x=>CodexJson.Text(x,"type")=="page"&&CodexJson.Text(x,"url")=="about:blank");if(page==null)throw new IOException("找不到 Sunday 的空白瀏覽頁。");var ws=new Uri(CodexJson.Text(page,"webSocketDebuggerUrl"));if(ws.Scheme!="ws"||ws.Host!="127.0.0.1"||ws.Port!=port)throw new IOException("瀏覽器端點不符。");socket=new ClientWebSocket();socket.Options.Proxy=null;await socket.ConnectAsync(ws,token);ConnectionWorker.Observe(Task.Run(()=>Pump()),"Browser pump");await Call("Page.enable",new{},token);await Call("Network.enable",new{},token);await Call("Network.setBypassServiceWorker",new{bypass=true},token);var frameTree=await Call("Page.getFrameTree",new{},token);mainFrame=CodexJson.Text(CodexJson.Get(CodexJson.Get(frameTree,"frameTree"),"frame"),"id");await Call("Emulation.setScriptExecutionDisabled",new{value=true},token);await Call("Page.setDownloadBehavior",new{behavior="deny"},token);await Call("Fetch.enable",new{patterns=new[]{new{urlPattern="*",requestStage="Request"}}},token);
   }catch{Dispose();throw;}
  }
  async Task Send(object data,CancellationToken token){byte[] bytes=Encoding.UTF8.GetBytes(SecureFiles.Json().Serialize(data));await writer.WaitAsync(token);try{await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,token);}finally{writer.Release();}}
  async Task<object> Call(string method,object p,CancellationToken token){token.ThrowIfCancellationRequested();var waiter=new TaskCompletionSource<object>();int id=Interlocked.Increment(ref next);lock(gate)requests[id]=waiter;try{await Send(new{id=id,method=method,@params=p},token);using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token,life.Token)){limit.CancelAfter(20000);using(limit.Token.Register(()=>waiter.TrySetCanceled()))return await waiter.Task;}}finally{lock(gate)requests.Remove(id);}}
  async Task Pump(){try{byte[] bytes=new byte[32768];while(!life.IsCancellationRequested){using(var message=new MemoryStream()){WebSocketReceiveResult r;do{r=await socket.ReceiveAsync(new ArraySegment<byte>(bytes),life.Token);if(r.MessageType==WebSocketMessageType.Close)throw new IOException("瀏覽器已關閉。");message.Write(bytes,0,r.Count);if(message.Length>12*1024*1024)throw new IOException("頁面訊息過大。");}while(!r.EndOfMessage);var obj=SecureFiles.Json().DeserializeObject(Encoding.UTF8.GetString(message.ToArray()));object raw=CodexJson.Get(obj,"id");if(raw!=null){TaskCompletionSource<object> waiter;lock(gate)requests.TryGetValue(Convert.ToInt32(raw),out waiter);if(waiter!=null){if(CodexJson.Get(obj,"error")!=null)waiter.TrySetException(new IOException("瀏覽器操作失敗："+CodexJson.Text(CodexJson.Get(obj,"error"),"message")));else waiter.TrySetResult(CodexJson.Get(obj,"result"));}}else{string method=CodexJson.Text(obj,"method");var p=CodexJson.Get(obj,"params");if(method=="Fetch.requestPaused")ConnectionWorker.Observe(Task.Run(()=>Filter(p)),"Browser filter");if(method=="Network.responseReceived"&&CodexJson.Text(p,"type")=="Document"&&CodexJson.Text(p,"frameId")==mainFrame){var response=CodexJson.Get(p,"response");documentStatus=Convert.ToInt32(CodexJson.Get(response,"status"));IPAddress ip;if(IPAddress.TryParse(CodexJson.Text(response,"remoteIPAddress"),out ip)&&!PublicWeb.PublicAddress(ip)){networkError="頁面來自私人網路，已停止讀取。";Dispose();}}}}}}catch(Exception e){lock(gate)foreach(var p in requests.Values)p.TrySetException(new IOException("瀏覽器連線中斷："+SecureFiles.Clip(e.Message,100)));}}
  async Task Filter(object p){bool allow=false;try{var request=CodexJson.Get(p,"request");string url=CodexJson.Text(request,"url");if(CodexJson.Text(request,"method")=="GET"){
    await PublicWeb.Check(url,life.Token);allow=true;
    if(CodexJson.Text(p,"resourceType")=="Document"){
     if(CodexJson.Text(p,"frameId")!=mainFrame)allow=false;
     else if(googleScripts&&!PublicWeb.GoogleScriptPage(url)){googleScripts=false;await Call("Emulation.setScriptExecutionDisabled",new{value=true},life.Token);}
    }
   }}catch{allow=false;}try{string id=CodexJson.Text(p,"requestId");await Call(allow?"Fetch.continueRequest":"Fetch.failRequest",allow?(object)new{requestId=id}:new{requestId=id,errorReason="BlockedByClient"},life.Token);}catch{}}
  async Task<object> Eval(string expression,CancellationToken token){var value=await Call("Runtime.evaluate",new{expression=expression,returnByValue=true,awaitPromise=false},token);if(CodexJson.Get(value,"exceptionDetails")!=null)throw new IOException("無法讀取目前頁面。");return CodexJson.Get(CodexJson.Get(value,"result"),"value");}
  public async Task<WebPage> Open(string url,Func<ActionReview,CancellationToken,Task<bool>> reviewer,CancellationToken token){var uri=PublicWeb.Url(url);if(PublicWeb.IsGoogleSearch(uri.AbsoluteUri))PublicWeb.SearchQuery(uri.AbsoluteUri);var review=new ActionReview("web","開啟公開網頁","Sunday 獨立瀏覽器將以 GET 讀取此網址。網頁是外部資料，不能授予本機權限。\n不使用你既有的瀏覽器登入狀態，不提交表單或下載檔案。Google 搜尋頁會啟用必要的 JavaScript；離開搜尋頁即停用。",uri.AbsoluteUri,ActionOrigin.UserInterface);var permit=await SafetyPolicy.Review(review,reviewer,token);permit.Consume(review);await PublicWeb.Check(uri.AbsoluteUri,token);await Start(token);googleScripts=PublicWeb.IsGoogleSearch(uri.AbsoluteUri);await Call("Emulation.setScriptExecutionDisabled",new{value=!googleScripts},token);documentStatus=0;networkError="";var navigation=await Call("Page.navigate",new{url=uri.AbsoluteUri},token);if(CodexJson.Text(navigation,"errorText").Length>0)throw new IOException("網頁導覽失敗："+CodexJson.Text(navigation,"errorText"));for(int i=0;i<35;i++){await Task.Delay(250,token);try{if(Convert.ToString(await Eval("document.readyState",token))=="complete")break;}catch(OperationCanceledException){throw;}catch{}}if(documentStatus==429&&PublicWeb.IsGoogleSearch(uri.AbsoluteUri))throw new IOException("Google 暫時限制自動搜尋（HTTP 429）。沒有繞過驗證或改用其他搜尋商；可稍後再試，或按「在瀏覽器開啟 Google」手動查看。");if(documentStatus>=400)throw new IOException("網站回應 HTTP "+documentStatus+"；未當作可靠研究來源。");if(networkError.Length>0)throw new IOException(networkError);if(PublicWeb.IsGoogleSearch(uri.AbsoluteUri)){for(int i=0;i<40;i++){token.ThrowIfCancellationRequested();bool ready=Convert.ToBoolean(await Eval("location.pathname.startsWith('/sorry') || !!document.querySelector('a h3, #captcha-form, form[action*=sorry]')",token));if(ready)break;await Task.Delay(250,token);}}var page=await Read(token);if(PublicWeb.IsGoogleSearch(uri.AbsoluteUri))PublicWeb.CheckSearch(page,PublicWeb.SearchQuery(uri.AbsoluteUri));return page;}
  public const string PageExtractionScript=@"(()=>{
   const google=(location.hostname==='www.google.com'||location.hostname==='google.com')&&location.pathname==='/search';
   const visible=e=>!!(e.offsetWidth||e.offsetHeight);
   const anchors=Array.from(document.querySelectorAll('a[href]')).filter(e=>visible(e)&&(!google||e.querySelector('h3'))).slice(0,60);
   const blocked=(location.hostname==='www.google.com'||location.hostname==='google.com')&&(location.pathname.startsWith('/sorry')||!!document.querySelector('#captcha-form,form[action*=sorry],iframe[src*=recaptcha]'));
   return {Url:location.href,Title:document.title,Text:(document.body?.innerText||'').slice(0,24000),Blocked:blocked,Links:anchors.map(e=>({Title:((google?e.querySelector('h3')?.innerText:'')||e.innerText||e.title||'連結').slice(0,180),Url:e.href}))};
  })()";
  public async Task<WebPage> Read(CancellationToken token){var obj=await Eval(PageExtractionScript,token);if(CodexJson.Get(obj,"Blocked") is bool&&(bool)CodexJson.Get(obj,"Blocked"))throw new IOException("Google 要求人工驗證或暫時限制搜尋，已停止，沒有繞過驗證。可稍後重試或直接閱讀已知公開網址。");var page=SecureFiles.Json().Deserialize<WebPage>(SecureFiles.Json().Serialize(obj));PublicWeb.Url(page.Url);page.Links=(page.Links??new List<WebLink>()).Where(x=>{try{x.Url=PublicWeb.Unwrap(x.Url);PublicWeb.Url(x.Url);return !PublicWeb.IsGoogleSearch(page.Url)||PublicWeb.SearchSource(x.Url);}catch{return false;}}).GroupBy(x=>x.Url).Select(x=>x.First()).Take(30).ToList();page.Retrieved=DateTime.UtcNow;page.EvidenceHash=SecureFiles.HashText(page.Url+"\n"+page.Text);page.Screenshot=Convert.FromBase64String(CodexJson.Text(await Call("Page.captureScreenshot",new{format="png",captureBeyondViewport=false},token),"data"));if(page.Screenshot.Length>8*1024*1024)throw new IOException("網頁預覽圖過大。");SecureFiles.Save(SecureFiles.Area("Data/WebResearch/"+page.EvidenceHash+".json"),new{page.Url,page.Title,page.Text,page.Retrieved,page.EvidenceHash,page.Links});return page;}
  public async Task<WebPage> Search(string query,Func<ActionReview,CancellationToken,Task<bool>> reviewer,CancellationToken token){var p=await Open(PublicWeb.SearchUrl(query),reviewer,token);PublicWeb.CheckSearch(p,query);return p;}
  public async Task<WebPage> Scroll(bool down,CancellationToken token){SafetyPolicy.Demand("read",ActionOrigin.UserInterface);await Eval(down?"window.scrollBy(0,650)":"window.scrollBy(0,-650)",token);return await Read(token);}
  static void Warn(string reason){
   try{Trace.TraceWarning("Browser cleanup: {0}",reason);}catch(Exception){}
  }
  public void Dispose(){
   lock(gate){if(disposed)return;disposed=true;}
   try{life.Cancel();}catch(Exception e){Warn(e.GetType().Name);}
   try{if(socket!=null)socket.Abort();}catch(Exception e){Warn(e.GetType().Name);}
   // Keep cleanup alive through normal application exit without blocking the UI.
   try{new Thread(FinishCleanup){Name="Browser cleanup",IsBackground=false}.Start();}
   catch(Exception e){Warn(e.GetType().Name);FinishCleanup();}
   lock(gate)foreach(var r in requests.Values.ToArray())r.TrySetCanceled();
  }
  void FinishCleanup(){
   bool ok=false;
   try{if(StopBrowser())ok=ClearProfile();}
   catch(Exception e){Warn(e.GetType().Name);}
   cleanup.TrySetResult(ok);
  }
  bool StopBrowser(){
   bool stopped=false,closed=true;
   using(process){
    try{
     bool terminating=jobAssigned&&TerminateJobObject(job,1);
     if(jobAssigned&&!terminating)Warn("job termination failed");
     if(process!=null){
      if(!terminating&&!process.HasExited)process.Kill();
      if(!process.WaitForExit(5000)){Warn("process timeout");return false;}
     }
     stopped=!jobAssigned||WaitForJob();
    }finally{
     if(job!=IntPtr.Zero&&!CloseHandle(job)){Warn("job close failed");closed=false;}
    }
   }
   return stopped&&closed;
  }
  bool WaitForJob(){
   var timer=Stopwatch.StartNew();
   while(timer.ElapsedMilliseconds<5000){
    Accounting info;
    if(!QueryInformationJobObject(job,1,out info,(uint)Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero)){
     Warn("job query failed");return false;
    }
    if(info.ActiveProcesses==0)return true;
    Thread.Sleep(50);
   }
   Warn("job timeout");return false;
  }
  bool ClearProfile(){
   if(String.IsNullOrEmpty(profile))return true;
   string id=Path.GetFileName(profile);Guid parsed;
   if(!Guid.TryParseExact(id,"N",out parsed)||!String.Equals(Path.GetFullPath(profile),SecureFiles.Inside(profileRoot,id),StringComparison.OrdinalIgnoreCase)){
    Warn("invalid profile path");return false;
   }
   const int attempts=6;
   for(int i=1;i<=attempts;i++){
    try{
     SecureFiles.DeleteTree(profileRoot,id);
     // Exists also returns false on access errors. Only accept confirmed absence.
     try{File.GetAttributes(profile);}
     catch(FileNotFoundException){return true;}
     catch(DirectoryNotFoundException){return true;}
     throw new IOException();
    }catch(Exception e){
     Warn("delete "+i+"/"+attempts+" "+e.GetType().Name);
     if(i==attempts||!(e is IOException||e is UnauthorizedAccessException))return false;
     Thread.Sleep(50<<(i-1));
    }
   }
   return false;
  }
  [StructLayout(LayoutKind.Sequential)]struct Accounting{
   public long User,Kernel,PeriodUser,PeriodKernel;
   public uint PageFaults,TotalProcesses,ActiveProcesses,TerminatedProcesses;
  }
  [DllImport("kernel32.dll")]static extern bool TerminateJobObject(IntPtr job,uint code);
  [DllImport("kernel32.dll")]static extern bool QueryInformationJobObject(IntPtr job,int kind,out Accounting info,uint size,IntPtr length);
  [StructLayout(LayoutKind.Sequential)]struct Basic{public long A,B;public uint Flags;public UIntPtr C,D;public uint E;public UIntPtr F;public uint G,H;}
  [StructLayout(LayoutKind.Sequential)]struct JobInfo{public Basic Basic;public ulong A,B,C,D,E,F;public UIntPtr G,H,I,J;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr a,string b);[DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr a,int b,IntPtr c,uint d);[DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr a,IntPtr b);[DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr a);
 }
}
