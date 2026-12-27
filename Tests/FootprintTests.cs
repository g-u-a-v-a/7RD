using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

class FootprintTests {
 static int passed;
 static void Check(bool ok,string name){
  if(!ok)throw new Exception("FAIL "+name);
  Console.WriteLine("PASS "+name);passed++;
 }
 static DateTimeOffset morning=new DateTimeOffset(2026,12,17,8,0,0,TimeSpan.FromHours(8));
 static void Rules(){
  var now=morning;
  int reads=0,draws=0;
  int[] sequence={10,9,0,119,179,70,0,0,0,99,99,99};
  var s=new FootprintSession(()=>{reads++;return now;},limit=>sequence[draws++]);
  Check(!s.Enabled&&s.Read(FootprintTrial.Low,true)==""&&reads==0&&draws==0,"off ignores all inputs");
  Check(!Directory.EnumerateFileSystemEntries(Storage.Root).Any(),"off zero writes");
  s.SetEnabled(true);
  string start=s.Read();
  Check(start.Contains("11:00")&&start.Contains("15:00")&&start.Contains("20:00")&&draws==0,"08 fixed windows");
  var day=s.Read(FootprintTrial.Low);
  Check(day.Contains("11:00  ·  未抽中")&&day.Contains("15:00  ·  留下足跡")&&day.Contains("20:00  ·  今日已有足跡"),"10 percent boundary and daily cap");
  Check(s.Read()==day&&s.Read(FootprintTrial.Low)==day&&draws==3,"no reroll");
  Check(s.Read(FootprintTrial.Hit).Contains("11:00  ·  留下足跡")&&s.Read(FootprintTrial.Low)==day,"forced hit does not replace draw");
  string random=s.Read(FootprintTrial.None,true);
  Check(random.Contains("11:59")&&random.Contains("16:59")&&random.Contains("20:10"),"random window limits");
  var busy=s.Read(FootprintTrial.Busy);
  Check(busy.Contains("20:25 仍忙，30 分鐘到期")&&busy.Contains("11:59  ·  忙線，時窗結束"),"GPU backoff bounded by window and expiry");
  Check(s.Read(FootprintTrial.Asleep).Contains("不補算")&&s.Read(FootprintTrial.Paused).Contains("已暫停"),"sleep and refusal examples");
  Check(s.Read(FootprintTrial.Low,false)==day&&s.Read(FootprintTrial.None,true)==random&&draws==6,"mode changes reuse samples");
  now=morning.AddHours(15);
  Check(s.Read(FootprintTrial.Hit).Contains("安靜")&&s.Quiet,"23 clears and blocks");
  now=morning.AddDays(1).AddMinutes(-1);
  Check(s.Read(FootprintTrial.Low).Contains("安靜")&&draws==6,"no overnight draws");
  now=now.AddMinutes(1);
  Check(s.Read().Contains("10:00  ·  尚未試算")&&draws==9,"new day no catch up");
  Check(!s.Read(FootprintTrial.Low).Contains("留下足跡")&&draws==12,"new day can stay empty");
  s.Reset();Check(s.Enabled&&s.Read()==start&&!s.Randomized,"reset clears without revocation");
  s.Read(FootprintTrial.Hit);s.SetEnabled(false);s.SetEnabled(true);
  Check(s.Read()==start,"disable clears");
  now=now.AddSeconds(-1);
  Check(s.Read().Contains("異常")&&!s.Enabled&&s.Read()=="","clock rollback revokes");
  s.SetEnabled(true);s.Read();now=now.ToOffset(TimeSpan.Zero);
  Check(s.Read().Contains("異常")&&!s.Enabled,"offset change revokes");
  var fault=new FootprintSession(()=>morning,n=>{throw new InvalidOperationException();});
  fault.SetEnabled(true);
  Check(fault.Read(FootprintTrial.Low).Contains("異常")&&!fault.Enabled,"draw failure revokes");
  Check(!new FootprintSession().Enabled,"restart off");
 }
 static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject {
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
   var child=VisualTreeHelper.GetChild(root,i);
   if(child is T)yield return (T)child;
   foreach(var item in Find<T>(child))yield return item;
  }
 }
 static void Toggle(CheckBox box,bool value){
  box.IsChecked=value;box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
 }
 static void Panel(){
  var now=morning;
  var session=new FootprintSession(()=>now,n=>0);
  var p=new FootprintPanel(session);
  var box=Find<CheckBox>(p).First();
  var detail=(StackPanel)Find<WrapPanel>(p).First().Parent;
  Func<string> text=()=>String.Join(" ",Find<TextBlock>(p).Select(b=>b.Text));
  Action<string> click=title=>Find<Button>(p).Single(b=>(string)b.Content==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(box.IsChecked==false&&detail.Visibility==Visibility.Collapsed&&!text().Contains("11:00"),"panel off collapsed");
  Toggle(box,true);click("模擬命中");
  Check(detail.Visibility==Visibility.Visible&&text().Contains("留下足跡"),"panel shows footprint");
  Toggle(Find<CheckBox>(p).Last(),true);click("低頻試算");
  Check(text().Contains("10:00  ·  留下足跡"),"random replay");
  click("重置");Check(!text().Contains("留下足跡")&&text().Contains("11:00"),"panel reset");
  click("模擬命中");now=now.AddHours(15);p.Refresh();
  Check(!Find<WrapPanel>(p).First().IsEnabled&&text().Contains("安靜")&&!text().Contains("留下足跡"),"quiet panel");
  now=morning.AddDays(1);p.Refresh();click("模擬命中");Toggle(box,false);
  Check(!session.Enabled&&detail.Visibility==Visibility.Collapsed&&!text().Contains("留下足跡"),"off clears panel");
 }
 // As in MoodTests, inspect the compiled callbacks as well as the session.
 static void Dependencies(){
  var codes=typeof(OpCodes).GetFields().Select(f=>(OpCode)f.GetValue(null)).ToDictionary(o=>o.Value);
  var flags=BindingFlags.DeclaredOnly|BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var allowed=new HashSet<Type>{typeof(object),typeof(string),typeof(Array),typeof(int),typeof(bool),typeof(DateTimeOffset),typeof(DateTime),
   typeof(Func<DateTimeOffset>),typeof(Func<int,int>),typeof(Action),typeof(Random),typeof(InvalidOperationException),
   typeof(DateTimeOffset?),typeof(TimeSpan),typeof(bool?),typeof(double?),typeof(CancellationToken),typeof(System.Globalization.CultureInfo),
   typeof(UIElement),typeof(Panel),typeof(StackPanel),typeof(WrapPanel),typeof(TextBlock),typeof(UIElementCollection),
   typeof(System.Windows.Controls.Primitives.ButtonBase),typeof(System.Windows.Controls.Primitives.ToggleButton),
   typeof(RoutedEventHandler),typeof(DependencyPropertyChangedEventHandler),typeof(ClockSignals),typeof(ClockSignals.Sample),
   typeof(DiaryActivity),typeof(DiaryResources),typeof(IdleState),typeof(IdleDecision)};
  var local=new[]{"NightPage.Label","JournalLayout.Card","JournalLayout.Command","InteractionPage.Option",
   "ProactiveClockPolicy..ctor","ProactiveClockPolicy.get_Quiet","IdlePolicy.Evaluate"};
  foreach(var type in typeof(FootprintSession).Assembly.GetTypes().Where(x=>x.FullName.StartsWith("WhaleDesk.Footprint"))){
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
       if(!allowed.Contains(owner)&&!owner.FullName.StartsWith("WhaleDesk.Footprint")&&
          !(owner.Namespace=="WhaleDesk"&&local.Contains(owner.Name+"."+member.Name)))
        throw new Exception("Unexpected dependency "+owner+"."+member.Name);
       i+=4;break;
      default:i+=4;break;
     }
    }
   }
  }
  Check(true,"compiled dependencies only UI, primitives, time and synthetic idle policy");
 }
 static void Desktop(){
  var api=new FakeDiscord();var probe=new FakeActivity();
  Func<TimeSpan> elapsed=()=>TimeSpan.Zero;
  using(var clock=new ProactiveClock(()=>morning,elapsed))
  using(var gate=new SpeechGate(Guid.NewGuid(),()=>morning,elapsed))
  using(var memory=new AutoMemoryService(new Settings(),null,false)){
   var remote=new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",CancellationToken.None,()=>true,null,api);
   gate.AttachDiscord(clock,probe,()=>remote);
   clock.SetEnabled(true);gate.SetEnabled(true);
   Check(gate.SetDiscord(true),"fake Discord attached");
   Func<FootprintPanel> page=()=>{
    var tabs=new MemoryPanel(null,memory).Children.OfType<TabControl>().Single();
    var tab=tabs.Items.Cast<TabItem>().Single(t=>(string)t.Header=="窗台足跡");
    return (FootprintPanel)((ScrollViewer)tab.Content).Content;
   };
   var panel=page();
   Check(!panel.Enabled,"desktop entry independent and off");
   Toggle(Find<CheckBox>(panel).First(),true);
   var reopened=page();
   Check(reopened.Enabled,"desktop session survives page rebuild");
   Toggle(Find<CheckBox>(reopened).First(),false);
   Check(!page().Enabled,"revocation survives page rebuild");
   var demo=new FootprintPanel(new FootprintSession(()=>morning,n=>0));
   Toggle(Find<CheckBox>(demo).First(),true);
   foreach(var button in Find<Button>(demo))button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Toggle(Find<CheckBox>(demo).First(),false);
   Check(clock.Last.Stage==ClockStage.Empty&&clock.Last.Attempts==0&&probe.Samples==0,"no candidate or live samples");
   Check(api.Messages==0&&api.Lookups==0&&api.Channels==0,"fake Discord zero calls");
  }
 }
 [STAThread] public static int Main(){
  try{
   var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"empty");
   Directory.CreateDirectory(root);Environment.CurrentDirectory=SecureFiles.Home=Storage.Root=root;
   Rules();Panel();Dependencies();
   Check(!Directory.EnumerateFileSystemEntries(root).Any(),"zero writes across standalone lifecycle");
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture");
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);
   Desktop();
   Console.WriteLine(passed+" passed");return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
