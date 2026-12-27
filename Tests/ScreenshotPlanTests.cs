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
 static void TestPage(string root){
  SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
  var host=new DockPanel();
  var page=new ScreenshotPage(host,CancellationToken.None);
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
   Check(!button("開始盤點").IsEnabled&&recursive.IsChecked==false&&list.Items.Count==0,"idle, recursion off");
   page.Choose(root);layout();
   Check(button("開始盤點").IsEnabled&&list.Items.Count==0,"choosing alone does not scan");
   click("開始盤點");
   var timer=System.Diagnostics.Stopwatch.StartNew();
   while(!button("開始盤點").IsEnabled&&timer.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
   Check(list.Items.Count==4&&selected(0),"manual scan and initially unchecked");
   var box=Find<CheckBox>(list).First();
   var toggle=(System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(box);
   toggle.Toggle();layout();
   Check(selected(1),"check one");
   toggle.Toggle();layout();
   Check(selected(0),"uncheck one");
   click("全選");Check(selected(4)&&Find<CheckBox>(list).All(c=>c.IsChecked==true),"select all");
   click("全不選");Check(selected(0)&&Find<CheckBox>(list).All(c=>c.IsChecked==false),"clear selection");
   recursive.IsChecked=true;layout();
   Check(list.Items.Count==0,"scope change clears previous result");
   click("開始盤點");timer.Restart();
   while(!button("開始盤點").IsEnabled&&timer.ElapsedMilliseconds<5000){Thread.Sleep(10);layout();}
   Check(list.Items.Count==12&&selected(0),"recursive manual scan");
  }finally{window.Close();}
 }
 [STAThread] static int Main(){
  try{
   string root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Plan-"+Guid.NewGuid().ToString("N"))).FullName;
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
   var top=ScreenshotPlan.Scan(root,false,token);
   Check(top.Items.Select(i=>i.Name).SequenceEqual(new[]{"a.BMP","b.bmp","bad.png","c.png"}),"top level, case and non-image exclusion");
   var first=top.Items.First();
   Check(first.Bytes==new FileInfo(a).Length&&first.Modified==File.GetLastWriteTime(a),"bytes and timestamp");
   Check(first.Dimensions=="13×7"&&top.Items.Last().Dimensions=="13×7","BMP and PNG dimensions");
   Check(first.Bytes==top.Items[1].Bytes&&top.DuplicateGroups==0,"same size different content");
   Check(first.Category=="2026-12"&&first.Target==@"整理後\2026-12\a.BMP","month and relative target");
   Check(top.Items[2].Dimensions=="尺寸讀不到"&&top.Items[2].Category=="待確認","damaged item flagged and scan continues");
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
   Console.WriteLine(count+" passed");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
