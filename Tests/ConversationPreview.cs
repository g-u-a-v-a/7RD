using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

sealed class ConversationPreview:IDiaryProbe,IDisposable {
 internal DateTimeOffset Time=new DateTimeOffset(2026,12,19,10,0,0,TimeSpan.FromHours(8));
 readonly System.Diagnostics.Stopwatch watch=System.Diagnostics.Stopwatch.StartNew();
 internal TimeSpan offset;
 internal bool busy,bound,valid=true,active,full,draft,job;
 internal volatile bool continuousInput;
 internal int inputSamples;
 internal double gpu;
 internal string captured;
 internal readonly DesktopConversation Service;
 internal readonly ProactiveClock Clock;
 internal DateTimeOffset Now(){return Time+watch.Elapsed+offset;}
 internal void Advance(int minutes){offset+=TimeSpan.FromMinutes(minutes);Service.Gate.Recheck();Service.Tick();}
 public DiaryActivity Activity(){
  var a=new DiaryActivity{Chat=busy,IdleMinutes=10,FullScreen=full,Draft=draft,Jobs=job?1:0};
  if(continuousInput){
   a.IdleMinutes=0;
   a.NoteInput((uint)Interlocked.Increment(ref inputSamples));
  }
  return a;
 }
 public double Gpu(CancellationToken token){return gpu;}
 public DiaryResources Resources(CancellationToken token){return new DiaryResources{AvailableGiB=12,AvailablePercent=65};}
 internal ConversationPreview(ConversationModel model,DateTimeOffset? initial=null){
  if(initial.HasValue)Time=initial.Value;
  Clock=new ProactiveClock(Now,()=>watch.Elapsed+offset);
  Service=new DesktopConversation(Clock,this,async (input,start,ct,usage)=>{
   captured=input;active=true;
   try{return await model(input,start,ct,usage).ConfigureAwait(false);}
   finally{active=false;}
  },()=>!bound,Now,()=>watch.Elapsed+offset);
 }
 internal void Enable(){
  Clock.SetEnabled(true);Service.Configure(true,true,true,true);Service.Gate.SetEnabled(true);
 }
 internal bool Diary(){
  var day=new ReferenceDay{Date=Now().Date.AddDays(-1),Revision="r",Digest="d",Items=new[]{"書單尚未整理"}};
  return Service.Offer(ConversationItem.Diary(day,Now().Date,()=>valid?day:new ReferenceDay()));
 }
 internal void Poll(){
  Clock.Poll(new RoundProbe(this),CancellationToken.None);Service.Tick();
 }
 public void Dispose(){Service.Dispose();Clock.Dispose();}
 internal static void Show(){
  var app=new Application();
  using(var l=new ConversationPreview(DesktopConversation.Local(ConversationTests.Config()))){
   var panel=new StackPanel{Margin=new Thickness(18)};
   panel.Children.Add(SpeechReviewPanel.Line("4A 隔離驗收 · 合成資料與時鐘 / 真實本機 Qwen",21));
   panel.Children.Add(SpeechReviewPanel.Line("只在本機暫時顯示。無 Discord、無聊天寫入。先開生物鐘、主動搭話、桌面、來源與桌面審核，再建立候選。",14));
   var input=new CheckBox{Content="模擬持續鍵鼠輸入（每次取樣閒置 0 秒）",Foreground=Brushes.White,Margin=new Thickness(0,8,0,8)};
   input.Click+=(s,e)=>l.continuousInput=input.IsChecked==true;
   panel.Children.Add(input);
   var tools=new WrapPanel();panel.Children.Add(tools);
   var message=SpeechReviewPanel.Line("",15);panel.Children.Add(message);
   Action<bool> report=ok=>{message.Text=ok?"已加入候選":"未加入，請確認權限、冷卻或是否重複";l.Poll();};
   tools.Children.Add(SpeechReviewPanel.ButtonFor("昨日書單",()=>report(l.Diary())));
   tools.Children.Add(SpeechReviewPanel.ButtonFor("新任務完成",()=>report(l.Service.Offer(ConversationItem.FromTask(Guid.NewGuid().ToString(),TaskOutcome.Completed)))));
   tools.Children.Add(SpeechReviewPanel.ButtonFor("切換聊天忙線",()=>{l.busy=!l.busy;if(l.busy)BackgroundInference.Interrupt();message.Text=l.busy?"聊天中":"已空閒";}));
   tools.Children.Add(SpeechReviewPanel.ButtonFor("撤銷日記",()=>{l.valid=false;l.Service.Tick();}));
   foreach(int minutes in new[]{5,15,60,180})tools.Children.Add(SpeechReviewPanel.ButtonFor("+"+minutes+" 分",()=>{if(!l.active){l.Advance(minutes);l.Poll();}}));
   panel.Children.Add(new ConversationPanel(l.Service));
   app.Run(new Window{Title="Sunday 4A · 隔離桌面搭話",Background=new SolidColorBrush(Color.FromRgb(17,31,47)),Width=820,Height=840,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
  }
 }
}