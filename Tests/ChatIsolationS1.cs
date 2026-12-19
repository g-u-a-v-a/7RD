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
 static void GuardTest(MemoryStore memory){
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
     ()=>dm.Command("!記住 "+Paraphrase,true),
     ()=>new DiscordBot().Answer(new Settings(),"!記憶",ct).GetAwaiter().GetResult()
    };
    if(!sinks.All(Blocked))throw new Exception("persistent sink");
    foreach(string path in new[]{"RuntimeTasks/job.json","file-index.json","cache.tmp","queue.json","summary.json","error.log","review.json"})
     if(!Blocked(()=>SecureFiles.Save(Path.Combine(Storage.Root,path),Paraphrase)))throw new Exception("file sink");
    return Answer;
   }))turn.Run(x=>Check(Blocked(()=>MemoryNotes.Save(x)),"T07 display flow protected")).GetAwaiter().GetResult();
   using(var turn=Turn((input,admit,ct)=>{throw new IOException(Paraphrase);})){
    bool clean=false;
    try{turn.Run(x=>{}).GetAwaiter().GetResult();}catch(InvalidOperationException e){clean=!Private(e.ToString());}
    Check(clean,"T07 provider failure redacted");
   }
   Thread.Sleep(100);
   Check(changes==0&&Tree()==before&&dm.Notes.Count==0&&dm.Turns.Count==0,"T07 async sinks, temp files, task and review records");
  }
  using(ChannelScope.DirectMessage()){
   Check(new Action[]{()=>Storage.LoadChats(),()=>memory.Snapshot(),()=>MemoryStore.Context("x"),()=>MemoryNotes.Read(),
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
  Init();Seed();var store=SeedMemory();GuardTest(store);MemoryTest(store);
  TestDM(null).GetAwaiter().GetResult();TestDM(Storage.LoadChats()[0].Id).GetAwaiter().GetResult();
  StatusTest().GetAwaiter().GetResult();Backup();Preview(true);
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
  Action<string,Func<Task<string>>> button=(label,work)=>{
   var b=new Button{Content=label,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,5,8,3)};
   b.Click+=async(s,e)=>{
    page.IsEnabled=false;
    try{result.Text=await work();refresh();}
    catch{result.Text="檢查失敗，請關閉並重開隔離預覽。";}
    finally{page.IsEnabled=true;}
   };bar.Children.Add(b);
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
  button("模擬單次提問並檢查",()=>{
   string before=Tree();
   using(var t=Turn((input,admit,ct)=>{admit();if(!input.Contains(Ref))throw new Exception();return Task.FromResult(Answer);}))
    t.Run(x=>{if(x!=Answer)throw new Exception();}).GetAwaiter().GetResult();
   GuardTest(store);
   if(Tree()!=before||!CleanDM(Json(lab.Saved())))throw new Exception();
   return Task.FromResult("單次引用已結束。問答未寫入檔案、私訊或背景工作，衍生寫入已攔截。");
  });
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
  page.Children.Add(state);page.Children.Add(result);refresh();
  if(smoke){
   win.Measure(new Size(740,650));win.Arrange(new Rect(0,0,740,650));
   Check(page.Children.OfType<WrapPanel>().Sum(x=>x.Children.Count)==10&&lab.Saved().Turns.Count==0,"WPF preview layout, no clicks");
   app.Shutdown();return;
  }
  app.Run(win);
 }
}
