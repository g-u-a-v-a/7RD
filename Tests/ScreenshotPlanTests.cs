using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WhaleDesk;

internal static class ScreenshotPlanTests {
 static int count;
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);count++;
 }
 static string[] Snapshot(string root){
  return Directory.GetFileSystemEntries(root,"*",SearchOption.AllDirectories).OrderBy(p=>p,StringComparer.Ordinal)
   .Select(p=>{
    if(Directory.Exists(p))return "D "+p;
    using(var hash=SHA256.Create())
    using(var file=File.OpenRead(p))
     return "F "+p+" "+File.GetLastWriteTimeUtc(p).Ticks+" "+Convert.ToBase64String(hash.ComputeHash(file));
   }).ToArray();
 }
 static IEnumerable<T> Find<T>(DependencyObject parent) where T:DependencyObject{
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var child=VisualTreeHelper.GetChild(parent,i);
   if(child is T)yield return (T)child;
   foreach(var element in Find<T>(child))yield return element;
  }
 }
 static void TestPage(string root,bool exerciseMoves=false){
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
  var host=new DockPanel();
  string prompt=null;
  bool approve=false;
  var page=new ScreenshotPage(host,CancellationToken.None,message=>{prompt=message;return approve;});
  var window=new Window{Content=host,Width=480,Height=560,ShowInTaskbar=false};
  try{
   window.Show();
   Action layout=()=>{window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();};
   layout();
   var list=Find<ListBox>(host).Single();
   Func<string,Button> button=name=>Find<Button>(host).Single(b=>Object.Equals(b.Content,name));
   Action<string> click=name=>{button(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));layout();};
   Func<int,bool> selected=n=>list.Items.Cast<ScreenshotItem>().Count(i=>i.Selected)==n&&
    Find<TextBlock>(host).Any(t=>t.Text.Contains("已勾選 "+n));
   var recursive=Find<CheckBox>(host).Single();
   if(!exerciseMoves)Check(!button("開始盤點").IsEnabled&&recursive.IsChecked==false&&list.Items.Count==0,"idle, recursion off");
   page.Choose(root);layout();
   if(exerciseMoves){
    Action<string> run=name=>{
     click(name);
     var wait=System.Diagnostics.Stopwatch.StartNew();
     while(!button("開始盤點").IsEnabled&&wait.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
    };
    run("開始盤點");click("全選");approve=true;run("執行搬移");
    Check(list.Items.Count==0&&ScreenshotMove.Last().Remaining.Count==4,"approved move refreshes page");
    approve=false;run("復原上一批");
    Check(prompt.Contains("4 項")&&prompt.Contains(root)&&ScreenshotMove.Last().Remaining.Count==4,"undo preview and cancel");
    approve=true;run("復原上一批");
    Check(list.Items.Count==4&&selected(0)&&ScreenshotMove.Last()==null,"approved undo refreshes unchecked list");
    run("復原上一批");
    Check(Find<TextBlock>(host).Any(t=>t.Text.Contains("沒有可復原")),"empty undo feedback");
    click("全選");run("執行搬移");
    click("搬移歷史");
    var timerHistory=System.Diagnostics.Stopwatch.StartNew();
    while(!button("搬移歷史").IsEnabled&&timerHistory.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
    var rows=Find<ListBox>(host).Single(l=>l!=list);
    rows.SelectedIndex=0;layout();
    approve=false;run("復原所選批次");
    Check(prompt.Contains("整理截圖")&&prompt.Contains(root)&&ScreenshotMove.Last().Remaining.Count==4,
     "screenshot selected confirmation cancels without restore");
    approve=true;run("復原所選批次");
    Check(list.Items.Count==4&&selected(0)&&((MoveHistoryItem)rows.Items[0]).Remaining==0&&
     Find<TextBlock>(host).Any(t=>t.Text.Contains("成功 a.BMP")),"selected screenshot restore refreshes rows and lists successes");
    return;
   }
   Check(button("開始盤點").IsEnabled&&list.Items.Count==0,"choosing alone does not scan");
   click("開始盤點");
   var timer=System.Diagnostics.Stopwatch.StartNew();
   while(!button("開始盤點").IsEnabled&&timer.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
   Check(list.Items.Count==4&&selected(0),"manual scan and initially unchecked");
   var box=Find<CheckBox>(list).First();
   var toggle=(System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(box);
   toggle.Toggle();layout();
   Check(selected(1),"check one");
   Check(Find<TextBlock>(host).Any(t=>t.Text.Contains("預估搬移 "+((ScreenshotItem)box.DataContext).Bytes.ToString("N0")+" B")),
    "single checkbox updates move estimate");
   toggle.Toggle();layout();
   Check(selected(0),"uncheck one");
   Check(Find<TextBlock>(host).Any(t=>t.Text.Contains("預估搬移 0 B")),"uncheck clears estimate");
   click("全選");Check(selected(4)&&Find<CheckBox>(list).All(c=>c.IsChecked==true),"select all");
   click("全不選");Check(selected(0)&&Find<CheckBox>(list).All(c=>c.IsChecked==false),"clear selection");
   recursive.IsChecked=true;layout();
   Check(list.Items.Count==0,"scope change clears previous result");
   click("開始盤點");timer.Restart();
   while(!button("開始盤點").IsEnabled&&timer.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
   Check(list.Items.Count==12&&selected(0),"recursive manual scan");
   var before=Snapshot(root);
   click("執行搬移");
   Check(prompt==null&&Find<TextBlock>(host).Any(t=>t.Text.Contains("請先勾選")),"empty selection blocked before confirmation");
   click("全選");click("執行搬移");
   Check(prompt.Contains("12 項")&&prompt.Contains(" B")&&prompt.Contains(Path.Combine(root,"整理後"))&&
    before.SequenceEqual(Snapshot(root))&&!Directory.Exists(Storage.Root),"cancelled preview includes count, bytes and destination without writes");
  }finally{window.Close();}
 }
 static void TestPreview(string root){
  Directory.CreateDirectory(root);
  using(var pic=new System.Drawing.Bitmap(1536,768)){
   pic.Save(Path.Combine(root,"000.png"),System.Drawing.Imaging.ImageFormat.Png);
  }
  using(var pic=new System.Drawing.Bitmap(12,24)){
   for(int i=1;i<320;i++)pic.Save(Path.Combine(root,i.ToString("D3")+".png"),System.Drawing.Imaging.ImageFormat.Png);
  }
  File.WriteAllBytes(Path.Combine(root,"bad.png"),File.ReadAllBytes(Path.Combine(root,"000.png")).Take(40).ToArray());
  var before=Snapshot(root);
  var host=new DockPanel();
  var page=new ScreenshotPage(host,CancellationToken.None,message=>true);
  var preview=page.Preview;
  var window=new Window{Content=host,Width=480,Height=560,ShowInTaskbar=false};
  try{
   window.Show();
   Action pump=()=>{window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));window.UpdateLayout();};
   Action<Func<bool>> wait=ready=>{
    var timer=System.Diagnostics.Stopwatch.StartNew();
    while(!ready()&&timer.ElapsedMilliseconds<8000){Thread.Sleep(5);pump();}
    if(!ready())throw new Exception("preview timeout");
   };
   pump();
   var list=Find<ListBox>(host).Single();
   Func<string,Button> button=name=>Find<Button>(host).Single(b=>Object.Equals(b.Content,name));
   Action<string> run=name=>{
    button(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    wait(()=>button("開始盤點").IsEnabled);
   };
   page.Choose(root);
   run("開始盤點");
   list.ScrollIntoView(list.Items[320]);pump();
   Check(list.Items.Count==321&&preview.Decodes==0&&Find<ListBoxItem>(list).Count()<40,"321 rows, virtualized scroll and zero preview decodes");
   list.SelectedIndex=320;pump();
   Check(preview.Current==null&&Find<TextBlock>(host).Any(t=>t.Text.StartsWith("⚠ 無法預覽")),"truncated PNG placeholder");
   for(int i=319;i>=0;i--)list.SelectedIndex=i;
   wait(()=>preview.Current!=null);
   var first=preview.Current;
   Check(preview.Decodes==1&&first.IsFrozen&&first.PixelWidth==768&&first.PixelHeight==384&&
    !list.Items.Cast<ScreenshotItem>().Any(i=>i.Selected),"320 selections coalesce to one reduced decode without checking");
   Action<int> view=index=>{list.SelectedIndex=index;wait(()=>preview.Current!=null);};
   view(1);view(0);
   Check(preview.Current==first&&preview.Decodes==2,"memory cache hit");
   for(int i=2;i<=ScreenshotPreview.Capacity;i++)view(i);
   view(0);
   Check(preview.Cached==8&&preview.Decodes==10&&preview.Current!=first,"FIFO evicts oldest after eight");
   var a=(ScreenshotItem)list.Items[0];
   var second=(ScreenshotItem)list.Items[1];
   Check(a.Detail.StartsWith("【待分類】")&&((ScreenshotItem)list.Items[320]).Detail.StartsWith("【待確認】"),"month-only suggestions distinct from damaged items");
   var launch=ScreenshotPreview.Original(root,a);
   Check(launch.UseShellExecute&&launch.FileName==Path.Combine(root,a.Relative)&&launch.Arguments=="","default viewer receives only the image path");
   using(var started=new ManualResetEventSlim())
   using(var release=new ManualResetEventSlim()){
    int ui=Thread.CurrentThread.ManagedThreadId;
    var slow=new ScreenshotPreview((folder,item)=>{
     if(item==a&&Thread.CurrentThread.ManagedThreadId!=ui){started.Set();release.Wait(5000);}
     return ScreenshotPreview.Decode(folder,item);
    });
    slow.Attach(new StackPanel());
    slow.Select(root,a);
    wait(()=>started.IsSet);
    slow.Select(root,second);
    Check(!release.IsSet&&slow.Current==null,"UI handles new selection while background decode blocked");
    release.Set();
    wait(()=>slow.Current!=null);
    Check(slow.Current.PixelWidth==12&&slow.Current.PixelHeight==24&&slow.Cached==1,"stale worker result discarded");
   }
   a.Suggest(failure:"逾時");pump();
   Check(a.Detail.StartsWith("【未分類】")&&preview.Current!=null,"classification failure marked and previewable");
   a.Suggest("聊天","高");pump();
   Check(!a.Detail.Contains("未分類")&&preview.Current!=null,"successful retry updates label");
   Check(before.SequenceEqual(Snapshot(root))&&!Directory.Exists(Storage.Root),"preview leaves fixtures and storage untouched");
   a.Suggest(failure:"逾時");
   string target=Path.Combine(root,a.Target);
   Directory.CreateDirectory(Path.GetDirectoryName(target));
   File.WriteAllText(target,"occupied");
   a.Selected=second.Selected=((ScreenshotItem)list.Items[2]).Selected=true;
   using(var held=new FileStream(Path.Combine(root,second.Relative),FileMode.Open,FileAccess.Read,FileShare.Read))
    run("執行搬移");
   Check(list.Items.Count==320&&preview.Current==null&&preview.Cached==0&&
    Find<TextBlock>(host).Any(t=>t.Text.Contains("已搬移 1 項")),"move clears old preview and reports success");
   view(0);
   Check(((ScreenshotItem)list.Items[0]).Detail.StartsWith("【跳過】【未分類】")&&preview.Current.PixelWidth==768,"skipped and unclassified retained after rescan");
   view(1);
   Check(((ScreenshotItem)list.Items[1]).Detail.StartsWith("【失敗】")&&preview.Current.PixelWidth==12,"failed move still previewable");
  }finally{window.Close();}
 }
 static bool Refused(Action action){
  try{action();return false;}catch(IOException){return true;}catch(InvalidOperationException){return true;}
 }
 static void TestMoves(string root){
  var token=CancellationToken.None;
  Check(Refused(()=>ScreenshotPlan.Scan(Path.GetPathRoot(root),false,token))&&
   Refused(()=>ScreenshotPlan.Scan(@"\\invalid\share",false,token)),"drive root and UNC rejected");
  var plan=ScreenshotPlan.Scan(root,true,token);
  Check(Refused(()=>ScreenshotBatch.Prepare(plan)),"empty batch rejected");
  foreach(var i in plan.Items)i.Selected=i.Name=="a.BMP";
  var batch=ScreenshotBatch.Prepare(plan);
  var before=Snapshot(root);
  var data=Storage.Root;
  Storage.Root=data+"-blocked";
  File.WriteAllText(Storage.Root,"blocked");
  Check(Refused(()=>ScreenshotMove.Run(batch,false))&&before.SequenceEqual(Snapshot(root)),"journal unavailable prevents all moves");
  Storage.Root=data;
  var result=ScreenshotMove.Run(ScreenshotBatch.Prepare(plan),false);
  Check(result.Success==2&&result.Skipped+result.Failed==0&&plan.Items.All(i=>
   File.Exists(Path.Combine(root,i.Relative))!=i.Selected&&File.Exists(Path.Combine(root,i.Target))==i.Selected&&
   SecureFiles.HashFile(Path.Combine(root,i.Selected?i.Target:i.Relative))==i.Digest),"only selected files moved, nested paths and SHA-256 preserved");
  Check(ScreenshotPlan.Scan(root,true,token).Items.Count==10,"rescan excludes output tree");
  var last=ScreenshotMove.Last();
  Check(last.Root==root&&last.Remaining.Count==2&&File.Exists(Path.Combine(data,"ScreenshotMoves",last.Id+".jsonl")),"persisted batch outside image folder");
  var lines=File.ReadAllLines(Path.Combine(data,"ScreenshotMoves",last.Id+".jsonl"));
  Storage.Root=data+"-interrupted";
  string recovery=Directory.CreateDirectory(Path.Combine(Storage.Root,"ScreenshotMoves")).FullName;
  File.WriteAllLines(Path.Combine(recovery,last.Id+".jsonl"),lines.Take(lines.Length-1));
  Check(ScreenshotMove.Last().Remaining.SetEquals(new[]{0,1}),"missing final receipt reconciled by file identity");
  Storage.Root=data;
  result=ScreenshotMove.Run(last,true);
  Check(result.Success==2&&plan.Items.All(i=>SecureFiles.HashFile(Path.Combine(root,i.Relative))==i.Digest)&&
   Directory.Exists(Path.Combine(root,@"整理後\2026-12\sub")),"restore originals and hashes, retain empty folders");
  Check(ScreenshotMove.Last()==null&&Refused(()=>ScreenshotMove.Run(last,true)),"completed undo cannot replay");

  plan=ScreenshotPlan.Scan(root,true,token);
  foreach(var i in plan.Items)i.Selected=true;
  Func<int,string> source=n=>Path.Combine(root,plan.Items[n].Relative);
  Func<int,string> target=n=>Path.Combine(root,plan.Items[n].Target);
  File.WriteAllText(target(0),"occupied");
  File.Move(source(1),source(1)+".away");
  File.WriteAllBytes(source(2),new byte[plan.Items[2].Bytes]);
  File.SetLastWriteTimeUtc(source(2),plan.Items[2].Modified.ToUniversalTime());
  using(var held=new FileStream(source(3),FileMode.Open,FileAccess.Read,FileShare.Read))
   result=ScreenshotMove.Run(ScreenshotBatch.Prepare(plan),false);
  Check(result.Skipped==3&&result.Failed==1&&result.Success==8&&result.Details.Count==4&&
   plan.Items.Take(4).All(i=>result.Summary.Contains(i.Relative))&&result.Summary.Contains("內容已變更"),"collision, missing source, same-size same-time edit and rename denial reported");
  Check(File.ReadAllText(target(0))=="occupied"&&File.Exists(source(0))&&File.Exists(source(3)),"existing destination and blocked source untouched");
  last=ScreenshotMove.Last();
  Check(last.Remaining.Count==8,"partial batch includes successes only");
  var row=ScreenshotMove.History().Items.First();
  Check(row.Tool=="整理截圖"&&row.Success==8&&row.Skipped==3&&row.Failed==1&&row.Unknown==0,
   "screenshot history records skipped and failed once per forward item");
  Storage.Root=data+"-legacy";
  var legacy=Directory.CreateDirectory(Path.Combine(Storage.Root,"ScreenshotMoves")).FullName;
  var records=File.ReadAllLines(Path.Combine(data,"ScreenshotMoves",last.Id+".jsonl"));
  File.WriteAllLines(Path.Combine(legacy,last.Id+".jsonl"),records.Where(line=>!line.Contains("\"Issue\"")));
  var old=ScreenshotMove.History().Items.Single();
  Check(old.Success==8&&old.Unknown==4&&old.Detail.Contains("未記錄"),"legacy screenshot outcomes stay unknown");
  Storage.Root=data;
  File.WriteAllText(source(4),"new");
  File.Move(target(5),target(5)+".away");
  File.AppendAllText(target(6),"changed");
  result=ScreenshotMove.Run(last,true);
  Check(result.Success==5&&result.Skipped==3&&result.Failed==0&&result.Details.Count==3&&
   result.Summary.Contains("同名")&&result.Summary.Contains("找不到")&&result.Summary.Contains("已變更"),"undo skips occupied, missing and changed files individually");
  Check(File.ReadAllText(source(4))=="new"&&File.Exists(target(4))&&!File.Exists(source(5))&&!File.Exists(source(6))&&
   plan.Items.Skip(7).All(i=>SecureFiles.HashFile(Path.Combine(root,i.Relative))==i.Digest),"undo preserves conflicts and restores unaffected hashes");
  Check(Refused(()=>ScreenshotMove.Run(last,true))&&ScreenshotMove.Last().Remaining.SetEquals(new[]{4,5,6}),"only unresolved entries remain eligible");
  File.Move(source(4),source(4)+".away");
  File.Move(target(5)+".away",target(5));
  result=ScreenshotMove.Run(ScreenshotMove.Last(),true);
  Check(result.Success==2&&result.Skipped==1&&ScreenshotMove.Last().Remaining.SetEquals(new[]{6}),"retry resolves only repaired conflicts");
  plan=ScreenshotPlan.Scan(root,true,token);
  var one=plan.Items.First();
  one.Selected=true;
  one.Target=@"整理後\..\..\outside.png";
  result=ScreenshotMove.Run(ScreenshotBatch.Prepare(plan),false);
  Check(result.Failed==1&&File.Exists(Path.Combine(root,one.Relative))&&ScreenshotMove.Last().Id==last.Id,"escape rejected and failed batch does not obscure undo");
  one.Selected=false;
  one=plan.Items.Single(i=>i.Name=="c.png");
  one.Selected=true;
  var path=Path.Combine(root,one.Relative);
  File.Move(path,path+".original");
  File.Copy(path+".original",path);
  result=ScreenshotMove.Run(ScreenshotBatch.Prepare(plan),false);
  Check(result.Skipped==1&&result.Summary.Contains("替換")&&File.Exists(path),"identical replacement with a different file identity skipped");
 }
 static void TestBoundaries(string fixture,string outside){
  string source=Path.Combine(fixture,"image.png");
  File.WriteAllText(source,"synthetic");
  var plan=ScreenshotPlan.Scan(fixture,true,CancellationToken.None);
  plan.Items.Single().Selected=true;
  var result=ScreenshotMove.Run(ScreenshotBatch.Prepare(plan),false);
  Check(result.Failed==1&&result.Summary.Contains("連結")&&File.Exists(source)&&
   !Directory.EnumerateFileSystemEntries(outside).Any(),"output junction cannot redirect moves or directory creation");
  var home=SecureFiles.Home;
  SecureFiles.Home=fixture+"-policy";
  SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
  var batch=ScreenshotBatch.Prepare(plan);
  bool denied=false;
  try{ScreenshotMove.Run(batch,false);}catch(UnauthorizedAccessException){denied=true;}
  Check(denied&&batch.Id==null,"read-only policy blocks writes before journal creation");
  SecureFiles.Home=home;
 }
 [STAThread] static int Main(string[] args){
  try{
   string root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Plan-"+Guid.NewGuid().ToString("N"))).FullName;
   Storage.Root=root+"-Data";
   string sub=Directory.CreateDirectory(Path.Combine(root,"sub")).FullName;
   string a=Path.Combine(root,"a.BMP"),b=Path.Combine(root,"b.bmp");
   using(var pic=new System.Drawing.Bitmap(13,7)){
    pic.Save(a,System.Drawing.Imaging.ImageFormat.Bmp);
    pic.SetPixel(1,2,System.Drawing.Color.Red);
    pic.Save(b,System.Drawing.Imaging.ImageFormat.Bmp);
    pic.Save(Path.Combine(root,"c.png"),System.Drawing.Imaging.ImageFormat.Png);
   }
   File.SetLastWriteTime(a,new DateTime(2026,12,7,12,30,0));
   File.Copy(a,Path.Combine(sub,"a.BMP"));
   File.Copy(b,Path.Combine(sub,"b.bmp"));
   File.WriteAllText(Path.Combine(root,"bad.png"),"broken");
   File.WriteAllText(Path.Combine(root,"ignore.txt"),"text");
   foreach(string ext in new[]{"jpg","jpeg","webp","gif","tif","tiff"})
    File.WriteAllText(Path.Combine(sub,"fake."+ext),ext);
   var before=Snapshot(root);
   var token=CancellationToken.None;
   var empty=new ScreenshotPlan().Summary;
   Check(empty.Contains("共 0 張")&&empty.Contains("原判定低信心 0 張")&&empty.Contains("已勾選 0 張")&&
    empty.Contains("預估搬移 0 B")&&ScreenshotClassifier.Choices().All(c=>empty.Contains(c+" 0")),"empty summary includes zero categories and totals");
   var top=ScreenshotPlan.Scan(root,false,token);
   Check(top.Items.Select(i=>i.Name).SequenceEqual(new[]{"a.BMP","b.bmp","bad.png","c.png"}),"top level, case and non-image exclusion");
   var first=top.Items.First();
   Check(first.Bytes==new FileInfo(a).Length&&first.Modified==File.GetLastWriteTime(a),"bytes and timestamp");
   Check(first.Dimensions=="13×7"&&top.Items.Last().Dimensions=="13×7","BMP and PNG dimensions");
   Check(first.Bytes==top.Items[1].Bytes&&top.DuplicateGroups==0,"same size different content");
   Check(first.Category=="2026-12"&&first.Target==@"整理後\2026-12\a.BMP","month and relative target");
   Check(top.Items[2].Dimensions=="尺寸讀不到"&&top.Items[2].Category=="待確認","damaged item flagged and scan continues");
   Check(top.Summary.Contains("未分類 4"),"month and damaged suggestions count as unclassified");
   first.Suggest("遊戲","低",cached:true);
   top.Items[1].Suggest("文件","中");
   top.Items[2].Suggest(failure:"尺寸讀不到");
   top.Items[3].Suggest("遊戲","高");
   first.Selected=top.Items[3].Selected=true;
   var mixed=top.Summary;
   Check(mixed.Contains("遊戲 2 · 聊天 0 · 文件 1 · 網頁 0 · 其他 0 · 未分類 1")&&mixed.Contains("原判定低信心 1 張")&&
    mixed.Contains("已勾選 2 張")&&mixed.Contains("預估搬移 "+(first.Bytes+top.Items[3].Bytes).ToString("N0")+" B"),
    "mixed predictions, cache hit, failure and checked bytes");
   var plan=ScreenshotPlan.Scan(root,true,token);
   Check(plan.Items.Count==12&&plan.Items.Count(i=>i.Relative.StartsWith(@"sub\"))==8,"recursive list and eight supported extensions");
   Check(plan.DuplicateGroups==2&&plan.Items.Count(i=>i.Duplicate>0)==4&&
    plan.Items.Where(i=>i.Duplicate>0).GroupBy(i=>i.Duplicate).All(g=>g.Count()==2&&g.Select(i=>i.Name).Distinct().Count()==1),"two exact groups including originals");
   Check(plan.Items.All(i=>!String.IsNullOrWhiteSpace(i.Reason)&&i.Category.Length>0&&i.Target.EndsWith(i.Relative)&&!Path.IsPathRooted(i.Target))&&
    plan.Items.Select(i=>i.Target).Distinct().Count()==12,"per-item reasons and distinct relative proposals");
   Check(plan.Summary.Contains("共 12 張")&&plan.Summary.Contains(plan.Items.Sum(i=>i.Bytes).ToString("N0")+" B")&&plan.Summary.Contains("重複 2 組"),"summary totals");
   Check(!ScreenshotPlan.Scan(root,false,token,4).Truncated,"exact limit");
   var cut=ScreenshotPlan.Scan(root,true,token,4);
   Check(cut.Items.Count==4&&cut.Truncated&&cut.Summary.Contains("已截斷"),"overflow explicitly flagged");
   TestPage(root);
   Check(before.SequenceEqual(Snapshot(root)),"all paths, SHA-256 hashes and UTC modification ticks unchanged");
   TestPage(root,true);
   TestMoves(root);
   TestBoundaries(args[0],args[1]);
   Storage.Root=root+"-PreviewData";
   TestPreview(root+"-Preview");
   Console.WriteLine(count+" passed");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
