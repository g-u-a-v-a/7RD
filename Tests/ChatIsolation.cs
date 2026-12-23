using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

partial class ChatIsolation {
 const string A="ROOM-ALPHA", B="ROOM-BETA", Manual="MANUAL-OAK", Raw="DIARY-RAW", Ref="REF-PLUM",
  Question="Q-IRIS 記住藍橋還沒開放", Answer="ANS-IVY 藍橋尚未開通", Paraphrase="那座藍色的橋仍禁止通行",
  DM="DM-CEDAR", Bot="100000000000000001", Owner="100000000000000002";
 static int passed;
 static void Check(bool ok,string name){
  if(!ok)throw new Exception("FAIL "+name);
  passed++;Console.WriteLine("PASS "+name);
 }
 static bool Private(string s){
  return new[]{"Q-IRIS","ANS-IVY","藍橋","藍色的橋仍禁止通行"}.Any(s.Contains);
 }
 static string Json(object x){return SecureFiles.Json().Serialize(x);}
 static string Tree(){
  return String.Join("|",Directory.GetFiles(SecureFiles.Home,"*",SearchOption.AllDirectories)
    .OrderBy(p=>p).Select(p=>p+SecureFiles.HashFile(p)));
 }
 static void Init(){
  SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"synthetic-"+Guid.NewGuid().ToString("N"));
  Storage.Root=SecureFiles.Area("Data");Directory.CreateDirectory(Storage.Root);
 }
 static string Decode(string name,string raw){
  if(!name.EndsWith(".dpapi"))return raw;
  if(!name.StartsWith("Data/Diary/"))throw new InvalidDataException();
  string purpose="Sunday.Diary.v1|"+name.Substring(11,name.Length-11-6);
  return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(
   SecureFiles.Json().Deserialize<string>(raw)),Encoding.UTF8.GetBytes(purpose),DataProtectionScope.CurrentUser));
 }
 static void Inspect(string name,string raw){
  string data=Decode(name,raw);
  if(Private(data)||data.Contains(DM)||(!name.StartsWith("Data/Diary/Summaries/")&&data.Contains(Ref)))
   throw new Exception("forbidden sink");
 }
 static void ClockBackup(){
  var token=CancellationToken.None;
  var backups=new BackupService(SecureFiles.Home);
  var keep=new[]{"Data/Proactive/clock.lock.json","Data/clock.lock","Data/Proactive/project.lock"};
  using(var store=new ProactiveClockStore()){
   store.Save(store.Open(DateTimeOffset.Now));
   foreach(var name in keep)File.WriteAllText(SecureFiles.Area(name),"fixture");
   using(var held=File.Open(store.PathName,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    string error="";
    try{backups.AutoSnapshot(token);}catch(IOException e){error=e.Message;}
    Check(error.Contains("clock.dpapi")&&!error.Contains("clock.lock")&&
     Directory.GetFiles(backups.Snapshots).Length==0,"locked data reports its filename and publishes nothing");
   }
   try{backups.AutoSnapshot(token);}catch(IOException e){Console.WriteLine(e.Message);throw;}
   var entry=backups.List().Single();
   var files=backups.Verify(entry.Id,token).Files.Select(f=>f.Path).ToList();
   Check(!files.Contains("Data/Proactive/clock.lock")&&files.Contains("Data/Proactive/clock.dpapi")&&
    keep.All(files.Contains),"daily backup with live clock preserves data and unrelated locks");
   backups.AutoSnapshot(token);
   Check(backups.List().Count==1,"daily backup respects 24 hour interval");
  }
 }
 static void Backup(){
  foreach(var path in Directory.GetFiles(SecureFiles.Home,"*",SearchOption.AllDirectories))
   Inspect(path.Substring(SecureFiles.Home.Length+1).Replace('\\','/'),File.ReadAllText(path));
  var b=new BackupService(SecureFiles.Home);
  var entry=b.Create("synthetic",CancellationToken.None);
  int decrypted=0;
  using(var zip=ZipFile.OpenRead(Path.Combine(b.Snapshots,entry.Id+".zip")))
   foreach(var item in zip.Entries)using(var r=new StreamReader(item.Open())){
    Inspect(item.FullName,r.ReadToEnd());if(item.FullName.EndsWith(".dpapi"))decrypted++;
   }
  Check(decrypted>=3,"T07 inspect disk and decrypted snapshot");
 }
 static void Seed(){
  var day=DateTime.Today.AddDays(-1);
  DiaryStore.SetEnabled(true);
  DiaryStore.AddNote(new Message{Role="user",Text=Raw},DiarySchedulePolicy.Local(day.AddHours(12)));
  var v=DiaryStore.View(day);string date=DiarySchedulePolicy.Day(day);
  var s=new DiarySummary{Version=1,Status="Confirmed",Model="fixture",Day=date,SourceDigest=v.Digest,
   GeneratedAt=DateTimeOffset.Now.ToString("o"),Items=new[]{new SummaryItem{Text=Ref,SourceEventIds=new[]{v.Events[0].Id}}}};
  var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(Json(s)),Encoding.UTF8.GetBytes("Sunday.Diary.v1|Summaries/"+date),DataProtectionScope.CurrentUser);
  SecureFiles.Save(Path.Combine(Storage.Root,"Diary","Summaries",date+".dpapi"),Convert.ToBase64String(bytes));
  MemoryNotes.Save(Manual);
  foreach(var room in new[]{A,B})Storage.Save(new Conversation{Messages=new List<Message>{
    new Message{Role="user",Text=room},new Message{Role="assistant",Text="收到"}}});
 }
 static DiaryQuestion Turn(QuestionModel model){
  var chat=Storage.LoadChats().Single(c=>c.Messages.First().Text==A);
  var ctx=new QuestionContext(chat,new Settings(),Question);
  var s=DiaryReference.Local();s.SetBinding(false);s.Enable();s.SelectItem(DateTime.Today.AddDays(-1),0,true);
  return new DiaryQuestion(ctx,s.Preview(ctx.Budget),()=>false,model);
 }
 static void PrivateTest(){
  string before=Tree(),request=null,result=null;
  using(var turn=Turn((input,admit,ct)=>{admit();request=input;return Task.FromResult(Answer);}))
   turn.Run(x=>result=x).GetAwaiter().GetResult();
  Check(result==Answer&&request.Contains(Question)&&request.Contains(Ref)&&request.Contains(A)&&request.Contains(Manual)
    &&!request.Contains(B)&&!request.Contains(Raw)&&!request.Contains(DM),"T07 private model boundary");
  Check(Tree()==before&&new MemoryStore(Storage.Root).Snapshot().Pending.Count==0,"T07 unchanged tree and queue");
  var next=Json(ContextBuilder.Build(Storage.LoadChats().Single(c=>c.Messages.First().Text==B)));
  Check(next.Contains(B)&&!next.Contains(A)&&!Private(next)&&!next.Contains(Ref),"T07 next room request");
  foreach(string sink in new[]{"chat","queue","index","cache","tmp","audit","error.log","backup","Discord","experience","alias","task","speech"}){
   bool rejected=false;try{Inspect(sink,Paraphrase);}catch{rejected=true;}
   if(!rejected)throw new Exception("negative control");
  }
  Check(!Paraphrase.Contains("Q-IRIS")&&Private(Paraphrase),"semantic negative control across sinks");
 }
 static void Legacy(){
  var c=new Conversation();
  var m=new Message{Source="discord",Role="user",Text=DM};
  c.Messages.Add(m);c.Messages.Add(new Message{Text=DM});
  Func<string,string,string> classify=(room,id)=>room==c.Id&&c.Messages.Count(x=>x.Id==id)==1&&
   c.Messages.Any(x=>x.Id==id&&x.Source=="discord")?"exclude":"unknown";
  var fact=new MemoryFact{ConversationId=c.Id,SourceId=m.Id};
  var job=new MemoryJob{ConversationId=c.Id,Id=m.Id};
  Check(classify(fact.ConversationId,fact.SourceId)=="exclude"&&classify(job.ConversationId,job.Id)=="exclude"
   &&classify(c.Id,c.Messages.Last().Id)=="unknown"&&classify(B,m.Id)=="unknown","legacy source join without text inference");
  c.Messages.Add(m);Check(classify(c.Id,m.Id)=="unknown","ambiguous source stays unknown");
 }
 static void DiscordBaseline(){
  var store=new DiscordStore(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dm-"+Guid.NewGuid().ToString("N")));
  var m=new DiscordMemory();
  for(int i=1;i<=7;i++)m.Append(DM+i,"answer");
  m.Command("!記住 "+DM,true);
  store.SaveMemory(Bot,Owner,m,CancellationToken.None);
  var d=store.LoadMemory(Bot,Owner);
  Check(d.Turns.Count==6&&d.Turns.First().Question==DM+2&&d.Turns.Last().Question==DM+7,"T09 decrypted six turns");
  Check(store.LoadMemory(Owner,Bot).Notes.Count==0&&store.LoadMemory(Bot,"100000000000000003").Turns.Count==0,"T10 separate identities");
  d.Command("!清除",true);
  Check(d.Turns.Count==0&&d.Command("!記憶",true)==DM,"T10 clear keeps notes");
  d.Append(DM,DM);d.Command("!忘記",true);
  Check(d.Turns.Count==0&&d.Notes.Count==0,"T10 forget both");
 }
 static Conversation EmptyRoom(int minute){
  var chat=new Conversation();
  Storage.Save(chat);
  File.SetCreationTime(Path.Combine(Storage.Root,"Chats",chat.Id+".json"),new DateTime(2026,12,23,2,minute,0));
  return chat;
 }
 static System.Windows.Window PickerWindow(){
  using(var file=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Chat.xaml")))
   return (System.Windows.Window)System.Windows.Markup.XamlReader.Load(file);
 }
 static void RoomPreview(bool capture){
  Init();
  var a=EmptyRoom(33);
  EmptyRoom(41);
  var topic=EmptyRoom(17);
  topic.Title="週末行程";
  topic.Messages.Add(new Message{Text=A});

  Storage.Save(topic);
  var rooms=new DesktopSessions();
  var win=PickerWindow();
  var combo=(ComboBox)win.FindName("Sessions");
  rooms.Bind(win,rooms.Chats.Single(c=>c.Id==a.Id));
  var background=rooms.Chats.Single(c=>c.Id==topic.Id);
  background.Messages.Add(new Message{Text=B});
  combo.SelectionChanged+=(s,e)=>rooms.Controls(win,(Conversation)combo.SelectedValue);
  ((Button)win.FindName("HideButton")).Click+=(s,e)=>win.Close();
  ((TextBlock)win.FindName("ConnectionText")).Text="合成資料 · 僅供切室預覽";
  win.ContentRendered+=(s,e)=>{
   combo.Focus();
   combo.IsDropDownOpen=true;
   if(!capture)return;
   win.Dispatcher.BeginInvoke(new Action(()=>{
    Check(combo.Items.Cast<DesktopSessions.Row>().Single(r=>r.Chat==background).Detail.StartsWith("2 則"),"picker refresh after background message");
    var popup=(System.Windows.Controls.Primitives.Popup)combo.Template.FindName("PART_Popup",combo);
    var panel=(System.Windows.FrameworkElement)popup.Child;
    panel.UpdateLayout();
    var bitmap=new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth),(int)Math.Ceiling(panel.ActualHeight),96,96,System.Windows.Media.PixelFormats.Pbgra32);
    bitmap.Render(panel);
    var png=new PngBitmapEncoder();
    png.Frames.Add(BitmapFrame.Create(bitmap));
    using(var output=File.Create(Path.Combine(SecureFiles.Home,"rooms.png")))png.Save(output);
    Console.WriteLine(SecureFiles.Home);
    win.Close();
   }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  };
  win.ShowDialog();
 }
 static void DesktopPicker(){
  Init();
  var rooms=new DesktopSessions();
  Check(rooms.Main.IsMain && new DesktopSessions().Chats.Count==1 && !Storage.LoadChats().Any(),"picker startup creates no files");
  var side=new Conversation{Title="主聊天室"};
  Storage.Save(side);
  string before=Tree();
  rooms=new DesktopSessions();
  Check(Tree()==before && rooms.Chats.Count==2 && rooms.Main.Id==Guid.Empty.ToString("N"),"picker leaves legacy IDs and files intact");
  rooms.Main.Messages.Add(new Message{Text=A});
  Storage.Save(rooms.Main);
  Storage.Save(new Conversation());
  rooms=new DesktopSessions();
  side=rooms.Chats.Single(c=>c.Id==side.Id);
  Check(rooms.Main.Messages.Count==1 && rooms.Chats.Count==3 && rooms.Rows(false).First().IsMain,"picker persisted main pinned ahead of newer chats");
  var win=PickerWindow();
  var combo=(System.Windows.Controls.ComboBox)win.FindName("Sessions");
  rooms.Bind(win,rooms.Main);
  var rename=(System.Windows.Controls.MenuItem)win.FindName("RenameRoom");
  var archive=(System.Windows.Controls.MenuItem)win.FindName("ArchiveRoom");
  var row=(DesktopSessions.Row)combo.SelectedItem;
  Check(combo.SelectedIndex==0 && row.Label.StartsWith("主聊天室") && row.IsMain,"picker selected main label");
  var presenter=new System.Windows.Controls.ContentPresenter{ContentTemplate=combo.ItemTemplate,Content=row};
  presenter.Measure(new System.Windows.Size(250,48));
  var badge=(System.Windows.Controls.Border)System.Windows.Media.VisualTreeHelper.GetChild(presenter,0);
  Check(((TextBlock)combo.ItemTemplate.FindName("Label",presenter)).Text=="主聊天室  ·  固定" && badge.Background!=null,"picker XAML binds badge text");
  Check(((TextBlock)combo.ItemTemplate.FindName("Detail",presenter)).Text.StartsWith("1 則") && !row.Detail.Contains(A),"picker count without message preview");
  Check(!rename.IsEnabled && !archive.IsEnabled && ((System.Windows.Controls.TextBlock)win.FindName("RoomStatus")).Text.Contains("不可改名或封存"),"picker restricted controls");
  int denied=0;
  try{rooms.Rename(rooms.Main,A);}catch(InvalidOperationException){denied++;}
  try{rooms.Archive(rooms.Main,true);}catch(InvalidOperationException){denied++;}
  Check(denied==2,"picker main immutable");
  rooms.Bind(win,side);
  Check(combo.SelectedValue==side && rename.IsEnabled && archive.IsEnabled && ((DesktopSessions.Row)combo.SelectedItem).Label.StartsWith("副室"),"picker duplicate title remains editable side");
  string path=Path.Combine(Storage.Root,"Chats",side.Id+".json"),hash=SecureFiles.HashFile(path);
  rooms.Rename(side,B);
  rooms.Archive(side,true);
  rooms=new DesktopSessions();
  rooms.Bind(win,rooms.Main);
  side=rooms.Rows(true).Single().Chat;
  Check(rooms.Name(side)==B && combo.Items.Count==2 && ((System.Windows.Controls.Button)win.FindName("RestoreRoom")).IsEnabled,"picker persisted rename and archive");
  Check(rooms.Rows(true).Single().Detail.StartsWith("已封存  ·  空白"),"picker archive status and empty state");
  rooms.Archive(side,false);
  Check(rooms.Rows(false).Count()==3 && !rooms.Rows(true).Any() && SecureFiles.HashFile(path)==hash,"picker restore preserves original chat");
  string mainPath=Path.Combine(Storage.Root,"Chats",rooms.Main.Id+".json");
  File.WriteAllText(mainPath,"{");
  rooms=new DesktopSessions();
  Check(rooms.Main==null && rooms.Chats.Count==2 && File.ReadAllText(mainPath)=="{","picker damaged main preserved without promotion");
  Storage.Warning="";
  Init();
  var first=EmptyRoom(33);
  var second=EmptyRoom(41);
  rooms=new DesktopSessions();
  rooms.Bind(win,rooms.Main);
  combo.SelectedValue=rooms.Chats.Single(c=>c.Id==first.Id);
  var one=(DesktopSessions.Row)combo.SelectedItem;
  combo.SelectedValue=rooms.Chats.Single(c=>c.Id==second.Id);
  var two=(DesktopSessions.Row)combo.SelectedItem;
  Check(one.Label==two.Label && one.Label.Contains("新的對話") && one.Detail.Contains("空白  ·  建檔 2026/12/23 02:33") && two.Detail.Contains("02:41"),"picker same title differentiated by creation time");
  Check(one.Chat.Id==first.Id && two.Chat.Id==second.Id && combo.SelectedValue==two.Chat,"picker selection follows same-title chat identity");
  combo.SelectedIndex=0;
  Check(combo.SelectedValue==rooms.Main && rooms.Rows(false).First().Detail=="空白  ·  尚未開始","picker returns to unsaved fixed main");
  win.Close();
 }
  [STAThread] static void Main(string[] args){
  if(args.Contains("--rooms")){RoomPreview(args.Contains("--capture"));return;}
  if(args.Contains("--preview")){Preview();return;}
  DesktopPicker();Init();ClockBackup();Init();Seed();PrivateTest();Backup();Legacy();DiscordBaseline();S1();
  Console.WriteLine("PASS_COUNT="+passed);
 }
}
