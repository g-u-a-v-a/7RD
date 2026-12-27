using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using WhaleDesk;
using Session=WhaleDesk.DiaryStore.PrivateDiary;

class PrivateDiaryTests {
 static int passed;
 static DateTimeOffset now=DateTimeOffset.Now;
 static DateTime day {get{return now.Date.AddDays(-1);}}
 const string marker="私人紫鯨測試九七";
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS "+name);passed++;
 }
 static void Blocked(Action action,string name){
  try{action();}catch(InvalidOperationException){Check(true,name);return;}
  throw new Exception(name);
 }
 class Fixture:IDiarySummarizer {
  internal int Calls;
  public string Model {get{return "fixture";}}
  public Task<string> Generate(string input,CancellationToken token){
   if(++Calls!=1)throw new Exception("offline");
   return Task.FromResult("{\"items\":[{\"text\":\"合成摘要\",\"sources\":[1]},{\"text\":\"重複\",\"sources\":[1]}]}");
  }
 }
 static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject {
  foreach(var item in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){
   if(item is T)yield return (T)item;
   foreach(var child in Find<T>(item))yield return child;
  }
 }
 static void Panel(){
  var panel=new PrivateDiaryPanel(null,null);
  var toggle=Find<CheckBox>(panel).Single();
  Check(toggle.IsChecked==false&&!Find<Expander>(panel).Any(),"page starts empty");
  toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var expander=Find<Expander>(panel).Single();
  Check(!expander.IsExpanded&&!Find<TextBox>(panel).Any(),"history collapsed");
  expander.IsExpanded=true;
  Check(Find<TextBox>(panel).Single().Text==marker,"desktop opens saved text");
  toggle.IsChecked=false;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(!Find<TextBox>(panel).Any()&&!Find<Expander>(panel).Any(),"disable removes text and dates");
 }
 static void Compose(){
  SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"compose");
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");
  Directory.CreateDirectory(Storage.Root);
  DiaryStore.SetEnabled(true);
  DiaryStore.AddNote(new Message{Role="user",Text="另一筆合成原文"},now.AddDays(-1));
  DiaryStore.GenerateSummary(DiaryStore.View(day),new Fixture(),false,CancellationToken.None).GetAwaiter().GetResult();
  DiaryStore.ReviewSummary(DiaryStore.View(day),null);
  var p=new Session(null,()=>now);
  p.Open();
  p.Preview(p.Choices(),false);
  DiaryStore.ReviewSummary(DiaryStore.View(day),new[]{"合成修正甲","合成修正乙"});
  Blocked(()=>p.Save(),"source changed during preview");
  DiaryStore.ReviewSummary(DiaryStore.View(day),null);
  Blocked(()=>p.Save(),"revoked preview cannot replay");
  var panel=new PrivateDiaryPanel(null,null);
  Action<CheckBox> select=box=>{box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
  Func<string,Button> button=title=>Find<Button>(panel).Single(b=>b.Content as string==title);
  Action<string> click=title=>button(title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  select(Find<CheckBox>(panel).Single());
  select(Find<CheckBox>(panel).Skip(1).First());
  click("預覽一篇");
  Check(button("寫入待確認稿").IsEnabled&&p.Dates().Length==0,"UI preview before persistence");
  select(Find<CheckBox>(panel).Skip(2).First());
  Check(!button("寫入待確認稿").IsEnabled,"selection invalidates preview");
  click("預覽一篇");click("寫入待確認稿");
  Find<Expander>(panel).Single().IsExpanded=true;
  Check(p.Get(day).State=="Pending","UI writes pending only");
  click("確認保留");
  Check(p.Get(day).State=="Confirmed","UI confirms");
  Find<TextBox>(panel).Single().Text=marker;
  click("儲存修改");
  Check(p.Get(day).State=="Pending","UI edits need review");
  var window=new Window{Content=panel,ShowActivated=false,ShowInTaskbar=false,Opacity=0,Width=430,Height=550};
  window.Show();
  Find<Expander>(panel).Single().IsExpanded=true;
  Check(Find<TextBox>(panel).Single().Text==marker,"visible private draft");
  DiaryStore.ClearDay(day);
  window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
  Check(!Find<TextBox>(panel).Any(),"source removal retracts visible text");
  panel.Close();window.Close();
  var stale=p.Get(day);
  Check(!stale.Valid&&stale.Text==null,"revoked source hides pending text");
  var old=day;
  now=now.AddDays(1);
  p.Clear(stale);
  Check(p.Get(old)==null&&p.Dates().Length==0,"older entry cleared without marker");
  var task=new AgentTask{Version=1,Id=Guid.NewGuid().ToString("N"),Created=DateTime.UtcNow,
   Goal="整理測試清單",Status="完成",Steps=new List<AgentStep>{
    new AgentStep{Kind="analyze",Argument="fixture",Result="excluded-result",Verified=true,Status="完成"}}};
  SecureFiles.Save(AutonomousTasks.RecordPath(task.Id),task);
  DiaryStore.AddTask(task.Id,DiaryStore.Summary(task),now.AddDays(-1));
  DiaryStore.GenerateSummary(DiaryStore.View(day),new Fixture(),false,CancellationToken.None).GetAwaiter().GetResult();
  DiaryStore.ReviewSummary(DiaryStore.View(day),null);
  Check(p.Choices().Length==0,"task-only sources excluded");
 }
 static void Run(){
  var mood=new MoodSession(()=>0,()=>12);
  var p=new Session(mood,()=>now);
  Blocked(()=>p.Dates(),"disabled history");
  Blocked(()=>p.Save(),"disabled write");
  Blocked(()=>p.Open(),"local diary prerequisite");
  Check(!Directory.Exists(Storage.Root),"default zero files");
  Directory.CreateDirectory(Storage.Root);
  DiaryStore.SetEnabled(true);p.Open();
  Check(p.Choices().Length==0,"no content");
  DiaryStore.AddNote(new Message{Role="user",Text="合成原文"},now.AddDays(-1));
  var fixture=new Fixture();
  DiaryStore.GenerateSummary(DiaryStore.View(day),fixture,false,CancellationToken.None).GetAwaiter().GetResult();
  Check(p.Choices().Length==0,"unconfirmed excluded");
  DiaryStore.ReviewSummary(DiaryStore.View(day),null);
  var original=DiaryStore.View(day);
  var indices=p.Choices();
  Check(indices.Length==2,"confirmed yesterday only");
  Blocked(()=>p.Preview(new int[0],false),"no selection");
  Blocked(()=>p.Preview(indices,true),"tone requires opt-in");
  Check(p.Preview(indices,false)=="回頭看看，昨天留下了 1 則手寫紀錄。","deduplicate and exclude raw text");
  mood.SetEnabled(true);
  Check(p.Preview(indices,true).Contains("中性 · 平穩"),"optional tone");
  mood.SetEnabled(false);
  Blocked(()=>p.Save(),"revoked tone");
  p.Preview(indices,false);
  now=now.AddDays(1);Blocked(()=>p.Save(),"midnight");now=now.AddDays(-1);
  p.Preview(indices,false);
  var api=new FakeDiscord();
  Func<TimeSpan> elapsed=()=>TimeSpan.Zero;
  using(var clock=new ProactiveClock(()=>now,elapsed))
  using(var gate=new SpeechGate(Guid.NewGuid(),()=>now,elapsed)){
   var remote=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",CancellationToken.None,()=>true,null,api);
   gate.AttachDiscord(clock,new FakeActivity(),()=>remote);
   clock.SetEnabled(true);gate.SetEnabled(true);
   Check(gate.SetDiscord(true),"fake Discord connected");
   using(ChannelScope.DirectMessage()){
    Blocked(()=>p.Get(day),"DM cannot read");
    Blocked(()=>p.Save(),"DM cannot write");
   }
   using(ChannelScope.PrivateQuestion())Blocked(()=>p.Get(day),"private question cannot read");
   int signals=0;
   Action<string> observe=name=>signals++;
   DiaryStore.ReferenceChanged+=observe;
   p.Save();
   var entry=p.Get(day);
   Check(entry.State=="Pending"&&fixture.Calls==1,"fixed draft without model");
   Blocked(()=>p.Save(),"no duplicate");
   p.Review(entry,null);
   Blocked(()=>p.Clear(entry),"stale deletion");
   p.Review(p.Get(day),marker);
   Check(p.Get(day).State=="Pending","edit requires confirmation");
   p.Review(p.Get(day),null);
   DiaryStore.ReferenceChanged-=observe;
   Check(signals==0&&api.Messages==0&&api.Lookups==0&&api.Channels==0,"no source signal or outbound traffic");
  }
  Check(p.Choices().Length==0,"manual draft protected");
  var path=Path.Combine(Storage.Root,"Diary","Private",day.ToString("yyyy-MM-dd")+".dpapi");
  Check(!File.ReadAllText(path).Contains(marker),"encrypted at rest");
  var chat=new Conversation();chat.Messages.Add(new Message{Role="user",Text="回顧"});
  Check(!MemoryStore.Context("回顧").Contains(marker)&&!Storage.Json().Serialize(ContextBuilder.Build(chat)).Contains(marker),"memory and chat prompt isolated");
  Check(DiaryStore.View(day).Revision==original.Revision&&DiaryStore.View(day).Digest==original.Digest&&
   !DiaryPrompt.Input(DiaryStore.On(day)).Contains(marker),"ordinary diary and summary unchanged");
  Panel();
  p.Close();
  using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
   Blocked(()=>p.Get(day),"closed does not open locked file");
  }
  p=new Session(null,()=>now);p.Open();
  Check(p.Get(day).Text==marker,"reopen confirmed");
  DiaryStore.ClearSummary(original);
  Check(!p.Get(day).Valid&&p.Get(day).Text==marker,"source removed, confirmed retained");
  Blocked(()=>p.Review(p.Get(day),null),"invalid cannot review");
  p.Clear(p.Get(day));p.Close();p.Open();
  Check(p.Get(day)==null&&DiaryStore.On(day).Count==1,"clear only private copy");
  DiaryStore.GenerateSummary(DiaryStore.View(day),new Fixture(),false,CancellationToken.None).GetAwaiter().GetResult();
  DiaryStore.ReviewSummary(DiaryStore.View(day),null);
  Check(p.Choices().Length==0&&p.Dates().Length==0,"tombstone blocks reconstruction and is hidden");
  now=now.AddDays(1);
  Check(p.Dates().Length==0&&!File.Exists(path),"expired marker removed on authorized refresh");
  now=now.AddDays(-1);
  File.WriteAllText(path,"invalid");
  try{p.Get(day);throw new Exception("corrupt file accepted");}
  catch(IOException){Check(File.ReadAllText(path)=="invalid","corruption preserved");}
  DiaryStore.SetEnabled(false);DiaryStore.SetEnabled(true);
  Blocked(()=>p.Dates(),"permission revision revoked");
 }
 [STAThread] public static int Main(){
  try{
   SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
   Environment.CurrentDirectory=SecureFiles.Home;
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   Run();Compose();Console.WriteLine(passed+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
