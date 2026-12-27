using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WhaleDesk;

internal static class DocumentPlanTests {
 static int count;
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);count++;
 }
 static IEnumerable<string> Snapshot(string root){
  foreach(var entry in new DirectoryInfo(root).EnumerateFileSystemInfos().OrderBy(e=>e.Name,StringComparer.Ordinal)){
   bool link=(entry.Attributes&FileAttributes.ReparsePoint)!=0;
   // NTFS parent enumeration can still report the directory timestamp from before its children were created.
   var modified=entry is DirectoryInfo&&!link?Directory.GetLastWriteTimeUtc(entry.FullName):entry.LastWriteTimeUtc;
   string info=entry.FullName+" "+modified.Ticks;
   if(link)yield return "L "+info;
   else if(entry is DirectoryInfo){
    yield return "D "+info;
    foreach(string line in Snapshot(entry.FullName))yield return line;
   }else{
    using(var sha=SHA256.Create())
    using(var file=File.OpenRead(entry.FullName))
     yield return "F "+info+" "+Convert.ToBase64String(sha.ComputeHash(file));
   }
  }
 }
 static void Reject(string path,string label){
  try{DocumentPlan.Scan(path,true,CancellationToken.None);}
  catch(IOException){Check(true,label);return;}
  throw new Exception(label);
 }
 static IEnumerable<T> Find<T>(DependencyObject parent) where T:DependencyObject{
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var child=VisualTreeHelper.GetChild(parent,i);
   if(child is T)yield return (T)child;
   foreach(var element in Find<T>(child))yield return element;
  }
 }
 static void Page(string root){
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
  var host=new DockPanel();
  string prompt=null;
  int prompts=0;
  bool approve=false;
  var page=new DocumentPage(host,CancellationToken.None,message=>{prompt=message;prompts++;return approve;});
  var window=new Window{Content=host,Width=480,Height=560,ShowInTaskbar=false};
  try{
   window.Show();
   Action layout=()=>{window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();};
   layout();
   var list=Find<ListBox>(host).Single(l=>l.IsVisible);
   var recursive=Find<CheckBox>(host).Single(c=>Object.Equals(c.Content,"含子資料夾"));
   var filter=Find<CheckBox>(host).Single(c=>Object.Equals(c.Content,"只看重複項目（唯讀）"));
   Check(!filter.IsEnabled&&filter.IsChecked==false,"duplicate view off before scan");
   Func<string,Button> button=name=>Find<Button>(host).Single(b=>Object.Equals(b.Content,name));
   Action<string> click=name=>{button(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));layout();};
   Func<string,bool> shown=value=>Find<TextBlock>(host).Any(t=>t.Text.Contains(value));
   Func<int,bool> selected=n=>list.Items.Cast<DocumentItem>().Count(i=>i.Selected)==n&&shown("已勾選 "+n+" ·");
   Action<string> execute=name=>{
    click(name);
    var timer=System.Diagnostics.Stopwatch.StartNew();
    while(!button("開始盤點").IsEnabled&&timer.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
   };
   Action scan=()=>execute("開始盤點");
   Check(!button("開始盤點").IsEnabled&&recursive.IsChecked==false&&list.Items.Count==0,"idle without recursion");
   Check(Find<Button>(host).Where(b=>b.Content is string).Select(b=>b.Content).SequenceEqual(
    new object[]{"選擇資料夾","開始盤點","全選","全不選","搬移勾選項目","復原上一批","搬移歷史"}),"manual plan, move and undo controls");
   Check(!button("搬移勾選項目").IsEnabled,"move disabled before scan");
   page.Choose(root);layout();
   Check(button("開始盤點").IsEnabled&&list.Items.Count==0,"choosing alone does not scan");
   scan();
   Check(list.Items.Count==11&&selected(0)&&shown("略過 2 項")&&shown("未截斷"),"manual scan and visible skipped count");
   filter.IsChecked=true;layout();
   Check(filter.IsEnabled&&!list.IsVisible&&Find<TextBlock>(host).Any(t=>t.IsVisible&&t.Text.Contains("沒有重複檔案")),
    "no duplicates in nonrecursive scan");
   filter.IsChecked=false;layout();
   var box=Find<CheckBox>(list).First();
   var toggle=(System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(box);
   toggle.Toggle();layout();Check(selected(1)&&button("搬移勾選項目").IsEnabled,"check one enables move");
   var picked=list.Items.Cast<DocumentItem>().Single(i=>i.Selected);
   click("搬移勾選項目");
   Check(prompts==1&&prompt.Contains("1 項")&&prompt.Contains(picked.Bytes+" B")&&prompt.Contains(Path.Combine(root,"整理後"))&&
    selected(1)&&!Directory.Exists(Storage.Root)&&!Directory.Exists(Path.Combine(root,"整理後")),"cancel one confirmation without journal or move");
   toggle.Toggle();layout();Check(selected(0)&&!button("搬移勾選項目").IsEnabled,"uncheck disables move");
   click("全選");Check(selected(11)&&Find<CheckBox>(list).All(c=>c.IsChecked==true),"select all");
   click("全不選");Check(selected(0)&&Find<CheckBox>(list).All(c=>c.IsChecked==false),"clear selection");
   recursive.IsChecked=true;layout();
   Check(list.Items.Count==0,"changing scope clears without scanning");
   scan();
   Check(list.Items.Count==14&&selected(0)&&shown("重複 2 組"),"recursive results");
   filter.IsChecked=true;layout();
   var view=Find<ListBox>(host).Single(l=>l.IsVisible);
   var lines=view.Items.Cast<string>().ToArray();
   var copies=list.Items.Cast<DocumentItem>().Where(i=>i.Duplicate>0).ToArray();
   Check(lines.Length==6&&copies.All(i=>lines.Any(s=>s.Contains(i.Digest))&&
    lines.Any(s=>s.Contains(i.Relative+"\n"+i.Bytes+" B · 修改 "+i.Modified.ToString("yyyy-MM-dd HH:mm:ss"))))&&
    lines.Count(s=>s.StartsWith("建議保留"))==2&&lines.All(s=>!s.Contains("other.docx")),
    "duplicate filter shows hashes, paths, sizes, times and one suggestion per group");
   Check(!Find<CheckBox>(view).Any()&&!button("搬移勾選項目").IsVisible&&!button("復原上一批").IsVisible&&
    selected(0)&&prompts==1,"inspection hides actions and never checks files");
   filter.IsChecked=false;layout();
   click("全選");filter.IsChecked=true;layout();filter.IsChecked=false;layout();
   Check(selected(14)&&list.IsVisible&&prompts==1,"view switch preserves manual selection");
   filter.IsChecked=true;layout();
   string demo=Directory.CreateDirectory(root+"-page").FullName;
   string original=Path.Combine(demo,"demo.md");
   File.WriteAllText(original,"demo");
   page.Choose(demo);
   Check(!filter.IsEnabled&&filter.IsChecked==false&&view.Items.Count==0,"changing folder clears duplicate results");
   scan();
   click("全選");
   approve=true;
   execute("搬移勾選項目");
   Check(prompts==2&&shown("搬移結果")&&list.Items.Count==0&&!button("搬移勾選項目").IsEnabled&&
    !File.Exists(original)&&DocumentMove.Last().Remaining.Count==1,"approved move clears stale plan and reports result");
   approve=false;
   execute("復原上一批");
   Check(prompts==3&&prompt.Contains(demo)&&prompt.Contains("1 項")&&!File.Exists(original)&&
    DocumentMove.Last().Remaining.Count==1,"cancel undo retains pending item");
   approve=true;
   execute("復原上一批");
   Check(prompts==4&&shown("復原結果")&&File.ReadAllText(original)=="demo"&&DocumentMove.Last()==null,"approved undo restores document");
   execute("復原上一批");
   Check(prompts==4&&shown("沒有可復原的批次"),"no replay prompt");
   scan();click("全選");execute("搬移勾選項目");
   var older=DocumentMove.Last();
   Thread.Sleep(16);
   string newer=Path.Combine(demo,"new.txt");
   File.WriteAllText(newer,"new");
   scan();click("全選");execute("搬移勾選項目");
   var logs=Path.Combine(Storage.Root,"DocumentMoves");
   File.WriteAllText(Path.Combine(logs,"broken.jsonl"),"{broken");
   var before=Snapshot(logs).ToArray();
   click("搬移歷史");
   var wait=System.Diagnostics.Stopwatch.StartNew();
   while(!button("搬移歷史").IsEnabled&&wait.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
   var rows=Find<ListBox>(host).Single(l=>l!=list&&l.IsVisible);
   var history=rows.Items.Cast<MoveHistoryItem>().ToArray();
   Check(prompts==6&&history.Length==3&&history[1].Id==older.Id&&history[0].Time>=history[1].Time&&
    history[2].Detail.Contains("已復原")&&shown("已跳過")&&shown("broken.jsonl")&&before.SequenceEqual(Snapshot(logs)),
    "manual history sorted newest first, damaged log reported, read-only listing");
   rows.SelectedIndex=2;layout();
   Check(!button("復原所選批次").IsEnabled,"completed row disabled");
   rows.SelectedIndex=1;layout();approve=false;
   execute("復原所選批次");
   Check(prompts==7&&prompt.Contains(history[1].Detail)&&prompt.Contains(demo)&&!File.Exists(original)&&
    before.SequenceEqual(Snapshot(logs)),"cancel selected old batch without writing");
   approve=true;execute("復原所選批次");
   Check(prompts==8&&File.ReadAllText(original)=="demo"&&!File.Exists(newer)&&shown("成功 demo.md")&&
    ((MoveHistoryItem)rows.Items[1]).Remaining==0&&!button("復原所選批次").IsEnabled,
    "selected old batch restored, newer untouched, list refreshed");
  }finally{window.Close();}
 }
 static void Groups(string root){
  Directory.CreateDirectory(root);
  var early=new DateTime(2025,1,1);
  foreach(string name in new[]{"z.txt","c.pdf","b.md","a.txt","d.csv"}){
   string file=Path.Combine(root,name);
   File.WriteAllText(file,name=="b.md"||name=="d.csv"?"":"abc");
   File.SetLastWriteTime(file,name=="a.txt"?early.AddDays(1):early);
  }
  var plan=DocumentPlan.Scan(root,false,CancellationToken.None);
  var first=plan.Groups.First();
  Check(plan.Groups.Count==2&&first.Copies.All(i=>i.Duplicate==1)&&plan.Groups[1].Copies.All(i=>i.Duplicate==2)&&
   plan.Items.First().Name=="a.txt","group numbers follow first ordinal path");
  Check(first.Copies.Select(i=>i.Name).SequenceEqual(new[]{"c.pdf","z.txt","a.txt"})&&
   first.Rows().ElementAt(1).StartsWith("建議保留 · c.pdf")&&plan.Items.All(i=>!i.Selected),
   "oldest first with ordinal path tie break, no auto selection");
  Check(first.Reclaimable==6&&first.Rows().First().Contains("3 份 · 預估可釋放 6 B")&&plan.Groups[1].Reclaimable==0,
   "one retained copy, three files and zero byte group");
  var aliases=new DocumentDuplicateGroup(new[]{new DocumentItem{Bytes=3,FileId="same"},
   new DocumentItem{Bytes=3,FileId="same"}},1);
  Check(aliases.Reclaimable==0,"shared file identity does not inflate estimate");
 }
 [STAThread] static int Main(string[] args){
  try{
   string root=args[0],outside=args[1];
   Storage.Root=root+"-Data";
   SecureFiles.Home=root+"-Home";
   Groups(root+"-groups");
   string sub=Directory.CreateDirectory(Path.Combine(root,"子目錄")).FullName;
   string locked=Path.Combine(root,"locked.txt");
   var extensions="PDF doc DOCX xls XLSX ppt PPTX txt MD csv ZIP".Split(' ');
   var categories="PDF 文件 文件 試算表 試算表 簡報 簡報 文字 文字 試算表 壓縮檔".Split(' ');
   for(int i=0;i<extensions.Length;i++)
    File.WriteAllText(Path.Combine(root,"樣本."+extensions[i]),new string('a',i+1));
   string pdf=Path.Combine(root,"樣本.PDF");
   File.SetLastWriteTime(pdf,new DateTime(2026,12,7,12,30,0));
   File.WriteAllText(Path.Combine(sub,"樣本.PDF"),"a");
   File.WriteAllText(Path.Combine(sub,"other.docx"),"b");
   File.WriteAllText(Path.Combine(sub,"copy.md"),"aa");
   File.WriteAllText(Path.Combine(root,"ignore.png"),"a");
   File.WriteAllText(Path.Combine(outside,"hidden.txt"),"a");
   File.WriteAllText(locked,"unique locked content");
   var before=Snapshot(root).Concat(Snapshot(outside)).ToArray();
   var token=CancellationToken.None;
   using(File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.None)){
    var top=DocumentPlan.Scan(root,false,token);
    Check(top.Items.Count==11&&extensions.All(x=>top.Items.Any(i=>i.Name=="樣本."+x)),"11 formats, mixed case, excludes PNG and descendants");
    Check(top.Skipped==2&&top.Summary.Contains("略過 2 項"),"junction and locked file skipped");
    Check(top.DuplicateGroups==0&&top.Summary.Contains("66 B"),"unique sizes and total bytes");
    Check(top.Items.Single(i=>i.Extension==".PDF").Modified==File.GetLastWriteTime(pdf),"modification time");
    var full=DocumentPlan.Scan(root+@"\",true,token);
    Check(full.Items.Count==14&&full.Skipped==2&&full.Items.Count(i=>i.Relative.StartsWith(@"子目錄\"))==3,"recursive list excludes linked tree");
    Check(full.Items.All(i=>{
     int index=Array.FindIndex(extensions,x=>("."+x).Equals(i.Extension,StringComparison.OrdinalIgnoreCase));
     var file=new FileInfo(Path.Combine(root,i.Relative));
     return file.Length==i.Bytes&&file.LastWriteTime==i.Modified&&i.Category==categories[index]&&
      i.Target==Path.Combine("整理後",categories[index],i.Relative)&&i.Reason.Contains(i.Extension)&&
      i.Detail.Contains(i.Relative)&&i.Detail.Contains(i.Reason);
    })&&full.Items.Select(i=>i.Target).Distinct().Count()==14,"each row metadata, category, reason and distinct relative target");
    var matches=full.Items.Where(i=>i.Duplicate>0).ToList();
    Check(full.DuplicateGroups==2&&matches.Count==4&&matches.GroupBy(i=>i.Duplicate).All(g=>g.Count()==2&&
     g.Select(i=>i.Bytes).Distinct().Count()==1&&g.All(i=>i.Reason.Contains("只保留一份"))),"two duplicate groups across names and extensions");
    Check(full.Items.Single(i=>i.Name=="other.docx").Duplicate==0,"same size, different content");
    Check(full.Summary.Contains("共 14 筆")&&full.Summary.Contains("70 B")&&full.Summary.Contains("重複 2 組"),"recursive summary");
    Page(root);
   }
   Reject(Path.GetPathRoot(root),"disk root rejected");
   Reject(@"\\invalid.example\share","UNC rejected");
   Reject(@"\\?\C:\fixture","device path rejected");
   Reject(Path.Combine(root,"link"),"junction root rejected");
   Check(before.SequenceEqual(Snapshot(root).Concat(Snapshot(outside))),"paths, directory entries, UTC ticks and SHA-256 unchanged");
   Check(!Directory.Exists(Path.Combine(root,"整理後")),"no target folder");
   string bulk=Directory.CreateDirectory(root+"-limit").FullName;
   for(int i=0;i<2000;i++)File.WriteAllBytes(Path.Combine(bulk,i+".txt"),new byte[i]);
   var exact=DocumentPlan.Scan(bulk,false,token);
   Check(exact.Items.Count==2000&&!exact.Truncated,"2000 documents at exact limit");
   File.WriteAllText(Path.Combine(bulk,"extra.txt"),"extra");
   var cut=DocumentPlan.Scan(bulk,false,token);
   Check(cut.Items.Count==2000&&cut.Truncated&&cut.Summary.Contains("已截斷"),"2001 documents explicitly truncated");
   foreach(string name in new[]{"DocumentPlan.cs","DocumentPage.cs"}){
    string source=File.ReadAllText(Path.Combine(args[2],name));
    Check(!Regex.IsMatch(source,@"\b(FileMode|FileAccess|StreamWriter|BinaryWriter|FileStream|ScreenshotMove|Process)\b|\.(Write\w*|Append\w*|Create\w*|Delete|Copy|Move|MoveTo|Replace|SetAttributes|SetLastWriteTime\w*|Save)\s*\("),"no common mutation APIs in "+name);
   }
   Console.WriteLine("DocumentPlan "+count+" passed");
   DocumentMoveTests.Run(args[3],args[4],args[2]);
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
