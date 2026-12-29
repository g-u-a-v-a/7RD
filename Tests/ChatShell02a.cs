using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace WhaleDesk {
 // Compiled only by Run-ChatShell02a. No Host, startup, task, clipboard or network handlers.
 public partial class ChatWindow {
  internal ChatWindow(Window synthetic){
   Window=synthetic;
   Window.Title="02b 左側欄修訂版 · 隔離預覽 · 7RD // SUNDAY";
   BindShell();
   // Block native TextBox paste (including Ctrl+V) in the synthetic window.
   CommandManager.AddPreviewCanExecuteHandler(Window,(s,e)=>{
    if(e.Command==ApplicationCommands.Paste){e.CanExecute=false;e.Handled=true;}
   });
   CommandManager.AddPreviewExecutedHandler(Window,(s,e)=>{
    if(e.Command==ApplicationCommands.Paste)e.Handled=true;
   });
   Find<Button>("HideButton").Click+=delegate{Window.Close();};
   toolsButton.Click+=delegate{RoomNotice("隔離預覽 · 未執行真實工具。");};
   Find<Button>("PasteImageButton").Click+=delegate{
    try{
     SyntheticImage();
     if(draftImage!=null)RoomNotice("隔離預覽 · 已加入合成截圖，未讀取剪貼簿。");
    }catch(Exception ex){RoomNotice("合成截圖未加入："+ex.Message);}
   };
   Find<Button>("RemoveImageButton").Click+=delegate{draftImage=null;RefreshImageDraft();};
   foreach(string id in new[]{"SettingsButton","TasksButton","DiaryQuestionButton","RecallButton","ImageButton"}){
    Find<Button>(id).Click+=delegate{Notice("隔離預覽僅展示聊天外框，不會開啟其他功能。");};
   }
   stop.Click+=delegate{Simulate("停止");};
   reconnect.Click+=delegate{Simulate("連線中");};
   send.Click+=delegate{PreviewSend();};
   input.PreviewKeyDown+=(s,e)=>{if(IsSendKey(e.Key,Keyboard.Modifiers)){e.Handled=true;PreviewSend();}};
   Scenario("一般");
  }
  internal void PreviewSend(){
   if(!ready){Notice("模型尚未就緒，請按「重新連線」。");return;}
   if(!busy&&!String.IsNullOrWhiteSpace(input.Text))Simulate("回覆中");
  }
  internal void SyntheticImage(){
   using(var bytes=new MemoryStream())
   using(var bitmap=new System.Drawing.Bitmap(64,40)){
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     g.Clear(System.Drawing.Color.MidnightBlue);
     g.FillEllipse(System.Drawing.Brushes.Gold,20,8,24,24);
    }
    bitmap.Save(bytes,System.Drawing.Imaging.ImageFormat.Png);
    draftImage=VisionStore.Import(bytes.ToArray(),"fixture.png").Id;
    RefreshImageDraft();
   }
  }
  internal void Shift(bool down){menuModifiers=()=>down?ModifierKeys.Shift:ModifierKeys.None;}
  internal void ForceArchivedCurrent(Conversation chat){SwitchConversation(chat);}
  internal bool HasSavedDraft(string id){return drafts.ContainsKey(id);}
  FileStream deletionLock;
  internal void Unlock(){
   if(deletionLock!=null){deletionLock.Dispose();deletionLock=null;}
  }
  internal void Scenario(string mode){
   Unlock();
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   Storage.Root=SecureFiles.Area("Data");
   Directory.CreateDirectory(Path.Combine(Storage.Root,"Chats"));
   Storage.Warning="";
   if(search!=null)search.Clear();
   drafts.Clear();draftImage=null;input.Clear();RefreshImageDraft();
   if(mode=="主室異常")File.WriteAllText(Path.Combine(Storage.Root,"Chats",Guid.Empty.ToString("N")+".json"),"{");
   if(mode=="唯讀")File.WriteAllText(Path.Combine(Storage.Root,"DesktopSessions.json"),"{");
   if(mode!="無副室"){
    for(int i=1;i<=5;i++){
     var room=new Conversation{Id=i.ToString("x8")+new string('0',24),
      Title=i==3?new string('長',128):i==4?"空白副室":i==5?"已收起的研究":"週末研究"};
     if(i!=4)room.Messages.Add(new Message{Role="assistant",Text="合成訊息 · 房間 "+i});
     Storage.Save(room);
    }
   }
   if(rooms==null)BindRooms();else LoadRooms();
   if(mode=="一般")rooms.Archive(chats.Single(c=>c.Title=="已收起的研究"),true);
   if(mode=="多間封存"||mode=="刪除失敗"){
    foreach(var c in chats.Where(c=>!c.IsMain&&String.CompareOrdinal(c.Id.Substring(0,8),"00000003")<=0)){
     drafts[c.Id]=new Draft{Text="合成草稿"};
     rooms.Archive(c,true);
    }
    if(mode=="刪除失敗")deletionLock=File.Open(Path.Combine(Storage.Root,"DesktopSessions.json"),FileMode.Open,FileAccess.Read,FileShare.None);
   }
   if(rooms.Main!=null){
    rooms.Main.Messages.Add(new Message{Role="user",Text="今天要從哪裡開始？"});
    rooms.Main.Messages.Add(new Message{Role="assistant",Text="先從房間清單選一間副室，試試切換、改名或封存。"});
   }
   RefreshSessions();Render();Simulate("就緒");
   if(mode!="一般")Notice("合成情境 · "+mode+" "+Storage.Warning);
  }
  internal void Simulate(string state){
   busy=state=="連線中"||state=="回覆中";
   connectionFailed=state=="失敗";
   ready=state!="離線"&&state!="連線中"&&!connectionFailed;
   connection.Text="02b 左側欄修訂版 · 隔離預覽 · "+state;
   BusyControls(busy);
   switch(state){
    case "離線":Notice("模型尚未就緒，請按「重新連線」。");break;
    case "連線中":Notice("正在準備本機模型 · 可按停止");break;
    case "回覆中":Notice("正在回答 · 可按停止");break;
    case "停止":Notice("已停止，回覆未完成。");break;
    case "失敗":Notice("連線失敗，請按「重新連線」。");break;
    case "完成":Notice("模擬回覆完成，未執行工具。");break;
    default:Notice("隔離預覽 · 僅合成資料，未連線。");break;
   }
  }
  internal void VerifySelection(string id){ChatShell02a.Check(current.Id==id,"selected ID "+id.Substring(0,8));}
 }

 internal static class ChatShell02a {
  static int count;
  static Window win;
  static ChatWindow shell;
  static T Get<T>(string name) where T:FrameworkElement{return (T)win.FindName(name);}
  internal static void Check(bool ok,string label){
   if(!ok)throw new InvalidOperationException("FAIL "+label);
   Console.WriteLine("PASS "+label);count++;
  }
  static Window Panel(){
   var body=new StackPanel{Margin=new Thickness(12)};
   var controls=new Window{Owner=win,Title="02b 左側欄修訂版 · 隔離預覽 · 情境",Width=270,SizeToContent=SizeToContent.Height,
    WindowStartupLocation=WindowStartupLocation.Manual,Left=Math.Max(0,win.Left-280),Top=win.Top,
    Background=(Brush)win.FindResource("Canvas"),Content=body};
   foreach(var key in win.Resources.Keys.OfType<string>())if(win.Resources[key] is Brush)controls.Resources[key]=win.Resources[key];
   controls.Closing+=(s,e)=>{if(win.IsVisible){e.Cancel=true;controls.WindowState=WindowState.Minimized;}};
   Action<string,string[],Action<string>> group=(title,labels,action)=>{
    body.Children.Add(new TextBlock{Text=title,Foreground=(Brush)win.FindResource("Accent"),Margin=new Thickness(4,8,4,4)});
    var bar=new WrapPanel();body.Children.Add(bar);
    foreach(string label in labels){
     var b=new Button{Content=label,Margin=new Thickness(3),Style=(Style)win.FindResource(typeof(Button)),
      Background=(Brush)win.FindResource("Raised"),Foreground=(Brush)win.FindResource("Ink")};
     b.Click+=delegate{action(label);};bar.Children.Add(b);
    }
   };
   group("房間情境（重設合成資料）",new[]{"一般","無副室","主室異常","唯讀"},shell.Scenario);
   group("封存室刪除",new[]{"多間封存","刪除失敗","解除鎖定","空封存室"},s=>{
    if(s=="解除鎖定")shell.Unlock();else shell.Scenario(s);
   });
   group("模擬狀態",new[]{"就緒","離線","連線中","回覆中","停止","失敗","完成"},shell.Simulate);
   group("尺寸",new[]{"最小","預設","寬版"},s=>{
    win.Width=s=="最小"?430:s=="預設"?490:940;win.Height=s=="最小"?550:700;
    var area=SystemParameters.WorkArea;
    win.Left=Math.Max(area.Left,Math.Min(win.Left,area.Right-win.Width));
    controls.Left=Math.Max(area.Left,win.Left-controls.Width-10);
   });
   controls.Show();win.Activate();return controls;
  }
  static void Click(string id){
   var item=win.FindName(id) as MenuItem;
   if(item!=null){
    if(!item.IsEnabled)throw new Exception(id+" disabled");
    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));win.UpdateLayout();return;
   }
   var button=Get<Button>(id);
   if(!button.IsEnabled)throw new Exception(id+" disabled");
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));win.UpdateLayout();
  }
  static void KeyPress(FrameworkElement box,Key key){
   var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(box),0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
   box.RaiseEvent(e);win.UpdateLayout();
  }
  static void OpenDrawer(){
   Click("SidebarToggle");
   // Let the 150 ms WPF transition finish before checking physical hit targets.
   var frame=new DispatcherFrame();
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};
   timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
   timer.Start();Dispatcher.PushFrame(frame);
  }
  static bool Inside(FrameworkElement item){
   var p=item.TranslatePoint(new Point(),win);
   return item.IsVisible&&item.ActualWidth>0&&item.ActualHeight>0&&p.X>=0&&p.Y>=0&&p.X+item.ActualWidth<=win.ActualWidth+1&&p.Y+item.ActualHeight<=win.ActualHeight+1;
  }
  static void CheckInteraction(FrameworkElement entry){
   win.UpdateLayout();
   var center=entry.TranslatePoint(new Point(entry.ActualWidth/2,entry.ActualHeight/2),win);
   var hit=win.InputHitTest(center) as DependencyObject;
   Check(Inside(entry)&&hit!=null&&(entry==hit||entry.IsAncestorOf(hit))&&entry.Focus()&&entry.IsKeyboardFocused,"430x550 hit and focus "+entry.Name);
  }
  static Button Row(DesktopSessions.Row row,int column){
   win.UpdateLayout();
   var list=Get<ItemsControl>("RoomList");
   var presenter=list.ItemContainerGenerator.ContainerFromItem(row);
   var grid=(Grid)VisualTreeHelper.GetChild(presenter,0);
   return (Button)grid.Children[column];
  }
  static void Open(DesktopSessions.Row row,bool keyboard=false){
   if(keyboard){
    PressFocusedKey(Key.Tab);
    Check(Row(row,1).IsKeyboardFocused,"Tab reaches archive ellipsis");
    PressFocusedKey(Key.Enter);
   }else Row(row,1).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   win.UpdateLayout();
   Check(Get<ContextMenu>("RoomMenu").IsOpen&&Get<ContextMenu>("RoomMenu").Tag==row.Chat,"ellipsis targets "+row.ShortId);
  }
  static void PressFocusedKey(Key key){
   var source=(UIElement)Keyboard.FocusedElement;
   InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(source),Environment.TickCount,key){
    RoutedEvent=Keyboard.PreviewKeyDownEvent,Source=source
   });
   win.Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ApplicationIdle);
  }
  static void EscapeRoomMenu(){
   // IsOpen becomes false before the popup finishes closing. Don't reuse it until Closed.
   var menu=Get<ContextMenu>("RoomMenu");
   var frame=new DispatcherFrame();
   var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
   bool closed=false;
   RoutedEventHandler done=delegate{closed=true;frame.Continue=false;};
   timeout.Tick+=delegate{frame.Continue=false;};
   menu.Closed+=done;
   try{
    KeyPress(menu,Key.Escape);
    timeout.Start();
    if(!closed)Dispatcher.PushFrame(frame);
    if(!closed||menu.IsOpen)throw new InvalidOperationException("RoomMenu did not close after Escape");
   }finally{timeout.Stop();menu.Closed-=done;}
   win.Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ApplicationIdle);
  }
  static void TabToDelete(DesktopSessions.Row row){
   var menu=Get<ContextMenu>("RoomMenu");
   Check(menu.IsOpen&&menu.Tag==row.Chat&&Get<MenuItem>("RenameRoom").IsKeyboardFocused,"archive menu starts on rename");
   PressFocusedKey(Key.Tab);
   Check(Get<MenuItem>("ArchiveRoom").IsKeyboardFocused,"Tab reaches unarchive");
   PressFocusedKey(Key.Tab);
   Check(menu.IsOpen&&Get<MenuItem>("DeleteRoom").IsKeyboardFocused,"keyboard reaches archive delete");
  }
  static void Decide(DesktopSessions.Row row,bool accept,bool keyboard=false){
   Open(row,keyboard);
   if(keyboard)TabToDelete(row);
   var action=Get<MenuItem>("DeleteRoom");
   Check(action.IsVisible&&action.IsEnabled&&action.Header.ToString()=="刪除","archived danger action");
   bool inspected=false;
   win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
    var dialog=win.OwnedWindows.OfType<Window>().Single(x=>x.Title=="刪除封存副室");
    var body=(StackPanel)dialog.Content;
    var buttons=((StackPanel)body.Children[body.Children.Count-1]).Children.OfType<Button>().ToArray();
    var text=String.Join(" ",body.Children.OfType<TextBlock>().Select(x=>x.Text));
    var danger=win.Resources["Danger"];
    win.Resources["Danger"]=Brushes.Cyan;
    bool dynamicColor=buttons[1].Foreground==Brushes.Cyan;
    win.Resources["Danger"]=danger;
    inspected=dynamicColor&&buttons[0].IsCancel&&buttons[0].IsKeyboardFocused&&buttons[1].FocusVisualStyle!=null&&
     buttons[1].Content.ToString()=="永久刪除"&&buttons[1].Focus()&&dialog.ActualHeight<550&&dialog.ActualWidth<430&&
     ((TextBlock)body.Children.OfType<ScrollViewer>().Single().Content).Text==row.Title&&
     text.Contains(row.ShortId)&&text.Contains("無法復原")&&text.Contains("記憶候選")&&text.Contains("桌面共用");
    buttons[accept?1:0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(dialog.IsVisible)dialog.Close();
   }));
   if(keyboard)PressFocusedKey(Key.Enter);else Click("DeleteRoom");
   Check(inspected,"modal identity scope cancel focus and keyboard access");
  }
  static void PreviewDeletion(Button[] buttons){
   Action<string> scenario=label=>{
    buttons.Single(b=>(string)b.Content==label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    win.UpdateLayout();
   };
   scenario("空封存室");
   Check(!Get<Button>("RestoreRoom").IsEnabled,"empty fixture");
   scenario("刪除失敗");
   Click("RestoreRoom");
   var list=Get<ItemsControl>("RoomList");
   var row=(DesktopSessions.Row)list.Items[0];
   Decide(row,true);
   Check(list.Items.Count==3&&Get<TextBlock>("DrawerFeedback").Text.Contains("刪除失敗"),"preview lock");
   scenario("解除鎖定");
   shell.ForceArchivedCurrent(row.Chat);
   Decide(row,true);
   Check(list.Items.Count==2&&Get<ComboBox>("Sessions").SelectedIndex==0,"unlock retry and anomalous current returns to main");
   scenario("多間封存");
   var rooms=new DesktopSessions();
   var chat=rooms.Rows(true).First().Chat;
   var memory=new MemoryStore(Storage.Root);
   var note=new Message{Role="user",Text="記住：我偏好溫水"};
   Check(memory.Observe(note,chat.Id)==1,"seed live legacy memory");
   var stale=new DesktopSessions();
   rooms.Archive(chat,false);
   bool blocked=false;
   try{stale.DeleteArchived(stale.Chats.Single(c=>c.Id==chat.Id),memory);}catch(IOException){blocked=true;}
   Check(blocked&&memory.Snapshot().Explicit.Count==1,"stale archive rejected");
   rooms.Archive(chat,true);
   rooms.DeleteArchived(chat,memory);
   memory.SetEnabled(true);
   var saved=new MemoryStore(Storage.Root).Snapshot();
   Check(!saved.Explicit.Any()&&!saved.Seen.Contains(note.Id),"service cache cannot restore deleted explicit fact");
  }
  static void Deletion(){
   win.Width=430;win.Height=550;win.UpdateLayout();
   shell.Scenario("多間封存");win.UpdateLayout();
   if(!Get<Border>("Sidebar").IsVisible)OpenDrawer();
   var picker=Get<ComboBox>("Sessions");
   var list=Get<ItemsControl>("RoomList");
   var feedback=Get<TextBlock>("DrawerFeedback");
   var store=new DesktopSessions();
   var memory=new MemoryStore(Storage.Root);
   foreach(var r in store.Rows(false)){
    bool denied=false;
    try{store.DeleteArchived(r.Chat,memory);}catch(InvalidOperationException){denied=true;}
    Check(denied,"store rejects "+r.Caption);
    Open(list.Items.Cast<DesktopSessions.Row>().Single(x=>x.Chat.Id==r.Chat.Id));
    Check(!Get<MenuItem>("DeleteRoom").IsVisible,"no delete for active or main");
    EscapeRoomMenu();
   }
   picker.SelectedIndex=1;
   var selected=(Conversation)picker.SelectedValue;
   Get<TextBox>("Input").Text="保留草稿";
   Click("RestoreRoom");
   var row=list.Items.Cast<DesktopSessions.Row>().Single(r=>r.ShortId=="00000001");
   string id=row.Chat.Id;
   string path=Path.Combine(Storage.Root,"Chats",id+".json");
   var db=DesktopRecall.Open();
   var room=Guid.Parse(id);
   var other=Guid.Parse(selected.Id);
   db.ExtractDesktop(row.Chat);db.ExtractDesktop(selected);
   db.Append(room,RoomSource.DesktopUser,"合成測試訊息",false);
   db.GenerateSummary(room,1,1,_=>"合成測試摘要");
   var promoted=db.WriteNote(room,"交通",RecallKind.Preference,"我偏好搭火車");
   db.DecideRecall(db.PromoteRecall(promoted.Version).Version,true);
   db.WriteNote(room,"茶飲",RecallKind.Preference,"我偏好紅茶");
   db.WriteNote(room,"茶飲",RecallKind.Preference,"我偏好綠茶");
   db.WriteNote(Guid.Empty,"水果",RecallKind.Preference,"我偏好香蕉");
   var origin=db.WriteNote(other,"音樂",RecallKind.Preference,"我偏好古典樂");
   db.EditActive(origin.Version,"我偏好爵士樂");
   Storage.Save(row.Chat);
   var legacy=new MemoryDocument();
   foreach(string key in new[]{id,selected.Id,Guid.Empty.ToString("N")}){
    legacy.Facts.Add(new MemoryFact{Key="language",Text="偏好繁體中文",ConversationId=key});
    legacy.Pending.Add(new MemoryJob{ConversationId=key,Text="合成"});
   }
   Storage.Write(Path.Combine(Storage.Root,"auto-memory.json"),legacy);
   // Finish fixture I/O and process pending window activation before starting
   // the keyboard sequence. Nothing may refocus the row between Escape and Tab.
   win.Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ApplicationIdle);
   if(!win.IsActive)win.Activate();
   Check(win.IsActive,"archive keyboard window active");
   var entry=Row(row,0);
   entry.BringIntoView();
   Check(entry.Focus()&&entry.IsKeyboardFocused,"archive row receives focus");
   PressFocusedKey(Key.Apps);
   TabToDelete(row);
   EscapeRoomMenu();
   Check(entry.IsKeyboardFocused,"archive Escape returns to row");
   Decide(row,false,keyboard:true);
   Check(list.Items.Count==3&&File.Exists(path)&&shell.HasSavedDraft(id),"cancel keeps archive and draft");
   var snapshot=Directory.GetFiles(Storage.Root,"*",SearchOption.AllDirectories).ToDictionary(p=>p,p=>SecureFiles.HashFile(p));
   using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))Decide(row,true);
   Check(feedback.Text.Contains("刪除失敗")&&list.Items.Contains(row)&&shell.HasSavedDraft(id),"late failure keeps retry target");
   Check(snapshot.All(p=>File.Exists(p.Key)&&SecureFiles.HashFile(p.Key)==p.Value),"rollback restores all original bytes");
   Decide(row,true);
   shell.Simulate("就緒");
   Check(feedback.Text.Contains(row.Title)&&feedback.Text.Contains(row.ShortId)&&feedback.Text.Contains("已刪除"),"persistent feedback");
   Check(list.Items.Count==2&&!list.Items.Contains(row)&&picker.SelectedValue==selected&&Get<TextBox>("Input").Text=="保留草稿","live list and current room");
   Check(!shell.HasSavedDraft(id)&&!File.Exists(path)&&!File.Exists(path+".bak")&&new DesktopSessions().Chats.All(c=>c.Id!=id),"no room draft messages or chat backup after restart");
   Check(!Directory.GetFiles(DesktopRecall.DirectoryPath,id+".*").Any()&&db.ListRooms(false).All(x=>x.Id!=room),"removed summary segments and registration");
   var history=db.DesktopHistory();
   Check(history.All(r=>r.Room!=room)&&history.Count(r=>r.Scope==ContextScope.DesktopShared&&r.State==RecallState.Confirmed)==2,"removed local history and kept promoted and main shared");
   var active=history.Single(r=>r.Room==other&&r.State==RecallState.Confirmed);
   Check(active.Text=="我偏好爵士樂"&&history[active.Parent-1].Text=="我偏好古典樂"&&active.Replaces==active.Parent,"other room version links valid");
   var after=new MemoryStore(Storage.Root).Snapshot();
   Check(after.Facts.Count==2&&after.Pending.Count==2&&after.Facts.All(f=>f.ConversationId!=id),"legacy room scoped cleanup");
   for(int i=0;i<2;i++)
    Decide(list.Items.Cast<DesktopSessions.Row>().First(),true);
   Check(!Get<Button>("RestoreRoom").IsEnabled&&feedback.Text.Contains("封存室已空")&&list.Items.Count==picker.Items.Count,"last archive returns to chat list");
  }
  static void Smoke(){
   var picker=Get<ComboBox>("Sessions");
   var edit=Get<TextBox>("RoomName");
   var input=Get<TextBox>("Input");
   var result=Get<TextBlock>("ProgressText");
   var restore=Get<Button>("RestoreRoom");
   var archive=Get<MenuItem>("ArchiveRoom");
   var rename=Get<MenuItem>("RenameRoom");
   var home=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
   Check(win.IsVisible&&win.Title.Contains("02b 左側欄修訂版 · 隔離預覽")&&win.Width==490&&win.Height==700,"visible default window");
   Check(Storage.Root.StartsWith(home+"fixture-")&&SecureFiles.Home==Path.GetDirectoryName(Storage.Root),"synthetic roots");
   Check(new[]{"Header","Messages","MessagesScroll","ConnectionText","ProgressText","Input","RoomControls","TasksButton","ToolsButton","SettingsButton","PasteImageButton","DiaryQuestionButton","ImageDraft","StopButton","SendButton"}.All(id=>win.FindName(id)!=null),"named controls");
   Check(Get<Button>("RecallButton").Content.ToString()=="本室記憶","recall entry");
   var rows=picker.Items.Cast<DesktopSessions.Row>().ToArray();
   Check(rows.Length==5&&rows[0].IsMain&&rows[0].Label.Contains("固定")&&!archive.IsEnabled&&!rename.IsEnabled,"pinned protected main");
   Check(rows.Any(r=>r.Chat.Messages.Count==0)&&restore.IsEnabled,"empty and archived rooms");
   var pair=rows.Where(r=>r.Chat.Title=="週末研究").ToArray();
   Check(pair.Length==2&&pair[0].ShortId!=pair[1].ShortId,"same title distinct codes");
   var bar=Get<Border>("Sidebar");
   var search=Get<TextBox>("Search");
   var list=Get<ItemsControl>("RoomList");
   var menu=Get<ContextMenu>("RoomMenu");
   Click("SidebarToggle");
   Check(bar.IsVisible&&Get<Border>("Shade").IsVisible&&bar.HorizontalAlignment==HorizontalAlignment.Left,"left drawer");
   Open(rows[0]);Check(!rename.IsEnabled&&!archive.IsVisible,"protected menu");
   KeyPress(menu,Key.Escape);Check(!menu.IsOpen&&Row(rows[0],0).IsKeyboardFocused,"menu escape returns focus");
   Click("DrawerClose");
   Check(Grid.GetColumn(Get<Button>("SidebarToggle"))==0&&!Get<Border>("Shade").IsVisible&&((TranslateTransform)bar.RenderTransform).GetAnimationBaseValue(TranslateTransform.XProperty).Equals(-248d),"left drawer retracts");
   Click("SidebarToggle");
   var xaml=XDocument.Load(Path.Combine(home,"Chat.xaml"));
   Check(win.FindName("ChangeSide")==null&&!xaml.Descendants().Attributes("Content").Any(a=>a.Value=="移到左側"||a.Value=="移到右側"),"no side switch");
   var tools=Get<Button>("ToolsButton");
   var paste=Get<Button>("PasteImageButton");
   var image=Get<Button>("ImageButton");
   var labels=xaml.Descendants().Attributes("Content");
   Check(bar.IsAncestorOf(tools)&&tools.ActualWidth==restore.ActualWidth&&labels.Count(a=>a.Value=="工具")==1,"single full-width sidebar tool");
   Check(!bar.IsAncestorOf(paste)&&paste.Parent==image.Parent&&input.Parent==((FrameworkElement)image.Parent).Parent&&
    labels.Count(a=>a.Value=="貼上截圖")==1,"paste only beside image in composer");
   search.Text="週末";Check(list.Items.Count==2,"search name");
   search.Text="找不到";Check(list.Items.Count==0&&Get<TextBlock>("EmptyRooms").Text.Length>0,"search empty");
   search.Text=pair[1].ShortId;
   win.Width=840;win.UpdateLayout();
   Check(Inside(bar)&&bar.ActualWidth==248&&bar.HorizontalAlignment==HorizontalAlignment.Left&&!Get<Border>("Shade").IsVisible&&list.Items.Count==1&&list.Items[0]==pair[1],"left rail at 840 and code filter");
   var transcript=Get<ScrollViewer>("MessagesScroll");
   Get<StackPanel>("Messages").Children.Add(new Border{Height=1200});
   input.Text="跨界測試";search.Focus();
   win.UpdateLayout();transcript.ScrollToVerticalOffset(123);win.UpdateLayout();
   var feedback=result.Text;
   win.Width=839;win.UpdateLayout();
   Check(search.IsKeyboardFocused&&Get<Border>("Shade").IsVisible&&search.Text==pair[1].ShortId&&input.Text=="跨界測試","839 drawer retains focus, filter and draft");
   KeyPress(search,Key.Escape);
   Check(!Get<Border>("Shade").IsVisible&&Get<Button>("SidebarToggle").IsKeyboardFocused,"drawer escape returns to toggle");
   Click("SidebarToggle");
   win.Width=940;win.UpdateLayout();
   Check(transcript.VerticalOffset==123&&result.Text==feedback&&picker.SelectedIndex==0&&input.Text=="跨界測試"&&search.Text==pair[1].ShortId,"scroll and feedback survive layout changes");
   Check(bar.HorizontalAlignment==HorizontalAlignment.Left&&Inside(bar)&&picker.SelectedIndex==0,"left rail");
   Click("ClearSearch");Check(list.Items.Count==5&&picker.SelectedIndex==0,"clear keeps selection");
   var other=Row(pair[1],0);other.Focus();
   shell.Shift(true);KeyPress(other,Key.F10);shell.Shift(false);
   Check(menu.IsOpen&&menu.Tag==pair[1].Chat&&picker.SelectedIndex==0,"Shift+F10 on inactive row");
   KeyPress(menu,Key.Escape);
   KeyPress(other,Key.Apps);
   Check(menu.IsOpen&&menu.Tag==pair[1].Chat,"menu key");KeyPress(menu,Key.Escape);
   var mouse=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right){RoutedEvent=UIElement.PreviewMouseUpEvent};
   other.RaiseEvent(mouse);
   Check(menu.IsOpen&&menu.Tag==pair[1].Chat&&picker.SelectedIndex==0,"right click without selection");
   Click("RenameRoom");edit.Text="  ";KeyPress(edit,Key.Enter);
   Check(Get<TextBlock>("EditError").Text.Length>0&&result.Text.Contains("請輸入"),"inline and persistent blank error");
   KeyPress(edit,Key.Escape);
   Open(pair[1]);Click("RenameRoom");edit.Text="同名改名";KeyPress(edit,Key.Enter);
   Check(picker.SelectedIndex==0&&picker.Items.Cast<DesktopSessions.Row>().Single(r=>r.Chat==pair[1].Chat).Title=="同名改名"&&picker.Items.Cast<DesktopSessions.Row>().Single(r=>r.Chat==pair[0].Chat).Title=="週末研究","rename inactive duplicate by ID");
   Open(picker.Items.Cast<DesktopSessions.Row>().Single(r=>r.Chat==pair[1].Chat));Click("ArchiveRoom");
   Check(picker.SelectedIndex==0&&picker.Items.Cast<DesktopSessions.Row>().Any(r=>r.Chat==pair[0].Chat)&&!picker.Items.Cast<DesktopSessions.Row>().Any(r=>r.Chat==pair[1].Chat),"inactive duplicate archive by ID");
   Click("RestoreRoom");Open(list.Items.Cast<DesktopSessions.Row>().Single(r=>r.Chat==pair[1].Chat));Click("ArchiveRoom");
   rows=picker.Items.Cast<DesktopSessions.Row>().ToArray();
   pair=rows.Where(r=>r.Chat.Title=="週末研究").ToArray();
   input.Clear();Click("PasteImageButton");
   Check(rows[0].Summary.Contains("草稿"),"image draft badge");
   input.Text="main draft";
   foreach(var row in pair){
    Row(row,0).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));win.UpdateLayout();
    shell.VerifySelection(row.Chat.Id);
    Check(input.Text==""&&!input.CanUndo&&!Get<StackPanel>("ImageDraft").IsVisible,"draft isolation");
    input.Text=row.ShortId;
    Check(Get<TextBlock>("RoomCode").Text==row.ShortId,"collapsed code");
   }
   picker.SelectedIndex=0;Check(input.Text=="main draft"&&Get<StackPanel>("ImageDraft").IsVisible,"text and image draft restored");
   var longRow=rows.Single(r=>r.Chat.Title.Length==128);
   picker.SelectedValue=longRow.Chat;
   win.Width=430;win.Height=550;
   input.Text=new string('測',900);
   result.Text=new string('測',500);
   win.UpdateLayout();
   var code=Get<TextBlock>("RoomCode");
   var label=Get<TextBlock>("RoomTitle");
   Check(!ApplicationCommands.Paste.CanExecute(null,input),"preview blocks native paste");
   Check(Get<TextBlock>("RoomStatus").Text.Contains("主室置頂"),"main protection visible in secondary room");
   Check(Inside(code)&&Inside(label)&&code.Text==longRow.ShortId&&label.TextTrimming==TextTrimming.CharacterEllipsis&&picker.ToolTip.ToString().Contains(longRow.Chat.Id),"128 character title and full identity");
   shell.Simulate("離線");win.UpdateLayout();
   foreach(string id in new[]{"SidebarToggle","RecallButton","TasksButton","DiaryQuestionButton","ReconnectButton","ImageButton","SettingsButton","HideButton"}){
    var button=Get<Button>(id);
    var point=button.TranslatePoint(new Point(button.ActualWidth/2,button.ActualHeight/2),win);
    var hit=win.InputHitTest(point) as DependencyObject;
    Check(button.IsEnabled&&hit!=null&&(hit==button||button.IsAncestorOf(hit)),"430x550 hit "+id);
   }
   Check(!Get<Border>("Shade").IsVisible,"chat unobstructed");
   Check(new[]{"SendButton","StopButton","Input","SidebarToggle","RecallButton","TasksButton","DiaryQuestionButton","ReconnectButton","ImageButton","SettingsButton","HideButton","MessagesScroll","ResultScroll"}.All(id=>Inside(Get<FrameworkElement>(id))),"430x550 layout");
   result.Text=new string('測',500);win.UpdateLayout();
   Check(Get<ScrollViewer>("MessagesScroll").ActualHeight>50&&Get<ScrollViewer>("ResultScroll").ScrollableHeight>0,"bounded feedback and transcript");
   shell.PreviewSend();
   Check(input.Text.Length==900&&result.Text.Contains("重新連線")&&!Get<Button>("SendButton").IsEnabled,"offline draft retained");
   shell.Simulate("就緒");
   OpenDrawer();
   CheckInteraction(tools);
   CheckInteraction(restore);
   Click("ToolsButton");
   Check(!Get<Border>("Shade").IsVisible&&result.Text.Contains("未執行真實工具"),"isolated tools closes drawer");
   CheckInteraction(image);
   CheckInteraction(paste);
   Click("PasteImageButton");
   Check(!Get<Border>("Shade").IsVisible&&input.IsKeyboardFocused&&input.Text.Length==900&&picker.SelectedValue==longRow.Chat&&
    Inside(Get<StackPanel>("ImageDraft"))&&result.Text.Contains("合成截圖"),"composer paste retains current draft and focuses input");
   CheckInteraction(Get<Button>("RemoveImageButton"));
   CheckInteraction(input);
   CheckInteraction(Get<Button>("SendButton"));
   shell.Simulate("回覆中");
   CheckInteraction(Get<Button>("StopButton"));
   shell.Simulate("就緒");
   shell.Notice("背景更新");win.UpdateLayout();
   Check(Get<TextBlock>("RoomFeedback").Text.Contains("合成截圖"),"persistent synthetic paste result");
   Click("RemoveImageButton");
   Check(!Get<StackPanel>("ImageDraft").IsVisible,"remove synthetic image");
   Click("SidebarToggle");
   picker.Visibility=Visibility.Visible;win.UpdateLayout();
   win.Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ApplicationIdle);
   picker.IsDropDownOpen=true;win.UpdateLayout();
   var popup=(Popup)picker.Template.FindName("PART_Popup",picker);
   popup.Child.UpdateLayout();
   var container=(ComboBoxItem)picker.ItemContainerGenerator.ContainerFromItem(longRow);
   Check(popup.IsOpen&&container!=null&&container.IsSelected&&popup.Child.RenderSize.Width<=picker.ActualWidth+1,"popup width and selection");
   var presenter=(ContentPresenter)VisualTreeHelper.GetChild(container,0);
   Check(((FrameworkElement)picker.ItemTemplate.FindName("Check",presenter)).IsVisible&&((TextBlock)picker.ItemTemplate.FindName("Label",presenter)).Text.Contains(longRow.Chat.Title),"selected check and long label");
   picker.IsDropDownOpen=false;picker.Visibility=Visibility.Collapsed;
   Open(longRow);Click("RenameRoom");KeyPress(edit,Key.Escape);
   Check(!edit.IsVisible,"escape cancels rename");
   Open(longRow);Click("RenameRoom");edit.Text="修訂名稱";KeyPress(edit,Key.Enter);
   Check(result.Text.Contains("已改名")&&((DesktopSessions.Row)picker.SelectedItem).Label.Contains("修訂名稱"),"rename feedback");
   shell.Notice("背景任務狀態更新");win.UpdateLayout();
   Check(Get<TextBlock>("RoomFeedback").IsVisible&&Get<TextBlock>("RoomFeedback").Text.Contains("已改名"),"room result survives background status");
   Open((DesktopSessions.Row)picker.SelectedItem);Click("ArchiveRoom");
   Check(result.Text.Contains("草稿已保留")&&result.Text.Contains("已封存")&&picker.SelectedIndex==0&&input.Text=="main draft","archive returns to main");
   Click("RestoreRoom");
   var saved=list.Items.Cast<DesktopSessions.Row>().Single(r=>r.Chat==longRow.Chat);
   Check(saved.Summary.Contains("草稿"),"archived draft badge");
   Open(saved);Click("ArchiveRoom");
   Check(result.Text.Contains("已取消封存")&&picker.Items.Cast<DesktopSessions.Row>().Any(r=>r.Chat.Id==longRow.Chat.Id),"restore by ID");
   picker.SelectedValue=longRow.Chat;
   Check(input.Text.Length==900,"restore draft by ID");
   Click("NewButton");
   Check(result.Text.Contains("已建立")&&picker.SelectedIndex!=0&&input.Text=="","new room result");
   picker.SelectedIndex=-1;
   Check(result.Text.Contains("切換失敗")&&picker.SelectedIndex>0,"invalid selection retained");
   Check(ChatWindow.IsSendKey(Key.Enter,ModifierKeys.Control)&&!ChatWindow.IsSendKey(Key.ImeProcessed,ModifierKeys.Control)&&!ChatWindow.IsSendKey(Key.Enter,ModifierKeys.None),"send key and IME filter");
   foreach(string state in new[]{"離線","連線中","回覆中","停止","失敗","完成"}){
    shell.Simulate(state);win.UpdateLayout();
    bool running=state=="連線中"||state=="回覆中";
    Check(Get<Button>("ReconnectButton").IsVisible==(state=="離線"||state=="失敗"),"reconnect "+state);
    Check(tools.IsEnabled!=running&&paste.IsEnabled!=running&&picker.IsEnabled!=running&&Get<Button>("StopButton").IsEnabled==running&&result.Text.Length>0,"state "+state);
   }
   shell.Scenario("無副室");Check(picker.Items.Count==1&&!restore.IsEnabled,"no side rooms");
   shell.Scenario("主室異常");Check(picker.Visibility==Visibility.Visible&&!archive.IsEnabled&&Get<TextBlock>("RoomStatus").Text.Contains("異常"),"missing main protected");
   shell.Scenario("唯讀");picker.SelectedIndex=1;
   Check(!archive.IsEnabled&&!rename.IsEnabled&&!restore.IsEnabled,"read only");
   shell.Scenario("一般");picker.SelectedIndex=1;
   Click("SidebarToggle");Open((DesktopSessions.Row)picker.SelectedItem);Click("ArchiveRoom");
   Check(result.Text.Contains("已封存")&&picker.Items.Count==4,"single action after scenario resets");
   picker.SelectedIndex=1;
   using(File.Open(Path.Combine(Storage.Root,"DesktopSessions.json"),FileMode.Open,FileAccess.Read,FileShare.None)){
    Open((DesktopSessions.Row)picker.SelectedItem);Click("RenameRoom");edit.Text="不可寫入";KeyPress(edit,Key.Enter);
    Check(result.Text.Contains("儲存失敗")&&!((DesktopSessions.Row)picker.SelectedItem).Label.Contains("不可寫入"),"failed write retains original");
   }
  }
  [STAThread] public static int Main(string[] args){
   bool preview=args.Contains("--preview");
   try{
    using(var f=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Chat.xaml")))win=(Window)XamlReader.Load(f);
    shell=new ChatWindow(win);
    win.WindowStartupLocation=WindowStartupLocation.CenterScreen;
    if(!preview)win.ShowInTaskbar=false;
    win.Show();win.UpdateLayout();
    if(preview){
     Panel();win.Closed+=delegate{Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);};
     Dispatcher.Run();
    }else{
     var controls=Panel();
     Check(controls.IsVisible&&controls.Title.Contains("02b 左側欄修訂版 · 隔離預覽"),"scenario controls open");
     var buttons=((StackPanel)controls.Content).Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).ToArray();
     Check(buttons.Length==18,"all scenario buttons");
     buttons.Single(b=>(string)b.Content=="離線").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     Check(Get<TextBlock>("ConnectionText").Text.Contains("離線"),"scenario control wired");
     shell.Simulate("就緒");
     foreach(string size in new[]{"寬版","最小","預設"}){
      buttons.Single(b=>(string)b.Content==size).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      win.UpdateLayout();
      Check(win.ActualWidth==(size=="寬版"?940:size=="最小"?430:490)&&win.ActualHeight==(size=="最小"?550:700),"scenario size "+size);
     }
     Smoke();Deletion();PreviewDeletion(buttons);win.Close();Check(!win.IsVisible&&!controls.IsVisible,"closed");
     Console.WriteLine("PASS_COUNT="+count);
    }
    return 0;
   }catch(Exception e){
    for(;e!=null;e=e.InnerException)Console.Error.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);
    return 1;
   }
  }
 }
}
