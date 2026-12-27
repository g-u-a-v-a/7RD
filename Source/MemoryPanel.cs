using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace WhaleDesk {
 internal static class JournalLayout {
  internal static bool CanWrite(){
   try{SafetyPolicy.Demand("write",ActionOrigin.UserInterface);return true;}
   catch(Exception){return false;}
  }
  internal static Button Command(Panel panel,string title,Action action,string style=null){
   var button=NightPage.Button(panel,title,style);
   button.PreviewMouseLeftButtonDown+=(s,e)=>{if(e.ClickCount>1)e.Handled=true;};
   button.PreviewKeyDown+=(s,e)=>{if(e.IsRepeat&&e.Key==System.Windows.Input.Key.Enter)e.Handled=true;};
   button.Click+=delegate{if(button.IsEnabled)action();};
   return button;
  }
  internal static StackPanel Card(Panel parent,string title){
   var panel=new StackPanel();
   var frame=new Border{Child=panel,Padding=new Thickness(12),Margin=new Thickness(5),CornerRadius=new CornerRadius(9)};
   frame.SetResourceReference(Border.BackgroundProperty,"Surface");
   parent.Children.Add(frame);
   NightPage.Label(panel,title,"Accent","Section").FontSize=16;
   return panel;
  }
  internal static ScrollViewer Scroll(UIElement child){
   return new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  }
  internal static void Check(CheckBox box){
   box.Content=new TextBlock{Text=(string)box.Content,TextWrapping=TextWrapping.Wrap};
   box.SetResourceReference(Control.ForegroundProperty,"Ink");
   box.SetResourceReference(FrameworkElement.FocusVisualStyleProperty,"Ring");
  }
  internal static TextBox Field(string name,int height,int limit=0){
   var box=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=height,MaxLength=limit,
    Padding=new Thickness(6),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,IsReadOnly=limit==0};
   System.Windows.Automation.AutomationProperties.SetName(box,name);
   return box;
  }
 }

 internal sealed class LivelyOverview:StackPanel {
  readonly Func<bool> mood,diary,footprint;
  readonly TextBlock toneStatus,diaryStatus,footprintStatus;

  internal LivelyOverview(Func<bool> mood,Func<bool> diary,Func<bool> footprint){
   this.mood=mood;this.diary=diary;this.footprint=footprint;
   NightPage.Label(this,"僅供查看。三項都不進聊天上下文、不送 Discord。請到「記憶」的對應分頁調整授權。","Ink");
   toneStatus=Row("心情 · 只看不發",mood==null?null:"模擬語氣",
    "狀態只存於記憶體，重啟 Sunday 後關閉。另勾選時，語氣標籤與取樣時間可隨私人日記保存。");
   diaryStatus=Row("私人日記 · 只寫不發","私人日記",
    "需先啟用本機日記。手動寫入的稿件以目前 Windows 帳戶的 DPAPI 加密保存。離開記憶工具後需重新授權，原稿保留。");
   footprintStatus=Row("窗台足跡 · 合成試算","窗台足跡",
    "試算只存於記憶體，關閉即清除，重啟 Sunday 後關閉。");
   Refresh();
  }
  static string Status(bool? enabled){
   return "預設關閉 · 本次工作階段"+(!enabled.HasValue?"無法使用":enabled.Value?"已授權":"未授權");
  }
  TextBlock Row(string title,string tab,string storage){
   var card=JournalLayout.Card(this,title);
   var status=NightPage.Label(card,"","Ink","Section");
   NightPage.Label(card,storage);
   NightPage.Label(card,tab==null?"此工作階段沒有「模擬語氣」分頁。":"入口　記憶 → "+tab,"Ink");
   return status;
  }
  internal void Refresh(){
   toneStatus.Text=Status(mood==null?(bool?)null:mood());
   diaryStatus.Text=Status(diary());
   footprintStatus.Text=Status(footprint());
  }
 }

 public class MemoryPanel:DockPanel {
  // Keep the preview across toolbox rebuilds, without attaching it to conversation or storage.
  static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AutoMemoryService,FootprintSession> footprints=
   new System.Runtime.CompilerServices.ConditionalWeakTable<AutoMemoryService,FootprintSession>();
  readonly ResourceDictionary styles=new ResourceDictionary();
  readonly AutoMemoryService service;
  readonly Window owner;
  readonly ListBox list=new ListBox{MaxHeight=240,BorderThickness=new Thickness(0)};
  readonly TextBox edit=JournalLayout.Field("所選記憶",86,180),source=JournalLayout.Field("來源原句",78);
  readonly TextBlock status,result,empty;
  readonly CheckBox enabled,suppress;
  readonly Button save,delete;
  readonly bool writable;
  string signature;
  bool busy;
  public MemoryPanel(Window parent,AutoMemoryService memory):this(parent,memory,null){}
  public MemoryPanel(Window parent,AutoMemoryService memory,Settings settings):this(parent,memory,settings,null){}
  internal MemoryPanel(Window parent,AutoMemoryService memory,Settings settings,DiarySchedule schedule,IDiarySummarizer model=null){
   owner=parent;service=memory;
   NightPage.Theme(this);
   // Limit implicit control styles to these pages, leaving sibling tools unchanged.
   foreach(var type in new[]{typeof(Button),typeof(TextBox),typeof(ListBoxItem)}){
    styles[type]=Resources[type];Resources.Remove(type);
   }
   SetResourceReference(BackgroundProperty,"Canvas");
   if(memory==null){NightPage.Label(this,"背景記憶服務無法使用，請稍後重新開啟工具。","Warning","Feedback");return;}
   writable=service.Store.Warning.Length==0&&JournalLayout.CanWrite();
   var controls=new StackPanel{Margin=new Thickness(6)};
   DockPanel.SetDock(controls,Dock.Top);Children.Add(controls);
   enabled=new CheckBox{Content="使用背景記憶並允許明確「記住」",Margin=new Thickness(0,2,0,5)};
   suppress=new CheckBox{Content="聊天停用所有長期記憶（含筆記、操作經驗及別名背景）",IsEnabled=writable};
   JournalLayout.Check(enabled);JournalLayout.Check(suppress);
   controls.Children.Add(enabled);controls.Children.Add(suppress);
   enabled.Click+=(s,e)=>Run(()=>{
    try{service.Change(()=>service.Store.SetEnabled(enabled.IsChecked==true));}
    finally{Refresh(false);}
    result.Text="已更新背景記憶設定。";
   });
   suppress.Click+=(s,e)=>Run(()=>{
    try{service.Change(()=>service.Store.SetSuppressed(suppress.IsChecked==true));}
    finally{Refresh(false);}
    result.Text="已更新長期記憶設定。";
   });
   status=NightPage.Label(controls,"","Muted","Section");
   var footer=new StackPanel();
   result=NightPage.Label(footer,"","Ink","Feedback");
   result.Visibility=Visibility.Collapsed;
   var messages=JournalLayout.Scroll(footer);messages.MaxHeight=78;
   DockPanel.SetDock(messages,Dock.Bottom);Children.Add(messages);
   var tabs=new TabControl{BorderThickness=new Thickness(0)};
   tabs.SetResourceReference(Control.BackgroundProperty,"Canvas");Children.Add(tabs);
   var automatic=Page(tabs,"背景記憶");
   var facts=JournalLayout.Card(automatic,"背景記憶 · 桌面來源");
   NightPage.Label(facts,"自動擷取已暫停。「記住：內容」存入背景。已匯入的候選請到聊天「本室記憶」確認、拒絕或撤銷。");
   empty=NightPage.Label(facts,"目前沒有背景記憶。啟用後可在桌面聊天輸入「記住：內容」。","Ink","Feedback");
   System.Windows.Automation.AutomationProperties.SetName(list,"背景記憶清單");
   list.SetResourceReference(Control.BackgroundProperty,"Canvas");
   ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
   ScrollViewer.SetCanContentScroll(list,false);facts.Children.Add(list);
   var bar=new WrapPanel();facts.Children.Add(bar);
   ActionButton(bar,"重新整理",()=>{Refresh(true);result.Text="已重新整理背景記憶。";});
   var export=ActionButton(bar,"匯出記憶",Export);
   export.IsEnabled=writable;
   if(model!=null){export.IsEnabled=false;NightPage.Label(facts,"隔離預覽不匯出檔案。");}
   var detail=JournalLayout.Card(automatic,"所選記憶 · 最多 180 字");
   detail.Children.Add(edit);
   NightPage.Label(detail,"來源與時間","Muted","Section");detail.Children.Add(source);
   bar=new WrapPanel();detail.Children.Add(bar);
   save=ActionButton(bar,"儲存修改",()=>{
    var f=Selected;
    service.Change(()=>service.Store.Edit(f.Key,edit.Text));Refresh(true);result.Text="已儲存背景記憶。";edit.Focus();
   },"Primary");
   delete=ActionButton(detail,"刪除所選",()=>{
    int index=list.SelectedIndex;
    var key=Selected.Key;
    service.Change(()=>service.Store.Delete(key));Refresh(true);result.Text="已刪除所選背景記憶，原始聊天保留。";
    if(list.Items.Count>0){
     list.SelectedIndex=Math.Min(index,list.Items.Count-1);
     ((NightCard)list.SelectedItem).Focus();
    }else ((TabItem)tabs.SelectedItem).Focus();
   },"Destructive");
   list.SelectionChanged+=(s,e)=>ShowSelected();
   var manual=JournalLayout.Card(Page(tabs,"手動補充"),"手動背景筆記 · 最多 600 字");
   NightPage.Label(manual,"留空儲存可清除。全停時不加入聊天。啟用聊天室記憶後，確認版本優先，共用 450 tokens 配額。");
   var notes=JournalLayout.Field("手動背景筆記",160,600);
   manual.Children.Add(notes);
   var write=ActionButton(manual,"儲存手動筆記",()=>{MemoryNotes.Save(notes.Text.Trim());result.Text="已儲存手動筆記。";},"Primary");
   if(!JournalLayout.CanWrite()){notes.IsReadOnly=true;write.IsEnabled=false;NightPage.Label(manual,"唯讀 · 請檢查寫入權限。");}
   try{notes.Text=MemoryNotes.ReadChecked();}
   catch{notes.IsReadOnly=true;write.IsEnabled=false;NightPage.Label(manual,"筆記讀取失敗，請檢查原檔後重新開啟。","Warning","Feedback");}
   var diary=new DiaryPanel(owner,settings,model);
   AddPage(tabs,"本機日記",diary);
   if(schedule!=null&&schedule.Speech!=null)tabs.Items.Add(new TabItem{Header="發言審核",Content=new ScrollViewer{Content=new SpeechReviewPanel(schedule.Speech,schedule.Speech.Desktop),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Proactive!=null)tabs.Items.Add(new TabItem{Header="生物鐘",Content=new ScrollViewer{Content=new ProactiveClockPanel(schedule.Proactive),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Conversation!=null)tabs.Items.Add(new TabItem{Header="主動搭話",Content=new ScrollViewer{Content=new ConversationPanel(schedule.Conversation),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null)tabs.Items.Add(new TabItem{Header="空閒整理",Content=new ScrollViewer{Content=new DiarySchedulePanel(schedule),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   var about=JournalLayout.Card(Page(tabs,"記錄方式"),"背景記憶 · 記錄方式");
   NightPage.Label(about,"自動擷取與舊佇列已暫停。明確記住只接受一般桌面文字，最多 180 字，不會覆蓋原項目。\n\n停用背景記憶仍會使用手動筆記。停止使用所有長期記憶後兩者均不會加入聊天。\n\n刪除所選項目會保留原始聊天。手動筆記留空儲存可清除。");
   ActionButton(about,"清空背景記憶（含明確記住）",()=>{
    if(MessageBox.Show(owner,"清空背景記憶（含明確記住）與待整理內容？原始聊天、手動筆記仍會保留。","清空記憶",MessageBoxButton.YesNo)==MessageBoxResult.Yes){
     service.Change(()=>service.Store.Clear());Refresh(true);result.Text="已清空背景記憶與待整理內容。";
    }
   },"Destructive").IsEnabled=writable;
   var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
   timer.Tick+=(s,e)=>Refresh(false);
   if(schedule!=null&&schedule.Conversation!=null){
    var conversation=schedule.Conversation;
    if(conversation.Mood==null)conversation.Mood=new MoodSession();
    var mood=new MoodPanel(conversation.Mood);
    AddPage(tabs,"模擬語氣",JournalLayout.Scroll(mood));
    timer.Tick+=delegate{if(conversation.Mood.Enabled&&mood.IsVisible)mood.Refresh();};
   }
   var tone=schedule==null||schedule.Conversation==null?null:schedule.Conversation.Mood;
   var privatePage=new PrivateDiaryPanel(owner,tone);
   AddPage(tabs,"私人日記",JournalLayout.Scroll(privatePage));
   var footprint=new FootprintPanel(footprints.GetValue(memory,key=>new FootprintSession()));
   AddPage(tabs,"窗台足跡",JournalLayout.Scroll(footprint));
   timer.Tick+=delegate{if(footprint.Enabled&&footprint.IsVisible)footprint.Refresh();};
   // Read only the flags. Session Read() methods advance the simulations.
   var overview=new LivelyOverview(tone==null?null:new Func<bool>(()=>tone.Enabled),()=>privatePage.Active,()=>footprint.Enabled);
   var overviewTab=AddPage(tabs,"授權總覽",JournalLayout.Scroll(overview));
   tabs.SelectionChanged+=delegate{if(overviewTab.IsSelected)overview.Refresh();};
   overview.Loaded+=delegate{overview.Refresh();};
   timer.Tick+=delegate{if(overview.IsVisible)overview.Refresh();};
   diary.PrivatePage=privatePage;
   Unloaded+=delegate{privatePage.Close();};
   Refresh(true);
   Loaded+=(s,e)=>timer.Start();Unloaded+=(s,e)=>timer.Stop();
  }
  TabItem AddPage(TabControl tabs,string title,FrameworkElement content){
   content.Resources.MergedDictionaries.Add(styles);
   var tab=new TabItem{Header=title,Content=content};
   tab.SetResourceReference(FocusVisualStyleProperty,"Ring");
   tabs.Items.Add(tab);
   return tab;
  }
  StackPanel Page(TabControl tabs,string title){
   var page=new StackPanel();
   AddPage(tabs,title,JournalLayout.Scroll(page));return page;
  }
  Button ActionButton(Panel parent,string title,Action action,string style=null){
   return JournalLayout.Command(parent,title,()=>Run(action),style);
  }
  void Run(Action action){
   if(busy)return;
   busy=true;
   try{action();}
   catch(Exception){result.Text="操作失敗。請檢查內容、敏感資訊與檔案權限後重試。";}
   finally{busy=false;result.Visibility=result.Text==""?Visibility.Collapsed:Visibility.Visible;}
  }
  MemoryFact Selected {get{return list.SelectedItem==null?null:(MemoryFact)((NightCard)list.SelectedItem).Tag;}}
  void ShowSelected(){
   var f=Selected;
   edit.Text=f==null?"":f.Text;
   edit.IsReadOnly=f==null||!writable;
   save.IsEnabled=delete.IsEnabled=!edit.IsReadOnly;
   source.Text=f==null?"選擇一筆可查看原句與時間。":"使用者原句「"+f.Quote+"」\n"+f.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+" · 對話 "+f.ConversationId;
  }
  static ScrollViewer FindScroll(DependencyObject parent){
   for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
    var child=VisualTreeHelper.GetChild(parent,i);
    var viewer=child as ScrollViewer??FindScroll(child);
    if(viewer!=null)return viewer;
   }
   return null;
  }
  void Refresh(bool force){
   var d=service.Store.Snapshot();
   enabled.IsChecked=d.Enabled;suppress.IsChecked=d.SuppressContext;enabled.IsEnabled=writable&&!d.SuppressContext;
   var rows=d.AllFacts().OrderBy(f=>Array.IndexOf(MemoryPolicy.Keys,f.Key)).ToList();
   status.Text=!writable?"唯讀 · "+(service.Store.Warning.Length==0?"請檢查寫入權限並重新開啟。":service.Store.Warning):(d.SuppressContext?"長期記憶全停用":d.Enabled?"背景記憶使用中":"只使用手動筆記")+" · "+rows.Count+" 筆背景 · "+d.Pending.Count+" 則舊工作已凍結";
   string sig=Storage.Json().Serialize(rows);
   if(!force&&sig==signature)return;
   string key=Selected==null?null:Selected.Key;
   var scroller=FindScroll(list);
   double offset=scroller==null?0:scroller.VerticalOffset;
   string draft=Selected!=null&&edit.Text!=Selected.Text&&!force?edit.Text:null;
   list.Items.Clear();signature=sig;
   empty.Visibility=rows.Count==0&&service.Store.Warning.Length==0?Visibility.Visible:Visibility.Collapsed;
   list.Visibility=rows.Count==0?Visibility.Collapsed:Visibility.Visible;
   foreach(var f in rows){
    var body=new StackPanel();
    NightPage.Label(body,f.Label+" · 對話 "+f.ConversationId+" · "+(f.Edited?"已手動修改":"已保存")+" · "+f.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),"Accent","Section");
    NightPage.Label(body,f.Text,"Ink");
    var card=new NightCard{SectionHeading="",Content=body,Tag=f};
    card.SetResourceReference(StyleProperty,typeof(ListBoxItem));
    System.Windows.Automation.AutomationProperties.SetName(card,f.Label+" "+f.Text);
    list.Items.Add(card);if(f.Key==key)list.SelectedItem=card;
   }
   ShowSelected();
   if(scroller!=null)scroller.ScrollToVerticalOffset(offset);
   if(draft!=null&&Selected!=null)edit.Text=draft;
  }
  void Export(){var dialog=new SaveFileDialog{Title="匯出Sunday記憶",Filter="Markdown (*.md)|*.md",FileName="Sunday記憶_"+DateTime.Now.ToString("yyyyMMdd")+".md"};if(dialog.ShowDialog(owner)!=true)return;var d=service.Store.Snapshot();var text=new StringBuilder("# Sunday背景記憶\n\n這是本機助手的外部記憶，不是模型權重或 ChatGPT 內部記憶。\n\n");foreach(var f in d.AllFacts()){text.Append("## "+f.Label+"\n\n"+f.Text+"\n\n來源原句："+f.Quote+"\n\n更新："+f.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"\n\n");}string manual=MemoryNotes.Read();if(manual.Length>0)text.Append("## 手動背景筆記\n\n"+manual+"\n");File.WriteAllText(dialog.FileName,text.ToString(),new UTF8Encoding(false));result.Text="已匯出背景記憶。";}
 }
}
