using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class NightCard : ListBoxItem {
  public string SectionHeading {get;set;}
 }

 internal static class NightPage {
  internal static void Theme(FrameworkElement window){
   window.Resources=Palette(window);
  }
  internal static ResourceDictionary Palette(FrameworkElement window){
   ResourceDictionary palette;
   using(var stream=typeof(NightPage).Assembly.GetManifestResourceStream("NightPage.xaml"))
    palette=(ResourceDictionary)XamlReader.Load(stream);
   var colors=palette.Keys.OfType<string>().Where(k=>palette[k] is Brush)
    .ToDictionary(k=>k,k=>palette[k]);
   Action theme=()=>{
    foreach(var pair in colors){
     bool surface=pair.Key=="Canvas" || pair.Key=="Raised" || pair.Key=="Surface";
     palette[pair.Key]=SystemParameters.HighContrast?
      (surface?SystemColors.WindowBrush:SystemColors.WindowTextBrush):pair.Value;
    }
   };
   theme();
   System.ComponentModel.PropertyChangedEventHandler changed=(s,e)=>{if(e.PropertyName=="HighContrast")theme();};
   window.Loaded+=delegate{theme();SystemParameters.StaticPropertyChanged+=changed;};
   window.Unloaded+=delegate{SystemParameters.StaticPropertyChanged-=changed;};
   return palette;
  }
  internal static DockPanel Create(Window window){
   Theme(window);
   window.SetResourceReference(Control.BackgroundProperty,"Canvas");
   window.SetResourceReference(Control.ForegroundProperty,"Ink");
   window.FontFamily=new FontFamily("Microsoft JhengHei UI, Microsoft JhengHei, Segoe UI");
   window.FontSize=14;window.UseLayoutRounding=true;window.SnapsToDevicePixels=true;
   var root=new DockPanel{Margin=new Thickness(12)};
   window.Content=root;
   return root;
  }
  internal static TextBlock Label(Panel panel,string text,string color="Muted",string style=null){
   var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap};
   if(style!=null)label.SetResourceReference(FrameworkElement.StyleProperty,style);
   label.SetResourceReference(TextBlock.ForegroundProperty,color);
   panel.Children.Add(label);return label;
  }
  internal static Button Button(Panel panel,string label,string style=null){
   var button=new Button{Content=label,Margin=new Thickness(5),Padding=new Thickness(8,4,8,4)};
   if(style!=null)button.SetResourceReference(FrameworkElement.StyleProperty,style);
   panel.Children.Add(button);return button;
  }
 }

 internal sealed class RecallWindow : Window {
  readonly ChatRoomStore store;
  readonly Guid room;
  readonly Conversation chat;
  readonly IEnumerable<Conversation> chats;
  internal readonly ListBox Rows=new ListBox{BorderThickness=new Thickness(0)};
  internal readonly TextBlock Status,Empty;
  internal readonly TextBox SourceText=Field("來源與原句"),Edit=Field("記憶內容"),Conflict=Field("既有記憶",34);
  internal readonly Button Confirm,Reject,Promote,Revoke,Extract,Import,ImportMonday,History;
  readonly StackPanel summaries=new StackPanel();
  readonly ScrollViewer summaryReader;
  readonly Grid body=new Grid();
  readonly StackPanel detail=new StackPanel{Margin=new Thickness(6)};
  readonly ScrollViewer reader=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  readonly TextBlock comparison,editTitle;
  readonly StackPanel oldVersion=new StackPanel{Margin=new Thickness(0,0,6,0)};
  readonly StackPanel proposal=new StackPanel();
  readonly WrapPanel tools=new WrapPanel(),actions=new WrapPanel();
  readonly string blocked;
  bool history,busy,stale;
  Recall selected,prior;
  static TextBox Field(string name,double height=56){
   var field=new TextBox{TextWrapping=TextWrapping.Wrap,IsReadOnly=true,MaxLength=180,
    Padding=new Thickness(8),MinHeight=height,Margin=new Thickness(0,2,0,6)};
   AutomationProperties.SetName(field,name);return field;
  }
  // Never display raw exceptions: serializers can include the source text.
  static string FailureReason(Exception error){
   if(error is System.Security.Cryptography.CryptographicException)return "無法解密，請確認 Windows 帳戶與資料是否相符。";
   if(error is UnauthorizedAccessException)return "沒有讀寫資料的權限。";
   if(error is InvalidDataException || error is ArgumentException || error is FormatException)
    return "資料無法讀取或格式不正確，請檢查來源與記憶檔。";
   if(error is IOException)return "檔案使用中或讀寫失敗，請稍後再試。";
   return "處理資料時發生未預期的錯誤，請重新開啟視窗。";
  }
  void Report(string text,string color="Focus"){
   Status.Text=text;
   Status.SetResourceReference(TextBlock.ForegroundProperty,color);
   ((ScrollViewer)Status.Parent).ScrollToTop();
  }
  Button ActionButton(Panel panel,string label,Func<string> action,string operation=null,string style=null){
   int attempts=0;
   var b=NightPage.Button(panel,label,style);
   b.PreviewMouseLeftButtonDown+=(s,e)=>{if(e.ClickCount>1)e.Handled=true;};
   b.PreviewKeyDown+=(s,e)=>{if(e.IsRepeat && e.Key==System.Windows.Input.Key.Enter)e.Handled=true;};
   b.Click+=delegate {
    if(busy || stale || !b.IsEnabled || blocked!=null || (panel==actions && selected==null))return;
    busy=true;
    string attempt=operation==null?"":"（第 "+(++attempts)+" 次"+operation+"）";
    string result=null;
    int version=selected==null?0:selected.Version;
    try{
     actions.IsEnabled=tools.IsEnabled=History.IsEnabled=false;
     Report("處理中，請稍候。");
     result=(operation==null?"v"+version+"  ·  ":"")+action()+attempt;
     history=false;
     Reload(operation==null?version:0,b==Promote,b==Confirm || b==Reject);
     if(Rows.Items.Count>0 && selected==null)Report(result+" 無法檢視來源，請重新開啟。","Danger");
     else Report(result,operation!=null?"Focus":"Success");
    }catch(Exception error){
     if(result!=null){
      stale=true;Edit.IsReadOnly=true;
      Report(result+" 清單更新失敗。請重新開啟核對，勿重複操作。","Danger");
     }else{
      string reason=error is InvalidOperationException?"版本或狀態可能已變更，請重新開啟核對。":
       operation==null && error is ArgumentException?"請檢查內容是否符合記憶規則，再試一次。":FailureReason(error);
      Report((operation??"操作")+"失敗。"+reason+attempt,"Danger");
     }
    }finally{
     busy=false;
     actions.IsEnabled=tools.IsEnabled=History.IsEnabled=!stale;
     if(result==null)b.Focus();
     else if(!stale && Rows.SelectedItem!=null)((ListBoxItem)Rows.SelectedItem).Focus();
     else if(!stale)Extract.Focus();
    }
   };
   return b;
  }
  internal void ShowDialogWithOwner(Window parent){Owner=parent;ShowDialog();}
  internal RecallWindow(Conversation current,IEnumerable<Conversation> all)
   :this(current,all,DesktopRecall.Open(),null,null){}
  internal RecallWindow(Conversation current,IEnumerable<Conversation> all,ChatRoomStore repository,
   Func<string> seedImport,string unavailable){
   chat=current;chats=all;room=Guid.Parse(chat.Id);store=repository;blocked=unavailable;
   string scope=(chat.IsMain?"主室":"副室")+"  "+chat.Id.Substring(0,8);
   Title="本室記憶  ·  "+scope+"  "+chat.Title;
   MinWidth=430;MinHeight=550;Width=Math.Min(940,SystemParameters.WorkArea.Width);
   Height=Math.Min(740,SystemParameters.WorkArea.Height);
   WindowStartupLocation=WindowStartupLocation.CenterOwner;
   var root=NightPage.Create(this);
   var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
   var heading=new DockPanel();top.Children.Add(heading);
   History=NightPage.Button(heading,"歷史");
   History.ToolTip="查看記憶歷史版本與本室摘要（唯讀）";
   DockPanel.SetDock(History,Dock.Right);
   History.Click+=delegate{
    if(busy || stale)return;
    history=!history;
    try{Reload(0,false);}
    catch(Exception){stale=true;History.IsEnabled=false;actions.IsEnabled=false;Edit.IsReadOnly=true;
     tools.IsEnabled=false;Report("清單無法讀取，請重新開啟。","Danger");}
   };
   var title=NightPage.Label(heading,"本室記憶   "+scope+"   "+chat.Title,"Ink","Section");
   title.FontSize=18;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
   title.ToolTip=title.Text;title.VerticalAlignment=VerticalAlignment.Center;
   NightPage.Label(top,chat.IsMain?"主室確認後桌面共用。S1 跨室匯入後保留舊檔並暫停使用，請到各來源室審核。":
    "確認後僅限本室。晉升會建立共用候選，須再確認才共用。");
   top.Children.Add(tools);
   Extract=ActionButton(tools,"擷取最近 64 則",()=>{
    int count=store.ExtractDesktop(chat);
    return count==0?"擷取 0 筆。最近 64 則訊息中沒有符合條件的新候選。":"擷取 "+count+" 筆候選，待確認。";
   },"擷取");
   Import=ActionButton(tools,"匯入 S1",()=>{
    int skipped,repeated;
    int count=store.ImportS1(chats,out skipped,out repeated);
    var parts=new List<string>();
    if(count>0)parts.Add("匯入 "+count+" 筆候選。");
    if(repeated>0)parts.Add("已匯入過，略過 "+repeated+" 筆。");
    if(skipped>0)parts.Add("不符合匯入條件，略過 "+skipped+" 筆。");
    if(count>0)parts.Add("請在各來源室審核。");
    return parts.Count==0?"無可匯入的舊記憶。":String.Join(" ",parts);
   },"匯入");
   ImportMonday=ActionButton(tools,"匯入 Monday",()=>{
    if(seedImport!=null)return seedImport();
    int repeated;
    int count=store.ImportMonday(room,out repeated);
    string result=count>0?"匯入 "+count+" 筆候選，待確認。":"";
    if(repeated>0)result+="已匯入過，略過 "+repeated+" 筆。";
    return MondaySeeds.Origin+" · "+result;
   },"匯入");
   ImportMonday.Visibility=Import.Visibility=chat.IsMain?Visibility.Visible:Visibility.Collapsed;
   var feedback=new ScrollViewer{MaxHeight=74,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   Status=new TextBlock();Status.SetResourceReference(StyleProperty,"Feedback");
   feedback.Content=Status;top.Children.Add(feedback);
   DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
   Confirm=ActionButton(actions,"確認生效",()=>{
    string text=Edit.Text.Trim();
    if(!RecallRules.Safe(text) && !(text==selected.Text && MondaySeeds.ApprovedLanguage(selected)))
     throw new ArgumentException();
    if(selected.State==RecallState.Confirmed){
     if(text==selected.Text)return "內容未變更。";
     store.EditActive(selected.Version,text);
    }else store.DecideRecall(selected.Version,true,prior==null?0:prior.Version,text==selected.Text?null:text);
    return "已確認。"+Scope(selected)+"生效。";
   },null,"Primary");
   Promote=ActionButton(actions,"提出晉升共用",()=>{
    store.PromoteRecall(selected.Version);return "已建立共用候選，請再次檢視並確認。";
   });
   Revoke=ActionButton(actions,"撤銷生效",()=>{store.RevokeRecall(selected.Version);return "已撤銷。";},null,"Destructive");
   Reject=ActionButton(actions,"拒絕候選",()=>{store.DecideRecall(selected.Version,false);return "已拒絕候選。";},null,"Destructive");
   Reject.Margin=Revoke.Margin=new Thickness(14,5,5,5);
   summaryReader=JournalLayout.Scroll(summaries);
   summaryReader.SetResourceReference(FocusVisualStyleProperty,"Ring");
   AutomationProperties.SetName(summaryReader,"本室摘要歷史");
   summaryReader.MaxHeight=144;
   DockPanel.SetDock(summaryReader,Dock.Bottom);root.Children.Add(summaryReader);
   root.Children.Add(body);
   body.ColumnDefinitions.Add(new ColumnDefinition());
   body.ColumnDefinitions.Add(new ColumnDefinition());
   body.RowDefinitions.Add(new RowDefinition());
   body.RowDefinitions.Add(new RowDefinition());
   Rows.SetResourceReference(BackgroundProperty,"Canvas");
   AutomationProperties.SetName(Rows,scope+" 記憶版本");
   ScrollViewer.SetHorizontalScrollBarVisibility(Rows,ScrollBarVisibility.Disabled);
   ScrollViewer.SetCanContentScroll(Rows,false);
   body.Children.Add(Rows);
   reader.Content=detail;reader.SetResourceReference(BackgroundProperty,"Surface");
   body.Children.Add(reader);
   var pair=new Grid();
   pair.ColumnDefinitions.Add(new ColumnDefinition());
   pair.ColumnDefinitions.Add(new ColumnDefinition());
   pair.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   pair.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   detail.Children.Add(pair);pair.Children.Add(oldVersion);pair.Children.Add(proposal);
   comparison=NightPage.Label(oldVersion,"","Warning","Section");oldVersion.Children.Add(Conflict);
   editTitle=NightPage.Label(proposal,"","Accent","Section");proposal.Children.Add(Edit);
   Action arrange=()=>{
    bool split=pair.ActualWidth>=410 && oldVersion.IsVisible;
    Grid.SetColumn(proposal,split?1:0);Grid.SetRow(proposal,split?0:1);
    pair.ColumnDefinitions[1].Width=split?new GridLength(1,GridUnitType.Star):new GridLength(0);
   };
   pair.SizeChanged+=delegate{arrange();};
   oldVersion.IsVisibleChanged+=delegate{arrange();};
   NightPage.Label(detail,"來源與原句","Muted","Section");detail.Children.Add(SourceText);
   Empty=NightPage.Label(body,"","Muted","Feedback");
   Empty.VerticalAlignment=VerticalAlignment.Center;Empty.HorizontalAlignment=HorizontalAlignment.Center;
   Grid.SetColumnSpan(Empty,2);Grid.SetRowSpan(Empty,2);
   body.SizeChanged+=delegate{
    bool wide=body.ActualWidth>=720;
    body.ColumnDefinitions[1].Width=wide?new GridLength(1,GridUnitType.Star):new GridLength(0);
    body.RowDefinitions[1].Height=wide?new GridLength(0):new GridLength(1,GridUnitType.Star);
    Grid.SetColumn(reader,wide?1:0);Grid.SetRow(reader,wide?0:1);
   };
   Rows.SelectionChanged+=delegate{
    try{Inspect();}
    catch(Exception){ClearSelection();Report("無法檢視來源，請重新開啟。","Danger");}
   };
   tools.IsEnabled=actions.IsEnabled=blocked==null;
   Reload(0,false);
   if(blocked!=null)Report(blocked,"Warning");
   else if(selected!=null)Report(selected.State==RecallState.Candidate?"選取卡片核對來源與內容，再決定是否生效。":"目前沒有待確認候選，可擷取最近 64 則訊息。");
   else if(Rows.Items.Count==0)Report("尚無待確認候選。");
  }
  static string Scope(Recall r){return r.Scope==ContextScope.Room?"僅本室":"桌面共用";}
  static string SourceKind(Recall r){
   if(r.Parent!=0)return r.Scope==ContextScope.DesktopShared && r.State==RecallState.Candidate?"晉升":"人工修訂";
   if(r.Origin==MondaySeeds.Origin)return "Monday 種子";
   if(r.ImportId!=null)return "S1 匯入";
   return r.Method==RecallMethod.Manual?"人工筆記":"訊息擷取";
  }
  static string State(Recall r){
   switch(r.State){
    case RecallState.Candidate:return "待確認";
    case RecallState.Confirmed:return "已生效";
    case RecallState.Rejected:return "已拒絕";
    default:return "已撤銷或被取代";
   }
  }
  ListBoxItem Card(Recall r,Recall existing,string heading){
   var content=new StackPanel();
   string label=State(r)+"  ·  "+Scope(r);
   NightPage.Label(content,label+"   v"+r.Version,r.State==RecallState.Candidate?"Accent":
    r.State==RecallState.Confirmed?"Success":"Muted","Section");
   NightPage.Label(content,r.Text,"Ink").FontSize=15;
   var time=new DateTime(r.UpdatedUtc,DateTimeKind.Utc).ToLocalTime().ToString("yyyy/MM/dd HH:mm");
   NightPage.Label(content,r.Topic+"  ·  "+SourceKind(r)+"  ·  "+time).Margin=new Thickness(0,7,0,0);
   if(existing!=null)NightPage.Label(content,"衝突  ·  "+Scope(existing)+" v"+existing.Version,"Warning");
   if(r.Parent!=0 && r.State==RecallState.Candidate)NightPage.Label(content,"確認後，本室 v"+r.Parent+" 將由共用版本取代。","Warning");
   if(r.Replaces!=0)NightPage.Label(content,"取代 v"+r.Replaces,"Warning");
   if(r.Overrides!=0)NightPage.Label(content,"本室例外  ·  共用 v"+r.Overrides,"Focus");
   var item=new NightCard{Content=content,Tag=r,SectionHeading=heading};
   item.SetResourceReference(StyleProperty,typeof(ListBoxItem));
   AutomationProperties.SetName(item,Title+" "+label+" v"+r.Version+" "+r.Topic+" "+r.Text);
   return item;
  }
  void ShowSummaries(){
   summaries.Children.Clear();
   summaryReader.Visibility=history?Visibility.Visible:Visibility.Collapsed;
   if(!history)return;
   summaryReader.ScrollToTop();
   NightPage.Label(summaries,"本室摘要 · 唯讀 · 不加入聊天","Accent","Section");
   try{
    // Desktop conversations need not have a matching room in the summary catalog.
    var rows=store.ListRooms(false).Any(x=>x.Id==room)?store.Summaries(room):new RoomSummary[0];
    if(rows.Length==0)NightPage.Label(summaries,"本室目前沒有摘要。可返回清單查看記憶候選。");
    foreach(var row in rows.OrderBy(x=>x.State).ThenByDescending(x=>x.Version)){
     string state=row.State==SummaryState.Candidate?"候選 · 待確認":row.State==SummaryState.Confirmed?"已確認":
      row.State==SummaryState.Rejected?"已拒絕":"已取代";
     var card=JournalLayout.Card(summaries,state+" · v"+row.Version+" · 訊息 #"+row.First+"–"+row.Last);
     NightPage.Label(card,(row.Method==SummaryMethod.Manual?"人工":"本機模型")+" · "+
      new DateTime(row.UpdatedUtcTicks,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
     NightPage.Label(card,row.Text,"Ink");
    }
   }catch(Exception){NightPage.Label(summaries,"摘要讀取失敗，請重新開啟歷史重試。","Warning");}
  }
  void Reload(int previous,bool promoted,bool advance=false){
   int position=Rows.SelectedIndex;
   bool reviewing=selected!=null && selected.State==RecallState.Candidate;
   var journal=store.DesktopHistory();
   var items=journal.Where(x=>x.Room==room &&
    history==(x.State==RecallState.Rejected || x.State==RecallState.Superseded))
    .OrderBy(x=>x.State).ThenBy(x=>x.Scope==ContextScope.Room?0:1).ThenByDescending(x=>x.Version).ToArray();
   ShowSummaries();
   History.Content=history?"返回清單":"歷史";
   Rows.Items.Clear();ClearSelection();
   var active=journal.Where(x=>x.State==RecallState.Confirmed).OrderByDescending(x=>x.Scope==ContextScope.Room).ToLookup(x=>x.Topic);
   foreach(var group in items.GroupBy(x=>new{x.State,x.Scope})){
    string heading=(group.Key.Scope==ContextScope.Room?"本室":"桌面共用")+"  /  "+State(group.First())+"  ("+group.Count()+")";
    foreach(var r in group){
     // Snapshot hints only. Inspect and Decide verify the current version under lock.
     var existing=r.State!=RecallState.Candidate?null:active[r.Topic].FirstOrDefault(x=>
      x.Visible(room) && (r.Scope==ContextScope.Room || x.Scope==ContextScope.DesktopShared));
     Rows.Items.Add(Card(r,existing,heading));
     heading=null;
    }
   }
   bool empty=items.Length==0;
   Empty.Text=history?"尚無已拒絕、已撤銷或被取代的記憶版本。":"沒有待確認候選。可擷取本室最近 64 則訊息，再逐筆確認。";
   Empty.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
   reader.Visibility=actions.Visibility=empty?Visibility.Hidden:Visibility.Visible;
   if(empty)return;
   int index=Array.FindIndex(items,x=>promoted?x.Parent==previous && x.State==RecallState.Candidate:
    x.Version==previous && x.State==RecallState.Confirmed);
   int pending=items.Count(x=>x.State==RecallState.Candidate);
   if(advance && reviewing && pending>0)index=Math.Min(position,pending-1);
   else if(index<0 && previous!=0)index=Math.Min(position,items.Length-1);
   Rows.SelectedIndex=Math.Max(0,index);
   Rows.ScrollIntoView(Rows.SelectedItem);
  }
  void ClearSelection(){
   selected=prior=null;
   Confirm.IsEnabled=Reject.IsEnabled=Promote.IsEnabled=Revoke.IsEnabled=false;
   Edit.IsReadOnly=true;
   SourceText.Text=Conflict.Text=Edit.Text=comparison.Text=editTitle.Text="";
  }
  void Inspect(){
   ClearSelection();
   var row=Rows.SelectedItem as ListBoxItem;
   if(row==null)return;
   selected=(Recall)row.Tag;
   bool candidate=selected.State==RecallState.Candidate;
   SourceText.Text=store.RecallSource(room,selected.Version);
   if(candidate)prior=store.ConflictFor(room,selected.Version);
   oldVersion.Visibility=prior==null?Visibility.Collapsed:Visibility.Visible;
   if(prior!=null){
    comparison.Text="衝突  ·  既有記憶  "+Scope(prior)+" v"+prior.Version+"  ·  "+SourceKind(prior);
    Conflict.Text=prior.Text;
   }
   editTitle.Text=State(selected)+"  ·  "+Scope(selected)+" v"+selected.Version+
    (history || blocked!=null?"  ·  唯讀":"  ·  可修正，限 180 字");
   Edit.Text=selected.Text;Edit.IsReadOnly=history || blocked!=null || stale;
   reader.ScrollToTop();
   Confirm.Content=!candidate?"修正並取代 v"+selected.Version:prior!=null?(prior.Scope!=selected.Scope?"確認本室例外":"確認取代 v"+prior.Version):
    selected.Scope==ContextScope.Room?"確認僅本室":"確認桌面共用";
   AutomationProperties.SetName(Confirm,Title+"  "+Scope(selected)+" v"+selected.Version+" "+Confirm.Content);
   Confirm.Visibility=history?Visibility.Collapsed:Visibility.Visible;
   Reject.Visibility=candidate?Visibility.Visible:Visibility.Collapsed;
   Promote.Visibility=!history && !candidate && selected.Scope==ContextScope.Room?Visibility.Visible:Visibility.Collapsed;
   Revoke.Visibility=!history && !candidate?Visibility.Visible:Visibility.Collapsed;
   Confirm.IsEnabled=!history;Reject.IsEnabled=candidate;
   Promote.IsEnabled=Promote.Visibility==Visibility.Visible;
   Revoke.IsEnabled=Revoke.Visibility==Visibility.Visible;
  }
 }
}
