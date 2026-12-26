using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WhaleDesk {
 internal static class Journal03c {
  sealed class Fake : IDiarySummarizer {
   internal bool Fail,Offline;
   public string Model {get{return "合成預覽";}}
   public async Task<string> Generate(string input,CancellationToken token){
    await Task.Delay(500,token).ConfigureAwait(false);
    if(Offline){Offline=false;throw new DiaryError(DiaryFailure.Unloaded,"合成離線");}
    if(Fail){Fail=false;throw new IOException("合成服務暫時失敗，請再按一次生成摘要。");}
    return "{\"items\":[{\"text\":\"讀書會選定海洋主題。\",\"sources\":[1]}]}";
   }
  }
  static int passed;
  static Fake model;
  static Window Fixture(string scenario){
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   Directory.CreateDirectory(Storage.Root);
   model=new Fake{Fail=scenario=="Failure",Offline=scenario=="Offline"};
   if(scenario=="RoomSummary"){
    var db=DesktopRecall.Open();
    Guid room=db.Create("合成讀書會");
    var chat=new Conversation{Id=room.ToString("N"),Title="合成讀書會"};
    db.ExtractDesktop(chat);
    for(int i=1;i<=3;i++){
     db.Append(room,RoomSource.DesktopUser,"合成訊息 "+i,false);
     var row=db.GenerateSummary(room,i,i,x=>"讀書會紀錄 "+i);
     if(i!=1)db.Review(room,row.Version,i==2);
    }
    var window=new RecallWindow(chat,new[]{chat},db,()=>"", "合成預覽 · 唯讀");
    window.Loaded+=delegate{window.History.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
    return window;
   }
   var service=new AutoMemoryService(new Settings(),null,false);
   service.Store.SetEnabled(true);
   DiaryStore.SetEnabled(true);
   if(scenario!="Empty"){
    service.Store.Observe(new Message{Role="user",Id=Guid.NewGuid().ToString("N"),Text="記住：我偏好無糖紅茶"},"合成讀書會");
    var task=new AgentTask{Version=1,Id=Guid.NewGuid().ToString("N"),Created=DateTime.UtcNow,
     Goal="整理讀書會書單",Status="完成",Steps=new List<AgentStep>{
      new AgentStep{Kind="analyze",Argument="合成書單",Verified=true,Status="完成"}}};
    SecureFiles.Save(AutonomousTasks.RecordPath(task.Id),task);
    var now=DateTimeOffset.Now;
    DiaryStore.AddNote(new Message{Role="user",Text="讀書會選定海洋主題。"},now);
    DiaryStore.AddNote(new Message{Role="user",Text=String.Concat(Enumerable.Repeat("觀察潮汐與岩岸的變化。",100))+"長文結尾"},now);
    if(!model.Fail&&!model.Offline){
     DiaryStore.GenerateSummary(DiaryStore.View(now.Date),model,false,CancellationToken.None).GetAwaiter().GetResult();
     if(scenario=="Confirmed")DiaryStore.ReviewSummary(DiaryStore.View(now.Date),null);
    }
   }
   if(scenario=="ReadOnly")SafetyPolicy.Save(new SafetySettings{ReadOnly=true});
   var w=new Window{Title="03c · 合成隔離預覽 · "+scenario,Width=720,Height=730,MinWidth=430,MinHeight=550,FontSize=14};
   w.Content=new MemoryPanel(w,service,new Settings(),null,model);
   w.Closed+=delegate{service.Dispose();};
   return w;
  }
  static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject{
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
    var child=VisualTreeHelper.GetChild(root,i);
    if(child is T)yield return (T)child;
    foreach(var item in Find<T>(child))yield return item;
   }
  }
  static bool Has(Window w,string text){return Find<TextBlock>(w).Any(x=>x.Text.Contains(text));}
  static Button Action(Window w,string title){return Find<Button>(w).Single(x=>x.Content as string==title);}
  static TextBox Field(Window w,string name){return Find<TextBox>(w).Single(x=>AutomationProperties.GetName(x)==name);}
  static void Check(bool ok,string label){
   if(!ok)throw new Exception("FAIL "+label);
   Console.WriteLine("PASS "+label);passed++;
  }
  static void Layout(Window w){
   w.UpdateLayout();w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));w.UpdateLayout();
  }
  static Window Show(Window w){
   w.Width=430;w.Height=550;w.Show();w.Activate();Layout(w);return w;
  }
  static void Hit(Window w,FrameworkElement e){
   Layout(w);e.Focus();Layout(w);e.BringIntoView();Layout(w);
   var point=e.TranslatePoint(new Point(e.ActualWidth/2,e.ActualHeight/2),w);
   var hit=w.InputHitTest(point) as DependencyObject;
   Check(hit!=null&&(hit==e||e.IsAncestorOf(hit)),"430 hit "+(e is Button?((Button)e).Content:e.GetType().Name));
  }
  static void Click(Window w,string title){
   var b=Action(w,title);
   if(!b.IsEnabled)throw new Exception("disabled "+title);
   w.Dispatcher.Invoke(DispatcherPriority.Normal,new Action(()=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));Layout(w);
  }
  static Window Summary(Window w){return Show(new DiarySummaryWindow(w,DateTime.Today,new Settings(),model));}
  static void Diary(Window w){
   var tabs=Find<TabControl>(w).Single();
   tabs.SelectedItem=tabs.Items.Cast<TabItem>().Single(x=>(string)x.Header=="本機日記");Layout(w);
  }
  static void Generate(Window s,bool verifyBusy=false){
   Click(s,"生成摘要");
   if(verifyBusy)Check(Action(s,"取消生成").IsEnabled&&!Action(s,"生成摘要").IsEnabled,"busy guard");
   for(int i=0;i<150&&Action(s,"取消生成").IsEnabled;i++){Thread.Sleep(20);Layout(s);}
  }
  static void Smoke(){
   var w=Show(Fixture("Minimum"));
   Check(Has(w,"背景記憶 · 桌面來源")&&Has(w,"本室記憶"),"background scope and guidance");
   var card=Find<NightCard>(w).Single();
   Hit(w,card);card.IsSelected=true;
   Check(card.Focus()&&card.FocusVisualStyle!=null,"keyboard card ring");
   var edit=Field(w,"所選記憶");
   Check(edit.Text.Contains("紅茶")&&Field(w,"來源原句").Text.Contains("合成讀書會"),"source");
   Hit(w,Action(w,"儲存修改"));Hit(w,Action(w,"刪除所選"));
   edit.Text="  ";Click(w,"儲存修改");
   Check(Has(w,"操作失敗")&&edit.Text=="  "&&card.IsSelected,"retain draft");
   edit.Text="我偏好綠茶";Click(w,"儲存修改");
   Check(Has(w,"已儲存背景記憶")&&edit.IsKeyboardFocused,"retry and focus");
   var panel=(MemoryPanel)w.Content;
   panel.Resources["Ink"]=SystemColors.WindowTextBrush;
   panel.Resources["Canvas"]=SystemColors.WindowBrush;
   Check(edit.Foreground==SystemColors.WindowTextBrush&&edit.Background==SystemColors.WindowBrush,"dynamic high contrast resources");
   Diary(w);
   Check(Has(w,"本機日記 · 私人"),"private diary");
   var entries=Field(w,"當日日記");
   Check(entries.Text.Contains("海洋")&&entries.Text.EndsWith("長文結尾")&&entries.ExtentHeight>entries.ViewportHeight,"long entries");
   Hit(w,Action(w,"儲存文字"));Hit(w,Action(w,"每日摘要"));Hit(w,Action(w,"清除當日"));
   Click(w,"載入已完成任務");
   var tasks=Find<ComboBox>(w).Single(x=>AutomationProperties.GetName(x)=="已完成任務");
   Check(tasks.Items.Count==1&&((AgentTask)tasks.Items[0]).Goal=="整理讀書會書單","synthetic task picker");
   bool opened=false;
   w.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var dialog=w.OwnedWindows.OfType<DiarySummaryWindow>().Single();
    opened=Has(dialog,"隔離預覽")&&Has(dialog,"候選 · 待確認");
    dialog.Close();
   }));
   Click(w,"每日摘要");Check(opened,"diary opens synthetic summary");
   var s=Summary(w);
   Check(Has(s,"每日摘要 · 私人")&&Has(s,"候選 · 待確認")&&Has(s,"來源事件 1"),"candidate scope");
   Hit(s,Action(s,"確認摘要"));Hit(s,Action(s,"清除摘要"));
   var draft=Field(s,"摘要項目 1");draft.Text="修正讀書會紀錄";
   Click(s,"確認摘要");Check(Has(s,"請先儲存修正")&&draft.Text=="修正讀書會紀錄","retain corrections");
   Click(s,"儲存修正");Check(Has(s,"手動修正 · 待確認")&&!Action(s,"重新生成").IsEnabled,"manual protection");
   Click(s,"確認摘要");Check(Has(s,"已確認摘要")&&!Action(s,"確認摘要").IsEnabled,"confirmed feedback");
   s.Close();w.Close();
   w=Show(Fixture("Confirmed"));s=Summary(w);
   Check(Has(s,"已確認")&&!Action(s,"重新生成").IsEnabled,"confirmed fixture protected");
   s.Close();w.Close();
   w=Show(Fixture("Empty"));
   Check(Has(w,"目前沒有背景記憶")&&!Action(w,"刪除所選").IsEnabled,"empty memory");
   Diary(w);Check(Field(w,"當日日記").Text.Contains("當日沒有日記"),"empty diary");
   s=Summary(w);Check(!Action(s,"生成摘要").IsEnabled&&Field(s,"原始事件").Text.Contains("沒有事件"),"empty summary");s.Close();w.Close();
   w=Show(Fixture("ReadOnly"));
   Check(Has(w,"唯讀")&&!Action(w,"儲存修改").IsEnabled,"read only memory");
   Diary(w);Check(!Action(w,"儲存文字").IsEnabled&&!Action(w,"清除當日").IsEnabled,"read only diary");
   s=Summary(w);Check(!Action(s,"確認摘要").IsEnabled&&!Action(s,"清除摘要").IsEnabled,"read only summary");s.Close();w.Close();
   w=Show(Fixture("Failure"));s=Summary(w);Generate(s,true);
   Check(Has(s,"合成服務暫時失敗")&&Action(s,"生成摘要").IsEnabled&&Field(s,"原始事件").Text.Contains("長文結尾"),"failure and retry");
   Generate(s);
   Check(Has(s,"已生成候選")&&DiaryStore.View(DateTime.Today).Status=="Generated","retry remains candidate");
   DiaryStore.AddNote(new Message{Role="user",Text="新增合成事件"},DateTimeOffset.Now);
   Click(s,"確認摘要");
   Check(Has(s,"已變更")&&Field(s,"摘要項目 1").Text.Contains("海洋"),"conflict preserves content");
   s.Close();w.Close();
   w=Show(Fixture("Offline"));s=Summary(w);Generate(s);
   Check(!Action(s,"生成摘要").IsEnabled&&Has(s,"本機模型無法使用"),"offline guidance");
   Click(s,"重新讀取");Check(Action(s,"生成摘要").IsEnabled,"offline recovery");
   s.Close();w.Close();
   w=Show(Fixture("RoomSummary"));
   Check(Has(w,"本室摘要")&&Has(w,"候選 · 待確認")&&Has(w,"已確認")&&Has(w,"已拒絕")&&Has(w,"訊息 #3"),"room summary history");
   Hit(w,Find<ScrollViewer>(w).Single(v=>AutomationProperties.GetName(v)=="本室摘要歷史"));
   w.Close();
   w=new Window();w.Content=new MemoryPanel(w,null);Show(w);
   Check(Has(w,"背景記憶服務無法使用")&&!Find<Button>(w).Any(),"unavailable service");w.Close();
  }
  [STAThread] static int Main(string[] args){
   try{
    if(args.Length==2&&args[0]=="--preview"){
     var w=Fixture(args[1]);
     if(args[1]=="Minimum"){w.Width=430;w.Height=550;}
     w.ShowDialog();
    }else{Smoke();Console.WriteLine(passed+" passed");}
    return 0;
   }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
  }
 }
}
