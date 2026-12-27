using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Net.Http;

namespace WhaleDesk {
 internal sealed class DiarySummaryWindow:Window {
  internal PrivateDiaryPanel PrivatePage;
  readonly IDiarySummarizer model;
  bool writable,enabled,offline;
  readonly DateTime day;
  readonly StackPanel items=new StackPanel();
  readonly List<TextBox> edits=new List<TextBox>();
  readonly TextBlock meta,status;
  readonly TextBox events=Box("",true);
  readonly Button generate,save,confirm,clear,cancel,reload;
  DiaryView view;
  CancellationTokenSource running;
  static TextBox Box(string text,bool readOnly){
   return new TextBox{Text=text,IsReadOnly=readOnly,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(7),
    MinHeight=42,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  }
  Button Add(Panel panel,string title,Action action){
   return JournalLayout.Command(panel,title,()=>{try{action();}catch(Exception ex){Error(ex);}},
    title=="清除摘要"?"Destructive":title=="確認摘要"?"Primary":null);
  }
  void Error(Exception ex){
   var failure=ex as DiaryError;
   if(ex is HttpRequestException||failure!=null&&(failure.Kind==DiaryFailure.Unloaded||failure.Kind==DiaryFailure.Transient)){
    offline=true;Controls();
    status.Text="本機模型無法使用。請確認服務與 Qwen 載入狀態，再按「重新讀取」重試。";
    return;
   }
   status.Text=ex is OperationCanceledException?"已取消或逾時，未保存新摘要。":
    ex is IOException||ex is UnauthorizedAccessException?ex.Message:"無法完成，請檢查本機模型連線與資料後重試。";
  }
  bool Ask(string action){
   return MessageBox.Show(this,action,"每日摘要",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
  }
  public DiarySummaryWindow(Window owner,DateTime date,Settings config,IDiarySummarizer engine=null){
   day=date.Date;
   try{model=engine??new LocalDiarySummarizer(config);}
   catch(Exception){model=null;} // Keep existing summaries readable with invalid local settings.
   Title="7RD // SUNDAY · 每日摘要 · "+day.ToString("yyyy-MM-dd");Owner=owner;
   Width=650;Height=690;MinWidth=430;MinHeight=550;WindowStartupLocation=WindowStartupLocation.CenterOwner;
   var root=NightPage.Create(this);
   var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
   var feedback=new StackPanel();status=NightPage.Label(feedback,"","Ink","Feedback");
   var message=JournalLayout.Scroll(feedback);message.MaxHeight=82;footer.Children.Add(message);
   NightPage.Label(root,"每日摘要 · 私人 · "+day.ToString("yyyy-MM-dd"),"Accent","Section").SetValue(DockPanel.DockProperty,Dock.Top);
   var bar=new WrapPanel();footer.Children.Add(bar);
   generate=Add(bar,"生成摘要",async()=>{try{
    if(view.Summary==null||Ask("重新生成成功後會取代原摘要及未儲存的修改，繼續？"))await Generate();
   }catch(Exception ex){Error(ex);}});
   cancel=Add(bar,"取消生成",()=>{if(running!=null)running.Cancel();cancel.IsEnabled=false;});
   save=Add(bar,"儲存修正",()=>{
    DiaryStore.ReviewSummary(view,edits.Select(x=>x.Text).ToArray());Refresh("已儲存修正，仍待確認。");confirm.Focus();
   });
   confirm=Add(bar,"確認摘要",()=>{
    if(Dirty())throw new IOException("請先儲存修正。");
    DiaryStore.ReviewSummary(view,null);Refresh("已確認摘要。");reload.Focus();
   });
   reload=Add(bar,"重新讀取",()=>{if(!Dirty()||Ask("捨棄未儲存的修改？"))Refresh();});
   var danger=new WrapPanel{Margin=new Thickness(12,0,0,0)};bar.Children.Add(danger);
   clear=Add(danger,"清除摘要",()=>{
    if(Ask("永久清除當日摘要與修正？原始日記事件會保留。")){
     DiaryStore.ClearSummary(view);
     if(PrivatePage!=null)PrivatePage.SourceRemoved(this,day);
     Refresh("已清除摘要，原始日記保留。");reload.Focus();
    }
   });
   var body=new StackPanel();
   root.Children.Add(JournalLayout.Scroll(body));
   var summary=JournalLayout.Card(body,"摘要核對 · 不加入聊天");
   meta=NightPage.Label(summary,"","Accent","Section");
   if(model==null)NightPage.Label(summary,"本機模型設定無法使用。請檢查 Qwen 與回送位址，再重新開啟。","Warning");
   summary.Children.Add(items);
   var original=JournalLayout.Card(body,"原始事件 · 依編號對照");
   NightPage.Label(original,engine==null?"手動生成時由本機 Qwen 整理所選日期的事件。":"隔離預覽 · 使用合成摘要服務。");
   System.Windows.Automation.AutomationProperties.SetName(events,"原始事件");
   original.Children.Add(events);
   Closing+=(s,e)=>{
    if(running!=null)running.Cancel();
    else if(Dirty()&&!Ask("捨棄未儲存的修改並關閉？"))e.Cancel=true;
   };
   try{Refresh();}catch(Exception ex){Error(ex);Controls();}
  }
  bool Dirty(){
   return view!=null&&view.Summary!=null&&edits.Where((x,i)=>x.Text!=view.Summary.Items[i].Text).Any();
  }
  void Controls(){
   if(view==null){generate.IsEnabled=save.IsEnabled=confirm.IsEnabled=clear.IsEnabled=cancel.IsEnabled=false;return;}
   bool busy=running!=null,valid=enabled&&writable&&view.Status!="Invalid"&&view.Status!="Stale"&&view.Summary!=null;
   generate.Content=view.Summary==null?"生成摘要":"重新生成";
   generate.IsEnabled=!offline&&model!=null&&enabled&&writable&&!busy&&view.Events.Count>0&&view.Status!="Invalid"&&!view.Protected;
   clear.IsEnabled=writable&&!busy&&view.Revision!=null;
   save.IsEnabled=!busy&&valid;
   foreach(var edit in edits)edit.IsReadOnly=!save.IsEnabled;
   confirm.IsEnabled=!busy&&valid&&view.Status!="Confirmed";
   cancel.IsEnabled=busy&&!running.IsCancellationRequested;reload.IsEnabled=!busy;
  }
  void Refresh(string result=""){
   var next=DiaryStore.View(day);
   enabled=DiaryStore.Enabled;
   writable=JournalLayout.CanWrite();
   view=next;offline=false;
   events.Text=view.Events.Count==0?"當日沒有事件，請先加入日記。":String.Join("\n\n",view.Events.Select((e,i)=>(i+1)+" · "+e.At.Substring(11,5)+"　"+e.Text));
   var s=view.Summary;
   string state=view.Status=="Generated"?"候選 · 待確認":view.Status=="Confirmed"?"已確認":view.Status=="UserEdited"?"手動修正 · 待確認":
    view.Status=="Stale"?"已失效，來源有異動":view.Status=="Invalid"?"摘要無法驗證，已保留原檔":"尚未生成 · 有事件後可按「生成摘要」";
   meta.Text=state+(s==null?"":"　·　"+s.GeneratedAt.Substring(0,19).Replace('T',' ')+"　·　"+s.Model);
   status.Text=result+(!writable?"唯讀 · 請檢查寫入權限後重新讀取。":!enabled?"新增已停用。請先啟用日記才能生成或審核。":
    view.Protected?"摘要已保護。重新生成前須先清除。":"請對照原始事件，核對事實及完成狀態。");
   items.Children.Clear();edits.Clear();
   if(s!=null)foreach(var item in s.Items){
    var ids=item.SourceEventIds.Select(id=>view.Events.FindIndex(x=>x.Id==id)+1);
    NightPage.Label(items,"來源事件 "+String.Join("、",ids.Select(i=>i==0?"已移除":i.ToString())));
    var edit=Box(item.Text,false);
    System.Windows.Automation.AutomationProperties.SetName(edit,"摘要項目 "+(edits.Count+1));
    items.Children.Add(edit);edits.Add(edit);
   }
   Controls();
  }
  internal async Task Generate(){
   if(running!=null||!generate.IsEnabled)return;
   running=new CancellationTokenSource();Controls();status.Text="正在整理當日事件…";
   try{
    await DiaryStore.GenerateSummary(view,model,view.Summary!=null,running.Token);
    Refresh("已生成候選，請核對後確認。");
   }finally{running.Dispose();running=null;Controls();if(IsVisible)reload.Focus();}
  }
 }
}
