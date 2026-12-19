using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

class HardeningTests {
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS "+name);
 }
 static string Key(string version,string arch,string publisher="abcdef0123456"){
  return "OpenAI.Codex_"+version+"_"+arch+"__"+publisher;
 }
 static void RegionalFormats(){
  var thread=Thread.CurrentThread;
  var saved=thread.CurrentCulture;
  try{
   foreach(string region in new[]{"zh-TW","tr-TR","th-TH"}){
    var culture=new System.Globalization.CultureInfo(region,false);
    culture.DateTimeFormat.TimeSeparator=".";
    culture.DateTimeFormat.DateSeparator="/";
    culture.NumberFormat.NumberDecimalSeparator=",";
    thread.CurrentCulture=culture;
    var old=Key("9.1.0.0","x64").ToLowerInvariant();
    var recent=Key("10.1.0.0","X64").ToUpperInvariant();
    Check(CodexConnection.PackageNames(new[]{old,recent},"AMD64").SequenceEqual(new[]{recent,old}),"package matching and numeric order independent of culture "+region);
    var history=new DiagnosticHistory();
    history.Enable(true);
    var midnight=new DateTime(2027,1,1);
    history.Record(midnight.AddSeconds(-1),LoadState.Timeout);
    history.Record(midnight,LoadState.Loaded);
    Check(history.Display().Contains("2026-12-31 23:59:59")&&history.Display().Contains("2027-01-01 00:00:00"),"diagnostic dates retain Gregorian year and separators "+region);
    var report=new ConnectionDiagnostics();
    report.Record("fixture",midnight.AddSeconds(3));
    Check(report.Open(()=>null).Contains("2027-01-01 00:00:03"),"last check uses the same timestamp format "+region);
    var capacity=new MonitorCapacity(1073741824,536870912);
    Check(capacity.Percent==50&&capacity.RamText=="0,5 / 1,0 GB"&&capacity.DiskText=="剩餘 0,5 GB","monitor capacity honors decimal separator "+region);
   }
  }finally{thread.CurrentCulture=saved;}
 }
 static void Registry(){
  var x=Key("26.9.0.0","x64");
  var newer=Key("26.10.0.0","x64","different1234");
  using(var listener=new WarningCapture()){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    var both=CodexConnection.DiscoverPackages(()=>new[]{x},()=>new[]{newer});
    Check(both.SequenceEqual(new[]{x,newer}),"both package sources contribute in original order");
    Check(CodexConnection.DiscoverPackages(()=>new string[0],()=>new string[0]).Count==0&&!listener.Received.Task.IsCompleted,"empty package lists are not read failures");
    foreach(Exception failure in new Exception[]{new UnreadableMessage(),new UnauthorizedAccessException("private"),new System.Security.SecurityException("private")}){
     var fromDirectory=CodexConnection.DiscoverPackages(()=>{throw failure;},()=>new[]{newer});
     var fromRegistry=CodexConnection.DiscoverPackages(()=>new[]{x},()=>{throw failure;});
     Check(fromDirectory.Single()==newer&&fromRegistry.Single()==x&&!listener.Received.Task.IsCompleted,"package fallback remains silent: "+failure.GetType().Name);
    }
    var missing=CodexConnection.DiscoverPackages(()=>{throw new UnauthorizedAccessException("private");},()=>{throw new UnreadableMessage();});
    Check(missing.Count==0&&listener.Received.Task.IsCompleted&&listener.Received.Task.Result=="Codex CLI search: package sources unavailable","double discovery failure exposes no account or path details");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
  var arm=Key("26.11.0.0","arm64");
  var neutral=Key("24.0.0.0","neutral");
  var small=Key("25.0.0.0","x86");
  var all=new[]{null,"",x,newer,arm,small,neutral,x.ToLowerInvariant()};
  Check(CodexConnection.PackageNames(all,"AMD64").SequenceEqual(new[]{newer,x,neutral,small}),"numeric versions and alternative publishers");
  Check(CodexConnection.PackageNames(all,"ARM64").SequenceEqual(new[]{arm,neutral,newer,x,small}),"ARM64 native first");
  Check(CodexConnection.PackageNames(all,"x86").SequenceEqual(new[]{small,neutral}),"x86 excludes incompatible binaries");
  Check(CodexConnection.PackageNames(all,"unknown").Single()==neutral,"unknown native architecture");
  Check(!CodexConnection.PackageNames(null,"x64").Any(),"missing registry");
  var mixed=Key("1.2.3.4","X64").Replace("OpenAI.Codex","oPeNaI.CoDeX");
  var same=new[]{Key("1.2.3.4","x86"),mixed,Key("1.2.3.4","neutral"),Key("1.2.3.4","ARM64")};
  Check(CodexConnection.PackageNames(same,"aRm64").SequenceEqual(same.Reverse()),"equal versions prioritize native then neutral then emulation");
  Check(CodexConnection.PackageNames(same,"AMD64").SequenceEqual(new[]{mixed,same[2],same[0]}),"mixed case and same version on AMD64");
  var max=Key("65535.65535.65535.65535","ARM64");
  var zero=Key("0.0.0.0","arm64");
  Check(CodexConnection.PackageNames(new[]{zero,max,max.ToLowerInvariant()},"arm64").SequenceEqual(new[]{max,zero}),"version endpoints and case-insensitive duplicate keys");
  foreach(var version in new[]{"65536.0.0.0","0.0.65536.0","0.0.0.65536"})
   Check(!CodexConnection.PackageNames(new[]{Key(version,"arm64")},"arm64").Any(),"reject overflow "+version);
  Check(CodexConnection.PackageNames(new[]{x,neutral,small},"arm64").SequenceEqual(new[]{neutral,x,small}),"ARM64 fallback without native package");
  Check(!CodexConnection.PackageNames(new[]{x,arm,small},null).Any(),"unknown architecture without neutral package");
  var malformed=new[]{x+"\n",x+@"\..\other",x+".tmp","X"+x,x.Replace("OpenAI.","OpenAIx"),Key("1.2.3","x64"),
   Key("1.65536.0.0","x64"),Key("1.2.3.4.5","x64"),Key("1.2.3.4","anything"),Key("1.2.3.4","x64","short"),
   Key("1.2.3.4","x64","path/abcdefgh"),x.Replace("__","_asset_"),x.Replace("Codex","Tools")};
  foreach(string value in malformed)Check(!CodexConnection.PackageNames(new[]{value},"x64").Any(),"reject malformed package "+Array.IndexOf(malformed,value));
  Check(!CodexConnection.SignedCli(typeof(HardeningTests).Assembly.Location),"reject unsigned binary");
 }
 static async Task Http(){
  var server=new TcpListener(IPAddress.Loopback,0);server.Start();
  var url="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
  try{
   foreach(var status in new[]{LocalStatus.Ready,LocalStatus.NotLoaded,LocalStatus.Invalid}){
    var serve=DiarySummaryTests.Serve(server,status==LocalStatus.Ready?"{\"data\":[{\"id\":\"qwen\"}]}":status==LocalStatus.NotLoaded?"{\"data\":[]}":"{}");
    Check(await StartupRuntime.Probe(url,"qwen",CancellationToken.None)==status,"loopback "+status);
    await serve;
   }
   foreach(var body in new[]{"{","null","[]","{\"data\":null}","{\"data\":{}}","{\"data\":[null]}",
    "{\"data\":[{}]}","{\"data\":[{\"id\":null}]}","{\"data\":[{\"id\":123}]}","{\"data\":[{\"id\":\"123\"},{\"id\":\" \"}]}"}){
    var serve=DiarySummaryTests.Serve(server,body);
    Check(await StartupRuntime.Probe(url,"123",CancellationToken.None)==LocalStatus.Invalid,"invalid model response "+body);
    await serve;
   }
   const string native="{\"models\":[{\"key\":\"vendor/q\",\"loaded_instances\":[{\"id\":\"q\"}]},{\"key\":\"other\",\"loaded_instances\":[]}]}";
   var get=DiarySummaryTests.Serve(server,native);
   Check(await ManualDiagnostics.Read(url,"q")==LoadState.Loaded,"loaded by instance ID");
   Check((await get)=="GET /api/v1/models HTTP/1.1\n","single read-only native list GET without body");
   Check(ManualDiagnostics.Parse(native,"vendor/q")==LoadState.Loaded,"loaded by model key");
   Check(ManualDiagnostics.Parse(native,"other")==LoadState.Unloaded,"installed without instances");
   Check(ManualDiagnostics.Parse(native,"absent")==LoadState.Missing,"missing model distinct from unloaded");
   Check(ManualDiagnostics.Parse("{}", "q")==LoadState.Unknown,"unsupported API cannot imply unloaded");
   Check(ManualDiagnostics.Parse(native," ")==LoadState.Unknown,"native parser rejects blank selection");
   const string alias="{\"key\":\"vendor/model\",\"loaded_instances\":[{\"id\":\"q\"}]}";
   const string idle="{\"key\":\"q\",\"loaded_instances\":[]}";
   foreach(var rows in new[]{alias+","+idle,idle+","+alias})
    Check(ManualDiagnostics.Parse("{\"models\":["+rows+"]}","q")==LoadState.Loaded,"instance evidence survives an unloaded key in either order");
   foreach(var invalidRow in new[]{"42","{}","{\"key\":\" \",\"loaded_instances\":[]}","{\"key\":\"q\",\"loaded_instances\":null}",
    "{\"key\":\"other\",\"loaded_instances\":[null]}","{\"key\":\"other\",\"loaded_instances\":[{\"id\":false}]}"}){
    Check(ManualDiagnostics.Parse("{\"models\":["+alias+","+invalidRow+"]}","q")==LoadState.Unknown,"malformed trailing native row invalidates earlier match: "+invalidRow);
   }
   Check(ManualDiagnostics.Parse("{\"models\":[{\"key\":\"q\",\"loaded_instances\":[{}]}]}","q")==LoadState.Unknown,"malformed instance");
   var invalid=DiarySummaryTests.Serve(server,"{");
   Check(await ManualDiagnostics.Read(url,"q")==LoadState.Unknown,"malformed JSON isolated");await invalid;
   var redirect=DiarySummaryTests.Serve(server,"",url+"/other");
   Check(await ManualDiagnostics.Read(url,"q",500)==LoadState.Unavailable,"no redirect follow");await redirect;
   var redirectedList=DiarySummaryTests.Serve(server,"{\"data\":[{\"id\":\"qwen\"}]}",url+"/other");
   Check(await StartupRuntime.Probe(url,"qwen",CancellationToken.None,1500)==LocalStatus.Invalid,"redirect body cannot establish readiness");
   await redirectedList;
   Check(!server.Pending(),"startup probe does not follow redirect");
   Check(await ManualDiagnostics.Read("https://example.invalid","q")==LoadState.Unknown&&!server.Pending(),"reject remote diagnostics");
   foreach(string address in new[]{url+"/chat",url+"?token=fixture",url+"#private",url.Replace("://","://user:fixture@"),url.Replace("http:","https:")})
    Check(await ManualDiagnostics.Read(address,"q",300)==LoadState.Unknown&&!server.Pending(),"unsafe endpoint rejected before network access");
   Check(await ManualDiagnostics.Read(url," ",300)==LoadState.Unknown&&!server.Pending(),"blank selection does not query models");
   foreach(string payload in new[]{"null","{\"models\":{}}","{\"models\":[null]}","{\"models\":[{\"key\":\"q\"}]}","{\"models\":[{\"key\":\"q\",\"loaded_instances\":[{\"id\":1}]}]}","{\"models\":[{\"key\":\"q\",\"loaded_instances\":[{\"id\":\"q\"}]},null]}"})
    Check(ManualDiagnostics.Parse(payload,"q")==LoadState.Unknown,"invalid native list cannot produce partial status");
   Check(ManualDiagnostics.Parse("{\"models\":[]}","q")==LoadState.Missing,"valid empty native list");
   Check(ManualDiagnostics.Parse(native,"Q")==LoadState.Missing,"model identifiers remain case sensitive");
   var slow=ManualDiagnostics.Read(url,"q",200);
   using(var silent=await server.AcceptTcpClientAsync())Check(await slow==LoadState.Timeout,"manual diagnostics bounded");
   using(var stopped=new CancellationTokenSource()){
    stopped.Cancel();
    bool cancelled=false;
    try{await StartupRuntime.Probe(url,"qwen",stopped.Token);}
    catch(OperationCanceledException e){cancelled=e.CancellationToken==stopped.Token;}
    Check(cancelled&&!server.Pending(),"pre-cancelled probe preserves caller token without opening a connection");
   }
   const string models="{\"data\":[{\"id\":\"qwen-large\"},{\"id\":\"qwen\"}]}";
   foreach(var requested in new[]{"qwen","QWEN","qwen-l"}){
    var serve=DiarySummaryTests.Serve(server,models);
    var expected=requested=="qwen"?LocalStatus.Ready:LocalStatus.NotLoaded;
    Check(await StartupRuntime.Probe(url,requested,CancellationToken.None)==expected,"exact model selection "+requested);
    await serve;
   }
   var recovery=DiarySummaryTests.Serve(server,"{\"data\":[{\"id\":\"123\"}]}");
   Check(await StartupRuntime.Probe(url,"123",CancellationToken.None)==LocalStatus.Ready,"valid response after invalid list");
   await recovery;
   var timeout=StartupRuntime.Probe(url,"qwen",CancellationToken.None,150);
   using(var wait=await server.AcceptTcpClientAsync()){
    Check(await timeout==LocalStatus.TimedOut,"silent HTTP server times out");
   }
   using(var stop=new CancellationTokenSource()){
    var p=StartupRuntime.Probe(url,"qwen",stop.Token);
    using(var wait=await server.AcceptTcpClientAsync()){
     stop.Cancel();bool cancelled=false;
     try{await p;}catch(OperationCanceledException){cancelled=true;}
     Check(cancelled,"caller cancellation preserved");
    }
   }
   var retry=DiarySummaryTests.Serve(server,"{\"data\":[{\"id\":\"qwen\"}]}");
   Check(await StartupRuntime.Probe(url,"qwen",CancellationToken.None)==LocalStatus.Ready,"fresh probe recovers after timeout and cancellation");
   await retry;
  }finally{server.Stop();}
  Check(await ManualDiagnostics.Read(url,"q",12000)==LoadState.Unavailable,"offline native API leaves load state undetermined");
  var offline=await StartupRuntime.Probe(url,"qwen",CancellationToken.None,12000);
  Check(offline==LocalStatus.Offline,"offline API "+offline);
  var label=StartupRuntime.Label(offline,"qwen");
  Check(label.Contains("尚未連線")&&label.Contains("重新連線"),"offline status offers reconnect");
  Check(StartupRuntime.Label((LocalStatus)999,"qwen").Contains("狀態不明"),"unknown status distinct from offline");
  Check(StartupRuntime.Label(LocalStatus.NotLoaded,"qwen").Contains("尚未就緒"),"connected but not loaded");
  Check(StartupRuntime.Label(LocalStatus.TimedOut,"qwen").Contains("逾時"),"timeout status");
  var task=new TaskCompletionSource<string>();task.SetCanceled();
  bool translated=false;
  try{await LocalClient.WithModelTimeout(task.Task,CancellationToken.None);}
  catch(TimeoutException ex){translated=ex.InnerException is TaskCanceledException&&ex.Message.Contains("LM Studio");}
  Check(translated,"TaskCanceledException timeout");
  bool caller=false;
  try{await LocalClient.WithModelTimeout(task.Task,new CancellationToken(true));}
  catch(OperationCanceledException){caller=true;}
  Check(caller,"explicit cancellation is not timeout");
 }
 sealed class BrokenListener:System.Diagnostics.TraceListener {
  internal int Attempts;
  public override void Write(string message){Attempts++;throw new IOException("fixture listener unavailable");}
  public override void WriteLine(string message){Write(message);}
  public override void TraceEvent(System.Diagnostics.TraceEventCache cache,string source,System.Diagnostics.TraceEventType type,int id,string format,params object[] args){
   Write(format);
  }
 }
 static void BrokenDiagnostics(){
  using(var listener=new BrokenListener()){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    int stops=0;
    StartupRuntime.TryStopCommand(()=>{stops++;throw new UnreadableMessage();});
    Check(stops==1&&listener.Attempts==1,"broken Trace listener cannot cause a second LM command stop");
    CodexConnection.ReportCleanup(CodexConnection.Cleanup(()=>false,()=>{throw new UnreadableMessage();}));
    Check(listener.Attempts==3,"broken Trace listener cannot suppress the second Codex cleanup attempt to warn");
    Check(PetPreferences.Height(()=>{throw new UnreadableMessage();})==72&&listener.Attempts==4,"broken Trace listener preserves icon fallback");
    int saves=0;
    PetPreferences.SavePosition(()=>{saves++;throw new UnreadableMessage();});
    Check(saves==1&&listener.Attempts==5,"broken Trace listener does not repeat a position write");
    var failed=new FixtureCounter{Fail=true};
    var good=new FixtureCounter();
    CounterLifetime.Release(new[]{failed,good});
    Check(listener.Attempts==6&&failed.Calls==1&&good.Calls==1,"broken Trace listener cannot interrupt counter cleanup");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
 }
 sealed class WarningCapture:System.Diagnostics.TraceListener {
  internal readonly TaskCompletionSource<string> Received=new TaskCompletionSource<string>();
  public override void Write(string message){}
  public override void WriteLine(string message){Received.TrySetResult(message);}
  public override void TraceEvent(System.Diagnostics.TraceEventCache cache,string source,System.Diagnostics.TraceEventType type,int id,string format,params object[] args){
   Received.TrySetResult(String.Format(format,args));
  }
 }
 static async Task CodexResponses(){
  using(var connection=new CodexConnection()){
   foreach(int invalid in new[]{-1,Int32.MinValue,Int32.MaxValue/1000+1,Int32.MaxValue}){
    bool invalidDeadline=false;
    try{await connection.Call("fixture",null,CancellationToken.None,invalid);}
    catch(ArgumentOutOfRangeException error){invalidDeadline=error.ParamName=="seconds";}
    Check(invalidDeadline&&!connection.IsAlive,"invalid Codex deadline rejected before transport: "+invalid);
   }
   bool expiredBeforeSend=false;
   try{await connection.Call("fixture",null,CancellationToken.None,0);}
   catch(TimeoutException){expiredBeforeSend=true;}
   Check(expiredBeforeSend,"expired Codex deadline rejected before transport");
   var token=new CancellationToken(true);
   bool callerFirst=false;
   try{await connection.Call("fixture",null,token,-1);}
   catch(OperationCanceledException error){callerFirst=error.CancellationToken==token;}
   Check(callerFirst,"Codex caller cancellation precedes invalid deadline");
   bool closed=false;
   try{await connection.Call("fixture",null,CancellationToken.None,Int32.MaxValue/1000);}
   catch(IOException){closed=true;}
   Check(closed,"maximum valid Codex deadline reaches normal closed-connection guard");
  }
  var expired=new TaskCompletionSource<object>();
  bool timedOut=false;
  try{await CodexConnection.WaitForResponse(expired,CancellationToken.None,0);}
  catch(TimeoutException){timedOut=true;}
  Check(timedOut&&expired.Task.IsCanceled&&!expired.TrySetResult("late"),"Codex timeout rejects late reply");
  using(var stop=new CancellationTokenSource()){
   var pending=new TaskCompletionSource<object>();
   var waiting=CodexConnection.WaitForResponse(pending,stop.Token,40);
   stop.Cancel();
   bool cancelled=false;
   try{await waiting;}catch(OperationCanceledException error){cancelled=error.CancellationToken==stop.Token;}
   Check(cancelled&&!pending.TrySetResult("late"),"Codex pending cancellation preserves token and rejects late reply");
  }
  var failed=new TaskCompletionSource<object>();
  var fault=new IOException("fixture");
  failed.SetException(fault);
  bool sameError=false;
  try{await CodexConnection.WaitForResponse(failed,CancellationToken.None,40);}
  catch(IOException error){sameError=Object.ReferenceEquals(error,fault);}
  Check(sameError,"Codex response fault is not a timeout");
  var fresh=new TaskCompletionSource<object>();
  fresh.SetResult("fresh");
  Check((string)await CodexConnection.WaitForResponse(fresh,CancellationToken.None,40)=="fresh","independent Codex response after timeout and cancellation");
 }
 static async Task ClosedConnection(){
  using(var connection=new CodexConnection())
  using(var stop=new CancellationTokenSource()){
   stop.Cancel();
   foreach(var phase in new[]{"before start","after dispose"}){
    Check(!connection.IsAlive,"Codex inactive "+phase);
    bool startCancelled=false;
    try{await connection.Start(stop.Token);}
    catch(OperationCanceledException e){startCancelled=e.CancellationToken==stop.Token;}
    Check(startCancelled&&!connection.IsAlive,"Codex startup respects pre-cancellation "+phase);
    bool cancelled=false,closed=false;
    try{await connection.Call("fixture",null,stop.Token);}
    catch(OperationCanceledException e){cancelled=e.CancellationToken==stop.Token;}
    Check(cancelled,"Codex respects pre-cancellation "+phase);
    try{await connection.Call("fixture",null,CancellationToken.None);}
    catch(IOException){closed=true;}
    Check(closed,"Codex rejects requests "+phase);
    connection.Dispose();
   }
   bool disposedStart=false;
   try{await connection.Start(CancellationToken.None);}
   catch(ObjectDisposedException){disposedStart=true;}
   Check(disposedStart&&!connection.IsAlive,"disposed Codex connection cannot start again");
  }
 }
 sealed class FixtureCounter:IDisposable {
  internal int Calls;
  internal bool Fail;
  public void Dispose(){Calls++;if(Fail)throw new UnreadableMessage();}
 }
 static async Task CounterClosing(){
  using(var buffer=new StringWriter())
  using(var listener=new System.Diagnostics.TextWriterTraceListener(buffer)){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    var good=new FixtureCounter();
    CounterLifetime.Release(new FixtureCounter[]{null,good});
    Check(good.Calls==1&&buffer.ToString()=="","missing CPU counter and normal disposal stay silent");
    var first=new FixtureCounter{Fail=true};
    var second=new FixtureCounter{Fail=true};
    var last=new FixtureCounter();
    CounterLifetime.Release(new[]{first,second,last});
    Check(first.Calls==1&&second.Calls==1&&last.Calls==1,"counter disposal continues after repeated failures");
    var lines=buffer.ToString().Split(new[]{Environment.NewLine},StringSplitOptions.RemoveEmptyEntries);
    Check(lines.Length==1&&lines[0].EndsWith("Sunday monitor: counter disposal failed"),"one fixed disposal warning per batch");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
  foreach(bool fail in new[]{false,true}){
   int releases=0;
   var lifetime=new CounterLifetime(()=>releases++);
   var pending=new TaskCompletionSource<int>();
   var reading=lifetime.Read(()=>pending.Task);
   bool blocked=false;
   try{await lifetime.Read(()=>Task.FromResult(1));}catch(InvalidOperationException){blocked=true;}
   Check(blocked&&!reading.IsCompleted,"overlapping counter reads blocked, fault="+fail);
   lifetime.Close();lifetime.Close();
   Check(lifetime.Closed&&releases==0&&!reading.IsCompleted,"close defers release while sampling, fault="+fail);
   if(fail)pending.SetException(new IOException("fixture"));else pending.SetResult(42);
   bool observed=false;
   try{observed=await reading==42&&!fail;}catch(IOException){observed=fail;}
   lifetime.Close();
   Check(observed&&releases==1,"counter completion preserves outcome and releases once, fault="+fail);
   bool ran=false,rejected=false;
   try{await lifetime.Read(()=>{ran=true;return Task.FromResult(1);});}catch(ObjectDisposedException){rejected=true;}
   Check(rejected&&!ran&&releases==1,"no counter access after close, fault="+fail);
  }
  int immediate=0;
  var idle=new CounterLifetime(()=>immediate++);
  Check(await idle.Read(()=>Task.FromResult(1))==1&&await idle.Read(()=>Task.FromResult(2))==2&&immediate==0,"open monitor reuses counters across readings");
  idle.Close();idle.Close();
  Check(immediate==1,"idle monitor releases immediately and only once");
 }
 static void Capacity(){
  Check(MonitorSamples.Failure(new UnauthorizedAccessException("fixture-secret"))=="監控權限不足，將自動重試"&&MonitorSamples.Failure(new System.Security.SecurityException())=="監控權限不足，將自動重試","monitor permission failures use a fixed label");
  Check(MonitorSamples.Failure(new TimeoutException())=="監控更新中斷，將自動重試"&&MonitorSamples.Failure(new TaskCanceledException())=="監控更新中斷，將自動重試","interrupted monitor refresh uses a fixed label");
  Check(MonitorSamples.Failure(new UnreadableMessage())=="無法讀取監控資料，將自動重試","monitor IO label never evaluates an exception message");
  Check(MonitorSamples.Failure(new Exception("fixture-secret"))=="監控更新失敗，將自動重試","unexpected monitor failures do not disclose details");
  var points=new System.Collections.Generic.Queue<double>();
  bool primed=false;
  Check(MonitorSamples.Cpu(()=>Double.NaN)==-1&&MonitorSamples.Cpu(()=>Double.PositiveInfinity)==-1&&MonitorSamples.Cpu(()=>-3)==-1,"invalid CPU readings cannot reach the chart");
  Check(MonitorSamples.Cpu(()=>102)==100&&MonitorSamples.Cpu(()=>0)==0,"CPU percentage respects both chart limits");
  Check(MonitorSamples.RecordCpu(points,0,ref primed)=="採樣中…"&&points.Count==0,"initial CPU rate waits for a second sample");
  Check(MonitorSamples.RecordCpu(points,0,ref primed)==0.0.ToString("0.0")+" %"&&points.Single()==0,"genuine idle is recorded");
  for(int i=1;i<=32;i++)MonitorSamples.RecordCpu(points,i,ref primed);
  Check(points.Count==30&&points.Peek()==3&&points.Last()==32,"CPU chart retains thirty consecutive readings");
  double failedCpu=MonitorSamples.Cpu(()=>{throw new UnreadableMessage();});
  Check(MonitorSamples.RecordCpu(points,failedCpu,ref primed)=="無法讀取"&&!primed&&points.Count==0,"CPU failure breaks chart continuity without a fabricated zero");
  Check(MonitorSamples.RecordCpu(points,11,ref primed)=="採樣中…"&&points.Count==0,"CPU recovery primes before charting");
  MonitorSamples.RecordCpu(points,42,ref primed);
  Check(points.Single()==42,"CPU recovery starts a fresh series");
  var engines=new[]{"pid_1_render","pid_2_render","pid_3_copy"};
  Check(MonitorSamples.Busiest(engines,n=>n,n=>n.EndsWith("copy")?40:30)==60,"combine processes per engine before choosing the busiest");
  Check(MonitorSamples.Busiest(engines,n=>n,n=>80)==100,"combined engine usage caps at 100");
  Check(MonitorSamples.Busiest(engines,n=>n,n=>{throw new UnreadableMessage();})==-1,"failed engine samples are unavailable");
  Check(MonitorSamples.Busiest(engines,n=>n,n=>{if(n.EndsWith("copy"))return 0;throw new IOException();})==0,"a valid idle engine survives vanished processes");
  Check(MonitorSamples.Dedicated(new double[0],v=>v,true)==-1,"absent adapters have no total");
  Check(MonitorSamples.Dedicated(new[]{0,0},v=>v,true)==0,"idle adapters report a real zero");
  Check(MonitorSamples.Dedicated(new[]{3},v=>v,false)==-1,"incomplete enumeration cannot report an adapter total");
  Check(MonitorSamples.Dedicated(new[]{3,7},v=>v,true)==10,"dedicated memory sums adapters");
  Check(MonitorSamples.Dedicated(new[]{3,7},v=>{if(v==7)throw new UnreadableMessage();return v;},true)==-1,"partial adapter total is unavailable");
  foreach(double bad in new[]{-1.0,Double.NaN,Double.PositiveInfinity,Double.NegativeInfinity}){
   Check(MonitorSamples.Busiest(engines,n=>n,n=>bad)==-1&&MonitorSamples.Dedicated(new[]{1.0,bad},v=>v,true)==-1,"invalid GPU counter rejected: "+bad);
  }
  const ulong gb=1073741824;
  var missing=default(MonitorCapacity);
  Check(missing.RamText=="無法讀取"&&missing.DiskText=="無法讀取"&&missing.Percent==0,"missing capacity is not zero GB");
  var invalid=new MonitorCapacity(gb,gb+1);
  Check(invalid.Percent==0&&invalid.RamText=="無法讀取"&&invalid.DiskText=="無法讀取","inconsistent capacity cannot underflow");
  var failed=MonitorCapacity.Disk(()=>{throw new UnreadableMessage();});
  Check(failed.Percent==0&&failed.DiskText=="無法讀取","failed disk query cannot appear full or reveal exception details");
  var full=MonitorCapacity.Disk(()=>new MonitorCapacity(gb,0));
  Check(full.Percent==100&&full.DiskText=="剩餘 "+0.0.ToString("0.0")+" GB","a full disk still reports zero available");
  var free=new MonitorCapacity(gb,gb);
  Check(free.Percent==0&&free.DiskText=="剩餘 "+1.0.ToString("0.0")+" GB","empty disk is distinguishable from missing data");
  var ram=new MonitorCapacity(4*gb,gb);
  Check(ram.Percent==75&&ram.RamText==String.Format("{0:0.0} / {1:0.0} GB",3,4),"valid RAM preserves used and total display");
 }
 static void PetSettings(){
  using(var listener=new WarningCapture()){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    Check(PetPreferences.Height(()=>16)==24&&PetPreferences.Height(()=>-1)==24&&PetPreferences.Height(()=>null)==24,"pet icon size retains lower bound and null behavior");
    Check(PetPreferences.Height(()=>256)==384&&PetPreferences.Height(()=>Int32.MaxValue)==384,"pet icon size retains upper bound");
    Check(PetPreferences.Height(()=>"52")==78&&!listener.Received.Task.IsCompleted,"valid desktop icon setting scales without warnings");
    Check(PetPreferences.Height(()=>"fixture-secret")==72&&listener.Received.Task.IsCompleted&&listener.Received.Task.Result=="Sunday pet: icon size unavailable","bad icon setting falls back without revealing its value");
    Check(PetPreferences.Height(()=>{throw new UnreadableMessage();})==72,"inaccessible icon setting retains default height");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
  using(var listener=new WarningCapture()){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    int saves=0;
    PetPreferences.SavePosition(()=>saves++);
    Check(saves==1&&!listener.Received.Task.IsCompleted,"successful drag save is silent");
    PetPreferences.SavePosition(()=>{saves++;throw new UnreadableMessage();});
    Check(saves==2&&listener.Received.Task.IsCompleted&&listener.Received.Task.Result=="Sunday pet: position save failed","failed drag save warns once without reading exception text or retrying");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
 }
 static void Worker(){
  using(var buffer=new StringWriter())
  using(var capture=new System.Diagnostics.TextWriterTraceListener(buffer)){
   System.Diagnostics.Trace.Listeners.Add(capture);
   try{
    CodexConnection.ReportCleanup(CodexConnection.Cleanup(()=>true,()=>{}));
    Check(buffer.ToString()=="","successful Codex cleanup stays silent");
    int stops=0;
    CodexConnection.ReportCleanup(CodexConnection.Cleanup(()=>false,()=>{stops++;}));
    Check(stops==1&&buffer.ToString().Contains("Codex cleanup: job close failed")&&!buffer.ToString().Contains("process stop"),"native job close failure still attempts process stop");
    buffer.GetStringBuilder().Clear();
    CodexConnection.ReportCleanup(CodexConnection.Cleanup(()=>{throw new IOException("fixture-secret");},()=>{throw new InvalidOperationException("fixture-secret");}));
    string warnings=buffer.ToString();
    Check(warnings.Contains("Codex cleanup: job close failed")&&warnings.Contains("Codex cleanup: process stop failed")&&!warnings.Contains("fixture-secret"),"both cleanup exceptions use fixed labels");
   }finally{System.Diagnostics.Trace.Listeners.Remove(capture);}
  }
  using(var listener=new WarningCapture()){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    int attempts=0;
    StartupRuntime.TryStopCommand(()=>{attempts++;});
    Check(attempts==1&&!listener.Received.Task.IsCompleted,"successful cleanup does not warn");
    StartupRuntime.TryStopCommand(()=>{attempts++;throw new UnreadableMessage();});
    Check(attempts==2&&listener.Received.Task.IsCompleted&&listener.Received.Task.Result=="LM Studio command: stop failed","failed cleanup reports once without retrying or accessing exception details");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
  using(var listener=new WarningCapture()){
   var output=new TaskCompletionSource<string>();
   var errors=new TaskCompletionSource<string>();
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    StartupRuntime.ObserveAfterCancellation(Task.WhenAll(output.Task,errors.Task));
    Check(!listener.Received.Task.IsCompleted,"cancelled command cleanup does not block on redirected streams");
    output.SetResult("fixture-private-output");
    errors.SetException(new IOException("fixture-private-error"));
    Check(listener.Received.Task.Wait(5000)&&listener.Received.Task.Result=="LM Studio command cleanup: IOException","late command failure logs only a fixed label and error type");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
  string original=Environment.GetEnvironmentVariable("PATH");
  string fixture=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
  string exe=Path.Combine(fixture,"codex.exe");
  using(var listener=new WarningCapture()){
   File.WriteAllBytes(exe,new byte[0]);
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    Environment.SetEnvironmentVariable("PATH","fixture-secret|invalid;"+fixture);
    Check(CodexConnection.FindCli()==exe,"invalid PATH entry does not prevent later CLI discovery");
    Check(listener.Received.Task.IsCompleted&&listener.Received.Task.Result=="Codex CLI search: invalid PATH entry","CLI discovery warning omits PATH contents");
   }finally{
    Environment.SetEnvironmentVariable("PATH",original);
    System.Diagnostics.Trace.Listeners.Remove(listener);
    File.Delete(exe);Directory.Delete(fixture);
   }
  }
  using(var listener=new WarningCapture()){
   var source=new TaskCompletionSource<int>();
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    ConnectionWorker.Observe(source.Task,"fixture");
    Check(!source.Task.IsCompleted&&!listener.Received.Task.IsCompleted,"observation returns without blocking the pending reply");
    source.SetException(new IOException("fixture-secret https://example.invalid/private"));
    Check(listener.Received.Task.Wait(5000),"worker fault observed within deadline");
    Check(listener.Received.Task.Result=="fixture: IOException","trace contains only worker label and exception type");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
 }
 static void CliMetadata(){
  var report=new ConnectionDiagnostics();
  string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sample-header.bin");
  // Only the DOS and COFF fields read by diagnostics are present. Never launch this fixture.
  foreach(var item in new[]{Tuple.Create(0x8664,"x64"),Tuple.Create(0xaa64,"ARM64"),Tuple.Create(0x14c,"x86"),Tuple.Create(0,"未知")}){
   using(var writer=new BinaryWriter(File.Create(path))){
    writer.Write((ushort)0x5a4d);
    writer.BaseStream.Position=0x3c;writer.Write(0x80);
    writer.BaseStream.Position=0x80;writer.Write(0x4550);writer.Write((ushort)item.Item1);
   }
   var text=report.Open(()=>path);
   Check(text.Contains("架構  "+item.Item2)&&text.Contains("檔案版本  未知"),"header without version resource "+item.Item2);
  }
  File.WriteAllBytes(path,new byte[]{0x4d,0x5a});
  Check(report.Open(()=>path).Contains("無法讀取檔案資訊"),"truncated file keeps diagnostics available");
  report.Record("fixture-status",new DateTime(2026,12,20,7,15,0));
  foreach(var error in new Exception[]{new UnauthorizedAccessException("fixture-secret"),new System.Security.SecurityException("fixture-secret"),new UnreadableMessage()}){
   var denied=report.Open(()=>{throw error;});
   Check(denied.Contains("無法讀取檔案資訊")&&!denied.Contains("fixture-secret")&&!denied.Contains("找不到")&&denied.Contains("fixture-status"),"unreadable CLI is not a missing CLI: "+error.GetType().Name);
  }
  var partial=report.Open(()=>path);
  Check(partial.Contains(path)&&partial.Contains("無法讀取檔案資訊")&&!partial.Contains("找不到")&&partial.Contains("fixture-status"),"known path retained on metadata failure");
  var recovered=report.Open(()=>typeof(HardeningTests).Assembly.Location);
  Check(recovered.Contains("架構  x64")&&!recovered.Contains("無法讀取檔案資訊")&&recovered.Contains("fixture-status"),"metadata recovery clears the CLI error only");
 }
 sealed class UnreadableMessage:IOException {
  public override string Message{get{throw new InvalidOperationException("unexpected exception message access");}}
 }
 static async Task CatalogOrdering(){
  var checks=new CatalogChecks();
  var updates=new List<string>();
  Action<List<string>> apply=models=>updates.Add(models.Single());
  Action<Exception> failed=error=>updates.Add("failed");
  foreach(bool lateError in new[]{false,true}){
   updates.Clear();
   var old=new TaskCompletionSource<List<string>>();
   var first=checks.Run(()=>old.Task,apply,failed);
   await checks.Run(()=>Task.FromResult(new List<string>{"latest"}),apply,failed);
   if(lateError)old.SetException(new UnreadableMessage());else old.SetResult(new List<string>{"old"});
   await first;
   Check(updates.SequenceEqual(new[]{"latest"}),"new catalog result survives late completion, fault="+lateError);
   updates.Clear();
   var obsolete=new TaskCompletionSource<List<string>>();
   var ignored=checks.Run(()=>obsolete.Task,apply,failed);
   checks.Invalidate();
   if(lateError)obsolete.SetException(new UnreadableMessage());else obsolete.SetResult(new List<string>{"old"});
   await ignored;
   Check(updates.Count==0,"address edit or window close drops pending catalog callback, fault="+lateError);
  }
  var older=new TaskCompletionSource<List<string>>();
  var newer=new TaskCompletionSource<List<string>>();
  var early=checks.Run(()=>older.Task,apply,failed);
  var recent=checks.Run(()=>newer.Task,apply,failed);
  older.SetResult(new List<string>{"old"});
  await early;
  Check(updates.Count==0&&!recent.IsCompleted,"old completion cannot clear a newer in-flight check");
  newer.SetException(new UnreadableMessage());
  await recent;
  Check(updates.SequenceEqual(new[]{"failed"}),"current catalog failure delivered once");
  await checks.Run(()=>Task.FromResult(new List<string>{"recovered"}),apply,failed);
  Check(updates.SequenceEqual(new[]{"failed","recovered"}),"new check recovers after failure");
 }
 static void Diagnostics(){
  const string endpoint="http://127.0.0.1:23456";
  foreach(string badAddress in new[]{null,"","http://example.invalid/private","http://localhost:1234/?fixture-secret"}){
   Check(ManualDiagnostics.CatalogFailure(badAddress,new UnreadableMessage())=="請使用本機位址，例如 http://127.0.0.1:1234","invalid catalog address shows a fixed local example");
  }
  foreach(var error in new Exception[]{new TimeoutException("fixture-secret"),new TaskCanceledException("fixture-secret")})
   Check(ManualDiagnostics.CatalogFailure(endpoint,error)=="取得模型清單逾時，請稍後再試。","catalog deadline label: "+error.GetType().Name);
  foreach(var error in new Exception[]{new System.Net.Http.HttpRequestException("fixture-secret"),new UnreadableMessage()})
   Check(ManualDiagnostics.CatalogFailure(endpoint,error)=="無法取得模型清單，請確認 LM Studio 服務與連接埠。","catalog transport label: "+error.GetType().Name);
  foreach(var error in new Exception[]{new ArgumentException(),new InvalidOperationException(),new InvalidCastException(),new System.Collections.Generic.KeyNotFoundException()})
   Check(ManualDiagnostics.CatalogFailure(endpoint,error)=="模型清單格式異常，請確認服務位址與版本。","catalog format label: "+error.GetType().Name);
  Check(ManualDiagnostics.CatalogFailure(endpoint,new Exception("fixture-secret"))=="無法取得模型清單，請稍後再試。","unknown catalog failure omits exception and endpoint");
  const string secret="https://example.invalid/private?token=fixture";
  Check(ManualDiagnostics.StartupFailure(new IOException(secret))=="FAILED IO","startup IO failure omits paths and exception message");
  Check(ManualDiagnostics.StartupFailure(new TimeoutException(secret))=="FAILED timeout","startup timeout only logs category");
  Check(ManualDiagnostics.StartupFailure(new UnauthorizedAccessException(secret))=="FAILED access","startup access error only logs category");
  Check(ManualDiagnostics.StartupFailure(new System.Net.Http.HttpRequestException(secret))=="FAILED connection","startup HTTP error omits URL");
  Check(ManualDiagnostics.StartupFailure(new Exception(secret))=="FAILED other","unrecognized startup exception uses fixed fallback");
  Check(ManualDiagnostics.StartupFailure(new UnreadableMessage())=="FAILED IO","classification never evaluates an exception message");
  Check(ManualDiagnostics.StartupFailure(new AggregateException(secret,new IOException(secret)))=="FAILED other","nested exceptions do not expose inner details");
  string hidden=ManualDiagnostics.Summary(null,LoadState.Unknown);
  foreach(string value in new[]{ModelStartup.Identifier+"\r\nREADY",ModelStartup.ExecutorIdentifier+" ",secret,"\t"})
   Check(ManualDiagnostics.KnownModel(value)==null&&ManualDiagnostics.Summary(value,(LoadState)999)==hidden,"noncanonical model and unknown state use safe defaults");
  var history=new DiagnosticHistory();
  var midnight=new DateTime(2027,1,1);
  history.Record(midnight.AddSeconds(-1),LoadState.Loaded);
  Check(!history.Enabled&&history.Display()=="","cross-day history is off by default");
  history.Enable(true);
  history.Record(midnight,LoadState.Unloaded);
  Check(!history.Display().Contains("2027-")&&!history.Display().Contains("23:59:59"),"disabled entries do not trigger dates");
  history.Record(midnight.AddSeconds(-1),LoadState.Loaded);
  history.Record(midnight.AddSeconds(1),LoadState.Timeout);
  var across=history.Display();
  Check(across.Contains("2027-01-01 00:00:00")&&across.Contains("2026-12-31 23:59:59")&&across.Contains("2027-01-01 00:00:01"),"dates distinguish a clock rollback even with identical first and last days");
  for(int second=2;second<=5;second++)history.Record(midnight.AddSeconds(second),LoadState.Loaded);
  Check(!history.Display().Contains("2027-")&&!history.Display().Contains("2026-")&&history.Display().Contains("00:00:01"),"dates collapse when the previous year leaves the five-entry window");
  history.Enable(false);
  history.Enable(true);
  history.Record(new DateTime(2026,12,20,12,34,56),(LoadState)999);
  Check(history.Display().EndsWith("12:34:56  無法判定",StringComparison.Ordinal),"unknown history status uses the same fixed label as the summary");
  Check(ManualDiagnostics.KnownModel(secret)==null&&ManualDiagnostics.KnownModel(ModelStartup.Identifier)==ModelStartup.Identifier,"startup logs retain only built-in model names");
  string shared=ManualDiagnostics.Summary(ModelStartup.ExecutorIdentifier,LoadState.Loaded);
  Check(shared.Contains("Sunday  v")&&shared.Contains(".NET Framework")&&shared.Contains("Windows  ")&&shared.Contains(ModelStartup.ExecutorIdentifier)&&shared.Contains("已載入"),"shareable system versions and known model");
  Check(ManualDiagnostics.Summary("private\nhttps://example.invalid/token",LoadState.Unknown)==ManualDiagnostics.Summary("diary",LoadState.Unknown),"all custom identifiers omitted from copy");
  int calls=0;
  string path=typeof(HardeningTests).Assembly.Location;
  Func<string> find=()=>{calls++;return path;};
  var report=new ConnectionDiagnostics();
  Check(report.Warnings()=="","no spurious initialization failures");
  report.RefreshApps(()=>Task.Run((Action)(()=>{throw new IOException("sensitive https://example.invalid");}))).GetAwaiter().GetResult();
  Check(!report.ReadStartup(()=>{throw new IOException("token");}),"registry failure keeps disabled fallback");
  Check(report.Warnings()=="\n程式清單更新失敗\n無法讀取登入啟動設定","failure status contains only fixed labels");
  Check(report.ReadStartup(()=>true)&&report.Warnings()=="\n程式清單更新失敗","registry recovery preserves unrelated warning");
  report.RefreshApps(()=>Task.FromResult(0)).GetAwaiter().GetResult();
  Check(!report.ReadStartup(()=>false)&&report.Warnings()=="","successful refresh clears stale warnings");
  report.WriteLog(path,"fixture-secret");
  Check(report.Warnings()=="\n無法寫入啟動記錄","file in place of directory emits a fixed warning");
  var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
  report.WriteLog(folder,"BEGIN");report.WriteLog(folder,"READY");
  var lines=File.ReadAllLines(Path.Combine(folder,"startup.log"));
  Check(lines.Length==2&&lines[0].EndsWith(" BEGIN")&&lines[1].EndsWith(" READY"),"successful writes append the original chronological format");
  Check(report.Warnings()=="","successful startup log write clears failure");
  var time=new DateTime(2026,12,20,7,5,3);
  Check(calls==0&&report.Open(find).Contains("尚未檢查"),"initial diagnostics without LM probe");
  report.Record("offline",time);
  report.Record("ready",time.AddSeconds(1));
  Check(calls==1,"status changes do not trigger CLI discovery");
  string text=report.Open(find);
  Check(text.Contains(path)&&text.Contains(System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileVersion)&&text.Contains("x64"),"CLI path, file version and PE architecture");
  Check(text.Contains("ready")&&!text.Contains("offline")&&text.Contains("2026-12-20 07:05:04"),"latest completed check replaces previous status");
  Check(!CodexConnection.LocalCandidate(@"\\server\share\codex.exe")&&report.Open(()=>null).Contains("略過"),"skip UNC paths without accessing the share");
  string missing=report.Open(()=>{throw new FileNotFoundException("sensitive");});
  Check(missing.Contains("找不到")&&missing.Contains("ready")&&!missing.Contains("sensitive"),"missing CLI preserves LM status without exception detail");
 }
 static int Main(string[] args){
  try{
   if(args.Contains("--installed")){
    var cli=CodexConnection.InstalledCli();
    Check(cli!=null&&File.Exists(cli)&&CodexConnection.SignedCli(cli),"installed signed CLI "+CodexConnection.NativeArchitecture());
    return 0;
   }
   ClosedConnection().GetAwaiter().GetResult();
   CodexResponses().GetAwaiter().GetResult();
   CounterClosing().GetAwaiter().GetResult();
   CatalogOrdering().GetAwaiter().GetResult();
   BrokenDiagnostics();Worker();PetSettings();Capacity();CliMetadata();Diagnostics();Registry();RegionalFormats();
   var run=Http();
   if(Task.WhenAny(run,Task.Delay(45000)).GetAwaiter().GetResult()!=run)throw new TimeoutException("Loopback fixture timed out");
   run.GetAwaiter().GetResult();return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
