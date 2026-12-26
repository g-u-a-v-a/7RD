using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WhaleDesk {
 internal static class TaskViews05 {
  static int passed;
  static readonly string[] States={"待核准","排隊中","執行中","等待補充","完成","未完成","已停止","中斷，需確認後繼續"};
  static readonly string Goal="整理合成研究紀錄 · "+new string('測',90)+"末尾";
  static AgentTask Sample(string state){
   bool done=state=="完成",failed=state=="未完成";
   return new AgentTask{Id=state,Goal=Goal,Created=DateTime.UtcNow,Status=state,Steps=new List<AgentStep>{
    new AgentStep{Kind="research",Argument="合成來源",Status=done?"完成":failed?"失敗":state=="執行中"?"驗證中":"待執行",
     Verified=done,Result=done?"合成摘要":state=="執行中"?"待核對摘要":"",Error=failed?"合成錯誤 · 無法核對來源":""}
   }};
  }
  static Window Center(Window owner,bool empty){
   var w=TaskViews.WindowFor(owner,"05 · 合成背景任務",owner.Width,owner.Height);
   var view=new TaskCenterView(w);
   view.Update(empty?new List<AgentTask>():States.Select(Sample).ToList(),empty?0:1,null);
   foreach(var label in new[]{"回到任務對話","新任務設定","重新整理","停止所選任務"}){
    NightPage.Button(label=="停止所選任務"?view.Stop:view.Actions,label).Click+=delegate{view.Feedback.Text="模擬 · "+label;};
   }
   return w;
  }
  static Window Create(string key){
   bool wide=key=="Wide",empty=key=="Empty";
   if(key=="Desktop"||key=="Draft"){
    var fixture=new Interaction03d(key);
    var w=new Window{Title="05 · 模擬提醒",Width=430,Height=550};
    var root=NightPage.Create(w);
    var stack=new StackPanel();root.Children.Add(JournalLayout.Scroll(stack));
    NightPage.Label(stack,"系統匣文字示意 · 不發送通知","Accent","Section");
    NotificationView.Status(stack).Text=key=="Desktop"?NotificationView.DesktopReview:NotificationView.PrivateReview;
    stack.Children.Add(fixture.Page);
    w.Closed+=delegate{fixture.Dispose();};return w;
   }
   Window window;
   using(var file=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Chat.xaml")))window=(Window)XamlReader.Load(file);
   window.Width=wide?860:430;window.Height=wide?750:550;
   window.Title="05 · 任務與結果隔離預覽";
   ((TextBlock)window.FindName("ConnectionText")).Text="合成資料 · 不執行操作";
   ((TextBox)window.FindName("Input")).IsReadOnly=true;
   ((Button)window.FindName("HideButton")).Click+=delegate{window.Close();};
   ((Button)window.FindName("TasksButton")).Click+=delegate{Center(window,empty).Show();};
   var feedback=(TextBlock)window.FindName("ProgressText");feedback.Text="按「任務」查看合成背景任務。";
   var messages=(StackPanel)window.FindName("Messages");
   var palette=NightPage.Palette(messages);
   if(empty){NightPage.Label(messages,"尚無背景任務。");TaskViews.Research(ToolPage.Card(messages),null,null);return window;}
   foreach(var task in States.Select(Sample)){
    var body=ToolPage.Card(messages);body.Resources.MergedDictionaries.Add(palette);
    NightPage.Label(body,"任務","Accent","Section").FontSize=16;
    TaskViews.Header(body,task,task.Status=="執行中");
    foreach(var step in task.Steps)TaskViews.Step(body,task,step);
    if(task.Status=="待核准"||task.Status=="執行中"){
     string label=task.Status=="待核准"?"執行計畫":"停止任務";
     var button=new Button{Content=label};
     TaskViews.Risk(body,button,label=="執行計畫"?"執行仍須逐次審核":"不撤銷已完成步驟");
     button.Click+=delegate{feedback.Text="模擬 · "+label;};
    }
    if(task.Status=="完成"){
     var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture.png");
     var encoder=new PngBitmapEncoder();
     encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2,2,96,96,PixelFormats.Bgr32,null,
      new int[]{0x131729,0xF3CB87,0xBDC5DB,0x292F48},8)));
     using(var stream=File.Create(path))encoder.Save(stream);
     var files=Enumerable.Range(1,7).Select(n=>new TaskResultItem{Name="合成報告 "+n+".md",Kind="報告",Text=()=>"合成結果 "+n}).ToList();
     files.Add(new TaskResultItem{Name="合成圖片.png",Kind="圖片",Path=()=>path});
     files.Add(new TaskResultItem{Name="失效圖片.png",Kind="圖片",Path=()=>{throw new IOException("合成圖片已失效");}});
     TaskResults.Results(body,files,window);
    }
   }
   var research=ToolPage.Card(messages);research.Resources.MergedDictionaries.Add(palette);
   NightPage.Label(research,"頁面內容","Accent","Section");
   TaskViews.Research(ToolPage.Card(research),"合成研究標題","https://example.invalid/"+new string('a',90));
   TaskViews.More(research,"研究明細","合成公開頁面摘錄，未連線。");
   return window;
  }
  static void Check(bool valid,string name){
   if(!valid)throw new Exception(name);
   Console.WriteLine("PASS "+name);passed++;
  }
  static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject{
   foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){
    if(child is T)yield return (T)child;
    foreach(var item in Find<T>(child))yield return item;
   }
  }
  static void Layout(Window w){
   w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));w.UpdateLayout();
  }
  static void Hit(Window w,Control b,string label){
   b.Focus();b.BringIntoView();Layout(w);
   var pt=b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),w);
   var hit=w.InputHitTest(pt) as DependencyObject;
   Check(hit!=null&&(b==hit||b.IsAncestorOf(hit)),"hit "+label);
   Check(b.IsKeyboardFocusWithin&&b.FocusVisualStyle!=null,"focus "+label);
  }
  static void Click(Window w,string label){
   var button=Find<Button>(w).First(x=>x.IsVisible&&x.Content.ToString().StartsWith(label));
   Hit(w,button,label);
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(w);
  }
  static bool Has(Window w,string value){return Find<TextBlock>(w).Any(x=>x.IsVisible&&x.Text.Contains(value));}
  static void Smoke(string key,bool expiry=false){
   var w=Create(key);w.Show();w.Activate();Layout(w);
   try{
    if(key=="Desktop"||key=="Draft"){
     for(int i=0;i<150&&!Find<Button>(w).Any(b=>b.IsVisible&&b.Content.ToString().StartsWith("待審"));i++){Thread.Sleep(20);Layout(w);}
     string secret=key=="Desktop"?"桌面任務完成，還需要協助嗎？":DiscordConversation.Fact;
     Check(!Find<TextBlock>(w).Any(t=>t.Text.Contains(secret))&&!Find<TextBox>(w).Any(t=>t.Text.Contains(secret)),"private "+key);
     Click(w,"待審");Check(Has(w,secret),"open "+key);
     if(key=="Desktop"){
      Click(w,"批准並暫時顯示");Check(Has(w,secret)&&Has(w,"兩分鐘後"),"approved local only");
      if(expiry){
       var elapsed=System.Diagnostics.Stopwatch.StartNew();
       while(elapsed.Elapsed.TotalSeconds<126&&Has(w,secret)){Thread.Sleep(200);Layout(w);}
       Check(elapsed.Elapsed.TotalSeconds>=119&&!Has(w,secret)&&!Has(w,"兩分鐘後"),"two minute expiry");
      }else{Click(w,"關閉暫時訊息");Check(!Has(w,secret),"cleared");}
     }else{Click(w,"收合");Check(!Has(w,secret),"collapsed");}
     return;
    }
    if(key=="Wide"){Check(w.ActualWidth==860&&Has(w,"背景處理中"),"wide");return;}
    Click(w,"任務");var center=w.OwnedWindows.Cast<Window>().Single();Layout(center);
    if(key=="Empty"){
     Check(Has(w,"尚未讀取")&&Has(center,"尚無背景任務"),"empty");return;
    }
    var list=Find<ListBox>(center).Single();list.SelectedIndex=4;Layout(center);
    Check(Has(center,"已核對 1 / 1")&&Has(center,"無法核對"),"selection and warning");
    Click(center,"停止所選任務");Check(Has(center,"模擬 · 停止"),"feedback");center.Close();w.Activate();Layout(w);
    var messages=(StackPanel)w.FindName("Messages");
    Check(w.ActualWidth==430&&w.ActualHeight==550,"minimum");
    foreach(var state in States)Check(Has(w,state+" ·")||Has(w,state+"   ·"),"badge "+state);
    var badge=Find<TextBlock>(messages).First(t=>t.Text.Contains("已核對"));
    var card=(StackPanel)badge.Parent;var resources=card.Resources.MergedDictionaries.Single();
    var old=resources["Accent"];resources["Accent"]=SystemColors.WindowTextBrush;Layout(w);
    Check(badge.Foreground==SystemColors.WindowTextBrush,"dynamic contrast");
    resources["Accent"]=old;Layout(w);Check(badge.Foreground==old,"restore");
    var more=Find<Expander>(messages).First(x=>x.IsVisible);
    Hit(w,more,"full goal");more.IsExpanded=true;Layout(w);
    Check(((TextBox)more.Content).Text==Goal,"full value");more.IsExpanded=false;
    Check(Find<Expander>(messages).Any(e=>e.Header.ToString().Contains("未驗證"))&&Has(w,"失敗"),"unverified and failed");
    Click(w,"執行計畫");
    var execute=Find<Button>(messages).Single(b=>Equals(b.Content,"執行計畫"));
    var template=(ControlTemplate)execute.FocusVisualStyle.Setters.OfType<Setter>().Single(x=>x.Property==Control.TemplateProperty).Value;
    Check(((Border)template.LoadContent()).BorderThickness==new Thickness(2),"2 DIP ring");
    Check(execute.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next))&&!execute.IsKeyboardFocused,"tab traversal");
    Click(w,"停止任務");
    Check(Has(w,"危險操作")&&Has(w,"檔案結果 · 9")&&Has(w,"合成研究標題"),"sections");
    Click(w,"預覽結果");var preview=w.OwnedWindows.Cast<Window>().Single();Layout(preview);
    Check(Has(preview,"明細")&&Find<TextBox>(preview).Any(t=>t.Text=="合成結果 1"&&t.IsReadOnly),"read only preview");
    Click(preview,"關閉預覽");w.Activate();
    var picture=Find<Button>(messages).Last(b=>Equals(b.Content,"預覽結果"));
    Hit(w,picture,"image");picture.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var image=w.OwnedWindows.Cast<Window>().Single();image.Width=430;image.Height=550;Layout(image);
    Check(Find<Image>(image).Any(i=>i.Source is BitmapSource&&i.ActualWidth>0),"synthetic image preview");
    Click(image,"關閉預覽");w.Activate();Click(w,"預覽全部 9 個結果");
    var all=w.OwnedWindows.Cast<Window>().Single();Layout(all);
    Check(Has(all,"檔案已變更")&&Find<Button>(all).Count(b=>Equals(b.Content,"預覽結果"))==9,"all and invalid image");
    all.Close();w.Activate();Layout(w);
    Hit(w,Find<Expander>(messages).Last(),"research");
    var scroll=(ScrollViewer)w.FindName("MessagesScroll");
    Check(scroll.VerticalOffset>0&&scroll.ScrollableWidth==0,"vertical reach");
   }finally{w.Close();}
  }
  [STAThread] public static int Main(string[] args){
   try{
    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
    if(args.Contains("--expiry")){Smoke("Desktop",true);return 0;}
    if(args.Length>0){Create(args[1]).ShowDialog();return 0;}
    foreach(var key in new[]{"Wide","Minimum","Empty","Desktop","Draft"})Smoke(key);
    Console.WriteLine(passed+" passed");return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
 }
}
