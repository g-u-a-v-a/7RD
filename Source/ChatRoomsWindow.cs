using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class ChatRoomsWindow {
  const int Page = 32;
  readonly ChatRoomStore store;
  readonly Dictionary<Guid,string> drafts = new Dictionary<Guid,string>();
  readonly ScrollViewer scroll;
  readonly StackPanel messages;
  readonly TextBox draft, name;
  internal readonly Window Window;
  RoomInfo current;
  Guid requested;
  long first;
  bool creating;

  T Get<T>(string key) where T:FrameworkElement { return (T)Window.FindName(key); }
  Button Btn(string key) { return Get<Button>(key); }
  void Show(string key,bool visible) {
   Get<FrameworkElement>(key).Visibility=visible ? Visibility.Visible : Visibility.Collapsed;
  }
  internal ChatRoomsWindow(ChatRoomStore storage) {
   store=storage;
   using(var stream=typeof(ChatRoomsWindow).Assembly.GetManifestResourceStream("ChatRooms.xaml"))
    Window=(Window)XamlReader.Load(stream);
   draft=Get<TextBox>("Draft");
   name=Get<TextBox>("RoomName");
   scroll=Get<ScrollViewer>("Scroll");
   messages=Get<StackPanel>("Messages");
   Btn("Create").Click+=delegate { Edit(true); };
   Btn("Rename").Click+=delegate { Edit(false); };
   Btn("Cancel").Click+=delegate { Show("Editor",false); };
   Btn("Save").Click+=delegate { Run(SaveName); };
   Btn("Archive").Click+=delegate {
    Run(delegate {
     store.Archive(current.Id,!current.Archived);
     Refresh(current.Id);
    });
   };
   Btn("Reload").Click+=delegate { Refresh(requested); };
   Btn("Send").Click+=delegate { Run(Append); };
   Btn("Earlier").Click+=delegate { Earlier(); };
   scroll.ScrollChanged+=(sender,e)=>{
    if(e.OriginalSource==scroll && e.VerticalChange<0 && e.VerticalOffset==0 && e.ExtentHeightChange==0) {
     // Measure the new extent after WPF has finished the current scroll event.
     var room=current;
     scroll.Dispatcher.BeginInvoke(new Action(delegate {
      if(room==current && scroll.VerticalOffset==0) Earlier();
     }),System.Windows.Threading.DispatcherPriority.Background);
    }
   };
   Window.Closed+=delegate { drafts.Clear(); draft.Clear(); };
   Refresh(Guid.Empty);
  }

  void Run(Action action) {
   Show("Warning",false);
   try { action(); }
   catch(InvalidDataException) { Warn("聊天室資料損壞，無法讀取。"); }
   catch(IOException) { Warn("儲存區忙碌或無法存取，請稍後再試。"); }
   catch(ArgumentException) { Warn("請檢查名稱（1–128 字元）或訊息（1–32,768 字元）的長度。"); }
   catch(Exception e) {
    if(e is OutOfMemoryException) throw;
    Warn("無法完成操作，請重新載入聊天室。");
   }
  }
  void Warn(string text) {
   Get<TextBlock>("Error").Text=text;
   Show("Warning",true);
  }
  void Edit(bool create) {
   creating=create;
   name.Text=create ? "" : current.Name;
   Btn("Save").Content=create ? "建立" : "儲存名稱";
   Show("Editor",true);
   name.Focus();
   name.SelectAll();
  }
  void SaveName() {
   Guid id;
   if(creating) id=store.Create(name.Text);
   else { id=current.Id; store.Rename(id,name.Text); }
   Refresh(id);
  }

  void Refresh(Guid id) {
   if(current!=null && draft.IsEnabled) {
    if(draft.Text.Length==0) drafts.Remove(current.Id);
    else drafts[current.Id]=draft.Text;
   }
   requested=id;
   current=null;
   draft.Clear();
   messages.Children.Clear();
   Get<TextBlock>("Heading").Text="";
   Show("Editor",false);
   Show("Earlier",false);
   Controls(false);
   Run(delegate {
    var active=store.ListRooms(false);
    var archived=store.ListRooms(true);
    current=active.Concat(archived).First(r=>r.Id==id);
    Group("Main",active.Where(r=>r.IsMain));
    Group("Active",active.Where(r=>!r.IsMain));
    Group("Archived",archived);
    Get<TextBlock>("Heading").Text=current.Name;
    Controls(false);
    var recent=store.Recent(id,Page);
    foreach(var item in recent) messages.Children.Add(Row(item));
    first=recent.Length==0 ? 0 : recent[0].Sequence;
    Show("Earlier",first>1);
    Controls(true);
    if(!current.Archived && drafts.ContainsKey(id)) draft.Text=drafts[id];
    draft.CaretIndex=draft.Text.Length;
    scroll.ScrollToEnd();
   });
  }
  void Controls(bool loaded) {
   Show("Rename",current!=null && !current.IsMain);
   Show("Archive",current!=null && !current.IsMain);
   bool archived=current!=null && current.Archived;
   Btn("Archive").Content=archived ? "取消封存" : "封存";
   draft.IsEnabled=Btn("Send").IsEnabled=loaded && !archived;
   Get<TextBlock>("Hint").Text=archived ? "已封存 · 僅供檢視，取消封存後才能追加訊息。"
    : !loaded ? "請重新載入或選擇其他聊天室。"
    : (messages.Children.Count==0 ? "尚無訊息 · " : "")+"草稿只保留到關閉視窗 · 追加後寫入測試目錄";
  }
  void Group(string key,IEnumerable<RoomInfo> rooms) {
   var panel=Get<StackPanel>(key);
   panel.Children.Clear();
   foreach(var r in rooms) {
    Guid id=r.Id;
    var button=new Button { Tag=id, Margin=new Thickness(0,6,0,0),
     ToolTip=r.Name+" · "+id.ToString("N").Substring(0,8),
     Content=new TextBlock { Text=r.Name, TextTrimming=TextTrimming.CharacterEllipsis } };
    if(id==current.Id) button.Background=BrushOf("#61567B");
    button.Click+=delegate { Refresh(id); };
    panel.Children.Add(button);
   }
  }
  static Brush BrushOf(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
  static Border Row(RoomMessage item) {
   var panel=new StackPanel();
   panel.Children.Add(new TextBlock { Text="#"+item.Sequence+"   ·   "+
    (item.Source==RoomSource.DesktopUser ? "桌面使用者" : "桌面助手"),
    FontSize=12, Foreground=BrushOf("#E5CD9F") });
   panel.Children.Add(new TextBlock { Text=item.Text, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,5,0,0) });
   return new Border { Tag=item.Sequence, Child=panel, Background=BrushOf("#1B1E33"),
    Padding=new Thickness(14,10,14,10), CornerRadius=new CornerRadius(9), Margin=new Thickness(0,0,0,8) };
  }
  void Earlier() {
   if(!Btn("Earlier").IsVisible || first<=1) return;
   Run(delegate {
    var page=store.Range(current.Id,Math.Max(1,first-Page),first-1);
    double anchor=scroll.ExtentHeight-scroll.VerticalOffset;
    for(int i=page.Length-1;i>=0;i--) messages.Children.Insert(0,Row(page[i]));
    first=page[0].Sequence;
    Show("Earlier",first>1);
    scroll.UpdateLayout();
    scroll.ScrollToVerticalOffset(scroll.ExtentHeight-anchor);
   });
  }
  void Append() {
   if(!draft.IsEnabled) return;
   var item=store.Append(current.Id,RoomSource.DesktopUser,draft.Text,false);
   draft.Clear();
   drafts.Remove(current.Id);
   messages.Children.Add(Row(item));
   Controls(true);
   scroll.ScrollToEnd();
  }
 }
}
