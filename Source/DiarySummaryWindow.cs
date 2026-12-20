using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class DiarySummaryWindow:Window {
  readonly Settings settings;
  readonly DateTime day;
  readonly StackPanel items=new StackPanel();
  readonly List<TextBox> edits=new List<TextBox>();
  readonly TextBlock meta=Label(""),status=Label("");
  readonly TextBox events=Box("",true);
  readonly Button generate,save,confirm,clear,cancel,reload;
  DiaryView view;
  CancellationTokenSource running;
  static TextBlock Label(string text){
   return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.White,Margin=new Thickness(0,6,0,6)};
  }
  static TextBox Box(string text,bool readOnly){
   return new TextBox{Text=text,IsReadOnly=readOnly,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(7),
    MinHeight=42,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  }
  Button Add(Panel panel,string title,Action action){
   var b=new Button{Content=title,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,5,6,5)};
   b.Click+=(s,e)=>{try{action();}catch(Exception ex){Error(ex);}};
   panel.Children.Add(b);return b;
  }
  void Error(Exception ex){
   status.Text=ex is OperationCanceledException?"已取消或逾時，未保存新摘要。":
    ex is IOException||ex is UnauthorizedAccessException?ex.Message:"無法完成，請檢查本機模型連線與資料。";
  }
  bool Ask(string action){
   return MessageBox.Show(this,action,"每日摘要",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
  }
  public DiarySummaryWindow(Window owner,DateTime date,Settings config){
   day=date.Date;settings=config;
   Title="7RD // SUNDAY · 每日摘要 · "+day.ToString("yyyy-MM-dd");Owner=owner;
   Width=650;Height=690;MinWidth=470;MinHeight=460;WindowStartupLocation=WindowStartupLocation.CenterOwner;
   Background=new SolidColorBrush(Color.FromRgb(22,25,43));FontSize=14;
   var root=new DockPanel{Margin=new Thickness(18)};Content=root;
   var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
   footer.Children.Add(status);
   var bar=new WrapPanel();footer.Children.Add(bar);
   generate=Add(bar,"生成摘要",async()=>{try{
    if(view.Summary==null||Ask("重新生成成功後會取代原摘要及未儲存的修改，繼續？"))await Generate();
   }catch(Exception ex){Error(ex);}});
   cancel=Add(bar,"取消生成",()=>{if(running!=null)running.Cancel();});
   save=Add(bar,"儲存修正",()=>{
    DiaryStore.ReviewSummary(view,edits.Select(x=>x.Text).ToArray());Refresh();
   });
   confirm=Add(bar,"確認摘要",()=>{
    if(Dirty())throw new IOException("請先儲存修正。");
    DiaryStore.ReviewSummary(view,null);Refresh();
   });
   clear=Add(bar,"清除摘要",()=>{
    if(Ask("永久清除當日摘要與修正？原始日記事件會保留。")){DiaryStore.ClearSummary(view);Refresh();}
   });
   reload=Add(bar,"重新讀取",()=>{if(!Dirty()||Ask("捨棄未儲存的修改？"))Refresh();});
   var body=new StackPanel();
   root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   body.Children.Add(Label("原始事件　·　按下生成才會將當日事件交給本機 Qwen，不加入聊天。"));
   body.Children.Add(events);body.Children.Add(meta);body.Children.Add(items);
   Closing+=(s,e)=>{
    if(running!=null)running.Cancel();
    else if(Dirty()&&!Ask("捨棄未儲存的修改並關閉？"))e.Cancel=true;
   };
   Refresh();
  }
  bool Dirty(){
   return view!=null&&view.Summary!=null&&edits.Where((x,i)=>x.Text!=view.Summary.Items[i].Text).Any();
  }
  void Controls(){
   bool busy=running!=null,valid=view.Status!="Invalid"&&view.Status!="Stale"&&view.Summary!=null;
   generate.Content=view.Summary==null?"生成摘要":"重新生成";
   generate.IsEnabled=!busy&&view.Events.Count>0&&view.Status!="Invalid"&&!view.Protected;
   clear.IsEnabled=!busy&&view.Revision!=null;
   save.IsEnabled=items.IsEnabled=!busy&&valid;
   confirm.IsEnabled=!busy&&valid&&view.Status!="Confirmed";
   cancel.IsEnabled=busy;reload.IsEnabled=!busy;
  }
  void Refresh(){
   view=DiaryStore.View(day);
   events.Text=String.Join("\n\n",view.Events.Select((e,i)=>(i+1)+" · "+e.At.Substring(11,5)+"　"+e.Text));
   var s=view.Summary;
   string state=view.Status=="Generated"?"模型草稿":view.Status=="Confirmed"?"已確認":view.Status=="UserEdited"?"已手動修正":
    view.Status=="Stale"?"已失效，來源有異動":view.Status=="Invalid"?"摘要無法驗證，已保留原檔":"尚未生成";
   meta.Text=state+(s==null?"":"　·　"+s.GeneratedAt.Substring(0,19).Replace('T',' ')+"　·　"+s.Model);
   status.Text=view.Protected?"已保護這份摘要。若要重新生成，請先清除摘要。":"請對照原始事件，核對事實及完成狀態。";
   items.Children.Clear();edits.Clear();
   if(s!=null)foreach(var item in s.Items){
    var ids=item.SourceEventIds.Select(id=>view.Events.FindIndex(x=>x.Id==id)+1);
    items.Children.Add(Label("來源事件 "+String.Join("、",ids.Select(i=>i==0?"已移除":i.ToString()))));
    var edit=Box(item.Text,false);items.Children.Add(edit);edits.Add(edit);
   }
   Controls();
  }
  internal async Task Generate(){
   if(running!=null)return;
   running=new CancellationTokenSource();Controls();status.Text="正在使用本機 Qwen 整理…";
   try{
    await DiaryStore.GenerateSummary(view,new LocalDiarySummarizer(settings),view.Summary!=null,running.Token);
    Refresh();
   }finally{running.Dispose();running=null;Controls();}
  }
 }
}
