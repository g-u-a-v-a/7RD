using System;using System.IO;using System.Linq;using System.Reflection;using System.Threading;using System.Threading.Tasks;using System.Collections.Generic;using WhaleDesk;
class GoogleSearchTests {
 static List<string> log=new List<string>();
 static void Check(bool value,string message){if(!value)throw new Exception(message);log.Add("PASS: "+message);}
 static void Reject(Action action,string message){bool rejected=false;try{action();}catch{rejected=true;}Check(rejected,message);}
 static async Task<object> Rpc(ResearchBrowser browser,string method,object data,CancellationToken token){return await (Task<object>)typeof(ResearchBrowser).GetMethod("Call",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(browser,new object[]{method,data,token});}
 static async Task<object> Eval(ResearchBrowser browser,string expression,CancellationToken token){var r=await Rpc(browser,"Runtime.evaluate",new{expression=expression,returnByValue=true},token);if(CodexJson.Get(r,"exceptionDetails")!=null)throw new Exception("Fixture JavaScript failed");return CodexJson.Get(CodexJson.Get(r,"result"),"value");}
 static ResearchBrowser Browser(string root,string profile=null){
  var flags=BindingFlags.Instance|BindingFlags.NonPublic;
  var browser=(ResearchBrowser)Activator.CreateInstance(typeof(ResearchBrowser),flags,null,new object[]{root},null);
  if(profile!=null)typeof(ResearchBrowser).GetField("profile",flags).SetValue(browser,profile);
  return browser;
 }
 static async Task<bool> Finish(ResearchBrowser browser){
  browser.Dispose();
  if(await Task.WhenAny(browser.Cleanup,Task.Delay(15000))!=browser.Cleanup)throw new Exception("Browser cleanup timeout");
  return await browser.Cleanup;
 }
 class Warnings:System.Diagnostics.TraceListener {
  internal readonly ManualResetEvent first=new ManualResetEvent(false);
  internal int deletes;
  public override void Write(string value){}
  public override void WriteLine(string value){
   if(value.Contains("Browser cleanup: delete ")){Interlocked.Increment(ref deletes);first.Set();}
  }
 }
 static async Task Locked(string root,bool release){
  string id=Guid.NewGuid().ToString("N"),profile=SecureFiles.Inside(root,id);
  Directory.CreateDirectory(profile);
  var warnings=new Warnings();
  System.Diagnostics.Trace.Listeners.Add(warnings);
  try{
   using(var file=File.Create(Path.Combine(profile,"locked"))){
    var browser=Browser(root,profile);
    browser.Dispose();
    if(release){
     Check(warnings.first.WaitOne(5000),"Locked profile logs the first failed delete");
     file.Dispose();
     Check(await Finish(browser)&&!Directory.Exists(profile),"Transient lock clears on retry after repeated Dispose");
    }else{
     Check(!await Finish(browser)&&warnings.deletes==6&&Directory.Exists(profile),"Persistent lock reports failure after six logged attempts");
    }
   }
  }finally{
   System.Diagnostics.Trace.Listeners.Remove(warnings);
   warnings.first.Dispose();
   SecureFiles.DeleteTree(root,id);
  }
 }
 static async Task CleanupTests(string root){
  var canceled=Browser(root);
  bool interrupted=false;
  try{await canceled.Start(new CancellationToken(true));}
  catch(OperationCanceledException){interrupted=true;}
  finally{canceled.Dispose();}
  Check(interrupted&&await Finish(canceled)&&!Directory.EnumerateFileSystemEntries(root).Any(),"Canceled Edge startup removes its profile");
  await Locked(root,true);
  await Locked(root,false);
  string id=Guid.NewGuid().ToString("N"),outside=root+"-other";
  string sentinel=SecureFiles.Inside(outside,id),sibling=SecureFiles.Inside(root,id);
  Directory.CreateDirectory(sentinel);Directory.CreateDirectory(sibling);
  try{
   Check(!await Finish(Browser(root,sentinel))&&Directory.Exists(sentinel)&&Directory.Exists(sibling),"Outside GUID path cannot delete either directory with the same name");
  }finally{Directory.Delete(sentinel);Directory.Delete(sibling);Directory.Delete(outside);}
 }
 static async Task Run(string root){SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);
  string query="Python 中文 & C++ # path";string url=PublicWeb.SearchUrl(query);
  Check(new Uri(url).Host=="www.google.com"&&PublicWeb.SearchQuery(url)==query,"Google query preserves Chinese, plus, ampersand and fragment characters");
  Check(PublicWeb.SearchQuery("https://www.google.com/search?hl=zh-TW&q=Python+pathlib")=="Python pathlib","Search parameters parse correctly regardless of ordering");
  Reject(()=>PublicWeb.SearchUrl("sk-ABCDEFGHIJKLMNOPQRSTUV"),"Credential-like query blocked before navigation");
  Reject(()=>PublicWeb.SearchQuery("https://www.google.com/search?q="),"Empty Google query rejected");
  Check(PublicWeb.GoogleScriptPage("https://www.google.com/search?q=test")&&PublicWeb.GoogleScriptPage("https://www.google.com/httpservice/retry/enablejs?sei=x"),"JavaScript exception only accepts intended Google pages");
  foreach(string u in new[]{"http://www.google.com/search?q=x","https://www.google.com.evil.example/search?q=x","https://example.com/search?q=x","https://accounts.google.com/search?q=x","https://www.google.com/url?q=x"})Check(!PublicWeb.GoogleScriptPage(u),"No script exception for "+u);
  Check(PublicWeb.Unwrap("https://www.google.com/url?q=https%3A%2F%2Fdocs.python.org%2F3%2Flibrary%2Fpathlib.html&sa=U")=="https://docs.python.org/3/library/pathlib.html","Google redirect resolves to original public source");
  Check(!PublicWeb.SearchSource(PublicWeb.Unwrap("https://www.google.com/url?q=http%3A%2F%2F127.0.0.1%2Fprivate")),"Google redirect cannot introduce a private-network source");
  Check(!PublicWeb.SearchSource("https://www.google.com/search?q=Python")&&!PublicWeb.SearchSource("https://support.google.com/?q=Python")&&PublicWeb.SearchSource("https://developers.google.com/search/docs"),"Search navigation and help links excluded while real developer documentation remains eligible");
  string runs=Path.Combine(root,"BrowserRuns");await CleanupTests(runs);var b=Browser(runs);using(b){var token=new CancellationTokenSource(TimeSpan.FromSeconds(35)).Token;await b.Start(token);var tree=await Rpc(b,"Page.getFrameTree",new{},token);string frame=CodexJson.Text(CodexJson.Get(CodexJson.Get(tree,"frameTree"),"frame"),"id");
   string html="<html><body><a href='https://docs.python.org/3/library/pathlib.html'><h3>pathlib Python documentation</h3></a><a href='https://www.google.com/url?q=https%3A%2F%2Fwww.python.org%2F'><h3>Welcome to Python</h3></a><a href='https://support.google.com/?q=Python'>Google help Python</a><a href='https://example.com' style='display:none'><h3>hidden Python</h3></a><script>window.sundayFixture=41;</script></body></html>";
   await Rpc(b,"Page.setDocumentContent",new{frameId=frame,html=html},token);
   Check(Convert.ToString(await Eval(b,"typeof window.sundayFixture",token))=="undefined","Ordinary document scripts remain disabled in the independent browser");
   string prefix="(()=>{const location={hostname:'www.google.com',pathname:'/search',href:'https://www.google.com/search?q=Python'};return ";var obj=await Eval(b,prefix+ResearchBrowser.PageExtractionScript+";})()",token);var page=SecureFiles.Json().Deserialize<WebPage>(SecureFiles.Json().Serialize(obj));
   Check(page.Links.Count==2&&page.Links.All(x=>x.Title.Contains("Python")),"Offline Google-style DOM yields visible result headings, not help/footer or hidden links");
   foreach(var link in page.Links)link.Url=PublicWeb.Unwrap(link.Url);PublicWeb.CheckSearch(page,"Python pathlib");Check(page.Links.Count==2&&page.Links.All(x=>PublicWeb.SearchSource(x.Url)),"Extracted result URLs remain eligible after redirect and relevance validation");
   var blocked=await Eval(b,prefix.Replace("pathname:'/search'","pathname:'/sorry/index'")+ResearchBrowser.PageExtractionScript+";})()",token);Check(CodexJson.Get(blocked,"Blocked") is bool&&(bool)CodexJson.Get(blocked,"Blocked"),"Google challenge page is marked blocked rather than research content");
  }Check(await Finish(b)&&!Directory.EnumerateFileSystemEntries(runs).Any(),"Edge profile removed before test exit");
 }
 static int Main(string[] args){try{Run(args[1]).GetAwaiter().GetResult();}catch(Exception e){log.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],log);Console.WriteLine(String.Join("\n",log));return Environment.ExitCode;}
}
