using System;
using System.Collections.Generic;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 // Presentation metadata only. Keep old conversation IDs, titles and timestamps intact.
 internal sealed class DesktopSessions {
  internal sealed class Preference {
   public string Name {get;set;}
   public bool Archived {get;set;}
  }
  internal sealed class Row : INotifyPropertyChanged {
   public Conversation Chat {get;set;}
   public bool IsMain {get{return Chat.IsMain;}}
   public string Label {get;set;}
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
     Chat=c,Label=c.IsMain?"主聊天室  ·  固定":"副室  ·  "+(name.Length==0?"新的對話":name),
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
   picker.ItemsSource=Rows(false).ToArray();
   picker.SelectedValue=current;
   Controls(window,current);
  }
  internal void Controls(Window window,Conversation current) {
   bool editable=!current.IsMain && !ReadOnly;
   ((Button)window.FindName("RenameRoom")).IsEnabled=editable;
   ((Button)window.FindName("ArchiveRoom")).IsEnabled=editable && Main!=null;
   ((Button)window.FindName("RestoreRoom")).IsEnabled=!ReadOnly && Chats.Any(Archived);
   ((TextBlock)window.FindName("RoomStatus")).Text=Main==null?"主室異常 · 已停用":current.IsMain?"置頂 · 不可改名或封存":"副室 · "+current.Id.Substring(0,8);
  }
 }

 public partial class ChatWindow {
  DesktopSessions rooms;
  void RefreshSessions() {
   selecting=true;
   try {rooms.Bind(Window,current);}
   finally {selecting=false;}
  }
  void SetupRooms() {
   Find<Button>("RecallButton").Click+=delegate {
    if(busy || preparingImage || rooms.ReadOnly || rooms.Archived(current)){Notice("請在聊天室可用且回覆完成後開啟記憶。");return;}
    try { new RecallWindow(current,rooms.Chats).ShowDialogWithOwner(Window); }
    catch(Exception){Notice("無法開啟長期記憶，請檢查儲存區。");}
   };
   rooms=new DesktopSessions();
   chats=rooms.Chats;
   current=rooms.Main ?? chats.FirstOrDefault(c=>!rooms.Archived(c));
   if(current==null){current=new Conversation();chats.Add(current);}
   RefreshSessions();
   Find<Button>("RenameRoom").Click+=(s,e)=>{
    var edit=Find<TextBox>("RoomName");
    edit.Text=rooms.Name(current);
    edit.Visibility=Visibility.Visible;
    edit.Focus();edit.SelectAll();
   };
   var name=Find<TextBox>("RoomName");
   name.LostKeyboardFocus+=(s,e)=>name.Visibility=Visibility.Collapsed;
   name.PreviewKeyDown+=(s,e)=>{
    if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;name.Visibility=Visibility.Collapsed;}
    if(e.Key!=System.Windows.Input.Key.Enter)return;
    e.Handled=true;
    if(String.IsNullOrWhiteSpace(name.Text)){Notice("請輸入副室名稱。");return;}
    UpdateRoom(()=>rooms.Rename(current,name.Text));
    name.Visibility=Visibility.Collapsed;
   };
   Find<Button>("ArchiveRoom").Click+=(s,e)=>UpdateRoom(()=>rooms.Archive(current,true));
   Find<Button>("RestoreRoom").Click+=(s,e)=>{
    var menu=new ContextMenu{PlacementTarget=(Button)s};
    foreach(var row in rooms.Rows(true)) {
     var item=new MenuItem{Header=row,HeaderTemplate=(DataTemplate)Window.FindResource("RoomRow")};
     item.Click+=(sender,args)=>UpdateRoom(()=>rooms.Archive(row.Chat,false));
     menu.Items.Add(item);
    }
    menu.IsOpen=true;
   };
  }
  void UpdateRoom(Action update) {
   if(busy||preparingImage)return;
   try {update();}
   catch(Exception){Notice("無法儲存聊天室設定，原設定已保留。");return;}
   if(rooms.Archived(current)){
    draftImage=null;RefreshImageDraft();SwitchConversation(rooms.Main);Render();
   }
   RefreshSessions();
   Notice("已更新聊天室設定。");
  }
 }

}
