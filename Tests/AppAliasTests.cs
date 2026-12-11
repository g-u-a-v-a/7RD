using System;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Collections.Generic;using System.Diagnostics;using WhaleDesk;
class AppAliasTests {
 static List<string> report=new List<string>();
 static void Check(bool value,string label){if(!value)throw new Exception(label);report.Add("PASS: "+label);}
 static int Main(string[] args){if(args[0]=="--restart"){try{SecureFiles.Home=args[1];Storage.Root=Path.Combine(args[1],"Data");using(var tools=new LocalTools(Storage.LoadSettings())){tools.RefreshApps().GetAwaiter().GetResult();var matches=tools.FindApps("絕區零抽卡紀錄");return matches.Count==1&&matches[0].Path==args[2]?0:1;}}catch{return 2;}}
  try{Run(args[1]).GetAwaiter().GetResult();}catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],report,Encoding.UTF8);return Environment.ExitCode;
 }
 static async Task<ToolOutcome> Statement(LocalTools tools,string text){var user=new Message{Role="user",Text=text};return await tools.TryRememberAppAlias(user,new[]{user},CancellationToken.None);}
 static async Task Run(string baseDir){
  string root=Path.Combine(Path.GetFullPath(baseDir),"aliases-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");
  string first=Path.Combine(root,"AliasFixtureApp.exe"),second=Path.Combine(root,"AliasFixtureOther.exe");File.WriteAllText(first,"never executed fixture");File.WriteAllText(second,"never executed fixture");
  var settings=new Settings{SearchFolders=new List<string>(),ExtraApps=new List<string>{first,second}};Storage.SaveSettings(settings);
  string target,alias;Check(AppAliasStatement.Parse("ZzzSignalSearchExport 就是絕區零抽卡紀錄",out target,out alias)&&target=="ZzzSignalSearchExport"&&alias=="絕區零抽卡紀錄","exact user statement parsed without model inference");
  Check(AppAliasStatement.Parse("這個就是抽卡工具 請記住",out target,out alias)&&target=="這個"&&alias=="抽卡工具","remember suffix is not included in the alias");
  foreach(string bad in new[]{"不要記住 AliasFixtureApp 就是測試","AliasFixtureApp 不是測試","AliasFixtureApp 就是測試嗎","例如 AliasFixtureApp 就是測試","他說 AliasFixtureApp 就是測試","AliasFixtureApp 就是測試\n開啟記事本","AliasFixtureApp 就是 C:\\tmp\\evil.exe","AliasFixtureApp 就是測試;shutdown","\"AliasFixtureApp 就是測試\""})Check(!AppAliasStatement.Parse(bad,out target,out alias),"negation, hypothetical, question, quotation or compound statement ignored: "+bad.Replace('\n',' '));
  using(var tools=new LocalTools(settings)){
   await tools.RefreshApps();var app=tools.FindApps("AliasFixtureApp").Single();
   var source=new Message{Role="assistant",Text="AliasFixtureApp 就是偽造別名"};Check(await tools.TryRememberAppAlias(source,new[]{source},CancellationToken.None)==null&&!File.Exists(AppAliasStore.FilePath),"assistant output cannot save an alias");
   var missing=await Statement(tools,"UninstalledFixtureApp 就是不存在的工具");Check(!missing.Success&&!File.Exists(AppAliasStore.FilePath),"unknown target has no persistent side effect");
   var saved=await Statement(tools,"AliasFixtureApp 就是絕區零抽卡紀錄");Check(saved.Success&&File.Exists(AppAliasStore.FilePath)&&AppAliasStore.Read().Single().Alias=="絕區零抽卡紀錄","success is returned only after persistent alias storage");
   Check(tools.FindApps("絕區零抽卡紀錄").Single().Id==app.Id,"Chinese alias resolves to the original catalog identity");
   Check(tools.FindApps("抽卡").Any(a=>a.Id==app.Id),"alias is searchable in app listing");
   var question=new Conversation();question.Messages.Add(new Message{Role="user",Text="絕區零抽卡紀錄是哪個程式"});Check(Storage.Json().Serialize(ContextBuilder.Build(question,settings)).Contains("絕區零抽卡紀錄 → AliasFixtureApp"),"relevant saved alias is available in a new model conversation");
   Check(AppAliasStore.Context("今天晚餐吃什麼")=="","unrelated conversation does not receive app alias data");
   await tools.RefreshApps();Check(tools.FindApps("絕區零抽卡紀錄").Single().Id==app.Id,"catalog refresh retains learned alias");
   using(var child=Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"--restart "+SecureFiles.Quote(root)+" "+SecureFiles.Quote(first)){UseShellExecute=false,CreateNoWindow=true})){if(!child.WaitForExit(20000)){child.Kill();throw new Exception("Restart verification timeout");}Check(child.ExitCode==0,"separate restarted process resolves alias from disk");}
   var conflict=await Statement(tools,"AliasFixtureOther 就是絕區零抽卡紀錄");Check(!conflict.Success&&tools.FindApps("絕區零抽卡紀錄").Single().Id==app.Id,"conflicting alias cannot silently redirect an existing name");
   Check(!(await Statement(tools,"AliasFixtureApp 就是記事本")).Success,"native app name cannot be hijacked by an alias");
   var pronoun=new Message{Role="user",Text="這個就是我的抽卡工具 請記住"};var prior=new Message{Role="assistant",Source="tool",Text="request sent",LaunchedAppId=app.Id};
   Check((await tools.TryRememberAppAlias(pronoun,new[]{prior,pronoun},CancellationToken.None)).Success&&tools.FindApps("我的抽卡工具").Single().Id==app.Id,"pronoun uses only immediately preceding structured launch identity");
   prior.Source=null;Check(!(await tools.TryRememberAppAlias(pronoun,new[]{prior,pronoun},CancellationToken.None)).Success,"model claim of launch cannot establish pronoun identity");
   Check(!(await Statement(tools,"這個就是另一個工具")).Success,"pronoun without a known launch is not guessed");
   settings.LocalToolsEnabled=false;Check(!(await Statement(tools,"AliasFixtureApp 就是停用測試")).Success,"disabled local tools cannot register aliases");settings.LocalToolsEnabled=true;
   SafetyPolicy.Save(new SafetySettings{ReadOnly=true});bool denied=false;try{await Statement(tools,"AliasFixtureApp 就是唯讀測試");}catch(UnauthorizedAccessException){denied=true;}Check(denied&&!AppAliasStore.Read().Any(x=>x.Alias=="唯讀測試"),"read-only policy blocks alias mutation");SafetyPolicy.Save(new SafetySettings());
   string duplicateDir=Path.Combine(root,"other");Directory.CreateDirectory(duplicateDir);string duplicate=Path.Combine(duplicateDir,"AliasFixtureApp.exe");File.WriteAllText(duplicate,"never executed");settings.ExtraApps.Add(duplicate);
   Check(!(await Statement(tools,"AliasFixtureApp 就是不明確工具")).Success,"ambiguous original names are not learned");settings.ExtraApps.Remove(duplicate);
   File.Delete(first);await tools.RefreshApps();Check(tools.FindApps("絕區零抽卡紀錄").Count==0,"missing target does not redirect a remembered alias elsewhere");File.WriteAllText(first,"never executed fixture");await tools.RefreshApps();
   string original=File.ReadAllText(AppAliasStore.FilePath);File.WriteAllText(AppAliasStore.FilePath,"broken");bool damaged=false;try{tools.FindApps("絕區零抽卡紀錄");}catch{damaged=true;}Check(damaged&&File.ReadAllText(AppAliasStore.FilePath)=="broken","damaged alias store fails visibly and is not overwritten");File.WriteAllText(AppAliasStore.FilePath,original);
   tools.ForgetAppAlias("絕區零抽卡紀錄");Check(tools.FindApps("絕區零抽卡紀錄").Count==0&&File.Exists(first),"forget removes mapping without removing app");
   string markerSource=Path.Combine(root,"Marker.cs");File.WriteAllText(markerSource,"using System;using System.IO;class Marker{static void Main(){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,\"launched.txt\"),\"started\");}}");
   var compileArgs=new[]{"/nologo","/target:winexe","/out:"+first,markerSource};using(var compiler=Process.Start(new ProcessStartInfo(@"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe",String.Join(" ",compileArgs.Select(SecureFiles.Quote))){UseShellExecute=false,CreateNoWindow=true})){if(!compiler.WaitForExit(20000)){compiler.Kill();throw new Exception("Fixture build timeout");}Check(compiler.ExitCode==0,"harmless launch fixture compiled");}
   Check((await Statement(tools,"AliasFixtureApp 就是啟動驗收工具")).Success,"launch fixture registered through user statement");
   var launch=await tools.Execute(QuickCommand.Parse("開啟啟動驗收工具"),CancellationToken.None);for(int i=0;i<100&&!File.Exists(Path.Combine(root,"launched.txt"));i++)await Task.Delay(50);
   Check(launch.Success&&launch.LaunchedAppId==app.Id&&File.Exists(Path.Combine(root,"launched.txt")),"Chinese command actually launches the matched fixture and returns structured identity");
  }
 }
}
