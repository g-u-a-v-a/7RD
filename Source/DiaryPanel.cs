using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class DiaryPanel:StackPanel {
  readonly CheckBox enabled=new CheckBox{Content="啟用本機日記",Foreground=Brushes.White};
  readonly TextBox note=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  readonly ComboBox tasks=new ComboBox{Margin=new Thickness(0,4,0,4)};
  readonly TextBlock status=Label("");
  readonly DatePicker date=new DatePicker{SelectedDate=DateTime.Today,Width=150};
  readonly TextBox entries=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=170,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  readonly StackPanel input=new StackPanel();
  readonly Window owner;
  static TextBlock Label(string text){
   return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(0,5,0,5)};
  }
  void Run(Action action){
   try{action();}catch(Exception ex){status.Text=ex.Message;}
  }
  Button Command(string title,Action action){
   var button=new Button{Content=title,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(9,4,9,4),Margin=new Thickness(4,3,0,3)};
   button.Click+=(s,e)=>Run(action);
   return button;
  }
  void Sync(){
   enabled.IsChecked=input.IsEnabled=false;
   enabled.IsChecked=input.IsEnabled=DiaryStore.Enabled;
  }
  void ShowDay(){
   entries.Clear();
   if(!date.SelectedDate.HasValue)throw new InvalidOperationException("請選擇日期。");
   var rows=DiaryStore.On(date.SelectedDate.Value);
   entries.Text=String.Join("\n\n",rows.Select(x=>x.At.Substring(11,5)+(x.TaskId==null?"　手寫":"　任務")+"\n"+x.Text));
   status.Text="當日共 "+rows.Count+" 筆。";
  }
  void Saved(bool added,DateTimeOffset now){
   if(!added){status.Text="這筆日記已保存，沒有重複新增。";return;}
   date.SelectedDate=now.Date;
   ShowDay();
   status.Text="已儲存至本機日記。";
  }
  public DiaryPanel(Window parent,Settings settings=null){
   owner=parent;
   Margin=new Thickness(10);
   Children.Add(enabled);
   Children.Add(Label("只儲存你手動加入的內容。日記以 Windows 帳戶加密，不帶入聊天。停用後仍可查閱及清除。"));
   enabled.Click+=(s,e)=>Run(()=>{
    try{DiaryStore.SetEnabled(enabled.IsChecked==true);}
    finally{Sync();}
    status.Text=input.IsEnabled?"已啟用本機日記。":"已停用新增，原有日記保留。";
   });
   Children.Add(input);
   input.Children.Add(Label("今天想記下什麼？（最多 1,500 字）"));
   input.Children.Add(note);
   input.Children.Add(Command("儲存文字",()=>{
    var now=DateTimeOffset.Now;
    bool added=DiaryStore.AddNote(new Message{Role="user",Text=note.Text},now);
    if(added)note.Clear();
    Saved(added,now);
   }));
   input.Children.Add(Command("載入已完成任務",()=>{
    tasks.ItemsSource=AutonomousTasks.History().Where(t=>t.Status=="完成"&&t.Steps.All(x=>x.Verified&&x.Status=="完成")).ToList();
    status.Text=tasks.Items.Count==0?"沒有符合條件的任務。":"請選擇一筆任務，再預覽摘要。";
   }));
   input.Children.Add(tasks);
   input.Children.Add(Command("預覽並加入任務摘要",()=>{
    var task=tasks.SelectedItem as AgentTask;
    if(task==null)throw new InvalidOperationException("請先載入並選擇已完成的任務。");
    string preview=DiaryStore.Summary(task);
    if(MessageBox.Show(owner,preview+"\n\n將以上摘要加入今日日記？","確認任務摘要",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    var now=DateTimeOffset.Now;
    Saved(DiaryStore.AddTask(task.Id,preview,now),now);
   }));
   Children.Add(status);
   var bar=new WrapPanel();
   Children.Add(bar);
   bar.Children.Add(date);
   date.SelectedDateChanged+=(s,e)=>{entries.Clear();status.Text="";};
   bar.Children.Add(Command("查詢",ShowDay));
   bar.Children.Add(Command("每日摘要",()=>{
    if(!date.SelectedDate.HasValue)throw new InvalidOperationException("請選擇日期。");
    new DiarySummaryWindow(owner,date.SelectedDate.Value,settings??new Settings()).ShowDialog();
    ShowDay();
   }));
   bar.Children.Add(Command("清除當日",()=>{
    if(!date.SelectedDate.HasValue)throw new InvalidOperationException("請選擇日期。");
    var day=date.SelectedDate.Value;
    if(MessageBox.Show(owner,"永久清除 "+day.ToString("yyyy-MM-dd")+" 的所有日記與當日摘要（含手動修正）？聊天、任務與記憶會保留。","清除當日日記",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    DiaryStore.ClearDay(day);
    ShowDay();
   }));
   Children.Add(entries);
   Run(Sync);
  }
 }
}
