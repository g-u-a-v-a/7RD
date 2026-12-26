using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

class FakeStartup:IStartupRuntime {
 public Action BeforeList,BeforeApiResult;
 public Action<string> BeforeCommandResult;
 public string ListOverride;
 public int ApiCalls,ReadyOnCall;
 public readonly List<int> Delays=new List<int>();
 public List<string[]> Calls=new List<string[]>();public bool Loaded,Api,Server,Missing,BackendDown,ApiNever,AfterLoadAbsent,Ambiguous;public bool CancelLoad,FailLoad;public int Port=1234,BackendStarts;public string Id=ModelStartup.Identifier,Path=ModelStartup.ModelPath,CatalogPath=ModelStartup.ModelPath,CatalogKey="qwen3.5-35b-a3b";
 public Task<string> Run(string[] args,int seconds,CancellationToken token){token.ThrowIfCancellationRequested();Calls.Add(args);string cmd=String.Join(" ",args);string result="";
  if(cmd=="ps --json"){if(BeforeList!=null)BeforeList();if(BackendDown)throw new IOException("backend down");result=Loaded?Storage.Json().Serialize(new[]{new LmsModel{identifier=Id,path=Path,type="llm"}}):"[]";}
  else if(cmd=="ls --json"){var files=new List<LmsModel>();if(!Missing)files.Add(new LmsModel{path=CatalogPath,type="llm",modelKey=CatalogKey});if(Ambiguous)files.Add(new LmsModel{path="another-quant/model-Q4.gguf",type="llm",modelKey=CatalogKey});result=Storage.Json().Serialize(files);}
  else if(args[0]=="load"){if(CancelLoad)throw new OperationCanceledException();if(FailLoad)throw new IOException("load failed");Loaded=!AfterLoadAbsent;}
  else if(cmd=="server status --json")result=Storage.Json().Serialize(new LmsServer{running=Server,port=Port});
  else if(args[0]=="server"&&args[1]=="start"){Server=true;Api=true;}
  else throw new Exception("Unexpected mutation/command: "+cmd);
  if(BeforeCommandResult!=null)BeforeCommandResult(cmd);
  if(cmd=="ps --json"&&ListOverride!=null)result=ListOverride;
  return Task.FromResult(result);
 }
 public Task StartBackend(CancellationToken token){token.ThrowIfCancellationRequested();BackendStarts++;BackendDown=false;return Task.FromResult(true);}
 public Task<bool> ApiHasModel(string endpoint,string id,CancellationToken token){token.ThrowIfCancellationRequested();ApiCalls++;if(BeforeApiResult!=null)BeforeApiResult();return Task.FromResult(!ApiNever&&(Api||(ReadyOnCall>0&&ApiCalls>=ReadyOnCall)));}
 public Task Delay(int ms,CancellationToken token){token.ThrowIfCancellationRequested();Delays.Add(ms);return Task.FromResult(true);}
 public bool Did(string prefix){return Calls.Any(c=>String.Join(" ",c).StartsWith(prefix,StringComparison.Ordinal));}
}
class StartupTests {
 static List<string> log=new List<string>();static void Check(bool ok,string text){if(!ok)throw new Exception(text);log.Add("PASS: "+text);}
 static async Task<bool> Fails(FakeStartup fake,Settings settings){try{await new ModelStartup(fake).Prepare(settings,s=>{},CancellationToken.None);return false;}catch(IOException){return true;}}
 static async Task Run(){var settings=new Settings{Model=ModelStartup.Identifier};var cold=new FakeStartup();var stages=new List<string>();await new ModelStartup(cold).Prepare(settings,stages.Add,CancellationToken.None);
  Check(cold.Loaded&&cold.Api&&stages.Last()=="模型已就緒，可以聊天","Cold start loads model then starts API and reports ready");
  var load=cold.Calls.Single(c=>c[0]=="load");Check(load.SequenceEqual(new[]{"load","qwen3.5-35b-a3b","--identifier",ModelStartup.Identifier,"--context-length","4096","--parallel","1","--gpu","0.35","--yes"}),"Catalog-verified Q3 file and key, alias, 4096 context, parallel 1, GPU 0.35");
  var small=new FakeStartup{Id=ModelStartup.ExecutorIdentifier,Path=ModelStartup.ExecutorPath,CatalogPath=ModelStartup.ExecutorPath,CatalogKey="qwen3.5-9b"};var nine=new Settings{Model=ModelStartup.ExecutorIdentifier};await new ModelStartup(small).Prepare(nine,s=>{},CancellationToken.None);Check(small.Calls.Single(c=>c[0]=="load").SequenceEqual(new[]{"load","qwen3.5-9b","--identifier",ModelStartup.ExecutorIdentifier,"--context-length","8192","--parallel","1","--gpu","0.75","--yes"}),"9B profile verifies Q4 file and loads 8192 context at GPU 0.75");Check(new Settings().Model==LlamaServer.Alias&&new Settings().Endpoint==LlamaServer.Endpoint,"New installs default to llama-server 4B");
  Check(nine.Endpoint=="http://127.0.0.1:1234"&&new Settings{Endpoint=nine.Endpoint}.Model==nine.Model,"legacy partial settings select LM Studio 9B");
  string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
  bool missingBackend=false;
  try{LlamaServer.FindBackend(root);}catch(FileNotFoundException e){missingBackend=e.Message.Contains(root);}
  Check(missingBackend,"missing Vulkan backend gives actionable path");
  foreach(string version in new[]{"2.9.0","2.89.0","2.100.0","2.105.0"}){
   string folder=Directory.CreateDirectory(Path.Combine(root,"llama.cpp-win-x86_64-vulkan-avx2-"+version)).FullName;
   if(version!="2.105.0")File.WriteAllText(Path.Combine(folder,"llama-server.exe"),"");
  }
  Check(LlamaServer.FindBackend(root).Contains("2.100.0"),"numeric backend order skips incomplete updates");
  var mismatch4=new FakeStartup();
  Check(await Fails(mismatch4,new Settings{Model=LlamaServer.Alias,Endpoint=nine.Endpoint})&&mismatch4.Calls.Count==0,"4B cannot fall through to LMS");
  foreach(var profile in new[]{settings,nine}){
   string expected=profile==nine?ModelStartup.ExecutorPath:ModelStartup.ModelPath;
   string equivalent=expected.Replace('/','\\').ToUpperInvariant();
   var existing=new FakeStartup{Id=profile.Model,Path=equivalent,Loaded=true,Api=true};
   await new ModelStartup(existing).Prepare(profile,s=>{},CancellationToken.None);
   Check(existing.Calls.Count==1&&existing.ApiCalls==1,"equivalent slash and case variations reuse the built-in file: "+profile.Model);
   existing.Id="fixture-alias";
   Check(await Fails(existing,profile)&&existing.Calls.Count==2&&existing.ApiCalls==1,"alternate alias prevents duplicate load after path normalization: "+profile.Model);
   foreach(var otherPath in new[]{null,"",expected+".backup",expected+" "}){
    var mismatch=new FakeStartup{Id=profile.Model,Path=otherPath,Loaded=true,Api=true};
    Check(await Fails(mismatch,profile)&&mismatch.ApiCalls==0&&mismatch.Calls.Count==1&&!mismatch.Did("load"),"built-in preparation rejects a missing or changed path before service checks: "+profile.Model+" length "+(otherPath==null?-1:otherPath.Length));
   }
  }
  var named=new FakeStartup{Id="fixture-custom",Path="fixture/model.gguf",Loaded=true,Api=true};
  await new ModelStartup(named).Prepare(new Settings{Model=named.Id},s=>{},CancellationToken.None);
  Check(named.Calls.Count==1&&named.ApiCalls==1&&!named.Did("load"),"preloaded custom identifiers do not require a built-in file path");
  var wrongNine=new FakeStartup{Loaded=true,Id=ModelStartup.ExecutorIdentifier,Path=ModelStartup.ModelPath};Check(await Fails(wrongNine,nine)&&!wrongNine.Did("load"),"9B alias cannot point to 35B or another model");
  var missingNine=new FakeStartup();Check(await Fails(missingNine,nine)&&!missingNine.Did("load"),"9B startup never guesses 35B catalog entry");
  Check(cold.Calls.Any(c=>c.SequenceEqual(new[]{"server","start","--bind","127.0.0.1","--port","1234"})),"API startup binds localhost only");
  wrongNine.Api=true;
  Check(!await new ModelStartup(wrongNine).IsReady(nine,CancellationToken.None),"read-only probe rejects 35B behind 9B identifier");
  var warm=new FakeStartup{Loaded=true,Api=true,Server=true};await new ModelStartup(warm).Prepare(settings,s=>{},CancellationToken.None);Check(warm.Calls.Count==1&&!warm.Did("load")&&!warm.Did("server start"),"Warm start reuses loaded model and running API without mutations");
  var jit=new FakeStartup{Api=true,Server=true};await new ModelStartup(jit).Prepare(settings,s=>{},CancellationToken.None);Check(jit.Did("load"),"API disk/JIT listing alone does not count as model loaded");
  var noApi=new FakeStartup{Loaded=true};await new ModelStartup(noApi).Prepare(settings,s=>{},CancellationToken.None);Check(!noApi.Did("load")&&noApi.Did("server start"),"Loaded model with stopped API starts only API");
  var missing=new FakeStartup{Missing=true};Check(await Fails(missing,settings)&&!missing.Did("load"),"Missing model reports error without downloading or guessing another file");
  var ambiguous=new FakeStartup{Ambiguous=true};Check(await Fails(ambiguous,settings)&&!ambiguous.Did("load"),"Ambiguous model key cannot silently load another quantization");
  var alias=new FakeStartup{Loaded=true,Id="already-loaded-as-other-name"};Check(await Fails(alias,settings)&&!alias.Did("load"),"Same file under another alias does not create a second 18 GB instance");
  var wrong=new FakeStartup{Loaded=true,Path="other/model.gguf"};Check(await Fails(wrong,settings)&&!wrong.Did("load"),"Default alias pointing to wrong file is not reported ready");
  var custom=new FakeStartup();Check(await Fails(custom,new Settings{Model="some-other-model"})&&!custom.Did("load"),"Unknown configured model does not silently load Qwen under wrong identity");
  var port=new FakeStartup{Loaded=true,Server=true,Port=9999};Check(await Fails(port,settings)&&!port.Did("server start"),"Different running server port is reported without stopping/rebinding it");
  var unreachable=new FakeStartup{Loaded=true,Server=true,ApiNever=true};Check(await Fails(unreachable,settings),"Failed API verification is not reported ready");
  Check(unreachable.ApiCalls==11&&unreachable.Delays.SequenceEqual(Enumerable.Repeat(500,9)),"10 verification attempts wait only between probes");
  var lastChance=new FakeStartup{Loaded=true,Server=true,ReadyOnCall=11};
  await new ModelStartup(lastChance).Prepare(settings,s=>{},CancellationToken.None);
  Check(lastChance.ApiCalls==11&&lastChance.Delays.Count==9&&!lastChance.Did("server start"),"final verification can succeed without restarting an existing server");
  var absent=new FakeStartup{AfterLoadAbsent=true};Check(await Fails(absent,settings)&&!absent.Did("server start"),"CLI success without loaded instance is not reported ready");
  var backend=new FakeStartup{BackendDown=true};await new ModelStartup(backend).Prepare(settings,s=>{},CancellationToken.None);Check(backend.BackendStarts==1&&backend.Loaded,"Stopped backend is started and rechecked before model load");
  foreach(bool recovers in new[]{false,true}){
   var delayed=new FakeStartup{Loaded=true,Api=true};
   int attempts=0;
   delayed.BeforeList=()=>{
    attempts++;
    if(!recovers||attempts<21)throw new IOException("fixture unavailable");
   };
   Check(await Fails(delayed,settings)==!recovers,"backend outcome honors the final allowed inspection: "+recovers);
   Check(attempts==21&&delayed.BackendStarts==1&&delayed.Delays.SequenceEqual(Enumerable.Repeat(1000,19)),"backend starts once and waits only between 20 retries: "+recovers);
   Check(!delayed.Did("load")&&!delayed.Did("server start")&&delayed.ApiCalls==(recovers?1:0),"no extra model or server changes during backend retries: "+recovers);
  }
  var cancelled=new FakeStartup();using(var cts=new CancellationTokenSource()){cts.Cancel();bool caught=false;try{await new ModelStartup(cancelled).Prepare(settings,s=>{},cts.Token);}catch(OperationCanceledException){caught=true;}Check(caught&&cancelled.Calls.Count==0,"Pre-cancelled startup performs no CLI operations");}
  var mid=new FakeStartup{CancelLoad=true};bool midCancelled=false;try{await new ModelStartup(mid).Prepare(settings,s=>{},CancellationToken.None);}catch(OperationCanceledException){midCancelled=true;}Check(midCancelled&&!mid.Did("server start"),"Cancellation during load cannot report ready or start API");
  var fail=new FakeStartup{FailLoad=true};Check(await Fails(fail,settings)&&!fail.Did("server start"),"Load error surfaces without success state");
  var invalid=new FakeStartup();bool invalidBlocked=false;try{await new ModelStartup(invalid).Prepare(new Settings{Endpoint="http://example.com"},s=>{},CancellationToken.None);}catch{invalidBlocked=true;}Check(invalidBlocked&&invalid.Calls.Count==0,"Invalid non-local endpoint rejected before process launch");
  var migrated=Storage.Json().Deserialize<Settings>("{\"Model\":\"qwen3.5-35b-a3b-q3\",\"PetX\":77}");Check(migrated.AutoStartModel&&migrated.PetX==77,"Existing settings gain autoload default and retain prior values");
  var disabled=Storage.Json().Deserialize<Settings>("{\"AutoStartModel\":false}");Check(!disabled.AutoStartModel,"Explicitly disabled autoload persists");
  var inspect=new FakeStartup{Loaded=true,Api=true};Check(await new ModelStartup(inspect).IsReady(settings,CancellationToken.None)&&inspect.Calls.Count==1,"Readiness check is read-only");
  var status=new ModelStartup(inspect);
  inspect.Loaded=false;
  Check(await status.CheckStatus(settings,CancellationToken.None)==LocalStatus.NotLoaded,"API listing alone cannot prove a model is loaded");
  inspect.Loaded=true;inspect.Api=false;
  Check(await status.CheckStatus(settings,CancellationToken.None)==LocalStatus.Offline,"loaded CLI model alone cannot establish API connectivity");
  inspect.Api=true;inspect.BackendDown=true;
  Check(await status.CheckStatus(settings,CancellationToken.None)==LocalStatus.Offline,"failed CLI inspection clears previous readiness");
  inspect.BackendDown=false;
  Check(await status.CheckStatus(settings,CancellationToken.None)==LocalStatus.Ready,"CLI and API agreement restores readiness");
  Check(inspect.BackendStarts==0&&inspect.Calls.Count==5&&inspect.Calls.All(a=>a.SequenceEqual(new[]{"ps","--json"})),"status transitions never load a model or start the backend");
  foreach(var fault in new Exception[]{new TimeoutException(),new OperationCanceledException(),new IOException()}){
   inspect.BeforeList=()=>{throw fault;};
   var expected=fault is IOException?LocalStatus.Offline:LocalStatus.TimedOut;
   Check(await status.CheckStatus(settings,CancellationToken.None)==expected,"CLI classification without caller cancellation: "+fault.GetType().Name);
   using(var caller=new CancellationTokenSource()){
    inspect.BeforeList=()=>{caller.Cancel();throw fault;};
    bool callerCancelled=false;
    try{await status.CheckStatus(settings,caller.Token);}
    catch(OperationCanceledException error){callerCancelled=error.CancellationToken==caller.Token;}
    Check(callerCancelled,"caller cancellation preserved alongside "+fault.GetType().Name);
   }
  }
  inspect.BeforeList=null;
  foreach(var apiError in new Exception[]{new TimeoutException(),new TaskCanceledException(),new IOException()}){
   var failedProbe=new FakeStartup{Loaded=true,Api=true,BeforeApiResult=()=>{throw apiError;}};
   var apiStatus=new ModelStartup(failedProbe);
   var classified=apiError is IOException?LocalStatus.Offline:LocalStatus.TimedOut;
   Check(await apiStatus.CheckStatus(settings,CancellationToken.None)==classified,"API status classification: "+apiError.GetType().Name);
   using(var caller=new CancellationTokenSource()){
    failedProbe.BeforeApiResult=()=>{caller.Cancel();throw apiError;};
    bool preserved=false;
    try{await apiStatus.CheckStatus(settings,caller.Token);}
    catch(OperationCanceledException error){preserved=error.CancellationToken==caller.Token;}
    Check(preserved,"API fault preserves caller cancellation: "+apiError.GetType().Name);
   }
   failedProbe.BeforeApiResult=null;
   Check(await apiStatus.IsReady(settings,CancellationToken.None)&&failedProbe.ApiCalls==3&&failedProbe.Calls.All(a=>a.SequenceEqual(new[]{"ps","--json"}))&&failedProbe.BackendStarts==0,"API status recovers without startup commands: "+apiError.GetType().Name);
  }
  var multi=new FakeStartup{Api=true};
  var multiStatus=new ModelStartup(multi);
  var target=new LmsModel{identifier=settings.Model};
  var other=new LmsModel{identifier=ModelStartup.ExecutorIdentifier,path=ModelStartup.ModelPath};
  foreach(var near in new[]{settings.Model.ToUpperInvariant(),settings.Model+" ",settings.Model+"-copy",null}){
   multi.ListOverride=Storage.Json().Serialize(new[]{other,new LmsModel{identifier=near}});
   Check(await multiStatus.CheckStatus(settings,CancellationToken.None)==LocalStatus.NotLoaded,"matching path or similar identifier cannot prove readiness: "+(near??"missing"));
  }
  multi.ListOverride=Storage.Json().Serialize(new[]{other,target});
  Check(await multiStatus.IsReady(settings,CancellationToken.None),"exact identifier after another loaded model is recognized");
  multi.ListOverride=Storage.Json().Serialize(new[]{other});
  Check(!await multiStatus.IsReady(settings,CancellationToken.None),"removing only the target clears readiness even if API still lists it");
  Check(multi.ApiCalls==6&&multi.Calls.Count==6&&multi.Calls.All(a=>a.SequenceEqual(new[]{"ps","--json"})),"multi-model inspection remains read-only and checks each snapshot");
  foreach(string broken in new[]{"{","null","[null]","[1]"}){
   var invalidList=new FakeStartup{ListOverride=broken,Loaded=true,Api=true};
   var checker=new ModelStartup(invalidList);
   Check(await checker.CheckStatus(settings,CancellationToken.None)==LocalStatus.Offline&&invalidList.ApiCalls==0,"unusable CLI list stops before API: "+broken);
   using(var caller=new CancellationTokenSource()){
    invalidList.BeforeList=caller.Cancel;
    bool stoppedBeforeParsing=false;
    try{await checker.CheckStatus(settings,caller.Token);}
    catch(OperationCanceledException error){stoppedBeforeParsing=error.CancellationToken==caller.Token;}
    Check(stoppedBeforeParsing&&invalidList.ApiCalls==0,"cancellation before malformed CLI parsing: "+broken);
   }
   invalidList.BeforeList=null;
   invalidList.ListOverride=null;
   Check(await checker.IsReady(settings,CancellationToken.None)&&invalidList.ApiCalls==1,"fresh status after malformed CLI list: "+broken);
  }
  using(var traceBuffer=new StringWriter())
  using(var listener=new System.Diagnostics.TextWriterTraceListener(traceBuffer)){
   System.Diagnostics.Trace.Listeners.Add(listener);
   try{
    var recovery=new FakeStartup{Loaded=true,Api=true};
    recovery.BeforeList=()=>{if(recovery.Calls.Count==1)throw new IOException("fixture-private-path",new Exception("fixture-private-inner"));};
    await new ModelStartup(recovery).Prepare(settings,s=>{},CancellationToken.None);
    var warning=traceBuffer.ToString();
    const string label="LM Studio startup: initial model check failed";
    Check(recovery.BackendStarts==1&&warning.Contains(label)&&warning.IndexOf(label)==warning.LastIndexOf(label),"initial check emits one warning and recovers");
    Check(!warning.Contains("fixture-private")&&!warning.Contains("IOException"),"initial check warning omits error details");
    traceBuffer.GetStringBuilder().Clear();
    await new ModelStartup(recovery).Prepare(settings,s=>{},CancellationToken.None);
    Check(traceBuffer.ToString().Length==0,"warm start does not emit a recovery warning");
   }finally{System.Diagnostics.Trace.Listeners.Remove(listener);}
  }
  foreach(string lateList in new[]{"[]","{","null","[null]","[{\"identifier\":\"wrong\"}]"}){
   using(var caller=new CancellationTokenSource()){
    var fixture=new FakeStartup();
    fixture.BeforeCommandResult=cmd=>{
     if(cmd=="ps --json"&&fixture.Loaded){fixture.ListOverride=lateList;caller.Cancel();}
    };
    var messages=new List<string>();
    bool cancelledAfterLoad=false;
    try{await new ModelStartup(fixture).Prepare(settings,messages.Add,caller.Token);}
    catch(OperationCanceledException error){cancelledAfterLoad=error.CancellationToken==caller.Token;}
    Check(cancelledAfterLoad&&fixture.Calls.Count==4&&fixture.ApiCalls==0&&messages.Count==3,"cancel wins over stale post-load model list: "+lateList);
   }
  }
  foreach(string command in new[]{"ls --json","server status --json"}){
   using(var caller=new CancellationTokenSource()){
    var fixture=new FakeStartup{Loaded=command=="server status --json"};
    fixture.BeforeCommandResult=cmd=>{if(cmd==command)caller.Cancel();};
    var messages=new List<string>();
    bool cancelledAtCommand=false;
    try{await new ModelStartup(fixture).Prepare(settings,messages.Add,caller.Token);}
    catch(OperationCanceledException error){cancelledAtCommand=error.CancellationToken==caller.Token;}
    Check(cancelledAtCommand&&fixture.Calls.Count==2&&messages.Count==2,"cancel during "+command+" suppresses the next startup stage");
   }
  }
  foreach(bool available in new[]{true,false}){
   using(var caller=new CancellationTokenSource()){
    var probe=new FakeStartup{Loaded=true,Api=available,BeforeApiResult=caller.Cancel};
    bool cancelledAtResult=false;
    try{await new ModelStartup(probe).CheckStatus(settings,caller.Token);}
    catch(OperationCanceledException error){cancelledAtResult=error.CancellationToken==caller.Token;}
    Check(cancelledAtResult&&probe.ApiCalls==1,"cancelled status ignores late API result: "+available);
   }
  }
  foreach(bool preCancelled in new[]{true,false}){
   using(var stop=new CancellationTokenSource()){
    if(preCancelled)stop.Cancel();
    var fake=new FakeStartup{BeforeList=()=>{stop.Cancel();throw new IOException("fixture");}};
    var progress=new List<string>();
    bool sawStop=false;
    try{await new ModelStartup(fake).Prepare(settings,progress.Add,stop.Token);}
    catch(OperationCanceledException error){sawStop=error.CancellationToken==stop.Token;}
    Check(sawStop&&fake.BackendStarts==0&&progress.Count==(preCancelled?0:1),"no startup or fallback progress after cancellation "+(preCancelled?"before inspection":"during failed inspection"));
   }
  }
  using(var finalStop=new CancellationTokenSource()){
   var pending=new FakeStartup();
   pending.BeforeList=()=>{
    if(pending.Calls.Count==21)finalStop.Cancel();
    throw new IOException("fixture still waiting");
   };
   bool preserved=false;
   try{await new ModelStartup(pending).Prepare(settings,s=>{},finalStop.Token);}
   catch(OperationCanceledException error){preserved=error.CancellationToken==finalStop.Token;}
   Check(preserved&&pending.BackendStarts==1&&pending.ApiCalls==0,"cancellation during the final backend failure wins over generic startup error");
  }
  string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;string[] literals={"中文 空白", "a\"b", "C:\\folder with spaces\\", "$() & echo never-executed", "", "slashes\\\"quoted"};string output=await StartupRuntime.RunProcess(exe,new[]{"--echo"}.Concat(literals).ToArray(),5,CancellationToken.None);Check(Storage.Json().Deserialize<string[]>(output).SequenceEqual(literals),"Real process arguments preserve Unicode, spaces, quotes, trailing slashes and shell metacharacters");
  foreach(int seconds in new[]{Int32.MinValue,-1,Int32.MaxValue/1000+1,Int32.MaxValue}){
   bool rejected=false;
   try{await StartupRuntime.RunProcess(exe+".missing",new string[0],seconds,CancellationToken.None);}
   catch(ArgumentOutOfRangeException error){rejected=error.ParamName=="seconds";}
   Check(rejected,"invalid deadline rejected before executable lookup: "+seconds);
  }
  bool expired=false;
  try{await StartupRuntime.RunProcess(exe+".missing",new string[0],0,CancellationToken.None);}
  catch(TimeoutException){expired=true;}
  Check(expired,"expired deadline never starts a command");
  var stoppedToken=new CancellationToken(true);
  bool stoppedFirst=false;
  try{await StartupRuntime.RunProcess(exe+".missing",new string[0],-1,stoppedToken);}
  catch(OperationCanceledException error){stoppedFirst=error.CancellationToken==stoppedToken;}
  Check(stoppedFirst,"caller cancellation precedes deadline validation");
  Check(await StartupRuntime.RunProcess(exe,new[]{"--echo","maximum"},Int32.MaxValue/1000,CancellationToken.None)==Storage.Json().Serialize(new[]{"maximum"}),"maximum whole-second deadline remains usable");
  bool nonzero=false;try{await StartupRuntime.RunProcess(exe,new[]{"--fail"},5,CancellationToken.None);}catch(IOException e){nonzero=e.Message.Contains("expected child failure");}Check(nonzero,"Nonzero child exit surfaces stderr");
  bool timedOut=false;try{await StartupRuntime.RunProcess(exe,new[]{"--sleep"},1,CancellationToken.None);}catch(TimeoutException){timedOut=true;}Check(timedOut,"Child timeout terminates the startup command and returns");
  using(var cts=new CancellationTokenSource(150)){
   bool stopped=false;
   try{await StartupRuntime.RunProcess(exe,new[]{"--sleep"},5,cts.Token);}
   catch(OperationCanceledException error){stopped=error.CancellationToken==cts.Token;}
   Check(stopped,"User cancellation interrupts a real running startup command and preserves the caller token");
   bool skipped=false;
   try{await StartupRuntime.RunProcess(exe+".missing",new[]{"--sleep"},5,cts.Token);}
   catch(OperationCanceledException error){skipped=error.CancellationToken==cts.Token;}
   Check(skipped,"An already cancelled request exits before starting a process");
  }
  string fresh=await StartupRuntime.RunProcess(exe,new[]{"--echo","fresh"},5,CancellationToken.None);
  Check(Storage.Json().Deserialize<string[]>(fresh).SequenceEqual(new[]{"fresh"}),"A new command succeeds after timeout and cancellation without stale output");
 }
 static int Main(string[] args){Console.OutputEncoding=new UTF8Encoding(false);if(args[0]=="--echo"){Console.Write(Storage.Json().Serialize(args.Skip(1).ToArray()));return 0;}if(args[0]=="--fail"){Console.Error.Write("expected child failure");return 7;}if(args[0]=="--sleep"){Thread.Sleep(10000);return 0;}
  try{Run().GetAwaiter().GetResult();File.WriteAllLines(args[0],log,Encoding.UTF8);Console.WriteLine(String.Join(Environment.NewLine,log));return 0;}catch(Exception e){log.Add("FAIL: "+e);File.WriteAllLines(args[0],log,Encoding.UTF8);Console.WriteLine(e);return 1;}
 }
}
