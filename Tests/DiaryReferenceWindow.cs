using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

sealed class DiaryReferenceWindow:Window {
 readonly DiaryReference session;
 readonly StackPanel days=new StackPanel(),result=new StackPanel();
 readonly CheckBox enable=Box("啟用本次引用預覽"),bound=Box("模擬 Discord 已綁定");
 readonly Slider history=new Slider{Minimum=0,Maximum=900,Value=530,TickFrequency=10,IsSnapToTickEnabled=true};
 static Brush Ink(string hex){return (Brush)new BrushConverter().ConvertFromString("#"+hex);}
 static TextBlock Label(string s,int size=14,string color="C5D1E2"){
  return new TextBlock{Text=s,FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,
   Margin=new Thickness(0,3,0,6),LineHeight=size+7};
 }
 static CheckBox Box(string s){
  return new CheckBox{Content=s,Foreground=Ink("F1F6FF"),FontSize=15,Margin=new Thickness(0,6,20,6)};
 }
 static Border Card(UIElement content){
  return new Border{Background=Ink("19283D"),CornerRadius=new CornerRadius(12),Padding=new Thickness(18),
   Margin=new Thickness(0,6,10,6),Child=content};
 }
 internal DiaryReferenceWindow(DiaryReference selection){
  session=selection;
  Title="Sunday  ·  1B-3A  日記引用隔離預覽";
  Width=Math.Min(1000,SystemParameters.WorkArea.Width*0.95);
  Height=Math.Min(830,SystemParameters.WorkArea.Height*0.94);
  WindowStartupLocation=WindowStartupLocation.CenterScreen;
  Background=Ink("0F1929");FontFamily=new FontFamily("Microsoft JhengHei UI");
  var root=new StackPanel{Margin=new Thickness(26,20,16,22)};
  root.Children.Add(Label("SUNDAY    /    1B-3A     •     合成日記",13,"61DCC6"));
  root.Children.Add(Label("單次引用預覽",26,"FFFFFF"));
  root.Children.Add(Label("僅供檢查選取與字數。未接正式聊天、不送模型、不儲存選取或對話。"));
  var switches=new WrapPanel();
  switches.Children.Add(enable);switches.Children.Add(bound);
  root.Children.Add(switches);
  var grid=new Grid();
  grid.ColumnDefinitions.Add(new ColumnDefinition());
  grid.ColumnDefinitions.Add(new ColumnDefinition());
  grid.Children.Add(Card(days));
  var right=new StackPanel();
  right.Children.Add(Label("原有上下文預算",18,"FFFFFF"));
  right.Children.Add(Label("拖曳模擬近期對話長度，已選條目不會改變原有內容。"));
  right.Children.Add(history);right.Children.Add(result);
  var panel=Card(right);Grid.SetColumn(panel,1);grid.Children.Add(panel);
  root.Children.Add(grid);
  Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  enable.Click+=(s,e)=>{if(enable.IsChecked==true)session.Enable();else session.Close();Render();};
  bound.Click+=(s,e)=>{session.SetBinding(bound.IsChecked);Render();};
  history.ValueChanged+=(s,e)=>Render();
  Closed+=(s,e)=>{session.Close();days.Children.Clear();result.Children.Clear();};
  Render();
 }
 void Render(){
  var b=new ReferenceBudget(260,(int)history.Value,80);
  var p=session.Preview(b);
  enable.IsChecked=session.Enabled;enable.IsEnabled=bound.IsChecked==false;
  days.Children.Clear();result.Children.Clear();
  days.Children.Add(Label("最近七天    ·    已選 "+p.Days.Count(x=>x.Selected)+"/2 天，"+session.Count+"/3 項",17,"FFFFFF"));
  if(p.Days.Count==0)days.Children.Add(Label(p.Notice,15,"F6CC89"));
  foreach(var day in p.Days){
   var date=day.Date;
   string caption=date.ToString("MM/dd")+(day==p.Days[0]?"   昨日":"");
   if(!day.Eligible){days.Children.Add(Label(caption+"     "+day.Reason,14,"A7B7CE"));continue;}
   var select=Box(caption+"     已確認");select.IsChecked=day.Selected;
   select.Foreground=Ink("61DCC6");
   select.IsEnabled=day.Selected||p.Days.Count(x=>x.Selected)<2;
   select.Click+=(s,e)=>{session.SelectDay(date,select.IsChecked==true);Render();};
   days.Children.Add(select);
   if(day.Selected)for(int i=0;i<day.Items.Length;i++){
    int index=i;
    var item=Box("");
    item.Content=new TextBlock{Text=day.Items[i],TextWrapping=TextWrapping.Wrap,MaxWidth=320};
    item.Margin=new Thickness(20,3,0,7);
    item.IsChecked=session.Marked(date,index);
    item.IsEnabled=item.IsChecked==true||session.Count<3;
    item.Click+=(s,e)=>{session.SelectItem(date,index,item.IsChecked==true);Render();};
    days.Children.Add(item);
   }
  }
  days.Children.Add(Label("只列可引用的已確認內容。取消日期會一併清除該日選取。",13));
  int used=b.Background+b.Question+b.History;
  result.Children.Add(Label("背景 260   ＋   近期對話 "+b.History+"   ＋   本輪問題 80"));
  result.Children.Add(Label("原有內容 "+used+" / 1,200     剩餘 "+Math.Max(0,1200-used)));
  result.Children.Add(Label("引用需 "+p.Required+" 字    /    可用 "+b.Available+" 字",19,
   p.Required>b.Available?"F6CC89":"61DCC6"));
  result.Children.Add(new ProgressBar{Maximum=240,Value=b.Available,Height=6,
   Foreground=Ink("61DCC6"),Background=Ink("334764"),BorderThickness=new Thickness(0)});
  result.Children.Add(Label("最多 240 字，含日期、標籤、分隔與跳脫字元。",13));
  result.Children.Add(Label("本次引用內容",18,"FFFFFF"));
  result.Children.Add(Label(p.Notice??p.Content,15,p.Notice==null?"F1F6FF":"F6CC89"));
 }
 internal void Smoke(){
  enable.IsChecked=true;enable.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  var item=days.Children.OfType<CheckBox>().Skip(1).First();
  item.IsChecked=true;item.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  if(session.Count!=1)throw new Exception("select");
  history.Value=900;
  if(!result.Children.OfType<TextBlock>().Any(x=>x.Text.Contains("空間不足")))throw new Exception("budget");
  bound.IsChecked=true;bound.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  if(session.Enabled||session.Count!=0||enable.IsEnabled)throw new Exception("binding");
 }
}
