using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WhaleDesk {
 public partial class ChatWindow {
  DiaryQuestionWindow questionWindow;
  bool discordDraft;
  int questionRunning;
  internal void CloseQuestion(){
   if(!Window.Dispatcher.CheckAccess()){Window.Dispatcher.Invoke(new Action(CloseQuestion));return;}
   if(questionWindow!=null)questionWindow.Close();
  }
  void OpenQuestion(){
   if(questionWindow!=null){questionWindow.Activate();return;}
   if(busy||preparingImage||discordDraft||host.Quitting){Notice("請先結束目前操作或清空 Discord 草稿。");return;}
   var chat=current;
   Func<bool?> bound=()=>current!=chat||discordDraft||host.Quitting?true:
    DiaryQuestion.Binding(chat.Id,DiscordBot.ActiveChatId,()=>DiscordStore.Desktop().BindingProfile());
   if(bound()!=false){Notice("此對話已綁定 Discord 或無法確認狀態，請改用未綁定對話。");return;}
   var dialog=new DiaryQuestionWindow(chat,host.Settings,bound,DiaryQuestion.Local(host.Settings),host.Memory){Owner=Window};
   dialog.Running=value=>{
    if(value)System.Threading.Interlocked.Increment(ref questionRunning);
    else if(System.Threading.Interlocked.Decrement(ref questionRunning)==0&&!busy)host.Memory.Idle();
   };
   questionWindow=dialog;
   dialog.Closed+=(s,e)=>questionWindow=null;
   dialog.Show();
  }
 }

 internal sealed class DiaryQuestionWindow:Window {
  readonly CheckBox enable=new CheckBox{Content="啟用本次日記引用",FontSize=16,Foreground=Brushes.Aquamarine};
  readonly StackPanel dates=new StackPanel();
  readonly TextBlock notice=Line(),preview=Line(),answer=Line();
  readonly TextBox question=new TextBox{MaxLength=1000,IsUndoEnabled=false,TextWrapping=TextWrapping.Wrap,
    MinHeight=52,MaxHeight=130,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8),FontSize=15};
  readonly Button ask=new Button{Content="這次參考日記並提問",Padding=new Thickness(14,8,14,8)};
  readonly Button clear=new Button{Content="停止並清空",Margin=new Thickness(12,0,0,0),Padding=new Thickness(14,8,14,8)};
  readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  readonly DiaryReference selection=DiaryReference.Local();
  readonly Conversation chat;
  readonly Settings settings;
  readonly Func<bool?> binding;
  readonly QuestionModel model;
  readonly AutoMemoryService memory;
  DiaryQuestion turn;
  string shown;
  DateTime opened;
  int generation;
  bool changing,closed;
  internal Action<bool> Running=delegate{};
  internal readonly StackPanel Extras=new StackPanel();
  static TextBlock Line(string text=""){
   return new TextBlock{Text=text,Foreground=Brushes.Gainsboro,FontSize=15,LineHeight=23,
    Margin=new Thickness(0,7,0,7),TextWrapping=TextWrapping.Wrap};
  }
  internal DiaryQuestionWindow(Conversation conversation,Settings config,Func<bool?> channel,QuestionModel provider,AutoMemoryService foreground=null){
   chat=conversation;settings=config;binding=channel;model=provider;memory=foreground;
   Title="7RD // SUNDAY · 這次參考日記";Background=new SolidColorBrush(Color.FromRgb(18,31,48));
   Width=Math.Min(740,SystemParameters.WorkArea.Width*0.94);Height=Math.Min(880,SystemParameters.WorkArea.Height*0.93);
   FontFamily=new FontFamily("Microsoft JhengHei UI");WindowStartupLocation=WindowStartupLocation.CenterScreen;
   var body=new StackPanel{Margin=new Thickness(22,16,22,22)};
   var heading=Line("單次日記問答");heading.FontSize=23;heading.LineHeight=32;body.Children.Add(heading);
   body.Children.Add(Line("只使用已載入的本機 Qwen。會參考近期普通對話與既有筆記，可能複述所選內容。不使用工具、不加入聊天紀錄。關閉或撤權即清空。"));
   body.Children.Add(Extras);body.Children.Add(enable);body.Children.Add(dates);
   body.Children.Add(Line("本輪問題  ·  僅限這個視窗"));body.Children.Add(question);
   body.Children.Add(preview);
   var actions=new WrapPanel();actions.Children.Add(ask);actions.Children.Add(clear);body.Children.Add(actions);
   notice.Foreground=Brushes.Wheat;body.Children.Add(notice);body.Children.Add(answer);
   Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   enable.Click+=(s,e)=>Toggle(enable.IsChecked==true);
   clear.Click+=(s,e)=>Reset("本次問答已清除。");
   question.TextChanged+=(s,e)=>{if(!changing&&turn==null)Refresh(false);};
   ask.Click+=async(s,e)=>await Ask();
   timer.Tick+=(s,e)=>CheckTurn();
   Closed+=(s,e)=>{closed=true;Reset("");};
   Reset("預設關閉。請明確勾選後選取已確認摘要。");
  }
  internal void Toggle(bool on){
   Reset("");
   if(!on)return;
   selection.SetBinding(binding());selection.Enable();
   enable.IsChecked=selection.Enabled;
   if(!selection.Enabled){Reset("日記未啟用、已綁定 Discord 或狀態無法確認。");return;}
   opened=DateTime.Today;
   DiaryStore.ReferenceChanged+=OnChange;
   question.IsEnabled=true;timer.Start();Refresh(true);
  }
  void OnChange(string name){
   if(name=="auto-summary-state"||Dispatcher.HasShutdownStarted)return;
   int epoch=generation;
   Dispatcher.BeginInvoke(new Action(()=>{
    if(epoch==generation&&selection.Enabled)Reset("日記已變更，請重新選取。");
   }),DispatcherPriority.Send);
  }
  internal void Reset(string reason){
   generation++;
   DiaryStore.ReferenceChanged-=OnChange;
   changing=true;timer.Stop();
   var old=turn;turn=null;
   if(old!=null)old.Dispose();
   selection.Close();enable.IsChecked=false;
   question.Clear();question.IsEnabled=ask.IsEnabled=false;
   shown=answer.Text=preview.Text="";dates.Children.Clear();notice.Text=reason;changing=false;
  }
  void CheckTurn(){
   try{
    if(turn!=null)turn.Verify();
    else if(opened!=DateTime.Today||binding()!=false||!DiaryStore.Enabled||SafetyPolicy.StopToken.IsCancellationRequested)
     throw new OperationCanceledException();
   }catch{Reset("來源或授權已變更，已清除。");}
  }
  void Refresh(bool rebuild){
   try{
    if(SafetyPolicy.StopToken.IsCancellationRequested||binding()!=false){Reset("通道已綁定或無法確認，已清除。");return;}
    var ctx=new QuestionContext(chat,settings,question.Text);
    var p=selection.Preview(ctx.Budget);
    if(!selection.Enabled){Reset(p.Notice);return;}
    if(rebuild){
     dates.Children.Clear();
     foreach(var d in p.Days){
      var date=d.Date;
      var box=new CheckBox{Content=date.ToString("yyyy-MM-dd")+"    "+(d.Reason??"已確認"),Foreground=Brushes.LightCyan,
       Margin=new Thickness(0,4,0,4),IsChecked=d.Selected,IsEnabled=d.Eligible&&(d.Selected||p.Days.Count(x=>x.Selected)<2)};
      if(!d.Eligible){dates.Children.Add(Line(box.Content.ToString()));continue;}
      box.Click+=(s,e)=>{selection.SelectDay(date,box.IsChecked==true);Refresh(true);};
      dates.Children.Add(box);
      if(d.Selected)for(int i=0;i<d.Items.Length;i++){
       int index=i;
       var item=new CheckBox{Content=new TextBlock{Text=d.Items[i],TextWrapping=TextWrapping.Wrap,MaxWidth=550},
        Margin=new Thickness(22,3,0,4),Foreground=Brushes.White,IsChecked=selection.Marked(date,i)};
       item.IsEnabled=item.IsChecked==true||selection.Count<3;
       item.Click+=(s,e)=>{selection.SelectItem(date,index,item.IsChecked==true);Refresh(true);};
       dates.Children.Add(item);
      }
     }
    }
    shown=p.Content;
    preview.Text="最多兩天三項  ·  引用 "+p.Required+" / "+ctx.Budget.Available+" 字\n"+(p.Notice??p.Content);
    notice.Text=MemoryPolicy.Sensitive(question.Text)?"問題可能含敏感資料，不會送出。":"";
    ask.IsEnabled=notice.Text==""&&p.Content!=""&&ctx.Question.Length>0;
   }catch{Reset("無法安全建立預覽，已清除。");}
  }
  async Task Ask(){
   if(!ask.IsEnabled||turn!=null||closed)return;
   DiaryQuestion request=null;
   try{
    var ctx=new QuestionContext(chat,settings,question.Text);
    var p=selection.Preview(ctx.Budget);
    if(!selection.Enabled||p.Content==""||p.Content!=shown){Reset("選取已變更，請重新核對。");return;}
    request=new DiaryQuestion(ctx,p,binding,model);turn=request;
    request.Revoked+=()=>Dispatcher.BeginInvoke(new Action(()=>{
     if(turn==request)Reset("來源已變更，已停止並清除。");
    }),DispatcherPriority.Send);
    DiaryStore.ReferenceChanged-=OnChange;
    selection.Close();dates.Children.Clear();ask.IsEnabled=question.IsEnabled=false;
    notice.Text="本機問答中，完成並通過檢查後才顯示。";
    Running(true);
    if(memory!=null)await memory.Foreground();
    if(turn!=request)return;
    await request.Run(text=>{
     if(turn!=request||closed)throw new OperationCanceledException();
     answer.Text=text;notice.Text="本次引用已用完。關閉或清空後不保留問答。";
     answer.BringIntoView();
    });
   }catch(Exception ex){
    if(turn==request&&!closed){
     var failure=ex as DiaryError;
     Reset(failure!=null&&failure.Kind==DiaryFailure.Unloaded?"請先在 LM Studio 載入指定的 Qwen，未送出內容。":
      "已取消、模型不可用或內容未通過檢查。未保存問答。");
    }
   }finally{
    if(request!=null)Running(false);
   }
  }
 }
}
