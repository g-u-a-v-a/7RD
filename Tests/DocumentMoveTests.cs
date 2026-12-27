using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using WhaleDesk;

internal static class DocumentMoveTests {
 static int count;
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);count++;
 }
 static void Refuse(Action action,string label){
  try{action();}
  catch(Exception ex){
   if(ex is IOException||ex is InvalidOperationException||ex is UnauthorizedAccessException){Check(true,label);return;}
   throw;
  }
  throw new Exception(label);
 }
 static DocumentPlan All(string root){
  var plan=DocumentPlan.Scan(root,true,CancellationToken.None);
  foreach(var item in plan.Items)item.Selected=true;
  return plan;
 }
 static ScreenshotResult Move(DocumentPlan plan){
  return DocumentMove.Run(DocumentMove.Prepare(plan),false);
 }
 static void Structure(string source){
  Func<string,string> read=name=>File.ReadAllText(Path.Combine(source,name+".cs"));
  var code=String.Join("\n",new[]{"DocumentPage","DocumentPlan","DocumentMove","ScreenshotMove"}.Select(read));
  Check(!Regex.IsMatch(code,@"\b(File|Directory)\s*\.\s*(Delete|Copy|Move|Replace)\s*\(|MOVEFILE_(REPLACE_EXISTING|COPY_ALLOWED)",RegexOptions.IgnoreCase),
   "no delete, copy, overwrite or alternative move APIs");
  var engine=read("ScreenshotMove");
  Check(Regex.Matches(engine,@"\bMoveFileEx\s*\(").Count==2&&engine.Contains("MoveFileEx(from,to,0)"),"single rename call with zero flags");
  Check(engine.Contains("file.Flush(true)")&&engine.IndexOf("Append(file,Storage.Json().Serialize(attempt))",StringComparison.Ordinal)>0&&
   engine.IndexOf("Serialize(attempt)",StringComparison.Ordinal)<engine.IndexOf("MoveFileEx(from,to,0)",StringComparison.Ordinal),"flush intent before rename");
  Check(read("DocumentPage").Contains("MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel"),"default confirmation is cancel");
 }
 internal static void Run(string escape,string outside,string source){
  Structure(source);
  var root=Directory.CreateDirectory(escape+"-documents").FullName;
  var data=Storage.Root=root+"-Data";
  SecureFiles.Home=root+"-Home";
  var sub=Directory.CreateDirectory(Path.Combine(root,@"子目錄\第二層")).FullName;
  foreach(string ext in "pdf doc docx xls xlsx ppt pptx txt md csv zip".Split(' '))
   File.WriteAllText(Path.Combine(sub,"sample."+ext),"duplicate");
  var keep=Path.Combine(root,"keep.pdf");
  File.WriteAllText(keep,"duplicate");
  var plan=DocumentPlan.Scan(root,true,CancellationToken.None);
  Refuse(()=>DocumentMove.Prepare(plan),"empty selection refused");
  foreach(var i in plan.Items)i.Selected=i.Name!="keep.pdf";
  Check(plan.Items.Count==12&&plan.DuplicateGroups==1&&plan.Items.All(i=>i.Digest.Length==64&&i.FileId.Length==24),"11 formats and duplicate identities captured");
  Func<DocumentItem,string> src=i=>Path.Combine(root,i.Relative);
  Func<DocumentItem,string> dst=i=>Path.Combine(root,i.Target);
  Storage.Root=data+"-blocked";
  File.WriteAllText(Storage.Root,"blocked");
  Refuse(()=>Move(plan),"journal unavailable");
  Check(plan.Items.All(i=>File.Exists(src(i)))&&!Directory.Exists(Path.Combine(root,"整理後")),"no rename or output without journal");
  Storage.Root=data;
  var result=Move(plan);
  Check(result.Success==11&&result.Details.Count==11&&plan.Items.All(i=>File.Exists(src(i))!=i.Selected&&File.Exists(dst(i))==i.Selected&&
   SecureFiles.HashFile(i.Selected?dst(i):src(i))==i.Digest),"selected files only, nested paths, all hashes preserved");
  Check(All(root).Items.Single().Name=="keep.pdf","recursive rescan ignores output");
  var last=DocumentMove.Last();
  var logs=Path.Combine(data,"DocumentMoves");
  var log=Path.Combine(logs,last.Id+".jsonl");
  var lines=File.ReadAllLines(log);
  Check(lines.Length==23&&last.Remaining.Count==11&&ScreenshotMove.Last()==null&&
   last.Entries.All(e=>plan.Items.Any(i=>e.Relative==i.Relative&&e.Target==i.Target&&e.Digest==i.Digest&&
    e.FileId==i.FileId&&e.Bytes==i.Bytes&&e.UtcTicks==i.Modified.ToUniversalTime().Ticks)),"separate durable plan and 11 intent/outcome pairs");
  Storage.Root=data+"-interrupted";
  var recovery=Directory.CreateDirectory(Path.Combine(Storage.Root,"DocumentMoves")).FullName;
  File.WriteAllLines(Path.Combine(recovery,Path.GetFileName(log)),lines.Take(lines.Length-1));
  Check(DocumentMove.Last().Remaining.Count==11,"missing receipt reconciled by identity");
  var recoveryPath=Path.Combine(recovery,Path.GetFileName(log));
  string originalHash=SecureFiles.HashFile(recoveryPath);
  var interrupted=DocumentMove.History().Items.Single();
  Check(interrupted.Success==11&&SecureFiles.HashFile(recoveryPath)==originalHash,"listing reconciles interrupted receipt without appending");
  File.AppendAllText(recoveryPath,"1");
  Refuse(()=>DocumentMove.Restore(interrupted),"receipt added after listing invalidates selection");
  File.AppendAllText(recoveryPath,"\n"+lines[1]+"\n1");
  var damaged=DocumentMove.History();
  Check(damaged.Items.Count==0&&damaged.Errors.Count==1&&damaged.Errors[0].Contains(last.Id),"duplicate success in valid JSON rejected");
  Storage.Root=data;
  var conflict=plan.Items.First(i=>i.Selected);
  File.WriteAllText(src(conflict),"occupied");
  result=DocumentMove.Run(last,true);
  Check(result.Success==10&&result.Skipped==1&&File.ReadAllText(src(conflict))=="occupied"&&
   SecureFiles.HashFile(dst(conflict))==conflict.Digest&&DocumentMove.Last().Remaining.Count==1,"partial undo leaves conflict and pending original intact");
  Refuse(()=>DocumentMove.Run(last,true),"stale undo refused");
  File.Move(src(conflict),src(conflict)+".aside");
  File.Move(dst(conflict),dst(conflict)+".saved");
  File.WriteAllText(dst(conflict),"duplicate");
  File.SetLastWriteTime(dst(conflict),conflict.Modified);
  Check(DocumentMove.Run(DocumentMove.Last(),true).Skipped==1&&!File.Exists(src(conflict))&&
   DocumentMove.Last().Remaining.Count==1,"undo skips replacement even with identical digest and timestamp");
  File.Move(dst(conflict),dst(conflict)+".aside");
  File.Move(dst(conflict)+".saved",dst(conflict));
  Check(DocumentMove.Run(DocumentMove.Last(),true).Success==1&&plan.Items.All(i=>SecureFiles.HashFile(src(i))==i.Digest)&&
   Directory.Exists(Path.GetDirectoryName(dst(conflict))),"retry only outstanding item, retain folders");
  Check(DocumentMove.Last()==null,"completed batch hidden");
  Refuse(()=>DocumentMove.Run(last,true),"completed batch cannot replay");

  plan=All(root);
  Func<int,string> path=n=>src(plan.Items[n]);
  Func<int,string> target=n=>dst(plan.Items[n]);
  Directory.CreateDirectory(Path.GetDirectoryName(target(0)));
  File.WriteAllText(target(0),"existing");
  File.WriteAllText(path(1),"changed size");
  File.SetLastWriteTime(path(2),plan.Items[2].Modified.AddMinutes(1));
  File.WriteAllText(path(3),"DUPLICATE");
  File.SetLastWriteTime(path(3),plan.Items[3].Modified);
  File.Move(path(4),path(4)+".original");
  File.WriteAllText(path(4),"duplicate");
  File.SetLastWriteTime(path(4),plan.Items[4].Modified);
  using(File.OpenRead(path(5)))result=Move(plan);
  Check(result.Success==6&&result.Skipped==5&&result.Failed==1&&result.Details.Count==12&&
   plan.Items.Take(6).All(i=>result.Issues.ContainsKey(i.Relative)&&File.Exists(src(i))),"individual results include skipped, failed and successful files");
  Check(File.ReadAllText(target(0))=="existing"&&Directory.GetFiles(Path.GetDirectoryName(target(0))).Length==1,"same name preserved without suffix");
  Check(result.Summary.Contains("內容已變更")&&result.Summary.Contains("已被替換")&&plan.Items.Skip(1).Take(5).All(i=>!File.Exists(dst(i))),
   "size, timestamp, digest, identity and sharing failures leave sources in place");
  last=DocumentMove.Last();
  var history=File.ReadAllText(Path.Combine(logs,last.Id+".jsonl"));
  Check(last.Remaining.Count==6&&history.Contains("skipped")&&history.Contains("failed"),"persisted per-item issues and successes");
  var bad=All(root);
  bad.Items[0].Relative=@"..\escape.pdf";
  foreach(var item in bad.Items.Skip(1))item.Category="其他";
  Check(Move(bad).Failed==6&&DocumentMove.Last().Id==last.Id,"traversal and wrong categories blocked without hiding last success");
  File.WriteAllText(Path.Combine(escape,"test.txt"),"test");
  Check(Move(All(escape)).Failed==1&&!Directory.EnumerateFileSystemEntries(outside).Any()&&File.Exists(Path.Combine(escape,"test.txt")),"output junction cannot redirect file or folder creation");
  var newer=All(root);
  foreach(var item in newer.Items)item.Selected=item.Name==plan.Items[1].Name;
  Check(Move(newer).Success==1&&DocumentMove.Last().Remaining.Count==1,"new success supersedes old partial batch");
  Refuse(()=>DocumentMove.Run(last,true),"older successful batch refused");
  Check(DocumentMove.Run(DocumentMove.Last(),true).Success==1&&DocumentMove.Last()==null&&File.Exists(log)&&
   File.Exists(Path.Combine(logs,last.Id+".jsonl")),"history retained without falling back after undo");
  var listing=DocumentMove.History();
  var selected=listing.Items.Single(i=>i.Id==last.Id);
  Check(selected.Tool=="整理檔案"&&selected.Success==6&&selected.Skipped==5&&selected.Failed==1&&
   selected.Unknown==0&&selected.Remaining==6,"old batch has exact forward counts");
  Refuse(()=>ScreenshotMove.Restore(selected),"cross-tool restore refused");
  File.WriteAllText(path(6),"keep");
  result=DocumentMove.Restore(selected);
  Check(result.Success==5&&result.Skipped==1&&result.Details.Count==6&&File.ReadAllText(path(6))=="keep"&&
   File.Exists(target(6)),"selected restore reports conflict and each success");
  Refuse(()=>DocumentMove.Restore(selected),"stale history selection refused");
  selected=DocumentMove.History().Items.Single(i=>i.Id==last.Id);
  Check(selected.Remaining==1&&selected.Skipped==5&&selected.Detail.Contains("部分復原"),"retry status excludes undo issues from forward counts");
  File.Move(path(6),path(6)+".aside");
  Check(DocumentMove.Restore(selected).Success==1&&SecureFiles.HashFile(path(6))==plan.Items[6].Digest,"retry only selected outstanding file");
  Refuse(()=>DocumentMove.Restore(selected),"completed selection cannot replay");
  var done=DocumentMove.History().Items.Single(i=>i.Id==last.Id);
  Refuse(()=>DocumentMove.Restore(done),"completed history row rejected by engine");
  SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
  Refuse(()=>Move(All(root)),"read-only policy blocks document moves");
  Console.WriteLine("DocumentMove "+count+" passed");
 }
}
