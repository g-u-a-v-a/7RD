#define TRACE
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

[assembly:System.Reflection.AssemblyVersion("0.7.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("0.7.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("v0.7.0-beta")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace WhaleDesk {
 internal sealed class ConnectionDiagnostics {
  string last="尚未檢查";
  volatile bool appsFailed,startupFailed,logFailed;
  internal async Task RefreshApps(Func<Task> refresh){
   try{await refresh();appsFailed=false;}
   catch(Exception){appsFailed=true;}
  }
  internal bool ReadStartup(Func<bool> read){
   try{bool enabled=read();startupFailed=false;return enabled;}
   catch(Exception){startupFailed=true;return false;}
  }
  internal void WriteLog(string root,string message){
   lock(SecureFiles.Gate){
    try{
     Directory.CreateDirectory(root);
     File.AppendAllText(Path.Combine(root,"startup.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine,Encoding.UTF8);
     logFailed=false;
    }catch(Exception){logFailed=true;}
   }
  }
  internal string Warnings(){
   return (appsFailed?"\n程式清單更新失敗":"")+(startupFailed?"\n無法讀取登入啟動設定":"")+(logFailed?"\n無法寫入啟動記錄":"");
  }
  internal void Record(string status,DateTime time){
   last=status+"\n最後檢查（本機時間）  "+time.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  }
  static string Architecture(string path){
   using(var reader=new BinaryReader(File.OpenRead(path))){
    if(reader.ReadUInt16()!=0x5a4d)return "未知";
    reader.BaseStream.Position=0x3c;
    reader.BaseStream.Position=reader.ReadUInt32();
    if(reader.ReadUInt32()!=0x4550)return "未知";
    switch(reader.ReadUInt16()){
     case 0x8664:return "x64";
     case 0xaa64:return "ARM64";
     case 0x14c:return "x86";
     default:return "未知";
    }
   }
  }
  // Read file metadata only. Never run an executable from PATH to query its version.
  internal string Open(Func<string> findCli){
   string cli=null;
   try{
    string candidate=findCli();
    if(candidate==null)return "Codex CLI\n略過非本機固定磁碟路徑\n\nLM Studio\n"+last+Warnings();
    string path=Path.GetFullPath(candidate);
    cli=path;
    string version=FileVersionInfo.GetVersionInfo(path).FileVersion;
    cli+="\n檔案版本  "+(String.IsNullOrWhiteSpace(version)?"未知":version);
    cli+="\n架構  "+Architecture(path);
   }catch(FileNotFoundException){cli="找不到 Codex CLI";}
   catch(Exception){cli=(cli==null?"":cli+"\n")+"無法讀取檔案資訊";}
   return "Codex CLI\n"+cli+"\n\nLM Studio\n"+last+Warnings();
  }
 }
 public class Entry {
  static Mutex mutex;
  [STAThread] public static void Main(string[] args){
   if(args.Contains("--render-assets")){File.Copy(Path.Combine(SpriteAssets.DirectoryPath,"Sunday.ico"),Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"WhaleDesk.ico"),true);return;}
   if(args.Contains("--self-test")){SelfTest.Run();return;}
   if(SecureUi.ResumeRecovery())return;
   bool created;mutex=new Mutex(true,"Local\\WhaleDesk.Desktop.v1",out created);
   if(!created){if(!args.Contains("--startup"))MessageBox.Show("7RD 已在執行。按 Ctrl + Alt + W，或點系統匣的 7RD 圖示。","7RD");return;}
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   app.DispatcherUnhandledException+=(s,e)=>{File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"error.log"),DateTime.Now+" "+e.Exception+Environment.NewLine);MessageBox.Show("7RD 遇到問題："+e.Exception.Message,"7RD");e.Handled=true;};
   var host=new Host();app.Exit+=(s,e)=>host.Dispose();host.Start(args.Contains("--startup"));app.Run();mutex.ReleaseMutex();
  }
 }
 public class Host:IDisposable {
  internal DiarySchedule Schedule;
  public ChatTaskService Tasks;public Settings Settings;public AutoMemoryService Memory;public LocalTools Tools;public PetWindow Pet;public ChatWindow Chat;public bool Quitting;Forms.NotifyIcon tray;HwndSource source;bool registered,stopRegistered;
  [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
  [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
  public Host(){Settings=Storage.LoadSettings();Memory=new AutoMemoryService(Settings);Tools=new LocalTools(Settings);Tasks=new ChatTaskService(Settings,(r,t)=>{ShowChat();return SecureUi.Review(Chat.Window,r,t);});Pet=new PetWindow(this);Chat=new ChatWindow(this);Tools.Reviewer=(r,t)=>SecureUi.Review(Chat.Window,r,t);SecureUi.Quit=Quit;}
  internal static void NotifySpeechLoss(Forms.NotifyIcon icon){
   icon.ShowBalloonTip(5000,"7RD","本次 Discord 發言授權已失效，請到記憶 → 發言審核重新啟用。舊候選不會補發。",Forms.ToolTipIcon.Warning);
  }
  public void Start(bool quiet=false){
   Schedule=new DiarySchedule(new DiaryIdleProbe(Chat.ScheduleActivity),()=>new LocalDiarySummarizer(Settings),null,new ProactiveClock());
   var conversation=Schedule.Conversation=new DesktopConversation(Schedule.Proactive,new DiaryIdleProbe(Chat.ScheduleActivity),
    DesktopConversation.Local(Settings),()=>String.IsNullOrEmpty(DiscordBot.ActiveChatId)&&String.IsNullOrEmpty((DiscordStore.Desktop().BindingProfile()??new DiscordProfile()).ChatId));
   conversation.ConnectRemote(Schedule.Speech);
   Schedule.Speech.AuthorizationLost+=()=>Pet.Dispatcher.BeginInvoke(new Action(()=>{
    if(tray!=null&&!Quitting)NotifySpeechLoss(tray);
   }));
   conversation.DiscordReminder=()=>{if(tray!=null&&!Quitting)tray.ShowBalloonTip(5000,"7RD","有一則待審私訊，請開啟記憶 → 發言審核",Forms.ToolTipIcon.Info);};
   conversation.Reminder=()=>{if(tray!=null&&!Quitting)tray.ShowBalloonTip(5000,"7RD","有一則待審搭話，請開啟記憶 → 主動搭話",Forms.ToolTipIcon.Info);};
   Tasks.DesktopCompleted+=(id,chat)=>Pet.Dispatcher.BeginInvoke(new Action(()=>{
    if(!Quitting&&conversation.Tasks)
     conversation.SourceCompleted(id,DiaryQuestion.Binding(chat,DiscordBot.ActiveChatId,()=>DiscordStore.Desktop().BindingProfile()));
   }));
   DiscordBot.Attach(this);DiscordBot.Restore(Settings);
   Pet.Show();source=HwndSource.FromHwnd(new WindowInteropHelper(Pet).Handle);source.AddHook(Hook);registered=RegisterHotKey(source.Handle,1,0x4003,0x57);stopRegistered=RegisterHotKey(source.Handle,2,0x4003,0x1B);
   tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location),Text="7RD · Ctrl+Alt+W",Visible=true};
   var menu=new Forms.ContextMenuStrip();menu.Items.Add("開啟聊天",null,(s,e)=>ShowChat());menu.Items.Add("顯示／隱藏精靈",null,(s,e)=>{if(Pet.IsVisible)Pet.Hide();else Pet.Show();});menu.Items.Add("離開",null,(s,e)=>Quit());var discordState=new Forms.ToolStripMenuItem{Enabled=false};menu.Items.Insert(0,discordState);menu.Opening+=(s,e)=>discordState.Text="Discord · "+DiscordBot.Status;tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>ShowChat();
   if(quiet)Pet.Dispatcher.BeginInvoke(new Action(async()=>await Chat.Initialize()));else ShowChat();if(!registered)Chat.Notice("Ctrl+Alt+W 已被其他程式使用；可點精靈或系統匣開啟聊天。");
  }
  IntPtr Hook(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){if(msg==0x312){if(w.ToInt32()==2){SafetyPolicy.StopAll();Chat.Cancel();Chat.Notice("已停止 Sunday 任務；到工具 → 權限可恢復。");}else ShowChat();handled=true;}return IntPtr.Zero;}
  public void ShowChat(){if(!Pet.IsVisible)Pet.Show();if(!Chat.Window.IsVisible){var area=SystemParameters.WorkArea;Chat.Window.Left=Math.Max(area.Left,Math.Min(Pet.Left-Chat.Window.Width-12,area.Right-Chat.Window.Width));Chat.Window.Top=Math.Max(area.Top,Math.Min(Pet.Top-Chat.Window.Height-10,area.Bottom-Chat.Window.Height));Chat.Window.Show();}Chat.Window.Activate();Chat.FocusInput();}
  public void ToggleChat(){foreach(Window child in Chat.Window.OwnedWindows)if(child.IsVisible){child.Activate();return;}if(Chat.Window.IsVisible)Chat.Window.Hide();else ShowChat();}
  public void Quit(){Quitting=true;Tasks.Dispose();Chat.Cancel();Pet.Stop();Application.Current.Shutdown();}
  public void Dispose(){if(Schedule!=null)Schedule.Dispose();DiscordBot.Stop();Tasks.Dispose();Memory.Dispose();Tools.Dispose();if(source!=null&&registered)UnregisterHotKey(source.Handle,1);if(source!=null&&stopRegistered)UnregisterHotKey(source.Handle,2);if(tray!=null)tray.Dispose();}
 }
 internal static class PetPreferences {
  internal static double Height(Func<object> read){
   int size;
   try{size=Convert.ToInt32(read());}
   catch(Exception){Warn("icon size unavailable");size=48;}
   return 1.5*Math.Max(16,Math.Min(256,size));
  }
  internal static void SavePosition(Action save){
   try{save();}catch(Exception){Warn("position save failed");}
  }
  static void Warn(string label){
   // Trace listeners must not interrupt startup or a drag gesture.
   try{Trace.TraceWarning("{0}: {1}","Sunday pet",label);}catch(Exception){}
  }
 }
 public class PetWindow:Window {
  Host host;AnimatedSpirit spirit;DispatcherTimer timer;Point down;double startX,startY;bool dragging;double petHeight;DateTime activity=DateTime.UtcNow;public bool Busy{get;private set;}
  public PetWindow(Host h){host=h;Title="7RD // SUNDAY · 桌面精靈";WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;ShowActivated=false;
   petHeight=PetPreferences.Height(()=>Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Bags\1\Desktop","IconSize",48));
   spirit=new AnimatedSpirit();Content=spirit;SizePet();spirit.AssetsReady+=()=>{SizePet();Clamp();};Cursor=Cursors.Hand;ToolTip="Sunday · 點我展開／收起聊天 · 拖曳移動 · 右鍵選單";
   var area=SystemParameters.WorkArea;Left=h.Settings.PetX<0?area.Right-Width-28:h.Settings.PetX;Top=h.Settings.PetY<0?area.Bottom-Height-25:h.Settings.PetY;Clamp();
   var menu=new ContextMenu();var chat=new MenuItem{Header="和 Sunday 聊天"};chat.Click+=(s,e)=>h.ShowChat();menu.Items.Add(chat);var pet=new MenuItem{Header="輕觸精靈"};pet.Click+=(s,e)=>Touch();menu.Items.Add(pet);var hide=new MenuItem{Header="暫時隱藏（快捷鍵可叫回）"};hide.Click+=(s,e)=>Hide();menu.Items.Add(hide);var quit=new MenuItem{Header="離開 Sunday"};quit.Click+=(s,e)=>h.Quit();menu.Items.Add(quit);ContextMenu=menu;
   MouseLeftButtonDown+=(s,e)=>{down=PointToScreen(e.GetPosition(this));startX=Left;startY=Top;dragging=false;CaptureMouse();};
   MouseMove+=(s,e)=>{if(!IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;Point now=PointToScreen(e.GetPosition(this));var mat=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;Vector d=mat.Transform(now-down);if(d.Length>5)dragging=true;if(dragging){Left=startX+d.X;Top=startY+d.Y;}};
   MouseLeftButtonUp+=(s,e)=>{if(!IsMouseCaptured)return;ReleaseMouseCapture();Wake();if(dragging){Clamp();host.Settings.PetX=Left;host.Settings.PetY=Top;PetPreferences.SavePosition(()=>Storage.SaveSettings(host.Settings));}else{Touch();host.ToggleChat();}};
   timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};timer.Tick+=(s,e)=>{if(IsVisible&&!Busy&&(DateTime.UtcNow-activity).TotalSeconds>=60&&spirit.State!="rest")spirit.Loop("rest");};timer.Start();
  }
  void SizePet(){Width=petHeight*spirit.Aspect+8;Height=petHeight+8;}
  void Wake(){activity=DateTime.UtcNow;if(!Busy)spirit.Loop("idle");}
  public void Touch(){Wake();spirit.Once("touch");}
  public void BeginThinking(){Busy=true;activity=DateTime.UtcNow;spirit.Loop("thinking");}
  public void BeginWorking(){Busy=true;activity=DateTime.UtcNow;spirit.Loop("work");}
  public void Finish(bool success,bool cancelled){Busy=false;Wake();if(!cancelled)spirit.Once(success?"done":"error");}
  void Clamp(){var a=SystemParameters.WorkArea;Left=Math.Max(a.Left,Math.Min(Left,a.Right-Width));Top=Math.Max(a.Top,Math.Min(Top,a.Bottom-Height));}
  public void Stop(){timer.Stop();spirit.Dispose();}
 }
 public partial class ChatWindow {
  readonly SundayRuntime runtime;
  public Window Window;Host host;TextBox input;TextBlock connection,progress;Button send,stop,newButton,settingsButton,toolsButton,reconnect;ComboBox sessions;StackPanel messages;ScrollViewer scroll;List<Conversation> chats;Conversation current;
  CancellationTokenSource cancellation;bool busy,selecting,initialized,ready;LocalClient client=new LocalClient();ModelStartup startup=new ModelStartup();DispatcherTimer elapsed;Stopwatch watch;string phase="";
  long lastDraft,lastChat;
  internal DiaryActivity ScheduleActivity(){
   long now=DateTime.UtcNow.Ticks;
   return new DiaryActivity{
    Chat=Volatile.Read(ref busy)||Volatile.Read(ref questionRunning)>0,Draft=IdlePolicy.RecentDraft(now-Interlocked.Read(ref lastDraft)),
    RecentChat=IdlePolicy.RecentChat(now-Interlocked.Read(ref lastChat)),
    Jobs=Math.Max(host.Tasks.Count,SundayAutonomyRuntime.IsActive?1:0),
    Model=DiaryStore.ManualBusy||LocalClient.ModelBusy||host.Memory.IsWorking
   };
  }
  public ChatWindow(Host h){host=h;using(var stream=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Source","Chat.xaml")))Window=(Window)XamlReader.Load(stream);Window.Title="7RD // SUNDAY · 本機聊天 · "+FileVersionInfo.GetVersionInfo(typeof(Entry).Assembly.Location).ProductVersion;Window.Topmost=true;
   BindShell();
   Find<Button>("HideButton").Click+=(s,e)=>Window.Hide();Window.Closing+=(s,e)=>{if(!host.Quitting){e.Cancel=true;Window.Hide();}};
   Find<Button>("DiaryQuestionButton").Click+=(s,e)=>OpenQuestion();
   Window.IsVisibleChanged+=(s,e)=>{if(!Window.IsVisible)CloseQuestion();};
   input.TextChanged+=(s,e)=>{RefreshSendButton();Interlocked.Exchange(ref lastDraft,DateTime.UtcNow.Ticks);BackgroundInference.Interrupt();};
   send.Click+=async(s,e)=>await Send();stop.Click+=(s,e)=>Cancel();input.PreviewKeyDown+=async(s,e)=>{if(IsSendKey(e.Key,Keyboard.Modifiers)){e.Handled=true;await Send();}};
   toolsButton.Click+=(s,e)=>ShowTools(null);
   reconnect.Click+=async(s,e)=>await PrepareConnection();send.IsEnabled=false;
   settingsButton.Click+=(s,e)=>SettingsDialog();
   runtime=new SundayRuntime(new LocalSundayModel(client),new LocalSundayTools(host.Tools,host.Tasks),new LocalSundayRunStore(),(message,id)=>host.Memory.Observe(message,id));
   try{int interrupted=new LocalSundayRunStore().RecoverInterrupted()+ChatTaskService.Recover();if(interrupted>0)Storage.Warning="上次有 "+interrupted+" 個任務中斷，已保留紀錄，沒有自動重做操作。";}catch(Exception e){Storage.Warning="任務復原檢查未完成："+e.Message;}
   SetupRooms();Render();InitializeTasks();InitializeImages();
   Window.Loaded+=async(s,e)=>await Initialize();
   elapsed=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};elapsed.Tick+=(s,e)=>progress.Text=phase+" · "+(int)watch.Elapsed.TotalSeconds+" 秒 · 可按停止";
  }
  T Find<T>(string n) where T:class{return Window.FindName(n) as T;}
  public async Task Initialize(){if(initialized)return;initialized=true;if(host.Settings.AutoStartModel)await PrepareConnection();else await Check();await diagnostics.RefreshApps(host.Tools.RefreshApps);if(Storage.Warning.Length>0)Notice(Storage.Warning);if(File.Exists(SecureFiles.Area("SundayRecovery.exe")))try{await Task.Run(()=>new BackupService(SecureFiles.Home).AutoSnapshot(CancellationToken.None));}catch(Exception e){Notice("自動備份未完成："+e.Message);}}
  internal static bool IsSendKey(Key key,ModifierKeys modifiers){
   // IME composition arrives as ImeProcessed. Never unwrap it as Enter.
   return key==Key.Enter && (modifiers&ModifierKeys.Control)!=0;
  }
  void BindShell(){
   input=Find<TextBox>("Input");connection=Find<TextBlock>("ConnectionText");progress=Find<TextBlock>("ProgressText");send=Find<Button>("SendButton");stop=Find<Button>("StopButton");sessions=Find<ComboBox>("Sessions");messages=Find<StackPanel>("Messages");scroll=Find<ScrollViewer>("MessagesScroll");newButton=Find<Button>("NewButton");settingsButton=Find<Button>("SettingsButton");
   Find<Grid>("Header").MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource is TextBlock||e.OriginalSource is Grid)Window.DragMove();};
   toolsButton=Find<Button>("ToolsButton");
   toolsButton.Click+=delegate{SetDrawer(false);};
   Find<Button>("PasteImageButton").Click+=delegate{SetDrawer(false);input.Focus();};
   reconnect=Find<Button>("ReconnectButton");
   newButton.Click+=(s,e)=>{
    if(busy||preparingImage)return;
    if(editing!=null)CloseEditor();
    archivedView=false;
    SetDrawer(false);New();
   };
   sessions.SelectionChanged+=SelectRoom;
   var results=Find<ScrollViewer>("ResultScroll");
   var descriptor=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
   var roomResult=Find<TextBlock>("RoomFeedback");
   EventHandler reset=(s,e)=>{
    results.ScrollToTop();
    roomResult.Visibility=String.IsNullOrEmpty(roomResult.Text)||roomResult.Text==progress.Text?
     Visibility.Collapsed:Visibility.Visible;
   };
   descriptor.AddValueChanged(progress,reset);
   var normal=Window.Resources.Keys.OfType<string>().Where(k=>Window.Resources[k] is Brush)
    .ToDictionary(k=>k,k=>Window.Resources[k]);
   Action theme=()=>{
    foreach(var pair in normal){
     string key=pair.Key;
     bool surface=key=="Canvas"||key=="Surface"||key=="Raised";
     Window.Resources[key]=SystemParameters.HighContrast?
      (surface?SystemColors.WindowBrush:SystemColors.WindowTextBrush):pair.Value;
    }
   };
   theme();
   System.ComponentModel.PropertyChangedEventHandler changed=(s,e)=>{if(e.PropertyName=="HighContrast")theme();};
   SystemParameters.StaticPropertyChanged+=changed;
   Window.Closed+=delegate{
    SystemParameters.StaticPropertyChanged-=changed;
    descriptor.RemoveValueChanged(progress,reset);
    drafts.Clear();
   };
  }
  public void FocusInput(){if(drawer)search.Focus();else input.Focus();}
  public void Notice(string s){progress.Text=s;}

  // Keep room decisions visible even when a background notice replaces the live status.
  void RoomNotice(string message){
   var feedback=Find<TextBlock>("RoomFeedback");
   feedback.Text=message;
   Find<TextBlock>("DrawerFeedback").Text=message;
   feedback.Visibility=Visibility.Collapsed;
   Notice(message);
  }
  void New(){if(busy||preparingImage)return;SwitchConversation(new Conversation());chats.Insert(0,current);Save();RefreshSessions();Render();RoomNotice(saveError.Length>0?"新對話儲存失敗，請檢查寫入權限。":"已建立新對話 · 副室 "+current.Id.Substring(0,8));input.Focus();}
  string saveError="";
  void Save(){saveError="";try{Storage.Save(current);}catch(Exception e){saveError="紀錄儲存失敗，請保留內容並檢查磁碟與寫入權限。"+e.Message;Notice(saveError);}}
  void Render(){taskNotifications.Clear();messages.Children.Clear();if(current.Messages.Count==0){var welcome=new StackPanel{Margin=new Thickness(4,24,4,20)};welcome.Children.Add(new TextBlock{Text="我是 Sunday，今天需要什麼協助？",FontSize=20,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=(Brush)Window.FindResource("Ink")});welcome.Children.Add(new TextBlock{Text="陪你聊天，也能幫你開程式、找檔案。\n點左側欄的「工具」可查看程式與搜尋範圍。",Foreground=(Brush)Window.FindResource("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,24),LineHeight=24});foreach(string prompt in new[]{"開啟記事本","找檔案 *.pdf","幫我拆解今天的待辦事項。"}){var b=new Button{Content=prompt,HorizontalContentAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,9)};b.Click+=(s,e)=>{input.Text=prompt;input.Focus();};welcome.Children.Add(b);}messages.Children.Add(welcome);}else foreach(var m in current.Messages){AddBubble(m.Source=="tool"?"tool":m.Source=="vision"?"vision":m.Role,(m.Role=="assistant"&&m.Source!="tool"&&m.Source!="vision"&&ActionEvidence.ClaimsExecution(m.Text)?"【模型文字：是否執行請以本機工具結果為準】\n":"")+m.Text,m.Incomplete);AddResults(m);}scroll.ScrollToEnd();}
  TextBox AddBubble(string role,string text,bool incomplete){
   var stack=new StackPanel();var author=new TextBlock{Text=role=="user"?"你":role=="tool"?"本機工具 · 執行結果":role=="vision"?"Sunday · 圖片分析（未操作電腦）":"Sunday"+(incomplete?" · 未完成":""),FontSize=12,Margin=new Thickness(0,0,0,7)};
   author.SetResourceReference(TextBlock.ForegroundProperty,"Accent");stack.Children.Add(author);
   var box=new TextBox{Text=text,IsReadOnly=true,IsReadOnlyCaretVisible=false,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),FontSize=15,AcceptsReturn=true};
   box.SetResourceReference(Control.ForegroundProperty,"Ink");stack.Children.Add(box);
   var border=new Border{Child=stack,CornerRadius=new CornerRadius(12),Padding=new Thickness(14),Margin=role=="user"?new Thickness(36,0,0,12):new Thickness(0,0,18,12)};
   border.SetResourceReference(Border.BackgroundProperty,role=="user"?"Raised":"Surface");messages.Children.Add(border);return box;
  }
  async void ShowTools(Message show){if(busy)return;await host.Memory.Foreground();try{new Toolbox(Window,host.Tools,host.Settings,RecordManual,show,host.Memory,SendSelection,host.Schedule).ShowDialog();Render();}finally{host.Memory.Idle();}}
  void RecordManual(string prompt,ToolOutcome outcome){var call=QuickCommand.Parse(prompt);if(prompt.StartsWith("開啟檔案 ")||prompt.StartsWith("顯示位置 "))ExperienceMemory.Current.TryObserve("open_file",prompt,host.Settings,outcome.Success?"requested":"failed","只記錄已送出開啟／顯示位置的請求。",outcome.Text);else if(call!=null)ExperienceMemory.Current.ObserveTool(call,host.Settings,outcome);if(!current.IsMain&&current.Messages.Count==0)current.Title=prompt.Substring(0,Math.Min(18,prompt.Length));current.Messages.Add(new Message{Role="user",Text=prompt});RecordOutcome(outcome);RefreshSessions();host.Pet.Finish(outcome.Success,false);}
  void RecordOutcome(ToolOutcome result){current.Messages.Add(new Message{Role="assistant",Source="tool",Text=result.Text,Help=result.Help,LaunchedAppId=result.LaunchedAppId,LaunchProcessId=result.LaunchProcessId,Files=result.Files,Apps=result.Apps,Knowledge=result.Knowledge,TaskId=result.TaskId,LaunchEvidence=result.LaunchEvidence});Save();Render();}
  Button ResultButton(string label,Action action){var b=new Button{Content=label,Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,6,6,0),IsEnabled=!busy&&host.Settings.LocalToolsEnabled};b.Click+=(s,e)=>{try{action();}catch(Exception ex){ExperienceMemory.Current.TryObserve("tools",label,host.Settings,"failed","結果操作未完成。",ex.Message);Notice(ex.Message);}};return b;}
  void AddResults(Message m){ShowMessageImage(m);LaunchActions(m);if(!String.IsNullOrEmpty(m.AutonomousTaskId)){AddTaskCard(m);return;}if(m.Role=="assistant"&&!String.IsNullOrEmpty(m.RuntimeTaskId)){var taskButton=new Button{Content="查看任務紀錄",Margin=new Thickness(10,0,20,8),HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=!busy};taskButton.Click+=(s,e)=>{try{RuntimePanel.Show(Window,m.RuntimeTaskId);}catch(Exception ex){Notice(ex.Message);}};messages.Children.Add(taskButton);}if(m.Help!=null){HelpActions(m);return;}if(m.Knowledge!=null)foreach(var hit in m.Knowledge){messages.Children.Add(new TextBlock{Text=hit.Citation+" "+hit.Name+" · "+hit.Location,Foreground=Brushes.Wheat,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,2,20,4)});var evidence=new Expander{Header="查看來源摘錄",Foreground=Brushes.White,Margin=new Thickness(10,0,20,8),Content=SecurePanel.ReadBox(hit.Text,120)};messages.Children.Add(evidence);}
   if(m.Files!=null)foreach(var hit in m.Files.Take(8)){var row=new StackPanel{Margin=new Thickness(10,0,22,12)};var visual=new DockPanel();var tile=FilePreview.Tile(hit,host.Tools,Window);DockPanel.SetDock(tile,Dock.Left);visual.Children.Add(tile);var text=new StackPanel();text.Children.Add(new TextBlock{Text=hit.DisplayName,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Bold});text.Children.Add(new TextBlock{Text=hit.Path,FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(180,176,202)),TextWrapping=TextWrapping.Wrap});visual.Children.Add(text);row.Children.Add(visual);var actions=new WrapPanel();row.Children.Add(actions);
    actions.Children.Add(ResultButton("開啟",()=>SendSelection("開啟檔案 "+hit.Path)));actions.Children.Add(ResultButton("顯示位置",()=>SendSelection("顯示檔案位置 "+hit.Path)));actions.Children.Add(ResultButton("複製路徑",()=>{Clipboard.SetText(hit.Path);Notice("已複製路徑。");}));messages.Children.Add(row);}
   if(m.Files!=null&&m.Files.Count>8)messages.Children.Add(ResultButton("查看全部 "+m.Files.Count+" 筆結果",()=>ShowTools(m)));
   if(m.Apps!=null)foreach(var app in m.Apps.Take(12)){var row=new StackPanel{Margin=new Thickness(10,0,22,10)};row.Children.Add(new TextBlock{Text=app.Name,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap});row.Children.Add(ResultButton("開啟程式",()=>SendSelection("開啟 "+app.Name)));messages.Children.Add(row);}
   if(m.Apps!=null&&m.Apps.Count>12)messages.Children.Add(ResultButton("在工具面板查看全部程式",()=>ShowTools(null)));
  }
  async void SendSelection(string text){if(busy)return;input.Text=text;await Send();}
  void HelpActions(Message m){if(m.Help==null||current.Messages.LastOrDefault()!=m)return;var h=m.Help;
   if(h.Stage=="confirm"){messages.Children.Add(ResultButton(h.Kind=="app"?"確認並記住及開啟":"確認並記住檔案位置",()=>SendSelection("確認")));}
   else{if(m.Apps!=null)foreach(var app in m.Apps.Take(20)){messages.Children.Add(new TextBlock{Text=app.Name+"\n"+app.Path,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap});messages.Children.Add(ResultButton("選擇這個程式",()=>SendSelection(String.IsNullOrEmpty(app.Arguments)?app.Path:app.Name)));}if(m.Files!=null)foreach(var hit in m.Files.Take(20)){messages.Children.Add(new TextBlock{Text=hit.Name+"\n"+hit.Path,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap});messages.Children.Add(ResultButton("選擇這個檔案",()=>SendSelection(hit.Path)));}}
   messages.Children.Add(ResultButton(h.Kind=="app"?"選擇程式":"選擇檔案",()=>{var picker=new Microsoft.Win32.OpenFileDialog{Title="選擇「"+h.Query+"」的位置",Filter=h.Kind=="app"?"程式或捷徑|*.exe;*.lnk":"檔案|*.*",CheckFileExists=true};if(picker.ShowDialog(Window)==true)SendSelection(picker.FileName);}));messages.Children.Add(ResultButton("取消這次尋找",()=>SendSelection("取消")));
  }
  void BusyControls(bool value){
   bool available=!value&&!preparingImage;
   Find<Button>("ImageButton").IsEnabled=available;
   Find<Button>("PasteImageButton").IsEnabled=available;
   Find<Button>("RemoveImageButton").IsEnabled=available;
   send.IsEnabled=available&&CanSendText();
   stop.IsEnabled=value;
   newButton.IsEnabled=sessions.IsEnabled=available;
   settingsButton.IsEnabled=toolsButton.IsEnabled=reconnect.IsEnabled=!value;
   Find<FrameworkElement>("RoomControls").IsEnabled=available;
   reconnect.Visibility=ShowIf(!value&&(!ready||connectionFailed));
   Find<Button>("RecallButton").IsEnabled=!value;
   Find<StackPanel>("Editor").IsEnabled=available;
  }
  void StartupLog(string message){diagnostics.WriteLog(Storage.Root,message);}
  readonly ConnectionDiagnostics diagnostics=new ConnectionDiagnostics();
  bool connectionFailed;
  async Task Check(){Notice("正在檢查本機連線…");try{var state=await startup.CheckStatus(host.Settings,CancellationToken.None);ready=state==LocalStatus.Ready;connection.Text=StartupRuntime.Label(state,host.Settings.Model);}catch{ready=false;connection.Text="○ 尚未連線 · 可按重新連線啟動模型";}connectionFailed=false;reconnect.Visibility=ShowIf(!ready&&!busy);diagnostics.Record(connection.Text,DateTime.Now);Notice(ready?"本機模型已就緒。":"模型尚未就緒，請按「重新連線」或開啟設定檢查連線。");RefreshSendButton();}
  async Task PrepareConnection(){if(busy)return;CloseQuestion();busy=true;connectionFailed=false;ready=false;BusyControls(true);host.Pet.BeginWorking();cancellation=new CancellationTokenSource(TimeSpan.FromMinutes(5));watch=Stopwatch.StartNew();phase="正在準備本機模型";Notice(phase+" · 可按停止");elapsed.Start();connection.Text="◌ "+phase;string result="";bool cancelled=false;StartupLog("BEGIN");
   try{await host.Memory.Foreground();await startup.Prepare(host.Settings,message=>{phase=message;connection.Text="◌ "+message;progress.Text=message+" · 可按停止";StartupLog(message);},cancellation.Token);ready=true;connection.Text="● 本機已連線  ·  "+host.Settings.Model;result="模型已就緒 · "+watch.Elapsed.TotalSeconds.ToString("0.0")+" 秒 · 可以開始聊天";StartupLog("READY "+(ManualDiagnostics.KnownModel(host.Settings.Model)??"custom")+" "+watch.Elapsed.TotalSeconds.ToString("0.0")+"s");ExperienceMemory.Current.TryObserve("model_startup",host.Settings.Model,host.Settings,"observed","已載入清單與本機 API 均確認指定模型可用。",result);}
   catch(OperationCanceledException){cancelled=true;connection.Text="○ 準備已停止 · 可按重新連線";result="已停止等待；LM Studio 可能仍在完成載入，重新連線時會先檢查狀態。";StartupLog("CANCELLED");}
   catch(Exception ex){connection.Text="○ 模型尚未就緒 · 可按重新連線";result="連線未完成，請在設定檢查連線後重試。"+ex.Message;StartupLog(ManualDiagnostics.StartupFailure(ex));ExperienceMemory.Current.TryObserve("model_startup",host.Settings.Model,host.Settings,"failed","未通過啟動與 API 檢查。",ex.Message);}
   finally{if(!cancelled)diagnostics.Record(connection.Text,DateTime.Now);elapsed.Stop();watch.Stop();host.Memory.Idle();busy=false;if(!host.Quitting){host.Pet.Finish(ready,cancelled);BusyControls(false);progress.Text=result;if(!drawer)input.Focus();}cancellation.Dispose();cancellation=null;}
  }
  public void Cancel(){CloseQuestion();if(cancellation!=null){phase="已要求停止，等待結果";Notice(phase);cancellation.Cancel();}}
  void RefreshSendButton(){send.IsEnabled=!busy&&!preparingImage&&CanSendText();}
  bool CanSendText(){return ready||(String.IsNullOrEmpty(draftImage)&&LocalTimeTool.Matches(input.Text));}
  async Task Send(){
   CloseQuestion();
   if(busy||preparingImage||(String.IsNullOrWhiteSpace(input.Text)&&String.IsNullOrEmpty(draftImage)))return;if(!CanSendText()){Notice("模型尚未就緒，請按上方「重新連線」。");return;}string text=String.IsNullOrWhiteSpace(input.Text)?"請描述這張圖片，指出與我可能需要處理的問題有關的內容。":input.Text.Trim();if(text.Length>1000){Notice("請將單則訊息縮短至 1,000 字以內。");return;}
   if(host.Schedule!=null&&host.Schedule.Conversation!=null)host.Schedule.Conversation.Interacted();
   DiscordCompletion completion;
   taskNotifications.TryGetValue(current.PendingTaskId??"",out completion);
   taskNotifications.Clear();
   var userMessage=new Message{Role="user",Text=text,ImageId=draftImage,Completion=completion};draftImage=null;RefreshImageDraft();TextBox answer=null;SundayRun run=null;string notice="";
   busy=true;host.Pet.BeginThinking();BusyControls(true);input.Clear();
   cancellation=CancellationTokenSource.CreateLinkedTokenSource(SafetyPolicy.StopToken);cancellation.CancelAfter(TimeSpan.FromMinutes(4));watch=Stopwatch.StartNew();phase="正在準備任務";elapsed.Start();progress.Text=phase;
   try{
    await host.Memory.Foreground();
    run=await runtime.Run(host.Settings,current,userMessage,e=>{
     if(e.Kind=="changed"){RefreshSessions();Render();answer=null;}
     else if(e.Kind=="reset"){if(answer!=null)answer.Text="";answer=null;}
     else if(e.Kind=="text"){if(answer==null)answer=AddBubble("assistant","",false);bool atBottom=scroll.VerticalOffset>=scroll.ScrollableHeight-45;answer.Text+=e.Text;if(atBottom)scroll.ScrollToEnd();}
     else if(e.Kind=="state"){phase=e.Text;progress.Text=phase;if(e.Run.State=="executing"||e.Run.State=="verifying")host.Pet.BeginWorking();else if(e.Run.State=="planning")host.Pet.BeginThinking();}
     else if(e.Kind=="activity")phase=e.Text=="thinking"?"正在思考":e.Text=="tool"?"正在準備本機操作":"正在回答";
    },cancellation.Token);
    notice=run.Notice;
    if(run.State=="failed")notice+=" 請檢查連線與任務紀錄後再試。";
    if(run.ModelAttempted&&!cancellation.IsCancellationRequested)connectionFailed=!run.ModelComplete;
    if(run.ModelComplete)connection.Text="● 本機已連線  ·  "+host.Settings.Model;else if(run.ModelAttempted)connection.Text="● 本機回應未完成 · 請查看下方錯誤提示";
   }catch(Exception e){connectionFailed=!cancellation.IsCancellationRequested;notice="未完成，請檢查連線、磁碟與寫入權限後再試。"+e.Message;}
   finally{
    userMessage.Completion=null;
    Interlocked.Exchange(ref lastChat,DateTime.UtcNow.Ticks);
    host.Memory.Idle();elapsed.Stop();watch.Stop();
    if(run!=null&&run.ModelAttempted)ExperienceMemory.Current.TryObserve("chat_connection",host.Settings.Model,host.Settings,cancellation.IsCancellationRequested?"cancelled":run.ModelComplete?"observed":"failed",run.ModelComplete?"模型 API 串流完整結束；不代表內容正確。":"模型回應未完整結束。",notice);
    busy=false;host.Pet.Finish(run!=null&&(run.State=="completed"||run.State=="submitted"),cancellation.IsCancellationRequested);if(host.Tasks.Count>0)host.Pet.BeginWorking();BusyControls(false);cancellation.Dispose();cancellation=null;Render();progress.Text=notice;if(!drawer)input.Focus();
   }
  }
  void SettingsDialog(){
   var w=new Window{Title="7RD // SUNDAY · 設定",Width=500,Height=540,ResizeMode=ResizeMode.NoResize,Owner=Window,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=(Brush)new BrushConverter().ConvertFromString("#1B1E33"),Foreground=Brushes.White,FontFamily=Window.FontFamily};
   var p=new StackPanel{Margin=new Thickness(24)};w.Content=p;
   p.Children.Add(new TextBlock{Text="本機連線",FontSize=23,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,16)});
   p.Children.Add(new TextBlock{Text="服務位址"});var address=new TextBox{Text=host.Settings.Endpoint,Margin=new Thickness(0,6,0,12),Padding=new Thickness(8)};p.Children.Add(address);
   p.Children.Add(new TextBlock{Text="模型識別名稱"});var model=new ComboBox{IsEditable=true,ItemsSource=new[]{ModelStartup.ExecutorIdentifier,ModelStartup.Identifier},Text=host.Settings.Model,Margin=new Thickness(0,6,0,12),Padding=new Thickness(6)};p.Children.Add(model);
   var auto=new CheckBox{Content="開啟 Sunday 時自動載入模型並連線",IsChecked=host.Settings.AutoStartModel,Foreground=Brushes.White,Margin=new Thickness(0,2,0,16)};p.Children.Add(auto);
   bool startupEnabled=diagnostics.ReadStartup(WindowsStartup.IsEnabled);var login=new CheckBox{Content="登入 Windows 時啟動 Sunday（先只顯示精靈）",IsChecked=startupEnabled,Foreground=Brushes.White,Margin=new Thickness(0,0,0,16)};p.Children.Add(login);
   var info=new TextBlock{Text="支援 Qwen 9B Q4 與原本的 35B Q3 自動載入。模型已載入時沿用；不會自動卸載其他模型。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
   var row=new StackPanel{Orientation=Orientation.Horizontal};var check=new Button{Content="檢查連線",Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,8,10)};var start=new Button{Content="載入模型並連線",Padding=new Thickness(10,6,10,6),VerticalAlignment=VerticalAlignment.Top};row.Children.Add(check);row.Children.Add(start);
   var details=new Button{Content="連線診斷",Padding=new Thickness(10,6,10,6),Margin=new Thickness(8,0,0,10)};
   var history=new DiagnosticHistory();
   var checks=new CatalogChecks();
   address.TextChanged+=(s,e)=>checks.Invalidate();
   w.Closed+=(s,e)=>{checks.Invalidate();history.Enable(false);};
   details.Click+=async(s,e)=>{
    details.IsEnabled=false;
    try{
     string selected=model.Text,endpoint=address.Text;
     var probe=ManualDiagnostics.Read(endpoint,selected);
     string report=await Task.Run(()=>diagnostics.Open(()=>CodexConnection.FindCli(true)));
     var state=await probe;
     string summary=ManualDiagnostics.Summary(selected,state);
     if(w.IsVisible){
      history.Record(DateTime.Now,state);
      ManualDiagnostics.Show(w,summary,"本次查詢模型  "+selected+"\n"+report,history);
     }
    }catch(Exception){info.Text="無法顯示診斷，請稍後再試。";
    }finally{details.IsEnabled=true;}
   };
   row.Children.Add(details);p.Children.Add(row);p.Children.Add(info);
   check.Click+=async(s,e)=>{
    string endpoint=address.Text;
    await checks.Run(()=>client.Models(endpoint),list=>{
     string selected=model.Text;model.ItemsSource=list;model.Text=list.Contains(selected)?selected:list.FirstOrDefault();
     info.Text=list.Count+" 個模型可選。";diagnostics.Record("設定測試已連線 · "+info.Text,DateTime.Now);
    },ex=>{
     diagnostics.Record("設定測試無法取得模型清單",DateTime.Now);
     info.Text=ManualDiagnostics.CatalogFailure(endpoint,ex);
    });
   };
   Action saveValues=()=>{string endpoint=LocalClient.Base(address.Text);if(String.IsNullOrWhiteSpace(model.Text))throw new Exception("請填入模型名稱。");host.Settings.Endpoint=endpoint;host.Settings.Model=model.Text.Trim();host.Settings.AutoStartModel=auto.IsChecked==true;Storage.SaveSettings(host.Settings);WindowsStartup.SetEnabled(login.IsChecked==true);};
   start.Click+=async(s,e)=>{try{saveValues();w.Close();await PrepareConnection();}catch(Exception ex){info.Text=ex.Message;}};
   var save=new Button{Content="儲存設定",Padding=new Thickness(12,8,12,8),HorizontalAlignment=HorizontalAlignment.Right};p.Children.Add(save);save.Click+=async(s,e)=>{try{saveValues();w.Close();if(host.Settings.AutoStartModel)await PrepareConnection();else await Check();}catch(Exception ex){info.Text=ex.Message;}};
   w.ShowDialog();
  }
 }
 public static class SelfTest {
  public static void Run(){
   var lines=new List<string>();try{
    foreach(string invalid in new[]{"http://example.com","http://127.0.0.1:1234/v1","file:///C:/"}){bool rejected=false;try{LocalClient.Base(invalid);}catch{rejected=true;}if(!rejected)throw new Exception("Endpoint validation");}lines.Add("PASS: local endpoint validation");
    var c=new Conversation();c.Messages.Add(new Message{Role="user",Text="first"});c.Messages.Add(new Message{Role="assistant",Text=new string('a',1700)});c.Messages.Add(new Message{Role="user",Text=new string('b',200)});var context=ContextBuilder.Build(c);if(context.Count!=2)throw new Exception("Context trimming");lines.Add("PASS: trims whole old turns, keeps current prompt");
    var copy=Storage.Json().Deserialize<Conversation>(Storage.Json().Serialize(c));if(copy.Messages.Count!=3||copy.Messages[0].Text!="first")throw new Exception("Round trip");lines.Add("PASS: conversation JSON roundtrip");
    c.Messages.Clear();c.Messages.Add(new Message{Role="user",Text="u"});c.Messages.Add(new Message{Role="assistant",Text="partial",Incomplete=true});c.Messages.Add(new Message{Role="user",Text="next"});if(ContextBuilder.Build(c).Count!=2)throw new Exception("Partial turn included");lines.Add("PASS: incomplete answers excluded from future context");
   }catch(Exception e){lines.Add("FAIL: "+e.Message);Environment.ExitCode=1;}File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"),lines,Encoding.UTF8);
  }
 }
}
