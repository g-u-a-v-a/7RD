using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhaleDesk;

internal static class SpeechGatePreview {
 internal static ClockSignals Idle(){
  var a=new DiaryActivity{IdleMinutes=10,FullScreen=false};
  return new ClockSignals{Before=a,After=a,Resources=new DiaryResources{Cpu=20,AvailableGiB=6,AvailablePercent=50},Gpu=10};
 }
 internal static ProactiveClockPolicy Ready(DateTimeOffset t,int age=0){
  var s=new ProactiveClockPolicy(t).Switch(t,true);
  return s.Offer(t,Guid.NewGuid(),t.AddMinutes(-age)).Check(t,Idle());
 }
 internal static ProactiveClockPolicy Run(DateTimeOffset t,int age=0){
  var p=Ready(t,age);
  return p.Begin(t,p.Candidate,p.Permit,Idle());
 }
 internal static void Show(){
  var watch=Stopwatch.StartNew();
  var start=new DateTimeOffset(2026,12,17,12,0,0,TimeSpan.FromHours(8));
  TimeSpan offset=TimeSpan.Zero;
  Func<TimeSpan> elapsed=()=>watch.Elapsed+offset;
  Func<DateTimeOffset> now=()=>start+elapsed();
  var session=Guid.NewGuid();
  using(var gate=new SpeechGate(session,now,elapsed)){
   var root=new StackPanel{Margin=new Thickness(28)};
   root.Children.Add(SpeechReviewPanel.Line("發言審核   /   隔離預覽",25));
   root.Children.Add(SpeechReviewPanel.Line("僅合成資料與模擬計次。沒有連接模型、聊天、Discord 或真實傳送端。",14,"#95E5D5"));
   var panel=new SpeechReviewPanel(gate,session);
   root.Children.Add(panel);
   root.Children.Add(new Separator{Margin=new Thickness(0,18,0,14)});
   root.Children.Add(SpeechReviewPanel.Line("測試控制",17));
   var controls=new WrapPanel();
   int sequence=0;
   var submit=SpeechReviewPanel.ButtonFor("加入合成草稿",()=>{
    var run=Run(now());
    gate.Submit(run,run.Candidate,session,"第 "+(++sequence)+" 則練習稿。這週的閱讀清單已整理好，想看下一本的簡介嗎？","測試書單（無日記或聊天）",48);
    panel.Render();
   },true);
   controls.Children.Add(submit);
   controls.Children.Add(SpeechReviewPanel.ButtonFor("前進 15 分鐘",()=>{offset+=TimeSpan.FromMinutes(15);gate.Recheck();}));
   controls.Children.Add(SpeechReviewPanel.ButtonFor("緊急停止",()=>{SafetyPolicy.StopAll();gate.Recheck();}));
   controls.Children.Add(SpeechReviewPanel.ButtonFor("解除停止",()=>{SafetyPolicy.Resume();gate.Recheck();}));
   Action refresh=()=>submit.IsEnabled=gate.Enabled&&gate.Pending==null;
   gate.Changed+=()=>root.Dispatcher.BeginInvoke(refresh);refresh();
   root.Children.Add(controls);
   root.Children.Add(SpeechReviewPanel.Line("每次加入都提供一個獨立的模擬時機。時間從中午開始，只調整預覽時鐘。緊急停止只作用於本測試程序。",13,"#B3C5DA"));
   var win=new Window{Title="Sunday  ·  3A 桌面審核測試",Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
    Width=720,Height=610,MinWidth=510,MinHeight=450,Background=new SolidColorBrush(Color.FromRgb(16,28,44)),WindowStartupLocation=WindowStartupLocation.CenterScreen};
   win.ShowDialog();
  }
 }
}
