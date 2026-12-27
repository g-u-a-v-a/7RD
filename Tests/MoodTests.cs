using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

class MoodTests {
 static int passed;
 static void Check(bool ok,string name){
  if(!ok)throw new Exception("FAIL "+name);
  Console.WriteLine("PASS "+name);passed++;
 }
 static bool Near(double x,double y){return Math.Abs(x-y)<1e-9;}
 static bool Baseline(MoodView s){
  return s!=null&&s.V==0&&s.A==.3&&!s.Recent&&Near(s.Score,.15)&&s.Last=="無";
 }
 static void Rules(){
  int reads=0,h=8;
  double t=0;
  var m=new MoodSession(()=>{reads++;return t;},()=>{reads++;return h;});
  Check(!m.Enabled&&m.Read()==null&&m.Complete("T1")==null&&m.Simulate(MoodChange.Softer)==null&&reads==0,"off no reads");
  m.SetEnabled(true);
  Check(Baseline(m.Read())&&m.Read().Label=="中性 · 平穩","baseline");
  var s=m.Complete("T1");
  Check(Near(s.V,.3)&&Near(s.A,.6)&&s.Label=="輕快 · 活躍"&&s.Last=="桌面任務完成","task at 08");
  Check(s.Recent&&Near(s.Score,.76),"score 0.76");
  t=599.99;Check(m.Read().Recent,"E before expiry");
  t=600;s=m.Read();
  Check(!s.Recent&&Near(s.Score,.5*s.A+.2*s.V),"E expires at 600s");
  t=7200;s=m.Read();
  Check(Near(s.A,.45)&&Near(s.V,.15),"two hour recovery across reads");
  Check(Near(m.Complete("T1").A,.45),"same key after cooldown");
  s=m.Complete("T2");
  Check(Near(s.A,.75)&&Near(s.V,.45),"new task after recovery");
  t+=1799;Check(m.Complete("T3").Throttled,"task throttle before 30m");
  t++;Check(!m.Complete("T4").Throttled,"task at 30m");
  t+=1800;Check(!m.Complete("T3").Recent,"throttled key cannot replay");
  m.Reset();Check(Baseline(m.Read())&&m.Enabled,"reset stays enabled");
  s=m.Simulate(MoodChange.Softer);
  Check(Near(s.V,-.4)&&!s.Recent&&Near(s.Score,.15),"softer negative V excluded");
  Check(Near(m.Simulate(MoodChange.Softer).V,-.4),"adjustment throttle");
  Check(Near(m.Simulate(MoodChange.Brighter).V,0),"brighter independent");
  s=m.Simulate(MoodChange.Slower);
  Check(s.A==0&&s.Label=="中性 · 緩慢"&&!s.Recent,"slower no E");
  t+=1800;s=m.Simulate(MoodChange.Slower);
  Check(s.A==0,"lower A clamp");
  for(int i=0;i<4;i++){t+=1800;s=m.Simulate(MoodChange.Softer);}
  Check(s.V==-1&&s.Label.StartsWith("柔和"),"lower V clamp");
  m.Reset();
  for(int i=0;i<5;i++){t+=1800;m.Simulate(MoodChange.Brighter);s=m.Simulate(MoodChange.Task);}
  Check(s.V==1&&s.A==1&&s.Score==1,"upper clamps");
  Check(m.Complete("T5").Throttled,"synthetic and desktop share task limit");
  h=23;t+=7200;s=m.Complete("T6");
  Check(s.Quiet&&Near(s.A,.65)&&Near(s.V,.5)&&!s.Recent,"23 only decay before event");
  h=7;Check(Near(m.Simulate(MoodChange.Slower).A,.65),"07 adjustment ignored");
  h=8;Check(!m.Read().Recent,"no catch-up");
  m.SetEnabled(false);int count=reads;
  Check(m.Read()==null&&m.Complete("T6")==null&&reads==count,"disabled again");
  m.SetEnabled(true);Check(Baseline(m.Read())&&m.Complete("T1").Recent,"off cleared state");
  var fresh=new MoodSession(()=>t,()=>8);
  Check(!fresh.Enabled,"restart off");fresh.SetEnabled(true);Check(Baseline(fresh.Read()),"restart baseline");
  t--;Check(m.Read()==null,"clock backwards unavailable");
  t=Double.NaN;m.Reset();Check(m.Read()==null,"invalid time unavailable");
  t=0;m.Reset();Check(Baseline(m.Read()),"reset after fault");
 }
 static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject {
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
   var child=VisualTreeHelper.GetChild(root,i);
   if(child is T)yield return (T)child;
   foreach(var item in Children<T>(child))yield return item;
  }
 }
 static void Click(MoodPanel p,string title){
  Children<Button>(p).Single(b=>(string)b.Content==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 static void Panel(){
  bool fault=false;
  var m=new MoodSession(()=>{if(fault)throw new Exception();return 0;},()=>12);
  var p=new MoodPanel(m);
  var box=Children<CheckBox>(p).Single();
  Func<string> text=()=>String.Join(" ",Children<TextBlock>(p).Select(b=>b.Text));
  var detail=Children<WrapPanel>(p).Single().Parent as StackPanel;
  Check(box.IsChecked==false&&detail.Visibility==Visibility.Collapsed&&!text().Contains("0.15"),"panel starts collapsed");
  box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  Click(p,"模擬任務完成");
  Check(detail.Visibility==Visibility.Visible&&text().Contains("只看不發")&&text().Contains("0.76"),"display only");
  Click(p,"柔和些");Click(p,"放慢");Click(p,"輕快些");
  Check(text().Contains("最近變化 · 輕快些")&&Near(m.Read().A,.3),"panel adjustments");
  Click(p,"重置");Check(Baseline(m.Read()),"panel reset");
  fault=true;Click(p,"放慢");Check(text().Contains("無法試算")&&!text().Contains("0.15"),"no stale values on failure");
  box.IsChecked=false;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
  Check(detail.Visibility==Visibility.Collapsed&&!text().Contains("無法試算")&&!m.Enabled,"panel clears on off");
 }

 // Inspect direct compiled references, including constructors and compiler-generated callbacks.
 static void Dependencies(){
  var codes=typeof(OpCodes).GetFields().Select(f=>(OpCode)f.GetValue(null)).ToDictionary(o=>o.Value);
  var flags=BindingFlags.DeclaredOnly|BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var allowed=new HashSet<Type>{typeof(object),typeof(string),typeof(double),typeof(Math),typeof(DateTime),
   typeof(StringComparer),typeof(Func<int>),typeof(Func<double>),typeof(Action),typeof(MoodChange?),
   typeof(HashSet<string>),typeof(Dictionary<MoodChange,double>),typeof(System.Globalization.CultureInfo),
   typeof(System.Diagnostics.Stopwatch),typeof(UIElement),typeof(Panel),typeof(StackPanel),typeof(WrapPanel),
   typeof(TextBlock),typeof(UIElementCollection),typeof(System.Windows.Controls.Primitives.ButtonBase),
   typeof(System.Windows.Controls.Primitives.ToggleButton),typeof(bool?),typeof(RoutedEventHandler),
   typeof(DependencyPropertyChangedEventHandler)};
  var local=new[]{"NightPage.Label","JournalLayout.Card","JournalLayout.Command","InteractionPage.Option"};
  foreach(var type in typeof(MoodSession).Assembly.GetTypes().Where(x=>x.FullName.StartsWith("WhaleDesk.Mood"))){
   foreach(var method in type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags))){
    var il=method.GetMethodBody().GetILAsByteArray();
    for(int i=0;i<il.Length;){
     short code=il[i++];
     if(code==0xfe)code=unchecked((short)(0xfe00|il[i++]));
     switch(codes[code].OperandType){
      case OperandType.InlineNone:break;
      case OperandType.ShortInlineBrTarget:case OperandType.ShortInlineI:case OperandType.ShortInlineVar:i++;break;
      case OperandType.InlineVar:i+=2;break;
      case OperandType.InlineI8:case OperandType.InlineR:i+=8;break;
      case OperandType.InlineSwitch:i+=4*(1+BitConverter.ToInt32(il,i));break;
      case OperandType.InlineMethod:case OperandType.InlineField:case OperandType.InlineTok:case OperandType.InlineType:
       var member=method.Module.ResolveMember(BitConverter.ToInt32(il,i));
       var owner=member as Type??member.DeclaringType;
       if(!allowed.Contains(owner)&&!owner.FullName.StartsWith("WhaleDesk.Mood")&&
          !(owner.Namespace=="WhaleDesk"&&local.Contains(owner.Name+"."+member.Name)))
        throw new Exception("Unexpected dependency "+owner+"."+member.Name);
       i+=4;break;
      default:i+=4;break;
     }
    }
   }
  }
  Check(true,"compiled mood dependencies restricted to framework primitives, clock and UI helpers");
 }
 static void Route(bool remote,bool enabled,bool fault){
  SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
  Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);
  Func<DateTimeOffset> now=()=>new DateTimeOffset(2026,12,17,12,0,0,TimeSpan.FromHours(8));
  Func<TimeSpan> elapsed=()=>TimeSpan.Zero;
  var probe=new FakeActivity();var api=new FakeDiscord();
  int calls=0,notices=0,reads=0;
  using(var clock=new ProactiveClock(now,elapsed))
  using(var gate=new SpeechGate(Guid.NewGuid(),now,elapsed))
  using(var service=new DesktopConversation(clock,probe,(input,start,ct,usage)=>{calls++;throw new Exception();},()=>true,now,elapsed)){
   var session=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",CancellationToken.None,()=>true,null,api);
   gate.AttachDiscord(clock,probe,()=>session);
   service.ConnectRemote(gate);
   clock.SetEnabled(true);service.Gate.SetEnabled(true);
   if(remote){gate.SetEnabled(true);Check(gate.SetDiscord(true),"fake remote authorized");}
   service.Configure(true,true,false,true,remote);
   service.Reminder=service.DiscordReminder=()=>notices++;
   double seconds=0;
   var m=service.Mood=new MoodSession(()=>{reads++;if(fault)throw new Exception();return seconds;},()=>12);
   m.SetEnabled(enabled);
   Check(!service.SourceCompleted("bound",true)&&!service.SourceCompleted("unknown",null)&&reads==0,"bound and unknown excluded");
   Check(service.SourceCompleted("fixture",false)&&clock.Last.Stage==ClockStage.Waiting,"original single candidate accepted");
   Check(reads==(remote||!enabled?0:1),"observe only authorized desktop");
   if(fault)Check(m.Read()==null,"observer fault isolated");
   else if(enabled&&!remote){
    Check(Near(m.Read().Score,.76)&&m.Read().Last=="桌面任務完成","accepted desktop key");
    Check(!service.SourceCompleted("occupied",false)&&reads==3,"rejected source ignored");
    seconds=1800;
    Check(!m.Complete("Tfixture").Recent,"original T + task id deduplicated after 30m");
    var id=clock.Last.Candidate;
    m.Reset();m.Simulate(MoodChange.Task);m.SetEnabled(false);
    Check(clock.Last.Candidate==id&&clock.Last.Stage==ClockStage.Waiting,"no replacement or cancellation");
   }
   Check(calls==0&&notices==0&&api.Messages==0&&api.Lookups==0&&api.Channels==0,"no outbound calls");
  }
 }
 [STAThread] public static int Main(){
  try{
   var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"empty");
   Directory.CreateDirectory(root);Environment.CurrentDirectory=SecureFiles.Home=Storage.Root=root;
   Rules();Panel();Dependencies();
   Check(!Directory.EnumerateFileSystemEntries(root).Any(),"empty synthetic home after mood lifecycle");
   Console.WriteLine("Mood only "+passed);
   Route(false,false,false);Route(false,true,false);Route(true,true,false);Route(false,true,true);
   Console.WriteLine(passed+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
