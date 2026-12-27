using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal sealed class DiaryPanel:DockPanel {
  internal PrivateDiaryPanel PrivatePage;
  readonly CheckBox enabled=new CheckBox{Content="啟用本機日記"};
  readonly TextBox note=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  readonly ComboBox tasks=new ComboBox{Margin=new Thickness(0,4,0,4)};
  readonly TextBlock status;
  bool busy;
  readonly DatePicker date=new DatePicker{SelectedDate=DateTime.Today,Width=150};
  readonly TextBox entries=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=170,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  readonly StackPanel input=new StackPanel();
  readonly Window owner;
  void Run(Action action){
   if(busy)return;
   busy=true;
   try{action();}
   catch(Exception ex){status.Text="操作失敗 · "+(ex is IOException||ex is InvalidOperationException?ex.Message:"請檢查權限與本機檔案後重試。");}
   finally{busy=false;}
  }
  Button Command(Panel panel,string title,Action action,string style=null){
   return JournalLayout.Command(panel,title,()=>Run(action),style);
  }
  void Sync(){
   enabled.IsChecked=input.IsEnabled=false;
   enabled.IsChecked=DiaryStore.Enabled;
   input.IsEnabled=enabled.IsEnabled&&enabled.IsChecked==true;
  }
  void ShowDay(){
   if(!date.SelectedDate.HasValue)throw new InvalidOperationException("請選擇日期。");
   var rows=DiaryStore.On(date.SelectedDate.Value);
   entries.Text=rows.Count==0?"當日沒有日記。可改選日期查詢，或啟用日記後儲存今天的文字。":
    String.Join("\n\n",rows.Select(x=>x.At.Substring(0,16).Replace('T',' ')+(x.TaskId==null?" · 手寫":" · 任務")+" · 私人已保存\n"+x.Text));
   status.Text="當日共 "+rows.Count+" 筆。";
  }
  void Saved(bool added,DateTimeOffset now){
   if(!added){status.Text="這筆日記已保存，沒有重複新增。";return;}
   date.SelectedDate=now.Date;
   ShowDay();
   status.Text="已儲存至本機日記。";
  }
  public DiaryPanel(Window parent,Settings settings=null,IDiarySummarizer model=null){
   owner=parent;
   var feedback=new StackPanel();
   status=NightPage.Label(feedback,"","Ink","Feedback");
   var message=JournalLayout.Scroll(feedback);message.MaxHeight=78;
   DockPanel.SetDock(message,Dock.Bottom);Children.Add(message);
   var page=new StackPanel();Children.Add(JournalLayout.Scroll(page));
   var header=JournalLayout.Card(page,"本機日記 · 私人");
   JournalLayout.Check(enabled);header.Children.Add(enabled);
   enabled.IsEnabled=JournalLayout.CanWrite();
   if(!enabled.IsEnabled)NightPage.Label(header,"唯讀 · 請檢查寫入權限並重新開啟。","Warning");
   NightPage.Label(header,"以 Windows 帳戶加密，僅保存手動加入的內容，不自動帶入聊天。停用後仍可查閱與清除。");
   enabled.Click+=(s,e)=>Run(()=>{
    try{DiaryStore.SetEnabled(enabled.IsChecked==true);}
    finally{if(PrivatePage!=null)PrivatePage.Close();Sync();}
    status.Text=input.IsEnabled?"已啟用本機日記。":"已停用新增，原有日記保留。";
   });
   var today=JournalLayout.Card(page,"今天 · 最多 1,500 字");
   today.Children.Add(input);
   System.Windows.Automation.AutomationProperties.SetName(note,"今天的私人日記");
   System.Windows.Automation.AutomationProperties.SetName(entries,"當日日記");
   System.Windows.Automation.AutomationProperties.SetName(tasks,"已完成任務");
   System.Windows.Automation.AutomationProperties.SetName(date,"查詢日期");
   date.SetResourceReference(FocusVisualStyleProperty,"Ring");
   tasks.SetResourceReference(FocusVisualStyleProperty,"Ring");
   input.Children.Add(note);
   Command(input,"儲存文字",()=>{
    var now=DateTimeOffset.Now;
    bool added=DiaryStore.AddNote(new Message{Role="user",Text=note.Text},now);
    Saved(added,now);
    if(added)note.Clear();
    note.Focus();
   },"Primary");
   Command(input,"載入已完成任務",()=>{
    tasks.ItemsSource=AutonomousTasks.History().Where(t=>t.Status=="完成"&&t.Steps.All(x=>x.Verified&&x.Status=="完成")).ToList();
    status.Text=tasks.Items.Count==0?"沒有符合條件的任務。":"請選擇一筆任務，再預覽摘要。";
   });
   input.Children.Add(tasks);
   Command(input,"預覽並加入任務摘要",()=>{
    var task=tasks.SelectedItem as AgentTask;
    if(task==null)throw new InvalidOperationException("請先載入並選擇已完成的任務。");
    string preview=DiaryStore.Summary(task);
    if(MessageBox.Show(owner,preview+"\n\n將以上摘要加入今日日記？","確認任務摘要",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    var now=DateTimeOffset.Now;
    Saved(DiaryStore.AddTask(task.Id,preview,now),now);
   });
   var history=JournalLayout.Card(page,"按日查閱 · 私人");
   var bar=new WrapPanel();
   history.Children.Add(bar);
   bar.Children.Add(date);
   date.SelectedDateChanged+=(s,e)=>{entries.Clear();status.Text="請按查詢載入所選日期。";};
   Command(bar,"查詢",ShowDay,"Primary");
   Command(bar,"每日摘要",()=>{
    if(!date.SelectedDate.HasValue)throw new InvalidOperationException("請選擇日期。");
    new DiarySummaryWindow(owner,date.SelectedDate.Value,settings??new Settings(),model){PrivatePage=PrivatePage}.ShowDialog();
    ShowDay();
   });
   history.Children.Add(entries);
   Command(history,"清除當日",()=>{
    if(!date.SelectedDate.HasValue)throw new InvalidOperationException("請選擇日期。");
    var day=date.SelectedDate.Value;
    if(MessageBox.Show(owner,"永久清除 "+day.ToString("yyyy-MM-dd")+" 的所有日記與當日摘要（含手動修正）？聊天、任務與記憶會保留。","清除當日日記",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    DiaryStore.ClearDay(day);
    if(PrivatePage!=null)PrivatePage.SourceRemoved(owner,day);
    ShowDay();status.Text="已清除當日日記與摘要。";
   },"Destructive").IsEnabled=enabled.IsEnabled;
   Run(Sync);
   Loaded+=delegate{if(entries.Text.Length==0&&status.Text.Length==0)Run(ShowDay);};
  }
 }
}
