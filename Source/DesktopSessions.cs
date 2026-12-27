using System;
using System.Collections.Generic;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WhaleDesk {
 // Presentation metadata only. Keep old conversation IDs, titles and timestamps intact.
 internal sealed partial class DesktopSessions {
  internal sealed class Preference {
   public string Name {get;set;}
   public bool Archived {get;set;}
  }
  internal sealed class Row : INotifyPropertyChanged {
   public Conversation Chat {get;set;}
   public bool IsMain {get{return Chat.IsMain;}}
   public string Identity {get{return Label+" · "+Chat.Id;}}
   public string Label {get;set;}
   public string Title {get;set;}
   public string Caption {get{return IsMain?Label:Title;}}
   public bool Current {get;private set;}
   public string Summary {get;private set;}
   internal void Mark(bool selected,bool draft){
    string summary=(selected?"✓ ":"")+(IsMain?"主室":ShortId)+(draft?" · 草稿":"");
    if(Summary==summary)return;
    Current=selected;Summary=summary;
    var changed=PropertyChanged;
    if(changed!=null)changed(this,new PropertyChangedEventArgs(""));
   }
   public string Detail {get;private set;}
   public event PropertyChangedEventHandler PropertyChanged;
   internal void RefreshDetail(string detail) {
    if(Detail==detail)return;
    Detail=detail;
    var changed=PropertyChanged;
    if(changed!=null)changed(this,new PropertyChangedEventArgs("Detail"));
   }
   public string ShortId {get;set;}
  }
  readonly string path=Path.Combine(Storage.Root,"DesktopSessions.json");
  Dictionary<string,Preference> preferences=new Dictionary<string,Preference>();
  internal readonly Conversation Main;
  internal readonly List<Conversation> Chats;
  internal bool ReadOnly {get;private set;}

  internal DesktopSessions() {
   Chats=Storage.LoadChats();
   var mains=Chats.Where(c=>c.IsMain).ToArray();
   Main=mains.FirstOrDefault();
   string id=Guid.Empty.ToString("N");
   // Never overwrite a damaged main or guess which duplicate is authoritative.
   if(mains.Length>1 || (Main==null && File.Exists(Path.Combine(Storage.Root,"Chats",id+".json")))) {
    Chats.RemoveAll(c=>c.IsMain);
    Main=null;
    Storage.Warning="主聊天室資料異常，已保留原檔，暫停使用主聊天室。";
   } else if(Main==null) {
    Main=new Conversation{Id=id,Title="主聊天室"};
    Chats.Insert(0,Main);
   }
   try {
    if(File.Exists(path)) {
     var saved=SecureFiles.Load<Dictionary<string,Preference>>(path);
     if(saved==null || saved.Values.Any(v=>v==null))throw new InvalidDataException();
     preferences=saved;
    }
   } catch(IOException) { Disable(); }
     catch(UnauthorizedAccessException) { Disable(); }
     catch(ArgumentException) { Disable(); }
     catch(InvalidOperationException) { Disable(); }
  }
  void Disable(){ReadOnly=true;Storage.Warning="聊天室管理設定無法讀取，暫停改名與封存。";}
  Preference Get(Conversation c) {
   Preference p;
   return !c.IsMain && preferences.TryGetValue(c.Id,out p)?p:new Preference();
  }
  internal string Name(Conversation c){return c.IsMain?"主聊天室":Get(c).Name??c.Title;}
  internal string MobileName(Conversation c){return c.IsMain?"主聊天室":Get(c).Name??("副室 "+c.Id.Substring(0,8));}
  internal bool Archived(Conversation c){return Get(c).Archived;}
  // Legacy chats have no creation field. Cache file metadata across UI refreshes.
  readonly Dictionary<string,DateTime> created=new Dictionary<string,DateTime>();
  string Timestamp(Conversation c) {
   DateTime time;
   if(!created.TryGetValue(c.Id,out time)) {
    string path=Path.Combine(Storage.Root,"Chats",c.Id+".json");
    try {
     if(File.Exists(path)) {
      time=File.GetCreationTime(path);
      if(time.Year>1601)created[c.Id]=time;
     }
    } catch(IOException) {} catch(UnauthorizedAccessException) {}
   }
   if(c.IsMain && c.Messages.Count==0 && time.Year<=1601)return "尚未開始";
   return time.Year>1601?"建檔 "+time.ToString("yyyy/MM/dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)
    :"更新 "+c.Updated.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  }
  string Detail(Conversation c,bool archived) {
   return (archived?"已封存  ·  ":"")+(c.Messages.Count==0?"空白":c.Messages.Count+" 則")+"  ·  "+Timestamp(c);
  }
  // Background tasks can append messages without changing the current selection.
  void Opened(object sender,EventArgs args) {
   foreach(Row row in ((ComboBox)sender).Items)row.RefreshDetail(Detail(row.Chat,false));
  }
  internal IEnumerable<Row> Rows(bool archived) {
   foreach(var c in Chats.Where(c=>Archived(c)==archived).OrderByDescending(c=>c.IsMain)) {
    string name=(Name(c)??"").Replace('\r',' ').Replace('\n',' ').Trim();
    var row=new Row {
     Chat=c,Title=c.IsMain?"主聊天室":name.Length==0?"新的對話":name,Label=c.IsMain?"主聊天室  ·  固定":"副室  ·  "+(name.Length==0?"新的對話":name),
     ShortId=c.IsMain?"":c.Id.Substring(0,8)
    };
    row.RefreshDetail(Detail(c,archived));
    yield return row;
   }
  }
  void Change(Conversation c,Preference next) {
   if(c.IsMain || ReadOnly || !Chats.Contains(c))throw new InvalidOperationException();
   var updated=new Dictionary<string,Preference>(preferences);
   updated[c.Id]=next;
   SecureFiles.NoLinks(path);
   Storage.Write(path,updated);
   preferences=updated;
  }
  internal void Rename(Conversation c,string name) {
   if(String.IsNullOrWhiteSpace(name)||name.Length>128)throw new ArgumentException();
   Change(c,new Preference{Name=name.Trim(),Archived=Archived(c)});
  }
  internal void Archive(Conversation c,bool value) {
   if(value && Main==null)throw new InvalidOperationException();
   Change(c,new Preference{Name=Get(c).Name,Archived=value});
  }
  internal void Bind(Window window,Conversation current) {
   var picker=(ComboBox)window.FindName("Sessions");
   picker.DropDownOpened-=Opened;
   picker.DropDownOpened+=Opened;
   picker.Visibility=Main==null?Visibility.Visible:Visibility.Collapsed;
   picker.ItemsSource=Rows(false).ToArray();
   picker.SelectedValue=current;
   Controls(window,current);
  }
  internal void Controls(Window window,Conversation current) {
   var menu=(ContextMenu)window.FindName("RoomMenu");
   if(menu==null){
    menu=new ContextMenu();
    window.RegisterName("RoomMenu",menu);
    foreach(string key in new[]{"RenameRoom","ArchiveRoom","DeleteRoom"}){
     var item=new MenuItem{Style=(Style)window.FindResource("RoomAction")};
     if(key=="DeleteRoom"){
      menu.Items.Add(new Separator());
      item.Header="刪除";
      item.SetResourceReference(Control.ForegroundProperty,"Danger");
     }
     window.RegisterName(key,item);
     menu.Items.Add(item);
    }
   }
   // A background refresh must never retarget an open menu.
   if(!menu.IsOpen)ConfigureMenu(menu,current);
   ((Button)window.FindName("RestoreRoom")).IsEnabled=Chats.Any(Archived);
   ((TextBlock)window.FindName("RoomStatus")).Text=Main==null?"主室異常 · 已停用":
    (ReadOnly?"房間管理唯讀\n":"")+"主室置頂 · 不可改名或封存";
  }
  internal void ConfigureMenu(ContextMenu menu,Conversation current){
   var rename=(MenuItem)menu.Items[0];
   var archive=(MenuItem)menu.Items[1];
   var delete=(MenuItem)menu.Items[3];
   delete.IsEnabled=Archived(current)&&!ReadOnly;
   delete.Visibility=((Separator)menu.Items[2]).Visibility=Archived(current)?Visibility.Visible:Visibility.Collapsed;
   menu.Tag=current;
   rename.Header=current.IsMain?"主聊天室固定，不可改名或封存":"改名";
   rename.IsEnabled=!current.IsMain&&!ReadOnly;
   archive.Header=Archived(current)?"取消封存":"封存";
   archive.Visibility=current.IsMain?Visibility.Collapsed:Visibility.Visible;
   archive.IsEnabled=!current.IsMain&&!ReadOnly&&(Archived(current)||Main!=null);
  }
 }

 public partial class ChatWindow {
  DesktopSessions rooms;
  sealed class Draft {
   internal string Text,ImageId;
  }
  readonly Dictionary<string,Draft> drafts=new Dictionary<string,Draft>();
  void SwitchConversation(Conversation value){
   if(current==value)return;
   CloseQuestion();
   if(current!=null){
    if(HasDraft(current))drafts[current.Id]=new Draft{Text=input.Text,ImageId=draftImage};
    else drafts.Remove(current.Id);
   }
   Find<TextBlock>("DrawerFeedback").Text=Find<TextBlock>("RoomFeedback").Text="";
   current=value;
   Draft draft;
   drafts.TryGetValue(value.Id,out draft);
   draftImage=draft==null?null:draft.ImageId;
   // Discard undo history so Ctrl+Z cannot expose text from a different room.
   input.IsUndoEnabled=false;
   try{input.Text=draft==null?"":draft.Text;input.CaretIndex=input.Text.Length;}
   finally{input.IsUndoEnabled=true;}
   RefreshImageDraft();
  }
  void SelectRoom(object sender,SelectionChangedEventArgs e){
   if(selecting || sessions.SelectedValue==current)return;
   var next=sessions.SelectedValue as Conversation;
   if(busy || preparingImage || next==null || !chats.Contains(next) || rooms.Archived(next)){
    RefreshSessions();
    RoomNotice("切換失敗，請等目前操作結束，再從清單重新選取。");
    return;
   }
   var previous=current;
   string image=draftImage;
   try{
    SwitchConversation(next);
    rooms.Controls(Window,current);
    MarkRooms();
    Render();
    RoomNotice(current.IsMain?"已切換至主聊天室。":"已切換至副室 "+current.Id.Substring(0,8)+"。");
   }catch(Exception){
    SwitchConversation(previous);
    draftImage=image;RefreshImageDraft();
    RefreshSessions();Render();
    RoomNotice("切換失敗，已回原室。請檢查聊天室資料後重試。");
   }
  }
  void RefreshSessions() {
   selecting=true;
   try {
    rooms.Bind(Window,current);
    archivedRows=rooms.Rows(true).ToArray();
    FilterRooms();
   }
   finally {selecting=false;}
  }
  void SetupRooms() {
   BindRooms();
   Find<Button>("RecallButton").Click+=delegate {
    if(busy || preparingImage || rooms.ReadOnly || rooms.Archived(current)){Notice("請在聊天室可用且回覆完成後開啟記憶。");return;}
    try { new RecallWindow(current,rooms.Chats).ShowDialogWithOwner(Window); }
    catch(Exception){Notice("無法開啟長期記憶，請檢查儲存區。");}
   };
  }
  void LoadRooms(){
   editing=null;archivedView=false;
   Find<StackPanel>("Editor").Visibility=Visibility.Collapsed;
   Find<TextBlock>("DrawerFeedback").Text=Find<TextBlock>("RoomFeedback").Text="";
   rooms=new DesktopSessions();
   chats=rooms.Chats;
   current=rooms.Main ?? chats.FirstOrDefault(c=>!rooms.Archived(c));
   if(current==null){current=new Conversation();chats.Add(current);}
   RefreshSessions();
  }
  DesktopSessions.Row[] archivedRows;
  bool drawer,wide,archivedView;
  Conversation editing;
  Button origin;
  ItemsControl list;
  TextBox search;
  ContextMenu roomMenu;
  static Visibility ShowIf(bool visible){return visible?Visibility.Visible:Visibility.Collapsed;}
  void LayoutSidebar(bool slide){
   var bar=Find<Border>("Sidebar");
   var toggle=Find<Button>("SidebarToggle");
   var body=Find<Grid>("ChatBody");
   var move=(TranslateTransform)bar.RenderTransform;
   double edge=-bar.Width;
   double from=bar.IsVisible?move.X:edge;
   move.BeginAnimation(TranslateTransform.XProperty,null);
   toggle.Visibility=Find<Button>("DrawerClose").Visibility=ShowIf(!wide);
   body.Margin=new Thickness(16+(wide?bar.Width:0),12,16,16);
   Find<Border>("Shade").Visibility=ShowIf(drawer);
   KeyboardNavigation.SetTabNavigation(bar,drawer?KeyboardNavigationMode.Cycle:KeyboardNavigationMode.Continue);
   KeyboardNavigation.SetTabNavigation(body,drawer?KeyboardNavigationMode.None:KeyboardNavigationMode.Continue);
   body.IsHitTestVisible=!drawer;
   bar.IsHitTestVisible=wide||drawer;
   bar.Visibility=ShowIf(wide||drawer||slide);
   move.X=wide||drawer?0:edge;
   if(slide&&SystemParameters.ClientAreaAnimation){
    var motion=new DoubleAnimation(from,move.X,TimeSpan.FromMilliseconds(150)){
     EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
    motion.Completed+=delegate{if(!wide&&!drawer)bar.Visibility=Visibility.Collapsed;};
    move.BeginAnimation(TranslateTransform.XProperty,motion);
   }else bar.Visibility=ShowIf(wide||drawer);
  }
  void SetDrawer(bool open){
   if(wide||drawer==open)return;
   drawer=open;
   LayoutSidebar(true);
   if(open){
    if(editing!=null)Find<TextBox>("RoomName").Focus();else search.Focus();
   }else Find<Button>("SidebarToggle").Focus();
  }
  bool HasDraft(Conversation chat){
   return chat==current?(input.Text.Length>0||!String.IsNullOrEmpty(draftImage)):drafts.ContainsKey(chat.Id);
  }
  void MarkRooms(){
   foreach(DesktopSessions.Row row in list.Items)row.Mark(row.Chat==sessions.SelectedValue,HasDraft(row.Chat));
  }
  void FilterRooms(){
   if(list==null||rooms==null)return;
   var archived=archivedRows;
   if(archived.Length==0)archivedView=false;
   var restore=Find<Button>("RestoreRoom");
   restore.Content=archivedView?"← 返回聊天室":"封存室  ·  "+archived.Length;
   string query=search.Text.Trim();
   // Project the same picker rows without filtering its selection.
   var source=archivedView?archived:sessions.Items.Cast<DesktopSessions.Row>();
   list.ItemsSource=source.Where(r=>r.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||
    r.ShortId.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
   Find<TextBlock>("EmptyRooms").Text=list.Items.Count==0?"找不到符合的聊天室":"";
   MarkRooms();
  }
  void OpenRoomMenu(Button button){
   var row=button.DataContext as DesktopSessions.Row;
   if(row==null||busy||preparingImage)return;
   if(editing!=null)CloseEditor();
   origin=(Button)((Grid)button.Parent).Children[0];
   rooms.ConfigureMenu(roomMenu,row.Chat);
   roomMenu.PlacementTarget=button;
   roomMenu.Placement=PlacementMode.Bottom;
   roomMenu.IsOpen=true;
  }
  static Button RowButton(object source){
   var node=source as DependencyObject;
   while(node is Visual && !(node is Button))node=VisualTreeHelper.GetParent(node);
   return node as Button;
  }
  void CloseEditor(){
   editing=null;
   Find<StackPanel>("Editor").Visibility=Visibility.Collapsed;
   if(origin==null||!origin.Focus())search.Focus();
  }
  Func<ModifierKeys> menuModifiers=()=>Keyboard.Modifiers;
  void BindRooms(){
   list=Find<ItemsControl>("RoomList");
   search=Find<TextBox>("Search");
   LoadRooms();
   roomMenu=Find<ContextMenu>("RoomMenu");
   roomMenu.Resources.MergedDictionaries.Add(Window.Resources);
   roomMenu.SetResourceReference(Control.BackgroundProperty,"Surface");
   roomMenu.SetResourceReference(Control.ForegroundProperty,"Ink");
   Find<MenuItem>("DeleteRoom").Click+=delegate{DeleteRoom();};
   var name=Find<TextBox>("RoomName");
   var error=Find<TextBlock>("EditError");
   Window.SizeChanged+=delegate{
    bool next=Window.ActualWidth>=840;
    if(next==wide)return;
    bool keepOpen=Find<Border>("Sidebar").IsKeyboardFocusWithin;
    wide=next;drawer=!wide&&keepOpen;
    LayoutSidebar(false);
    if(keepOpen&&!Find<Border>("Sidebar").IsKeyboardFocusWithin)search.Focus();
   };
   LayoutSidebar(false);
   Find<Button>("SidebarToggle").Click+=delegate{SetDrawer(true);};
   Find<Button>("DrawerClose").Click+=delegate{SetDrawer(false);};
   Find<Border>("Shade").MouseLeftButtonDown+=(s,e)=>{e.Handled=true;SetDrawer(false);};
   search.TextChanged+=delegate{FilterRooms();};
   Find<Button>("ClearSearch").Click+=delegate{search.Clear();search.Focus();};
   Find<Button>("RestoreRoom").Click+=delegate{archivedView=!archivedView;FilterRooms();};
   Action markDraft=delegate{
    var row=sessions.SelectedItem as DesktopSessions.Row;
    if(row!=null&&row.Chat==current)row.Mark(true,HasDraft(current));
   };
   input.TextChanged+=delegate{markDraft();};
   Find<StackPanel>("ImageDraft").IsVisibleChanged+=delegate{markDraft();};
   list.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>{
    var button=e.OriginalSource as Button;
    if(button==null||busy||preparingImage)return;
    if((string)button.Tag=="More"||archivedView){OpenRoomMenu(button);return;}
    var chat=((DesktopSessions.Row)button.DataContext).Chat;
    sessions.SelectedValue=chat;
    if(current==chat){
     if(editing!=null)CloseEditor();
     SetDrawer(false);input.Focus();
    }
   }));
   list.PreviewMouseUp+=(s,e)=>{
    if(e.ChangedButton!=MouseButton.Right)return;
    var b=RowButton(e.OriginalSource);
    if(b!=null&&b.DataContext is DesktopSessions.Row){e.Handled=true;OpenRoomMenu(b);}
   };
   list.PreviewKeyDown+=(s,e)=>{
    var b=RowButton(e.OriginalSource);
    if(b!=null&&b.DataContext is DesktopSessions.Row&&MenuKey(e.Key==Key.System?e.SystemKey:e.Key,menuModifiers())){
     e.Handled=true;OpenRoomMenu(b);
    }
   };
   roomMenu.Opened+=delegate{
    var first=roomMenu.Items.OfType<MenuItem>().FirstOrDefault(i=>i.IsEnabled&&i.IsVisible);
    if(first!=null)first.Focus();
   };
   roomMenu.PreviewKeyDown+=(s,e)=>{
    if(e.Key==Key.Escape){e.Handled=true;roomMenu.IsOpen=false;origin.Focus();}
   };
   roomMenu.Closed+=delegate{if(editing==null&&origin!=null&&origin.IsVisible)origin.Focus();};
   Window.PreviewKeyDown+=(s,e)=>{
    if(e.Key!=Key.Escape||sessions.IsDropDownOpen)return;
    if(editing!=null){e.Handled=true;CloseEditor();}
    else if(drawer){e.Handled=true;SetDrawer(false);}
   };
   Find<MenuItem>("RenameRoom").Click+=delegate{
    editing=(Conversation)roomMenu.Tag;
    roomMenu.IsOpen=false;
    Find<TextBlock>("EditLabel").Text="改名 "+editing.Id.Substring(0,8)+" · Enter 儲存 / Esc 取消";
    error.Text="";
    name.Text=rooms.Name(editing);
    Find<StackPanel>("Editor").Visibility=Visibility.Visible;
    name.Focus();name.SelectAll();
   };
   name.PreviewKeyDown+=(s,e)=>{
    if(e.Key!=Key.Enter||editing==null)return;
    e.Handled=true;
    if(String.IsNullOrWhiteSpace(name.Text)){error.Text="請輸入副室名稱。";RoomNotice(error.Text);return;}
    if(UpdateRoom(()=>rooms.Rename(editing,name.Text),"已改名 · 副室 "+editing.Id.Substring(0,8)))CloseEditor();
   };
   Find<MenuItem>("ArchiveRoom").Click+=delegate{
    var target=(Conversation)roomMenu.Tag;
    bool restore=rooms.Archived(target);
    roomMenu.IsOpen=false;
    string code=target.Id.Substring(0,8);
    string result=restore?"已取消封存 · 副室 "+code+"，可從清單切換。":
     "已封存副室 "+code+(target==current?"，已回主聊天室。":"。")+(HasDraft(target)?"草稿已保留。":"");
    if(UpdateRoom(()=>rooms.Archive(target,!restore),result)){
     if(editing==target)CloseEditor();
     if(restore){archivedView=false;FilterRooms();}
     search.Focus();
    }
   };
  }
  bool ConfirmDeletion(string title,string code){
   var dialog=new Window{Owner=Window,Title="刪除封存副室",Width=384,SizeToContent=SizeToContent.Height,
    ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,
    ShowInTaskbar=false,FontFamily=Window.FontFamily,FontSize=14};
   dialog.Resources.MergedDictionaries.Add(Window.Resources);
   dialog.SetResourceReference(Control.BackgroundProperty,"Surface");
   var panel=new StackPanel{Margin=new Thickness(20)};
   dialog.Content=panel;
   Action<string,string> label=(text,brush)=>{
    var line=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
    line.SetResourceReference(TextBlock.ForegroundProperty,brush);
    panel.Children.Add(line);
   };
   label("封存副室  ·  "+code,"Accent");
   var name=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold};
   name.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
   panel.Children.Add(new ScrollViewer{Content=name,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
    MaxHeight=104,Margin=new Thickness(0,0,0,14)});
   label("永久刪除後無法復原。","Danger");
   label("將刪除房間紀錄、訊息、草稿、本室記憶候選、已生效的本室記憶、歷史版本與本室摘要。","Ink");
   label("保留其他房間、桌面共用記憶、圖片檔、任務與執行紀錄、日記及獨立備份。記憶版本編號可能調整。","Muted");
   var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
   var cancel=new Button{Content="取消",IsCancel=true,MinWidth=78,Margin=new Thickness(4)};
   var confirm=new Button{Content="永久刪除",Margin=new Thickness(8,4,4,4)};
   confirm.SetResourceReference(Control.ForegroundProperty,"Danger");
   confirm.SetResourceReference(Control.BorderBrushProperty,"Danger");
   actions.Children.Add(cancel);actions.Children.Add(confirm);panel.Children.Add(actions);
   dialog.Loaded+=delegate{cancel.Focus();};
   confirm.Click+=delegate{dialog.DialogResult=true;};
   return dialog.ShowDialog()==true;
  }
  void DeleteRoom(){
   var target=roomMenu.Tag as Conversation;
   roomMenu.IsOpen=false;
   var row=archivedRows.FirstOrDefault(r=>r.Chat==target);
   if(!archivedView||row==null||rooms.ReadOnly||!rooms.Archived(target)||busy||preparingImage)return;
   if(!ConfirmDeletion(row.Title,row.ShortId))return;
   if(busy||preparingImage||target==current&&rooms.Main==null){
    RoomNotice("目前無法刪除，請檢查主室與聊天狀態後重試。");return;
   }
   string identity=row.ShortId+" · "+SecureFiles.Clip(row.Title,24)+(row.Title.Length>24?"…":"");
   try{rooms.DeleteArchived(target,host==null?new MemoryStore(Storage.Root):host.Memory.Store);}
   catch(AggregateException){RoomNotice("刪除失敗且無法完整還原，請先檢查資料 · "+identity);return;}
   catch(Exception){RoomNotice("刪除失敗 · "+identity+"，請檢查檔案與權限後重試。");return;}
   if(current==target){SwitchConversation(rooms.Main);Render();}
   drafts.Remove(target.Id);
   roomMenu.Tag=null;roomMenu.PlacementTarget=null;origin=null;
   if(rooms.Chats.All(c=>!rooms.Archived(c)))search.Clear();
   RefreshSessions();
   RoomNotice("已刪除副室 "+identity+(archivedRows.Length==0?" · 封存室已空":""));
   search.Focus();
  }
  internal static bool MenuKey(Key key,ModifierKeys modifiers){
   return key==Key.Apps||(key==Key.F10&&modifiers==ModifierKeys.Shift);
  }
  bool UpdateRoom(Action update,string result) {
   if(busy||preparingImage){RoomNotice("請等目前操作結束後再試。");return false;}
   try {update();}
   catch(Exception){RoomNotice("聊天室設定儲存失敗，請檢查寫入權限後重試。");return false;}
   if(rooms.Archived(current)){
    SwitchConversation(rooms.Main);Render();
   }
   RefreshSessions();
   RoomNotice(result);
   return true;
  }
 }

}
