using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using WhaleDesk;
class LaunchLearningTests {
 static List<string> log=new List<string>();static void Check(bool ok,string label){if(!ok)throw new Exception(label);log.Add("PASS: "+label);}static Message User(string t){return new Message{Role="user",Text=t};}
 static async Task Run(string root,string probe){SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(root);var s=new Settings{AutoStartModel=false,ExtraApps=new List<string>(),SearchFolders=new List<string>()};Storage.SaveSettings(s);
  string exit=Path.Combine(root,"ExitProbe.exe");File.Copy(probe,exit);using(var tools=new LocalTools(s)){
   var missing=await tools.Execute(new ToolCall{Name="open_app",Arguments="{\"name\":\"驗收別名\"}"},CancellationToken.None);var candidate=await tools.ResolveHelp(missing.Help,User(probe),CancellationToken.None);var launched=await tools.ResolveHelp(candidate.Help,User("確認"),CancellationToken.None);
   Check(launched.Success&&launched.PendingAlias=="驗收別名"&&AppAliasStore.Read().Count==0,"Windows accepting launch does not yet save the requested alias");
   await tools.VerifyLaunch(launched,CancellationToken.None);Check(launched.LaunchEvidence.State=="window_observed"&&AppAliasStore.Read().Single().Alias=="驗收別名","observed exact fixture window commits the user-confirmed alias");
   using(var restarted=new LocalTools(Storage.LoadSettings())){await restarted.RefreshApps();Check(restarted.FindApps("驗收別名").Single().Path==probe,"saved alias survives a newly constructed app service");}
   var absent=await tools.Execute(new ToolCall{Name="open_app",Arguments="{\"name\":\"不應學會的別名\"}"},CancellationToken.None);var choice=await tools.ResolveHelp(absent.Help,User(exit),CancellationToken.None);var quit=await tools.ResolveHelp(choice.Help,User("確認"),CancellationToken.None);await tools.VerifyLaunch(quit,CancellationToken.None);Check(quit.LaunchEvidence.State!="window_observed"&&!AppAliasStore.Read().Any(a=>a.Alias=="不應學會的別名"),"immediate process exit never saves an unverified success alias");
  }
 }
 static int Main(string[] args){try{Run(args[0],args[1]).GetAwaiter().GetResult();}catch(Exception e){log.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[2],log);Console.WriteLine(String.Join("\n",log));return Environment.ExitCode;}
}
