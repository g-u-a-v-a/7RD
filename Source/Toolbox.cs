using System;
using System.Windows.Input;
using System.Windows.Automation;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace WhaleDesk {
 public class Toolbox:Window {
  readonly Action<string> request;readonly AutoMemoryService memory;readonly LocalTools tools;readonly Settings settings;readonly Action<string,ToolOutcome> record;
  readonly CancellationTokenSource appLifetime=new CancellationTokenSource();
  AppPicker appList;ListBox fileList,rootList,recentList;TextBox fileQuery;StatusText info;Button search,stop;Action refreshRecent;Func<Task> reloadAliases;CancellationTokenSource cancellation;bool closing;SystemMonitor monitor;
  static Brush Ink=new SolidColorBrush(Color.FromRgb(243,237,229));
  public Toolbox(Window owner,LocalTools engine,Settings config,Action<string,ToolOutcome> onResult,Message show=null,AutoMemoryService autoMemory=null,Action<string> modelRequest=null)
   :this(owner,engine,config,onResult,show,autoMemory,modelRequest,null){}
  readonly DiarySchedule schedule;
  readonly ToolNavigation navigation;
  internal bool ShuttingDown;
  internal ScreenshotPage Screenshots {get;private set;}
  internal void Present(Message result,bool screenshots){
   SelectResult(result,screenshots);
   ToolboxVisibility.Show(this);
  }
  void SelectResult(Message result,bool screenshots){
   if(result!=null&&result.Files!=null){
    if(fileList!=null)fileList.ItemsSource=result.Files;
    navigation.Select("搜尋檔案");info.Text=result.Text;
   }else if(screenshots)navigation.Select(ScreenshotPage.Title);
  }
  internal Toolbox(Window owner,LocalTools engine,Settings config,Action<string,ToolOutcome> onResult,Message show,AutoMemoryService autoMemory,Action<string> modelRequest,DiarySchedule schedule,ScreenshotAuto screenshots=null,Action collapse=null){
   this.schedule=schedule;
   request=modelRequest;memory=autoMemory;tools=engine;settings=config;record=onResult;Title="7RD // SUNDAY · 本機工具";Width=900;Height=780;MinWidth=700;MinHeight=620;Owner=owner;WindowStartupLocation=owner.IsVisible?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen;Background=new SolidColorBrush(Color.FromRgb(22,25,43));Foreground=Ink;FontFamily=owner.FontFamily;FontSize=14;
   var root=new DockPanel{Margin=new Thickness(20)};Content=root;
   var header=new DockPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
   NightPage.Theme(header);
   header.SetResourceReference(Panel.BackgroundProperty,"Canvas");
   SetBinding(BackgroundProperty,new System.Windows.Data.Binding("Background"){Source=header});
   var enable=new CheckBox{Content="啟用本機工具",IsChecked=settings.LocalToolsEnabled,VerticalAlignment=VerticalAlignment.Center,Foreground=Ink};enable.SetResourceReference(StyleProperty,"ToolCheck");enable.SetResourceReference(ForegroundProperty,"Ink");DockPanel.SetDock(enable,Dock.Right);header.Children.Add(enable);var title=new TextBlock{Text="本機工具",FontSize=25,FontWeight=FontWeights.Bold,Foreground=Ink};
   title.SetResourceReference(TextBlock.ForegroundProperty,"Ink");DockPanel.SetDock(title,Dock.Left);header.Children.Add(title);
   info=new StatusText{Text="開程式與找檔案都在這台電腦執行。",TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(225,202,165)),Margin=new Thickness(0,12,0,0)};var status=StatusArea(info);NightPage.Theme(status);info.SetResourceReference(StyleProperty,"Feedback");info.SetResourceReference(TextBlock.ForegroundProperty,"Accent");root.Children.Add(status);

   DocumentPage documents=null;
   OrganizePanel organizer=null;
   navigation=new ToolNavigation(new Dictionary<string,Action<Panel>>{
    {"開啟程式",BuildApps},{"搜尋檔案",BuildFiles},{"新檔案",BuildRecent},{"搜尋範圍",BuildRoots},
    {"記憶",BuildMemory},{"程式別名",BuildAppAliases},{"檔案位置",BuildFileLocations},
    {"經驗",p=>p.Children.Add(new ExperiencePanel(this,ExperienceMemory.Current))},
    {"系統監控",p=>p.Children.Add(monitor=new SystemMonitor(tools,settings))},
    {"權限",p=>p.Children.Add(new SafetyPanel(this))},
    {"程式工作區",p=>p.Children.Add(new WorkPanel(this))},
    {"備份復原",p=>p.Children.Add(new BackupPanel(this))},
    {"知識庫",p=>p.Children.Add(new KnowledgePanel(this,settings))},
    {"Codex 協作",p=>p.Children.Add(new CodexPanel(this,settings))},
    {"任務與技能",p=>p.Children.Add(new AgentPanel(this,settings))},
    {"網路研究",p=>p.Children.Add(new WebResearchPanel(this,settings))},
    {"Bilibili 影片",p=>p.Children.Add(new BilibiliPanel(this,settings))},
    {"檔案整理",p=>p.Children.Add(organizer=new OrganizePanel(this))},
    {ScreenshotPage.Title,p=>Screenshots=new ScreenshotPage(p,appLifetime.Token,settings:settings,auto:screenshots)},
    {DocumentPage.Title,p=>documents=new DocumentPage(p,appLifetime.Token)},
    {"無人值守",p=>p.Children.Add(new AwayPanel())},
    {"Discord",p=>p.Children.Add(new ScrollViewer{Content=new DiscordPanel(settings,schedule==null?null:schedule.Speech),VerticalScrollBarVisibility=ScrollBarVisibility.Auto})},
   });
   root.Children.Add(navigation);
   if(screenshots!=null){
    if(collapse==null)collapse=()=>{Hide();owner.Hide();};
    ToolboxVisibility.Attach(this,()=>!ShuttingDown&&(screenshots.KeepWindow||
     (Screenshots!=null&&Screenshots.Occupied)||(documents!=null&&documents.Occupied)||
     (organizer!=null&&organizer.Running)||cancellation!=null),collapse);
    var hide=Btn("全部收起到系統匣",collapse);
    hide.ToolTip="收起聊天、工具與精靈，工作會繼續。雙擊系統匣圖示可叫回。";
    DockPanel.SetDock(hide,Dock.Right);header.Children.Insert(0,hide);
   }
   navigation.Changed+=async page=>{
    try{
     if(page=="新檔案"&&refreshRecent!=null)refreshRecent();
     if(page=="程式別名"&&reloadAliases!=null)await reloadAliases();
    }catch(Exception ex){info.Text=ex.Message;}
   };
   enable.Click+=(s,e)=>{try{settings.LocalToolsEnabled=enable.IsChecked==true;Storage.SaveSettings(settings);info.Text=settings.LocalToolsEnabled?"程式啟動與檔案開啟已開啟。":"程式啟動與檔案開啟已關閉；索引、記憶與監控仍可使用。";}catch(Exception ex){info.Text=ex.Message;}};
   Loaded+=async(s,e)=>{if(appList!=null)await LoadApps();if(show!=null)SelectResult(show,false);};
   Closing+=(s,e)=>{if(e.Cancel)return;closing=true;appLifetime.Cancel();if(cancellation!=null)cancellation.Cancel();if(monitor!=null)monitor.DisposeCounters();};
  }
  internal sealed class StatusText:TextBlock {
   internal ScrollViewer Viewer;
   static StatusText(){
    TextProperty.OverrideMetadata(typeof(StatusText),new FrameworkPropertyMetadata((d,e)=>{
     var viewer=((StatusText)d).Viewer;
     if(viewer!=null)viewer.ScrollToTop();
    }));
   }
  }
  internal static ScrollViewer StatusArea(StatusText text){
   var viewer=new ScrollViewer{MaxHeight=92,Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
   DockPanel.SetDock(viewer,Dock.Bottom);
   text.Viewer=viewer;
   return viewer;
  }
  Button Btn(string label,Action action){var b=new Button{Content=label,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,0)};b.Click+=(s,e)=>{try{action();}catch(Exception ex){ExperienceMemory.Current.TryObserve("tools",label,settings,"failed","工具面板操作未完成。",ex.Message);info.Text=ex.Message;}};return b;}
  Button AsyncBtn(string label,Func<Task> action){var b=new Button{Content=label,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,0)};b.Click+=async(s,e)=>{try{await action();}catch(Exception ex){info.Text=ex.Message;}};return b;}
  TextBox Box(){return new TextBox{Padding=new Thickness(8),Margin=new Thickness(0,0,8,10)};}
  ListBox List(){return new ListBox{Height=245,BorderThickness=new Thickness(0),Padding=new Thickness(5),HorizontalContentAlignment=HorizontalAlignment.Stretch};}
  void BuildApps(Panel p){
   appList=new AppPicker(tools.FindApps,LaunchApp,LoadApps,async()=>{
    var picker=new OpenFileDialog{Title="選擇要加入的Sunday程式",Filter="Windows 程式 (*.exe)|*.exe",CheckFileExists=true};
    if(picker.ShowDialog(this)==true){tools.AddApp(picker.FileName);await LoadApps();}
   });
   p.Children.Add(appList);
  }
  async Task<ToolOutcome> LaunchApp(string id,string name){
   var result=await tools.LaunchSelected(id,ActionOrigin.UserInterface,name,appLifetime.Token);
   await tools.VerifyLaunch(result,appLifetime.Token);
   if(!closing){
    try{record("開啟 "+name,result);}
    catch(Exception){result.Text+="\n聊天紀錄未能更新，請先核對啟動狀態。";}
   }
   return result;
  }
  async Task LoadApps(){
   try{
    info.Text="正在整理開始功能表與桌面捷徑…";
    await tools.RefreshApps();
    if(closing)return;
    appList.Refresh();
    info.Text="已找到 "+tools.FindApps("").Count+" 個程式，可在「程式別名」設定中文名稱。";
   }catch(Exception e){info.Text="無法整理程式，請重新整理："+e.Message;}
  }
  void BuildAppAliases(Panel p){
   var page=new ToolPage(p,"程式別名");
   var top=page.Section("目標與別名");
   top.Children.Add(new TextBlock{Text="讓 Sunday 記住你對程式的稱呼。聊天可輸入「ZzzSignalSearchExport 就是絕區零抽卡紀錄」。成功存檔才會顯示已記住；重開後仍可用。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
   top.Children.Add(new TextBlock{Text="目標程式",Margin=new Thickness(0,0,0,4)});var selected=new ComboBox{ItemTemplate=AppPicker.AliasTemplate(),Margin=new Thickness(0,0,0,8),Padding=new Thickness(6)};top.Children.Add(selected);var target=new TextBlock{Text="請先選擇目標程式",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};target.SetResourceReference(TextBlock.ForegroundProperty,"Accent");top.Children.Add(target);
   selected.SelectionChanged+=(s,e)=>{var app=selected.SelectedItem as AppEntry;target.Text=app==null?"請選擇目標程式":AppPicker.Summary(app);target.ToolTip=app==null?null:AppPicker.Details(app);target.TextWrapping=TextWrapping.NoWrap;target.TextTrimming=TextTrimming.CharacterEllipsis;};
   top.Children.Add(new TextBlock{Text="要記住的名稱",Margin=new Thickness(0,0,0,4)});var name=Box();name.ToolTip="輸入要記住的名稱，例如：絕區零抽卡紀錄";top.Children.Add(name);var list=List();
   Func<Task> reload=async()=>{await tools.RefreshApps();if(closing)return;selected.ItemsSource=tools.FindApps("");list.ItemsSource=AppAliasStore.Read();};
   var buttons=new WrapPanel{Margin=new Thickness(0,0,0,10)};top.Children.Add(buttons);
   buttons.Children.Add(Btn("儲存別名",()=>{var app=selected.SelectedItem as AppEntry;if(app==null){info.Text="請先選擇目標程式。";return;}var result=tools.RememberAppAlias(app.Id,name.Text.Trim(),"user-interface");info.Text=AppPicker.Summary(app)+" · "+result.Text;list.ItemsSource=AppAliasStore.Read();}));
   AliasList(page,list);
   page.Danger("刪除別名").Children.Add(Btn("刪除所選別名",()=>{var row=list.SelectedItem as AppAlias;if(row==null){info.Text="請先選擇要刪除的別名。";return;}tools.ForgetAppAlias(row.Alias);list.ItemsSource=AppAliasStore.Read();info.Text="已刪除別名「"+row.Alias+"」 · "+row.Name+" · "+row.Path+" "+row.Arguments+"，程式與捷徑仍保留。";}));buttons.Children.Add(AsyncBtn("重新整理",reload));
   reloadAliases=reload;
  }
  internal static void AliasList(ToolPage page,ListBox list){
   var item=new FrameworkElementFactory(typeof(TextBlock));
   var aliasText=new System.Windows.Data.MultiBinding{Mode=System.Windows.Data.BindingMode.OneWay,StringFormat="{0} → {1}\n{2} {3}",Bindings={new System.Windows.Data.Binding("Alias"),new System.Windows.Data.Binding("Name"),new System.Windows.Data.Binding("Path"),new System.Windows.Data.Binding("Arguments")}};
   item.SetBinding(TextBlock.TextProperty,aliasText);ToolPage.Summary(item);list.ItemTemplate=new DataTemplate{VisualTree=item};
   ToolPage.List(page.Section("已儲存的別名"),list,"尚未儲存別名。",null,aliasText);
  }
  void BuildFileLocations(Panel panel){
   var page=new ToolPage(panel,"檔案位置");var top=page.Section("單檔存取");
   top.Children.Add(new TextBlock{Text="你在求助對話中確認的檔案位置。只允許這些檔案，不會自動加入整個資料夾。刪除對應會撤回額外的單一檔案存取；若原本就在搜尋範圍內，仍可搜尋。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});var list=List();Action refresh=()=>list.ItemsSource=FileLocationStore.Read();var buttons=new WrapPanel();top.Children.Add(buttons);buttons.Children.Add(Btn("重新整理",refresh));
   ToolPage.List(page.Section("已記住的位置"),list,"尚未記住檔案位置。");
   page.Danger("撤回單檔存取").Children.Add(Btn("移除所選位置",()=>{var value=list.SelectedItem as FileLocation;if(value==null)return;FileLocationStore.Forget(value.Name);refresh();info.Text="已移除記住的位置，原始檔案保留。";}));try{refresh();}catch(Exception e){info.Text=e.Message;}}
  void BuildFiles(Panel p){
   var page=new ToolPage(p,"搜尋檔案");var main=page.Section("檔名與條件");
   fileQuery=Box();main.Children.Add(fileQuery);var top=new WrapPanel();main.Children.Add(top);
   search=Btn("搜尋",async()=>await Search());top.Children.Add(search);stop=Btn("停止",()=>{if(cancellation!=null)cancellation.Cancel();});stop.IsEnabled=false;top.Children.Add(stop);
   fileQuery.ToolTip="檔名關鍵字或 *.pdf；空白分隔表示同時符合";fileQuery.KeyDown+=async(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter)await Search();};
   var hint=new TextBlock{Text="依檔名搜尋；可輸入 報告、*.pdf 或 會議 *.docx",Margin=new Thickness(0,0,0,10),TextWrapping=TextWrapping.Wrap};main.Children.Add(hint);
   var results=page.Section("搜尋結果");var bottom=new WrapPanel();
   bottom.Children.Add(Btn("預覽圖片",()=>{var f=fileList.SelectedItem as FileHit;if(f!=null)FilePreview.Show(f,tools,this);}));bottom.Children.Add(Btn("開啟檔案",()=>UseFile(false)));bottom.Children.Add(Btn("顯示位置",()=>UseFile(true)));bottom.Children.Add(Btn("複製路徑",()=>{var f=fileList.SelectedItem as FileHit;if(f==null){info.Text="請先選擇檔案。";return;}Clipboard.SetText(f.Path);info.Text="已複製路徑。";}));
   fileList=List();fileList.ItemTemplate=FilePreview.Template(tools);ScrollViewer.SetHorizontalScrollBarVisibility(fileList,ScrollBarVisibility.Disabled);ToolPage.List(results,fileList,"尚無結果，請輸入檔名搜尋。","Path");results.Children.Add(bottom);
  }
  void BuildRecent(Panel p){
   var page=new ToolPage(p,"新檔案");var main=page.Section("最近新增與更名");
   var heading=new TextBlock{Text="背景偵測新增與更名的檔案。首次建立索引時，既有檔案不標為新檔。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};main.Children.Add(heading);
   var bar=new WrapPanel{Margin=new Thickness(0,10,0,0)};page.Section("所選檔案與清單").Children.Add(bar);
   Action refresh=()=>{var result=tools.Index.Recent("all");recentList.ItemsSource=result.Files;info.Text=result.Text;};
   bar.Children.Add(Btn("重新整理",()=>refresh()));bar.Children.Add(Btn("預覽圖片",()=>{var f=recentList.SelectedItem as FileHit;if(f!=null)FilePreview.Show(f,tools,this);}));bar.Children.Add(Btn("顯示位置",()=>{var f=recentList.SelectedItem as FileHit;if(f!=null){if(request!=null){Close();request("顯示檔案位置 "+f.Path);}else info.Text=tools.OpenFile(f.Path,true);}}));bar.Children.Add(Btn("標記所選為已看過",()=>{var f=recentList.SelectedItem as FileHit;if(f!=null){tools.Index.MarkSeen(new[]{f});refresh();}}));
   recentList=List();recentList.ItemTemplate=FilePreview.Template(tools);ScrollViewer.SetHorizontalScrollBarVisibility(recentList,ScrollBarVisibility.Disabled);ToolPage.List(main,recentList,"目前沒有新檔案。","Path");
   refreshRecent=refresh;
  }
  void BuildMemory(Panel p){p.Children.Add(new MemoryPanel(this,memory,settings,schedule));}
  void UseFile(bool reveal){var f=fileList.SelectedItem as FileHit;if(f==null){info.Text="請先選擇檔案。";return;}if(request!=null){Close();request((reveal?"顯示檔案位置 ":"開啟檔案 ")+f.Path);return;}string result=tools.OpenFile(f.Path,reveal);info.Text=result;record((reveal?"顯示位置 ":"開啟檔案 ")+f.Name,new ToolOutcome{Success=true,Text=result+"\n"+f.Path});}
  async Task Search(){if(cancellation!=null)return;string query=fileQuery.Text;if(request!=null){Close();request("找檔案 "+query);return;}search.IsEnabled=false;stop.IsEnabled=true;cancellation=new CancellationTokenSource();info.Text="正在搜尋檔名…";
   try{var result=await tools.Search(query,"all",cancellation.Token);if(closing)return;fileList.ItemsSource=result.Files;info.Text=result.Text;record("找檔案 "+query,result);}catch(OperationCanceledException){info.Text="搜尋已停止。";}catch(Exception e){ExperienceMemory.Current.TryObserve("search_files","all:"+query,settings,"failed","搜尋操作未完成。",e.Message);info.Text="搜尋失敗："+e.Message;}finally{cancellation.Dispose();cancellation=null;search.IsEnabled=true;stop.IsEnabled=false;}
  }
  void BuildRoots(Panel p){
   var page=new ToolPage(p,"搜尋範圍");var main=page.Section("索引資料夾");
   var text=new TextBlock{Text="只搜尋下面資料夾中的檔名。可加入專案資料夾；移除範圍不會刪除檔案。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};main.Children.Add(text);
   var bottom=new WrapPanel();main.Children.Add(bottom);
   bottom.Children.Add(Btn("加入資料夾",()=>{using(var picker=new Forms.FolderBrowserDialog{Description="選擇可搜尋的本機資料夾",ShowNewFolderButton=false}){if(picker.ShowDialog()==Forms.DialogResult.OK){tools.AddFolder(picker.SelectedPath);rootList.ItemsSource=tools.Folders();info.Text="已加入搜尋範圍。";}}}));
   var folders=page.Section("目前範圍");
   page.Danger("移除搜尋範圍").Children.Add(Btn("移除範圍",()=>{string selected=rootList.SelectedItem as string;if(selected!=null){tools.RemoveFolder(selected);rootList.ItemsSource=tools.Folders();info.Text="已移除搜尋範圍；檔案未變更。";}}));
   rootList=List();rootList.ItemsSource=tools.Folders();ToolPage.List(folders,rootList,"尚未加入資料夾。");
  }
 }
 internal static class ToolboxVisibility {
  internal static bool HideAll(Window chat,Window tools,Window pet){
   bool visible=tools!=null&&tools.IsVisible;
   if(visible)tools.Hide();
   chat.Hide();
   pet.Hide();
   return visible;
  }
  internal static void Attach(Window window,Func<bool> keepRunning,Action collapse=null){
   if(collapse==null)collapse=window.Hide;
   window.StateChanged+=delegate{if(window.WindowState==WindowState.Minimized)collapse();};
   window.Closing+=(s,e)=>{if(keepRunning()){e.Cancel=true;collapse();}};
  }
  internal static void Show(Window window){
   if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
   window.Show();
   window.Activate();
  }
 }
 // Only the active panel is mounted, preserving the old Loaded/Unloaded lifecycle.
 internal sealed class ToolNavigation : Grid {
  internal static readonly string[][] Groups={
   new[]{"程式與檔案","開啟程式","程式別名","搜尋檔案","新檔案","搜尋範圍","檔案位置","檔案整理",ScreenshotPage.Title,DocumentPage.Title},
   new[]{"記憶與互動","記憶","經驗"},
   new[]{"任務與研究","任務與技能","程式工作區","Codex 協作","知識庫","網路研究","Bilibili 影片"},
   new[]{"整合","Discord","無人值守"},
   new[]{"系統與安全","系統監控","權限","備份復原"}
  };
  readonly Dictionary<string,Panel> pages=new Dictionary<string,Panel>();
  readonly Dictionary<string,string> last=new Dictionary<string,string>();
  readonly StackPanel rows=new StackPanel{Margin=new Thickness(6)};
  readonly ScrollViewer rail=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
  readonly DockPanel menu=new DockPanel();
  readonly ContentControl body=new ContentControl{Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
  internal readonly Button Toggle=new Button{Margin=new Thickness(3),MinHeight=36};
  internal string Current{get;private set;}
  internal event Action<string> Changed;
  bool narrow,expanded;

  internal ToolNavigation(Dictionary<string,Action<Panel>> builders){
   RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   RowDefinitions.Add(new RowDefinition());
   ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   ColumnDefinitions.Add(new ColumnDefinition());
   SetRow(body,1);SetColumn(body,1);
   Children.Add(menu);Children.Add(body);
   // Scope implicit NightPage styles to the navigation, away from legacy panels.
   NightPage.Theme(menu);
   menu.SetResourceReference(BackgroundProperty,"Surface");
   DockPanel.SetDock(Toggle,Dock.Top);menu.Children.Add(Toggle);
   rail.Content=rows;menu.Children.Add(rail);
   Toggle.Click+=delegate{Expand(!expanded);};
   menu.PreviewKeyDown+=(s,e)=>{
    if(narrow&&expanded&&e.Key==Key.Escape){Expand(false);e.Handled=true;}
    else if(e.Key==Key.Up||e.Key==Key.Down){
     var focus=Keyboard.FocusedElement as UIElement;
     if(focus!=null)e.Handled=focus.MoveFocus(new TraversalRequest(e.Key==Key.Up?FocusNavigationDirection.Up:FocusNavigationDirection.Down));
    }
   };
   menu.PreviewTextInput+=(s,e)=>{
    if(String.IsNullOrEmpty(e.Text)||String.IsNullOrWhiteSpace(e.Text))return;
    var choices=rows.Children.Cast<Button>().ToList();
    int start=choices.IndexOf(Keyboard.FocusedElement as Button);
    var hit=choices.Skip(start+1).Concat(choices.Take(start+1)).FirstOrDefault(b=>((string)b.Tag).StartsWith(e.Text,StringComparison.CurrentCultureIgnoreCase));
    if(hit==null)return;
    string key=(string)hit.Tag;
    Select(last.ContainsKey(key)?last[key]:key);
    if(narrow)Expand(true);
    hit.Focus();e.Handled=true;
   };
   foreach(var group in Groups){
    string category=group[0];last.Add(category,group[1]);
    Row(category,true).Click+=delegate{Select(last[category]);};
    foreach(string page in group.Skip(1)){
     Row(page,false).Click+=delegate{Select(page);if(narrow)Expand(false);};
    }
   }
   // Preserve construction order independently of presentation order.
   foreach(string name in builders.Keys.Union(Groups.SelectMany(g=>g.Skip(1)))){
    var panel=new DockPanel{Margin=new Thickness(10)};
    pages.Add(name,panel);
    try{
     builders[name](panel);
     if(panel.Children.Count==0)throw new InvalidOperationException();
    }catch(Exception){
     panel.Children.Clear();
     NightPage.Theme(panel);
     NightPage.Label(panel,"！此頁無法載入。請關閉工具視窗後重新開啟，或先切換到其他頁面。","Danger","Feedback");
    }
   }
   Select(Groups[0][1]);
   Resize(true);
   SizeChanged+=(s,e)=>{bool compact=ActualWidth<840;if(narrow!=compact)Resize(compact);};
  }
  Button Row(string name,bool category){
   var row=new Button{Tag=name,Margin=new Thickness(category?3:18,3,3,3),MinHeight=36,
    FontWeight=category?FontWeights.Bold:FontWeights.Normal,HorizontalContentAlignment=HorizontalAlignment.Left};
   AutomationProperties.SetName(row,name);
   row.SetResourceReference(StyleProperty,"ToolRow");
   row.GotKeyboardFocus+=delegate{row.BringIntoView();};
   rows.Children.Add(row);return row;
  }
  void Resize(bool compact){
   narrow=compact;
   SetColumn(menu,narrow?1:0);
   menu.Width=narrow?Double.NaN:208;
   Toggle.Visibility=narrow?Visibility.Visible:Visibility.Collapsed;
   expanded=false;RenderSelection();
  }
  void Expand(bool open){
   expanded=open;RenderSelection();
   if(open)rows.Children.Cast<Button>().First(b=>(string)b.Tag==Current).Focus();
   else Toggle.Focus();
  }
  internal void Select(string page){
   if(Current==page)return;
   var group=Groups.Single(g=>g.Skip(1).Contains(page));
   last[group[0]]=page;
   Current=page;body.Content=pages[page];
   RenderSelection();
   if(rail.IsVisible)rows.Children.Cast<Button>().First(b=>(string)b.Tag==page).BringIntoView();
   if(Changed!=null)Changed(page);
  }
  void RenderSelection(){
   var group=Groups.Single(g=>g.Skip(1).Contains(Current));
   Toggle.Content=expanded?"收合分類  ▴":group[0]+"  ›  "+Current+"  ▾";
   rail.Visibility=narrow&&!expanded?Visibility.Collapsed:Visibility.Visible;
   body.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
   SetRowSpan(menu,narrow&&!expanded?1:2);
   foreach(Button row in rows.Children){
    var name=(string)row.Tag;
    bool category=last.ContainsKey(name),active=name==Current||name==group[0];
    row.Visibility=category||group.Contains(name)?Visibility.Visible:Visibility.Collapsed;
    row.Content=(category?(active?"▾  ":"▸  "):(active?"✓  ":"    "))+name;
    if(name==ScreenshotPage.Title)row.Content=new TextBlock{Text=(string)row.Content,TextWrapping=TextWrapping.Wrap};
    AutomationProperties.SetItemStatus(row,active?(category?"目前分類":"目前頁面"):"");
    row.SetResourceReference(Control.ForegroundProperty,active?"Accent":"Ink");
    row.SetResourceReference(Control.BackgroundProperty,active?"Raised":"Surface");
    row.SetResourceReference(Control.BorderBrushProperty,active?"Accent":"Divider");
   }
  }
 }
}
