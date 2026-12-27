using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using WhaleDesk;

class LivelyOverviewTests {
 static int passed;
 static void Check(bool ok,string name){
  if(!ok)throw new Exception("FAIL "+name);
  Console.WriteLine("PASS "+name);passed++;
 }
 static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject {
  foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){
   if(child is T)yield return (T)child;
   foreach(var item in Find<T>(child))yield return item;
  }
 }
 static string Text(DependencyObject page){
  return String.Join(" ",Find<TextBlock>(page).Select(b=>b.Text));
 }
 static bool States(LivelyOverview page,params string[] expected){
  return Find<TextBlock>(page).Select(b=>b.Text).Where(t=>t.StartsWith("預設關閉"))
   .SequenceEqual(expected.Select(s=>"預設關閉 · 本次工作階段"+s));
 }
 const string Off="未授權",On="已授權";
 static void Standalone(){
  int reads=0;
  var mood=new MoodSession(()=>{reads++;return 0;},()=>12);
  var diary=new DiaryStore.PrivateDiary(mood,()=>{reads++;return DateTimeOffset.Now;});
  var footprint=new FootprintSession(()=>{reads++;return DateTimeOffset.Now;},n=>{reads++;return 0;});
  var page=new LivelyOverview(()=>mood.Enabled,()=>diary.Active,()=>footprint.Enabled);
  Check(States(page,Off,Off,Off),"all default off");
  Check(!Find<Control>(page).Any(),"no interactive controls");
  string text=Text(page);
  Check(new[]{"記憶 → 模擬語氣","記憶 → 私人日記","記憶 → 窗台足跡","不進聊天上下文","不送 Discord"}.All(text.Contains),"entry locations and isolation");
  var cards=Find<Border>(page).Select(Text).ToArray();
  Check(cards.Length==3&&cards[0].Contains("記憶體")&&cards[0].Contains("標籤")&&cards[1].Contains("DPAPI")&&
   cards[1].Contains("原稿保留")&&cards[2].Contains("記憶體"),"storage and optional tone copy");
  footprint.SetEnabled(true);page.Refresh();
  Check(States(page,Off,Off,On),"footprint only");
  mood.SetEnabled(true);page.Refresh();page.Refresh();
  Check(States(page,On,Off,On)&&mood.Enabled&&!diary.Active&&footprint.Enabled,"refresh preserves grants");
  footprint.SetEnabled(false);page.Refresh();
  Check(States(page,On,Off,Off)&&reads==0,"revocation reflected without sampling");
  Check(!Directory.EnumerateFileSystemEntries(Storage.Root).Any(),"empty home remains empty");
 }
 static string[] Files(){
  return Directory.GetFileSystemEntries(SecureFiles.Home,"*",SearchOption.AllDirectories)
   .OrderBy(p=>p).Select(p=>p+" "+File.GetLastWriteTimeUtc(p).Ticks).ToArray();
 }
 static void Enable(DependencyObject panel){
  var box=Find<CheckBox>(panel).First();
  box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 static void Desktop(){
  DiaryStore.SetEnabled(true);
  var api=new FakeDiscord();var probe=new FakeActivity();
  Func<DateTimeOffset> now=()=>new DateTimeOffset(2026,12,17,12,0,0,TimeSpan.FromHours(8));
  Func<TimeSpan> elapsed=()=>TimeSpan.Zero;
  int calls=0,notices=0;
  using(var clock=new ProactiveClock(now,elapsed))
  using(var gate=new SpeechGate(Guid.NewGuid(),now,elapsed))
  using(var schedule=new DiarySchedule(probe,null,now))
  using(var memory=new AutoMemoryService(new Settings(),null,false)){
   var remote=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",CancellationToken.None,()=>true,null,api);
   gate.AttachDiscord(clock,probe,()=>remote);
   var service=schedule.Conversation=new DesktopConversation(clock,probe,(input,start,ct,usage)=>{calls++;throw new Exception();},()=>true,now,elapsed);
   service.ConnectRemote(gate);
   clock.SetEnabled(true);service.Gate.SetEnabled(true);gate.SetEnabled(true);
   Check(gate.SetDiscord(true),"fake Discord attached");
   service.Configure(true,true,false,true,true);
   service.Reminder=service.DiscordReminder=()=>notices++;
   service.Mood=new MoodSession(()=>0,()=>12);
   var panel=new MemoryPanel(null,memory,new Settings(),schedule);
   var tabs=panel.Children.OfType<TabControl>().Single();
   Func<string,TabItem> tab=name=>tabs.Items.Cast<TabItem>().Single(t=>(string)t.Header==name);
   Func<string,DependencyObject> content=name=>(DependencyObject)((ScrollViewer)tab(name).Content).Content;
   var page=(LivelyOverview)content("授權總覽");
   var diary=(PrivateDiaryPanel)content("私人日記");
   var footprint=(FootprintPanel)content("窗台足跡");
   Check(!tab("授權總覽").IsSelected&&States(page,Off,Off,Off),"entry leaves original default tab");
   Enable(diary);Enable(content("模擬語氣"));
   var before=Files();
   tabs.SelectedItem=tab("授權總覽");
   Check(States(page,On,On,Off)&&diary.Active&&service.Mood.Enabled&&!footprint.Enabled,"selection reads existing desktop grants");
   tabs.SelectedItem=tab("窗台足跡");
   diary.Close();Enable(footprint);
   tabs.SelectedItem=tab("授權總覽");
   Check(States(page,On,Off,On)&&!diary.Active&&service.Mood.Enabled&&footprint.Enabled,"reselection reflects diary close and footprint grant");
   Check(Files().SequenceEqual(before),"no filesystem changes");
   Check(clock.Last.Stage==ClockStage.Empty&&clock.Last.Attempts==0&&probe.Samples==0&&calls==0&&notices==0,"no offer, sampling, model or reminders");
   Check(api.Messages==0&&api.Lookups==0&&api.Channels==0,"fake Discord zero calls");
   var minimal=new MemoryPanel(null,memory);
   var entries=minimal.Children.OfType<TabControl>().Single().Items.Cast<TabItem>();
   var fallback=(LivelyOverview)((ScrollViewer)entries.Single(t=>(string)t.Header=="授權總覽").Content).Content;
   Check(States(fallback,"無法使用",Off,On)&&!Text(fallback).Contains("記憶 → 模擬語氣"),"unavailable mood has no misleading route");
  }
 }
 [STAThread] public static int Main(){
  try{
   var root=AppDomain.CurrentDomain.BaseDirectory;
   Environment.CurrentDirectory=SecureFiles.Home=Storage.Root=Directory.CreateDirectory(Path.Combine(root,"empty")).FullName;
   Standalone();
   SecureFiles.Home=Path.Combine(root,"fixture");
   Storage.Root=Directory.CreateDirectory(Path.Combine(SecureFiles.Home,"Data")).FullName;
   Desktop();
   Console.WriteLine(passed+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
