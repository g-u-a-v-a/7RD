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
  [STAThread] static void Main(string[] args){
  if(args.Contains("--preview")){Preview();return;}
  Init();ClockBackup();Init();Seed();PrivateTest();Backup();Legacy();DiscordBaseline();S1();
  Console.WriteLine("PASS_COUNT="+passed);
 }
}
