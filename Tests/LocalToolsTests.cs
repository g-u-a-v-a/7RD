using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using WhaleDesk;
class LocalToolsTests {
 static List<string> report=new List<string>();
 static void Check(bool value,string label){if(!value)throw new Exception(label);report.Add("PASS: "+label);}
 static void Main(string[] args){try{Run(args[1]).GetAwaiter().GetResult();}catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],report,Encoding.UTF8);}
 static async Task Wait(Func<bool> condition,string label){for(int i=0;i<100&&!condition();i++)await Task.Delay(100);Check(condition(),label);}
 static async Task Run(string baseDir){
  string root=Path.Combine(Path.GetFullPath(baseDir),"tools-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);string nested=Path.Combine(root,"子資料夾");Directory.CreateDirectory(nested);
  File.WriteAllText(Path.Combine(root,"季度 報告.PDF"),"fixture");File.WriteAllText(Path.Combine(nested,"季度 報告.txt"),"fixture");File.WriteAllText(Path.Combine(root,"special[1].txt"),"fixture");
  var result=LocalTools.SearchFolders(new[]{root,nested},"季度",CancellationToken.None);Check(result.Files.Count==2,"recursive Unicode filename search and overlapping-root deduplication");
  result=LocalTools.SearchFolders(new[]{root},"報告 *.pdf",CancellationToken.None);Check(result.Files.Count==1&&result.Files[0].Name.EndsWith("PDF"),"AND terms and case-insensitive extension glob");
  Check(LocalTools.SearchFolders(new[]{root},"special[1]",CancellationToken.None).Files.Count==1,"regex metacharacters treated literally");
  Check(LocalTools.SearchFolders(new[]{root},"definitely-missing",CancellationToken.None).Files.Count==0,"no match returns empty results");
  bool cancelled=false;using(var cancel=new CancellationTokenSource()){cancel.Cancel();try{LocalTools.SearchFolders(new[]{root},"*",cancel.Token);}catch(OperationCanceledException){cancelled=true;}}Check(cancelled,"search observes cancellation");
  for(int i=0;i<45;i++)File.WriteAllText(Path.Combine(root,"bound"+i+".txt"),"");Check(LocalTools.SearchFolders(new[]{root},"bound",CancellationToken.None).Files.Count==40,"result count bounded at 40");
  Storage.Root=Path.Combine(root,"Data");var settings=new Settings{SearchFolders=new List<string>{root}};var tools=new LocalTools(settings);Check(tools.CanAccess(Path.Combine(nested,"季度 報告.txt")),"result action accepts file inside configured root");
  string sibling=root+"-outside";Directory.CreateDirectory(sibling);string outside=Path.Combine(sibling,"other.txt");File.WriteAllText(outside,"");Check(!tools.CanAccess(outside),"root-prefix sibling escape rejected");
  Check(!tools.CanAccess(Path.Combine(root,"..",Path.GetFileName(sibling),"other.txt")),"path traversal outside root rejected");
  bool denied=false;try{tools.OpenFile(outside,false);}catch(IOException){denied=true;}Check(denied,"opening a stale or out-of-scope result rejected");
  string script=Path.Combine(root,"test.cmd");File.WriteAllText(script,"echo fixture");denied=false;try{tools.OpenFile(script,false);}catch(IOException){denied=true;}Check(denied,"file search results cannot execute scripts");
  Check(!LocalTools.AllowedApp(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","cmd.exe")),"command interpreter excluded from app catalog");
  Check(QuickCommand.Parse("幫我開啟記事本").Name=="open_app"&&QuickCommand.Parse("找檔案 報告").Name=="search_files","command parser recognizes names for local tooling; chat dispatch is tested separately");
  Check(QuickCommand.Parse("不要開啟記事本")==null&&QuickCommand.Parse("請解釋開啟記事本的方法")==null&&QuickCommand.Parse("開啟記事本的方法")==null,"negation and instructional questions do not trigger fast-path launch");
  await tools.RefreshApps();Check(tools.FindApps("notepad").Any(a=>a.Name=="記事本"),"installed app catalog and aliases");
  var unknown=await tools.Execute(new ToolCall{Name="open_app",Arguments="{\"name\":\"notepad & whoami\"}"},CancellationToken.None);Check(!unknown.Success,"shell-like app input cannot become command arguments");
  settings.LocalToolsEnabled=false;var disabled=await tools.Execute(new ToolCall{Name="search_files",Arguments="{\"query\":\"*\"}"},CancellationToken.None);Check(!disabled.Success,"disabled tools never execute through dispatcher");Check(!tools.Launch(tools.FindApps("notepad")[0].Id).Success,"disabled tools cannot launch from saved result cards");
  var restored=Storage.Json().Deserialize<Settings>("{\"Endpoint\":\"http://127.0.0.1:1234\",\"PetX\":123,\"PetY\":456}");Check(restored.LocalToolsEnabled&&restored.SearchFolders!=null&&restored.PetX==123,"stage-one settings migrate without losing position");
  Check(LocalTools.GameUri("steam://rungameid/1145350")&&!LocalTools.GameUri("steam://install/1145350")&&!LocalTools.GameUri("file:///C:/test.exe")&&!LocalTools.GameUri("steam://rungameid/1;bad"),"game launcher accepts only supported launch URI shapes");
  await Wait(()=>tools.Index.Ready,"initial filename index finishes");Check(tools.Index.NewCount==0,"initial existing files are not marked new");
  string fresh=Path.Combine(root,"fresh-image.png");File.WriteAllText(fresh,"filename-only fixture");await Wait(()=>tools.Index.Recent("圖片").Files.Any(f=>f.Path==fresh),"new file watcher detects image category and new marker");
  var found=tools.Index.Find("fresh",new[]{root},CancellationToken.None);Check(found.Files.Count==1,"indexed filename lookup finds new file");tools.Index.MarkSeen(found.Files);Check(!tools.Index.Recent("all").Files.Any(f=>f.Path==fresh),"mark-seen updates metadata without changing file");Check(File.ReadAllText(fresh)=="filename-only fixture","marker does not modify original file");
  string renamed=Path.Combine(root,"renamed-image.png");File.Move(fresh,renamed);await Wait(()=>tools.Index.Find("renamed",new[]{root},CancellationToken.None).Files.Count==1&&tools.Index.Find("fresh",new[]{root},CancellationToken.None).Files.Count==0,"rename reconciles old and new index entries");
  File.Delete(renamed);await Wait(()=>tools.Index.Find("renamed",new[]{root},CancellationToken.None).Files.Count==0,"deleted fixture is absent from results");
  MemoryNotes.Save("請使用繁體中文，偏好簡潔說明。");Check(MemoryNotes.Read().Contains("繁體中文"),"editable memory persists on disk");var conversation=new Conversation();conversation.Messages.Add(new Message{Role="user",Text="hello"});Check(Storage.Json().Serialize(ContextBuilder.Build(conversation)).Contains("偏好簡潔說明"),"saved memory is injected into a new conversation");MemoryNotes.Save("");Check(MemoryNotes.Read()=="","empty memory save clears active background notes");tools.Dispose();
 }
}
