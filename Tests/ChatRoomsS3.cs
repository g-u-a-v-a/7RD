using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WhaleDesk;

class ChatRoomsS3 {
 static Window window;
 static int passed;
 static T Get<T>(string name) where T:FrameworkElement { return (T)window.FindName(name); }
 static TextBox Draft { get { return Get<TextBox>("Draft"); } }
 static Button ButtonOf(string name) { return Get<Button>(name); }
 static Button[] Group(string name) { return Get<StackPanel>(name).Children.Cast<Button>().ToArray(); }
 static void Pump() {
  window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate {}));
 }
 static void Click(Button b) {
  if(!b.IsEnabled || !b.IsVisible) throw new InvalidOperationException();
  b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Pump();
 }
 static void Click(string name) { Click(ButtonOf(name)); }
 static void Check(bool ok,string label) {
  if(!ok) throw new Exception("check");
  Console.WriteLine("PASS "+label);
  passed++;
 }
 static Guid Create(string name) {
  Click("Create");
  Get<TextBox>("RoomName").Text=name;
  Click("Save");
  return (Guid)Group("Active").Last().Tag;
 }
 static bool Range(int start,int count) {
  return Get<StackPanel>("Messages").Children.Cast<Border>().Select(b=>(long)b.Tag)
   .SequenceEqual(Enumerable.Range(start,count).Select(n=>(long)n));
 }
 static bool Error(string expected) {
  string text=Get<TextBlock>("Error").Text;
  return Get<DockPanel>("Warning").IsVisible && text.Contains(expected) && !text.Contains("SYNTH");
 }
 static void Test(ChatRoomStore store,string root,Guid sample) {
  window.WindowStartupLocation=WindowStartupLocation.Manual;
  window.Left=-20000;
  window.ShowActivated=false;
  window.ShowInTaskbar=false;
  window.Show();
  Pump();
  Check(Group("Main").Single().Tag.Equals(Guid.Empty) && Group("Active").Length==1,"main first");
  Check(!ButtonOf("Rename").IsVisible && !ButtonOf("Archive").IsVisible,"fixed main");
  int reads=store.SegmentReads;
  Click(Group("Active")[0]);
  Check(Range(66,32) && store.SegmentReads==reads+1,"recent tail only");
  var scroll=Get<ScrollViewer>("Scroll");
  Check(scroll.VerticalOffset>0,"start at latest");
  scroll.ScrollToTop();
  Pump();
  Check(Range(34,64) && scroll.VerticalOffset>0,"scroll anchor and cross segment");
  Click("Earlier");
  Check(Range(2,96),"no gap");
  Click("Earlier");
  Check(Range(1,97) && !ButtonOf("Earlier").IsVisible,"partial first page");
  Guid a=Create("同名");
  Draft.Text="SYNTH-A";
  Guid b=Create("同名");
  Check(Group("Active").Select(x=>(Guid)x.Tag).SequenceEqual(new[]{sample,a,b}),"creation order");
  Check(Draft.Text=="" && !Draft.CanUndo && Range(1,0),"new room isolated");
  Draft.Text="SYNTH-B";
  Click("Send");
  Check(Range(1,1) && Draft.Text=="" && store.Recent(b,1).Single().Source==RoomSource.DesktopUser,"desktop append");
  Click(Group("Active")[1]);
  Check(Draft.Text=="SYNTH-A" && Range(1,0) && store.Recent(a,1).Length==0,"draft restored only in A");
  Click("Send");
  Check(store.Recent(a,1).Single().Text=="SYNTH-A" && store.Recent(b,1).Single().Text=="SYNTH-B","independent texts");
  Draft.Text="SYNTH-draft";
  Click("Archive");
  Check(Group("Archived").Single().Tag.Equals(a) && Group("Active").Length==2,"archive section");
  Check(!Draft.IsEnabled && !ButtonOf("Send").IsEnabled && Range(1,1) && Get<TextBlock>("Hint").Text.Contains("封存"),"archived read only");
  Click("Rename");
  Get<TextBox>("RoomName").Text="改名測試";
  Click("Save");
  Check(store.ListRooms(true).Single().Name=="改名測試","rename archived");
  Click("Archive");
  Check(Draft.IsEnabled && Draft.Text=="SYNTH-draft" && Group("Active")[1].Tag.Equals(a),"restore");
  Draft.Text="SYNTH"+new string('x',32768);
  Click("Send");
  Check(Error("32,768") && Draft.Text.Length>32768 && Range(1,1),"length redacted");
  Draft.Text="SYNTH-lock";
  using(File.Open(Path.Combine(root,"store.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
   Click("Send");
   Check(Error("忙碌") && Draft.Text=="SYNTH-lock","busy redacted");
  }
  using(File.Open(Path.Combine(root,"store.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
   Click(Group("Active")[2]);
   Check(Error("忙碌") && Draft.Text=="" && !Draft.IsEnabled && Range(1,0),"locked switch clears previous room");
  }
  Click("Reload");
  Check(Range(1,1) && Draft.Text=="" && Draft.IsEnabled,"retry opens requested room");
  Click(Group("Active")[1]);
  Check(Draft.Text=="SYNTH-lock","draft survives failed switch");
  store.BeforePublish=delegate { throw new IOException("SYNTH"); };
  Click("Send");
  Check(Error("忙碌") && Range(1,1),"exception text suppressed");
  store.BeforePublish=null;
  File.WriteAllText(Path.Combine(root,sample.ToString("N")+".1.bin"),"SYNTH");
  Click(Group("Active")[0]);
  Click("Earlier");
  Check(Error("損壞") && Range(66,32),"bad history preserves page");
  File.WriteAllText(Path.Combine(root,b.ToString("N")+".tail.bin"),"SYNTH");
  Click(Group("Active")[2]);
  Check(Error("損壞") && Range(1,0) && !Draft.IsEnabled,"bad tail clears view");
  Click(Group("Active")[1]);
  Check(Draft.Text=="SYNTH-lock" && Range(1,1),"healthy room usable");
  Click("Send");
  Check(Range(1,2) && !Get<DockPanel>("Warning").IsVisible,"retry succeeds");
  window.Close();
  Console.WriteLine("S3 passed: "+passed);
 }
 [STAThread]
 static int Main(string[] args) {
  try {
   var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   var store=new ChatRoomStore(root);
   var sample=store.Create("跨段測試 · 97 則");
   for(int i=1;i<=97;i++) store.Append(sample,RoomSource.DesktopUser,"合成測試訊息 "+i,false);
   window=new ChatRoomsWindow(store).Window;
   if(args.Length==1 && args[0]=="preview") window.ShowDialog();
   else Test(store,root,sample);
   return 0;
  } catch(Exception e) {
   Console.Error.WriteLine("S3 stopped after "+passed+" checks: "+e.GetType().Name);
   return 1;
  }
 }
}
