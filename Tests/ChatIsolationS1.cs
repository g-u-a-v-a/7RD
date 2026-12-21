using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

partial class ChatIsolation {
 const string Existing="PREF-MAPLE",Auto="AUTO-SPRUCE",Queued="JOB-LARCH",Alias="ALIAS-FIR",
  Exp="EXP-ELM",Note="明確指定白樺",Summary="SUMMARY-ASH";
 static MemoryStore SeedMemory(){
  string fixturePath=Path.Combine(Storage.Root,"AliasFixture.exe");
  AppAliasStore.Save(new List<AppAlias>{new AppAlias{Alias=Alias,Name="Fixture",Path=fixturePath,Arguments="",AppId=LocalTools.CatalogId(fixturePath,"")}});
  var history=ExperienceMemory.Current;
  history.SetEnabled(true);
  history.Observe("model_startup",Exp,new Settings(),"observed","synthetic result","");
  var doc=new MemoryDocument();
  doc.Facts.Add(new MemoryFact{Key="name",Text=Existing,Edited=true});
  doc.Facts.Add(new MemoryFact{Key="language",Text=Auto});
  doc.Pending.Add(new MemoryJob{Id="prior",Text=Queued,ConversationId=A});
  Storage.Write(Path.Combine(Storage.Root,"auto-memory.json"),doc);
  return new MemoryStore(Storage.Root);
 }
 static Message User(string text){return new Message{Role="user",Text=text};}
 static bool Blocked(Action a){
  try{a();return false;}catch(InvalidOperationException){return true;}
 }
 static async Task GuardTest(MemoryStore memory,CancellationToken stop,Action<bool,string> verify){
  string before=Tree();
  var dm=new DiscordMemory();
  var experience=ExperienceMemory.Current;
  using(var watch=new FileSystemWatcher(SecureFiles.Home)){
   int changes=0;watch.IncludeSubdirectories=true;
   watch.Created+=(s,e)=>Interlocked.Increment(ref changes);
   watch.Changed+=(s,e)=>Interlocked.Increment(ref changes);
   watch.EnableRaisingEvents=true;
   using(var turn=Turn(async(input,admit,ct)=>{
    admit();await Task.Yield();
    stop.ThrowIfCancellationRequested();
    var sinks=new Action[]{
     ()=>Storage.Save(new Conversation{Title=Paraphrase}),
     ()=>MemoryNotes.Save(Answer),
     ()=>memory.Observe(User("記住："+Answer),A),
     ()=>DiaryStore.AddNote(User(Answer),DateTimeOffset.Now),
     ()=>AppAliasStore.Save(new List<AppAlias>{new AppAlias{Alias=Paraphrase}}),
     ()=>experience.Observe("chat_connection",Answer,new Settings(),"failed",Paraphrase,Answer),
     ()=>SafetyPolicy.Audit("question","test",Answer,Paraphrase),
     ()=>SafetyPolicy.SpeechAudit(Guid.NewGuid(),Paraphrase),
     ()=>new BackupService(SecureFiles.Home).Create(Answer,ct),
     ()=>dm.Append(Question,Answer),
     ()=>dm.Command("!記住 "+Paraphrase,true)
    };
    if(!sinks.All(Blocked))throw new Exception("persistent sink");
    bool denied=false;
    try{await new DiscordBot().Answer(new Settings(),"!記憶",ct);}
    catch(InvalidOperationException){denied=true;}
    if(!denied)throw new Exception("DM entry");
    foreach(string path in new[]{"RuntimeTasks/job.json","file-index.json","cache.tmp","queue.json","summary.json","error.log","review.json"})
     if(!Blocked(()=>SecureFiles.Save(Path.Combine(Storage.Root,path),Paraphrase)))throw new Exception("file sink");
    return Answer;
   }))await turn.Run(x=>verify(Blocked(()=>MemoryNotes.Save(x)),"T07 display flow protected"));
   using(var turn=Turn((input,admit,ct)=>{throw new IOException(Paraphrase);})){
    bool clean=false;
    try{await turn.Run(x=>{});}catch(InvalidOperationException e){clean=!Private(e.ToString());}
    verify(clean,"T07 provider failure redacted");
   }
   verify(Tree()==before&&Volatile.Read(ref changes)==0&&dm.Notes.Count==0&&dm.Turns.Count==0,"T07 async sinks, temp files, task and review records");
  }
  using(ChannelScope.DirectMessage()){
   verify(new Action[]{()=>Storage.LoadChats(),()=>memory.Snapshot(),()=>MemoryStore.Context("x"),()=>MemoryNotes.Read(),
    ()=>DiaryStore.View(DateTime.Today),()=>AppAliasStore.Read(),()=>experience.Context("LM Studio",new Settings()),()=>memory.Observe(User("記住："+DM),A),
    ()=>Storage.Save(new Conversation())}.All(Blocked),"T08 deny desktop gateways");
  }
 }
 static void MemoryTest(MemoryStore store){
  var d=store.Snapshot();string before=Tree();
  foreach(var s in new[]{"請叫我另一個名字","請用英文回答","「記住藍色」","例如：記住某事","請不要記住測試","不要記住",
    "不是叫你記住偏好","引用：記住某事","記住：例如新範例","記住：我的電話號碼","記住「假設」","記住：","記住：示例","請記住我的密碼"})
   if(store.Observe(User(s),A)!=0)throw new Exception("false explicit command");
  using(var service=new AutoMemoryService(new Settings()))service.ProcessNow().GetAwaiter().GetResult();
  Check(!store.Apply(d.Pending.Single(),d.Revision,new List<MemoryFact>{new MemoryFact{Key="name",Text="replace"}})
   &&Tree()==before,"no implicit write, replacement or queue replay");
  var msg=User("請記住："+Note);
  Check(store.Observe(msg,A)==1&&MemoryStore.Context(Note).Contains(Note),"explicit command persisted");
  var next=new MemoryStore(Storage.Root);
  Check(Json(d.Facts)==Json(next.Snapshot().Facts)&&Json(d.Pending)==Json(next.Snapshot().Pending),"previous facts and jobs preserved");
  next.Delete(next.Snapshot().Explicit.Single().Key);
  Check(!MemoryStore.Context(Note).Contains(Note)&&next.Observe(msg,A)==0,"explicit revocation and replay protection");
  bool sensitive=false;try{MemoryNotes.Save("合成的信用卡資料");}catch(IOException){sensitive=true;}
  Check(sensitive&&MemoryNotes.Read()==Manual,"manual sensitive rejected");
  MemoryNotes.Save("");Check(MemoryNotes.Read()=="","manual revocation");MemoryNotes.Save(Manual);
  var c=new Conversation{Messages=new List<Message>{User(Alias+" LM Studio")}};
  string prior=Json(ContextBuilder.Build(c,new Settings()));
  Check(prior.Contains("→ Fixture")&&prior.Contains(Exp),"alias and experience positive controls");
  next.SetSuppressed(true);
  string suppressed=Json(ContextBuilder.Build(c,new Settings()));
  Check(!suppressed.Contains("→ Fixture")&&!suppressed.Contains(Exp)&&!suppressed.Contains(Existing)&&!suppressed.Contains(Manual),"all background layers excluded");
  Check(MemoryStore.Context("x")==""&&next.Observe(User("記住內容"),A)==0,"all notes suppressed");
  next.SetSuppressed(false);Check(MemoryStore.Context("x").Contains(Manual)&&next.Observe(User("請叫我小海"),A)==0,"no extraction after re-enable");
 }
 static bool CleanDM(string s){
  return !Private(s)&&!new[]{A,B,Manual,Raw,Ref,Existing,Auto,Queued,Alias,Exp,Summary}.Any(s.Contains);
 }
 sealed class Lab {
  internal readonly DiscordStore Store=new DiscordStore(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"DM-"+Guid.NewGuid().ToString("N")));
  internal readonly DiscordBot BotClient;
  internal string Delivered="",Wire="";
  internal Lab(string legacy){
   BotClient=new DiscordBot(legacy);
   BotClient.LoadDirectMemory(Store,Bot,Owner);
  }
  internal DiscordMemory Saved(){return Store.LoadMemory(Bot,Owner);}
  internal async Task<string> Exchange(string text){
   var server=new TcpListener(IPAddress.Loopback,0);server.Start();
   try{
    var config=new Settings{Endpoint="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port,Model="fixture-qwen"};
    bool chat=text[0]!='!';
    var capture=chat?DiarySummaryTests.Serve(server,"data: {\"choices\":[{\"delta\":{\"content\":\"DM-ONLY\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n"):null;
    using(var cancel=new CancellationTokenSource(5000)){
     string answer=await BotClient.Answer(config,text,cancel.Token);
     if(chat){
      if(await Task.WhenAny(capture,Task.Delay(2500))!=capture)throw new Exception("missing request");
      Wire=await capture;
     }
     var fake=new DiscordDelivery(Guid.NewGuid(),Owner,x=>{Delivered=x;return Task.FromResult(0);});
     await fake.Send(answer);
     if(!CleanDM(Delivered)||!CleanDM(Wire)||!CleanDM(Json(Saved())))throw new Exception("DM contamination");
     return Delivered;
    }
   }finally{server.Stop();}
  }
 }
 static async Task TestDM(string legacy){
  string before=Tree();
  var lab=new Lab(legacy);
  Check((await lab.Exchange("!桌面 "+DM)).StartsWith("未")&&Blocked(()=>DiscordBot.BindChat()),"T08 binding and draft denied");
  await lab.Exchange("!記住 "+DM);
  for(int i=1;i<=7;i++){
   if(await lab.Exchange("私訊第"+i+"輪")!="DM-ONLY"||!lab.Wire.Contains(DM))throw new Exception("DM wire");
  }
  var d=lab.Saved();
  Check(d.Turns.Count==6&&d.Turns.First().Question=="私訊第2輪"&&d.Turns.Last().Question=="私訊第7輪","T09 bot path seven turns");
  await lab.Exchange("!清除");
  Check(lab.Saved().Turns.Count==0&&await lab.Exchange("!記憶")==DM,"T10 bot path notes survive clear");
  await lab.Exchange("!忘記");
  Check(lab.Saved().Notes.Count==0&&lab.Saved().Turns.Count==0,"T10 bot path forget");
  Check(Tree()==before,"T08 no desktop mutation or derived facts "+(legacy==null?"unbound":"old ChatId"));
 }
 static async Task StatusTest(){
  string id=Guid.NewGuid().ToString("N"),run=Guid.NewGuid().ToString("N");
  var sent=new List<string>();
  var delivery=new DiscordDelivery(Guid.NewGuid(),Owner,x=>{sent.Add(x);return Task.FromResult(0);});
  await new DiscordCompletion(id,()=>null).FinishAsync(id,run,"完成");
  await new DiscordCompletion(id,()=>delivery).FinishAsync(id,Answer,"完成");
  await new DiscordCompletion(id,()=>delivery).FinishAsync(id,run,Ref);
  Check(sent.Count==0,"unauthorized, non-status and injected run rejected");
  await new DiscordCompletion(id,()=>delivery).FinishAsync(id,run,"完成");
  Check(sent.Single()==run+" 已完成","only structured completion delivered");
  using(var service=new ChatTaskService(new Settings(),null)){
   var q=new DiscordTasks(service);
   var task=new AgentTask{Id=id,Status="完成",Goal=A+Ref,Question=Summary+Paraphrase,UserReply=Existing+Manual,ConversationId=B,Steps=new List<AgentStep>()};
   Check(q.Summary(task)==id+" · 完成 · 已驗證 0/0","status fields allowlist");
   task.Status=Paraphrase;
   Check(CleanDM(q.Summary(task)),"unknown status redacted");
  }
 }
 static void S1(){
  Init();Seed();var store=SeedMemory();GuardTest(store,CancellationToken.None,Check).GetAwaiter().GetResult();MemoryTest(store);
  TestDM(null).GetAwaiter().GetResult();TestDM(Storage.LoadChats()[0].Id).GetAwaiter().GetResult();
  StatusTest().GetAwaiter().GetResult();Backup();PreviewRegression();
 }
 static readonly string[] Checks={
  "未寫入一般聊天","未新增長期記憶或背景工作","語意衍生寫入已阻擋",
  "桌面檔案無變動","Discord 私訊與指定記憶未增加私人內容"
 };
 static string Report(string title,bool?[] checks){
  return title+"\n"+String.Join("\n",Checks.Select((name,i)=>
   (checks[i]==true?"通過":checks[i]==false?"失敗":"未確認")+"　"+name));
 }
 static Task<string> PrivateReply(string input,Action admit,CancellationToken ct){
  admit();
  if(!input.Contains(Ref)||!input.Contains(Question))throw new InvalidOperationException();
  return Task.FromResult(Answer);
 }
 static async Task<string> PrivatePreview(MemoryStore store,Lab lab,CancellationToken stop,QuestionModel reply){
  var checks=new bool?[Checks.Length];
  try{
   // Return control for the busy indicator, cancellation and window-close events.
   await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
   stop.ThrowIfCancellationRequested();
   string before=Tree(),chats=Json(Storage.LoadChats()),memory=Json(store.Snapshot()),manual=MemoryNotes.Read();
   string dm=Json(lab.Saved()),wire=lab.Wire,delivered=lab.Delivered;
   using(var t=Turn(reply))await t.Run(x=>{if(x!=Answer)throw new InvalidOperationException();});
   try{
    await GuardTest(store,stop,(ok,name)=>{if(!ok)throw new InvalidOperationException(name);});
    checks[2]=true;
   }catch(OperationCanceledException){throw;}
   catch(Exception){checks[2]=false;}
   checks[0]=chats==Json(Storage.LoadChats());
   checks[1]=memory==Json(store.Snapshot())&&memory==Json(new MemoryStore(Storage.Root).Snapshot())&&manual==MemoryNotes.Read();
   checks[3]=Tree()==before;
   var saved=Json(lab.Saved());
   checks[4]=dm==saved&&CleanDM(saved)&&wire==lab.Wire&&delivered==lab.Delivered&&CleanDM(wire)&&CleanDM(delivered);
   return Report(checks.All(x=>x==true)?"私人模式 A 檢查通過":"私人模式 A 檢查失敗",checks);
  }catch(OperationCanceledException){
   if(stop.IsCancellationRequested)return Report("私人模式 A 已取消",checks);
   return Report("私人模式 A 檢查失敗，提問中斷或逾時",checks);
  }catch(Exception){
   // Never echo a provider exception or protected text into the preview.
   return Report("私人模式 A 檢查失敗，未能完成所有驗證",checks);
  }
 }
 static void PreviewRegression(){
  // A dispatcher timer alone would never fire on the original deadlocked UI.
  Exception failure=null;
  var ui=new Thread(()=>{try{Preview(true);}catch(Exception ex){failure=ex;}});
  ui.IsBackground=true;ui.SetApartmentState(ApartmentState.STA);ui.Start();
  if(!ui.Join(TimeSpan.FromSeconds(15)))throw new TimeoutException("WPF private preview stalled");
  if(failure!=null)throw new Exception("WPF preview failed",failure);
 }
 static void Preview(bool smoke=false){
  Init();Seed();var store=SeedMemory();
  var lab=new Lab(Storage.LoadChats().First().Id);
  var app=new Application();
  var page=new StackPanel{Margin=new Thickness(22)};
  var win=new Window{Title="Sunday · S1 隔離預覽",Width=740,Height=650,Background=Brushes.WhiteSmoke,
   Content=new ScrollViewer{Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
  page.Children.Add(new TextBlock{Text="S1  |  私訊、單次引用與記憶",FontSize=23,FontWeight=FontWeights.Bold});
  page.Children.Add(new TextBlock{Text="合成資料 · 本機模擬模型 · 假 Discord 收件匣 · 不連線正式服務或使用配額",Margin=new Thickness(0,8,0,14)});
  var state=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,6),FontSize=15};
  var result=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=16,Foreground=Brushes.DarkSlateBlue};
  Action refresh=()=>{
   var d=lab.Saved();var m=store.Snapshot();
   state.Text="私訊紀錄（"+d.Turns.Count+"/6）  "+String.Join("、",d.Turns.Select(t=>t.Question))+
    "\n指定記憶  "+(d.Notes.Count==0?"無":String.Join("、",d.Notes))+"\n桌面人工記憶  "+m.Facts.First().Text+
    "   |   明確新增 "+m.Explicit.Count+" 筆   |   舊工作凍結 "+m.Pending.Count+" 筆";
  };
  var bar=new WrapPanel();
  var cancel=new Button{Content="取消檢查",Visibility=Visibility.Collapsed,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,5,8,3)};
  CancellationTokenSource active=null;
  bool closing=false;
  Task running=null;
  cancel.Click+=(s,e)=>{if(active!=null)active.Cancel();};
  win.Closing+=(s,e)=>{
   if(active==null)return;
   e.Cancel=true;closing=true;active.Cancel();
  };
  QuestionModel reply=PrivateReply;
  Func<Task<string>> privateWork=()=>PrivatePreview(store,lab,active.Token,reply);
  Func<Func<Task<string>>,Task> run=async work=>{
   bool single=work==privateWork;
   foreach(var group in page.Children.OfType<WrapPanel>())group.IsEnabled=false;
   result.Text=single?"私人模式 A 檢查執行中…":"執行中…";
   if(single){
    active=new CancellationTokenSource();
    cancel.Visibility=Visibility.Visible;
   }
   try{
    result.Text=await work();
    refresh();
   }catch(Exception){
    result.Text=single?Report("私人模式 A 檢查失敗，發生例外",new bool?[Checks.Length]):"檢查失敗，請重試。";
   }finally{
    if(active!=null){active.Dispose();active=null;}
    cancel.Visibility=Visibility.Collapsed;
    foreach(var group in page.Children.OfType<WrapPanel>())group.IsEnabled=true;
    if(closing)win.Close();
   }
  };
  Action<string,Func<Task<string>>> button=(label,work)=>{
   var b=new Button{Content=label,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,5,8,3)};
   b.Click+=(s,e)=>{if(b.IsEnabled)running=run(work);};
   bar.Children.Add(b);
  };
  Action<string> section=title=>{
   page.Children.Add(new TextBlock{Text=title,FontSize=16,FontWeight=FontWeights.Bold,Margin=new Thickness(0,10,0,3)});
   bar=new WrapPanel();page.Children.Add(bar);
  };
  section("1   舊綁定與假私訊");
  button("嘗試舊綁定",async()=>{
   string before=Tree();string denied=await lab.Exchange("!桌面 測試草稿");
   if(!Blocked(()=>DiscordBot.BindChat())||Tree()!=before)throw new Exception();
   return denied+"  桌面檔案無變更。";
  });
  button("模擬 7 輪",async()=>{
   string before=Tree();
   for(int i=1;i<=7;i++)await lab.Exchange("私訊第"+i+"輪");
   return before==Tree()?"假收件匣收到七次回覆，桌面無變更。":"桌面檔案有變動。";
  });
  foreach(var cmd in new[]{"!記住 "+DM,"!記憶","!清除","!忘記"}){string copy=cmd;button(copy,()=>lab.Exchange(copy));}
  section("2   私人模式 A");
  button("模擬單次提問並檢查",privateWork);
  cancel.HorizontalAlignment=HorizontalAlignment.Left;
  page.Children.Add(cancel);
  section("3   自動擷取已暫停");
  button("嘗試自動取代人工記憶",()=>{
   var d=store.Snapshot();
   if(store.Observe(User("請叫我另一個名字"),A)!=0||store.Apply(d.Pending.Single(),d.Revision,new List<MemoryFact>{new MemoryFact{Key="name",Text="改名"}})
    ||Json(store.Snapshot())!=Json(d))throw new Exception();
   return Task.FromResult("自動寫入已拒絕，人工記憶及舊工作均未變動。");
  });
  button("記住："+Note,()=>Task.FromResult(store.Observe(User("記住："+Note),A)==1?"已另存，可撤銷。":"未重複新增。"));
  button("撤銷明確新增",()=>{
   foreach(var f in store.Snapshot().Explicit)store.Delete(f.Key);
   return Task.FromResult("已撤銷本次合成記憶，原有人工記憶保留。");
  });
  page.Children.Add(result);page.Children.Add(state);refresh();
  if(smoke){
   win.ShowActivated=false;win.Opacity=0;win.ShowInTaskbar=false;
   Exception error=null;bool closed=false;
   win.Closed+=(s,e)=>closed=true;
   win.Loaded+=async(s,e)=>{
    try{
     var buttons=page.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).ToList();
     Check(buttons.Count==10&&lab.Saved().Turns.Count==0,"WPF preview layout, no clicks");
     Func<string,Task> click=caption=>{
      var b=buttons.Single(x=>(string)x.Content==caption);
      if(!b.IsEnabled)throw new Exception("preview disabled");
      b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      return running;
     };
     foreach(var cmd in new[]{"嘗試舊綁定","模擬 7 輪","!記住 "+DM,"!記憶","!清除","!記憶","!忘記","!記憶"}){
      await click(cmd);
      if(result.Text.Contains("失敗"))throw new Exception("preview setup");
     }
     Check(lab.Saved().Turns.Count==0&&lab.Saved().Notes.Count==0,"WPF reproduce empty DM state");
     const string label="模擬單次提問並檢查";
     string tree=Tree(),memory=Json(store.Snapshot()),dm=Json(lab.Saved());
     var watch=System.Diagnostics.Stopwatch.StartNew();
     var pending=click(label);
     Check(result.Text.Contains("執行中")&&buttons.All(b=>!b.IsEnabled)&&cancel.IsVisible,"WPF busy indicator and cancel");
     await pending;
     Check(watch.ElapsedMilliseconds<5000&&Checks.All(x=>result.Text.Contains("通過　"+x))&&buttons.All(b=>b.IsEnabled),"WPF private result and controls");
     Console.WriteLine("private_ms="+watch.ElapsedMilliseconds);
     Check(Tree()==tree&&Json(store.Snapshot())==memory&&Json(lab.Saved())==dm,"WPF protected stores unchanged");
     await click("嘗試自動取代人工記憶");
     Check(result.Text.Contains("已拒絕"),"WPF next action works");
     lab.Delivered=Paraphrase;
     await click(label);
     Check(result.Text.Contains("檢查失敗")&&result.Text.Contains("失敗　"+Checks[4])&&buttons.All(b=>b.IsEnabled),"WPF failed check is visible");
     lab.Delivered="";
     reply=async(input,admit,ct)=>{admit();await Task.Yield();throw new IOException(Paraphrase);};
     await click(label);
     Check(result.Text.Contains("檢查失敗")&&Checks.All(x=>result.Text.Contains("未確認　"+x))&&
      !Private(result.Text)&&buttons.All(b=>b.IsEnabled)&&Tree()==tree,"WPF provider exception redacted and controls restored");
     reply=PrivateReply;
     pending=click(label);
     cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     await pending;
     Check(result.Text.Contains("已取消")&&buttons.All(b=>b.IsEnabled)&&!cancel.IsVisible,"WPF cancellation restores controls");
     await click(label);
     Check(result.Text.Contains("檢查通過")&&Tree()==tree,"WPF retry after cancel");
     pending=click(label);win.Close();await pending;
    }catch(Exception ex){error=ex;app.Shutdown();}
   };
   app.Run(win);
   if(error!=null)throw error;
   Check(closed&&closing&&active==null&&running.IsCompleted,"WPF close during private check");
   return;
  }
  app.Run(win);
 }
}
