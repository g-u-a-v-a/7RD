using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using WhaleDesk;

internal static class DiscordSpeechPreview {
 internal static void Show(bool live,bool conversation=false){
  var timer=Stopwatch.StartNew();
  var start=new DateTimeOffset(2026,12,17,10,0,0,TimeSpan.FromHours(8));
  TimeSpan offset=TimeSpan.Zero;
  Func<TimeSpan> ticks=()=>timer.Elapsed+offset;
  Func<DateTimeOffset> now=()=>live?DateTimeOffset.Now:start+ticks();
  var session=new CancellationTokenSource();
  var http=new FakeDiscord();
  DiscordSpeechSession bot=null;
  Guid issued=Guid.Empty;

  using(var clock=new ProactiveClock(now,ticks))
  using(var gate=new SpeechGate(Guid.NewGuid(),now,ticks,t=>!conversation&&live&&t!=SpeechFixture.Text&&t!=SpeechFixture.Context)){
   Func<bool> used=()=>issued!=Guid.Empty&&issued!=gate.RefundedDraft;
   Func<DiscordSpeechSession> fake=()=>new DiscordSpeechSession(FakeDiscord.Bot,FakeDiscord.Owner,"fixture-only",session.Token,()=>true,null,http);
   if(!live)bot=fake();
   gate.AttachDiscord(clock,live?(IDiaryProbe)new DiaryIdleProbe(()=>new DiaryActivity()):new FakeActivity(),()=>bot);
   var root=new StackPanel{Margin=new Thickness(24)};
   var window=new Window{Title=live?"Sunday 3B  ·  真實私訊驗收":"Sunday 3B  ·  離線模擬",
    Background=new SolidColorBrush(Color.FromRgb(16,28,44)),Width=760,Height=800,MinWidth=520,MinHeight=540,
    WindowStartupLocation=WindowStartupLocation.CenterScreen,
    Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
   root.Children.Add(SpeechReviewPanel.Line(live?"真實 Discord 私訊  /  最多一則":"Discord 私訊  /  離線模擬",24,live?"#FFCA8A":"#91E8D9"));
   root.Children.Add(SpeechReviewPanel.Line(live?
    "先唯讀預檢 Bot，通過才建立草稿。只有按下「批准並送出 Discord 私訊」才會嘗試送出。請先核對 Bot 與收件者。批准後請暫停輸入，等待核對完成。只讀取選定安裝位置的已儲存 Bot 設定。":
    "使用合成帳號與本機假傳送端，按批准也不會連到 Discord。每次測試後可前進 60 分鐘，模擬下一個機會。",14));
   var account=SpeechReviewPanel.Line(live?"尚未選取已儲存的指定帳號":"假 Bot 與假收件者已就緒",14);
   if(live){
    root.Children.Add(SpeechReviewPanel.ButtonFor("選擇已設定 Discord 的 WhaleDesk.exe（不啟動）",()=>{
     if(used()||gate.Sending||gate.Checking)return;
     var open=new OpenFileDialog{Filter="Sunday|WhaleDesk.exe",CheckFileExists=true,Title="選擇已有指定私訊帳號的 Sunday 安裝檔"};
     if(open.ShowDialog(window)!=true)return;
     gate.SetDiscord(false);session.Cancel();session.Dispose();session=new CancellationTokenSource();bot=null;
     try{
      var saved=DiscordStore.ForInstall(Path.GetDirectoryName(open.FileName));
      var p=saved.BindingProfile();
      if(p==null)throw new IOException();
      bot=new DiscordSpeechSession(p.Bot,p.Owner,p.Token,session.Token,()=>true,saved);
      account.Text="本次獨立 REST 工作階段  ·  Bot "+p.Bot+"  →  指定帳號 "+p.Owner;
     }catch{account.Text="沒有可驗證的已儲存帳號，已阻擋。請確認安裝位置及 Windows 帳戶。";}
    }));
   }
   root.Children.Add(account);
   if(conversation){
    window.Title="Sunday 4B · "+(live?"本人批准後傳送真實私訊":"離線假 Discord")+" / 本機 Qwen";
    root.Children.Clear();
    root.Children.Add(SpeechReviewPanel.Line(window.Title,22));
    root.Children.Add(SpeechReviewPanel.Line("合成任務及空閒訊號。開啟生物鐘、主動搭話、任務完成、改用 Discord，再啟用下方發言審核與 Discord 權限。",14));
    if(live){
     root.Children.Add(SpeechReviewPanel.ButtonFor("選擇已設定 Discord 的 WhaleDesk.exe（不啟動）",()=>{
      if(gate.Sending||gate.Pending!=null||clock.Last.Stage!=ClockStage.Empty)return;
      var picker=new OpenFileDialog{Filter="Sunday|WhaleDesk.exe",CheckFileExists=true};
      if(picker.ShowDialog(window)!=true)return;
      gate.SetDiscord(false);bot=null;session.Cancel();session.Dispose();session=new CancellationTokenSource();
      try{
       var store=DiscordStore.ForInstall(Path.GetDirectoryName(picker.FileName));var p=store.BindingProfile();
       bot=new DiscordSpeechSession(p.Bot,p.Owner,p.Token,session.Token,()=>true,store);
       account.Text="Bot "+p.Bot+" → "+p.Owner;
      }catch{account.Text="設定無效";}
     }));
    }
    root.Children.Add(account);
    var sensor=new FakeActivity();sensor.Signal.IdleMinutes=10;
    var config=new Settings{Endpoint="http://127.0.0.1:1234",Model="qwen3.5-9b-q4"};
    using(var service=new DesktopConversation(clock,sensor,DesktopConversation.Local(config),()=>false,now,ticks)){
     service.ConnectRemote(gate);
     root.Children.Add(new ConversationPanel(service));
     root.Children.Add(SpeechReviewPanel.Line("Discord 發言審核",18));
     root.Children.Add(new SpeechReviewPanel(gate,gate.Desktop,live));
     var result=SpeechReviewPanel.Line("",14);
     root.Children.Add(SpeechReviewPanel.ButtonFor("合成任務完成 · 唯讀預檢後生成",()=>{
      if(!service.DiscordTasks||gate.Sending||!gate.DiscordEnabled||live&&clock.Last.DiscordClaims>0){result.Text="請核對權限或實測名額";return;}
      bool added=service.TaskCompleted(Guid.NewGuid().ToString("N"));
      result.Text=added?"已加入":"未加入，請核對時段、名額及冷卻";
      if(added){clock.Poll(new RoundProbe(sensor),CancellationToken.None);service.Tick();}
     }));
     if(!live){
      var tray=new System.Windows.Forms.NotifyIcon{Icon=System.Drawing.SystemIcons.Information,Text="Sunday 4B 離線預覽",Visible=true};
      window.Closed+=(s,e)=>tray.Dispose();
      gate.AuthorizationLost+=()=>window.Dispatcher.BeginInvoke(new Action(()=>{if(window.IsVisible)Host.NotifySpeechLoss(tray);}));
      root.Children.Add(SpeechReviewPanel.ButtonFor("排入合成任務（不生成）",()=>{
       result.Text=service.DiscordTasks&&service.TaskCompleted(Guid.NewGuid().ToString("N"))?"已加入，等待判定":"未加入 · "+ProactiveDiagnostics.Label(clock.LastRejection);
      }));
      root.Children.Add(SpeechReviewPanel.ButtonFor("模擬重新連線",()=>{
       session.Cancel();session.Dispose();session=new CancellationTokenSource();bot=fake();gate.Recheck();service.Tick();
       result.Text=clock.Last.Reason;
      }));
      root.Children.Add(new ProactiveClockPanel(clock));
      root.Children.Add(SpeechReviewPanel.ButtonFor("前進三小時",()=>{if(clock.Last.Stage==ClockStage.Empty){offset+=TimeSpan.FromHours(3);service.Tick();}}));
      root.Children.Add(SpeechReviewPanel.ButtonFor("模擬身分失效",()=>{http.IdentityCode=401;result.Text="假端點將回應 401";}));
     }
     root.Children.Add(result);
     SessionSwitchEventHandler revoke=(s,e)=>gate.Revoke();
     PowerModeChangedEventHandler suspend=(s,e)=>{if(e.Mode==PowerModes.Suspend)gate.Revoke();};
     EventHandler change=(s,e)=>gate.Revoke();
     SystemEvents.SessionSwitch+=revoke;SystemEvents.PowerModeChanged+=suspend;SystemEvents.TimeChanged+=change;
     try{window.ShowDialog();}
     finally{SystemEvents.SessionSwitch-=revoke;SystemEvents.PowerModeChanged-=suspend;SystemEvents.TimeChanged-=change;}
    }
    session.Cancel();session.Dispose();http.Dispose();return;
   }
   var enable=new CheckBox{Content="啟用隔離生物鐘",Foreground=Brushes.White,FontSize=16,IsChecked=clock.Last.Enabled};
   enable.Click+=(s,e)=>{clock.SetEnabled(enable.IsChecked==true);if(!clock.Last.Enabled)gate.Revoke();};
   root.Children.Add(enable);
   var panel=new SpeechReviewPanel(gate,gate.Desktop,live);
   root.Children.Add(panel);
   var note=SpeechReviewPanel.Line("",14);
   var controls=new WrapPanel();
   var add=SpeechReviewPanel.ButtonFor(live?"唯讀預檢 Bot 並加入合成草稿":"加入合成草稿",async ()=>{
    if(used()||bot==null||!gate.DiscordEnabled||gate.Sending||gate.Checking||gate.Pending!=null||!clock.Last.Enabled)return;
    bool ok=await gate.PrepareDiscordAsync(bot.Address,()=>SpeechFixture.Prepare(clock),SpeechFixture.Text,SpeechFixture.Context,44);
    var draft=gate.Pending;
    if(ok&&live&&draft!=null)issued=draft.Id;
    panel.Render();
   });
   controls.Children.Add(add);
   if(!live){
    foreach(int delta in new[]{15,60}){
     int step=delta;
     controls.Children.Add(SpeechReviewPanel.ButtonFor("前進 "+step+" 分鐘",()=>{
      offset+=TimeSpan.FromMinutes(step);gate.Recheck();clock.Recover(false);
     }));
    }
    controls.Children.Add(SpeechReviewPanel.ButtonFor("模擬重新連線",()=>{
     session.Cancel();session.Dispose();session=new CancellationTokenSource();bot=fake();gate.Recheck();
    }));
    controls.Children.Add(SpeechReviewPanel.ButtonFor("模擬遺失回執",()=>{http.Lost=true;account.Text="假傳送端將遺失回執，不會重試";}));
   }
   controls.Children.Add(SpeechReviewPanel.ButtonFor("緊急停止",()=>{SafetyPolicy.StopAll();gate.Recheck();}));
   controls.Children.Add(SpeechReviewPanel.ButtonFor("解除停止",()=>{SafetyPolicy.Resume();gate.Recheck();}));
   root.Children.Add(controls);root.Children.Add(note);
   Action refresh=()=>{
    enable.IsChecked=clock.Last.Enabled;
    add.IsEnabled=!used()&&!gate.Checking&&bot!=null&&gate.DiscordEnabled&&gate.Pending==null&&!gate.Sending&&clock.Last.Enabled;
    note.Text="隔離額度  ·  嘗試 "+clock.Last.Attempts+"/8    呈交 "+clock.Last.Reviews+"    送出核銷 "+clock.Last.Actions+
     (live?(used()?"    本次名額已占用":"    尚可預檢"):"    假傳送端收到 "+http.Messages+" 次")+"\n"+
     (clock.Last.Earliest>now()?"下次可用時間 "+clock.Last.Earliest.Value.ToString("MM/dd HH:mm:ss"):clock.Last.Reason);
   };
   Action update=()=>root.Dispatcher.BeginInvoke(refresh);
   clock.Changed+=update;gate.Changed+=update;refresh();
   SessionSwitchEventHandler locked=(s,e)=>gate.Revoke();
   PowerModeChangedEventHandler power=(s,e)=>{if(e.Mode==PowerModes.Suspend)gate.Revoke();};
   EventHandler changed=(s,e)=>gate.Revoke();
   SystemEvents.SessionSwitch+=locked;SystemEvents.PowerModeChanged+=power;SystemEvents.TimeChanged+=changed;
   try{window.ShowDialog();}
   finally{
    SystemEvents.SessionSwitch-=locked;SystemEvents.PowerModeChanged-=power;SystemEvents.TimeChanged-=changed;
    clock.Changed-=update;gate.Changed-=update;session.Cancel();session.Dispose();
   }
  }
 }
}
