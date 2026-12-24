using System;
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
  ListBox appList,fileList,rootList,recentList;TextBox appQuery,fileQuery;StatusText info;Button search,stop;TabControl tabs;CancellationTokenSource cancellation;bool closing;SystemMonitor monitor;
  static Brush Ink=new SolidColorBrush(Color.FromRgb(243,237,229));
  public Toolbox(Window owner,LocalTools engine,Settings config,Action<string,ToolOutcome> onResult,Message show=null,AutoMemoryService autoMemory=null,Action<string> modelRequest=null)
   :this(owner,engine,config,onResult,show,autoMemory,modelRequest,null){}
  readonly DiarySchedule schedule;
  internal Toolbox(Window owner,LocalTools engine,Settings config,Action<string,ToolOutcome> onResult,Message show,AutoMemoryService autoMemory,Action<string> modelRequest,DiarySchedule schedule){
   this.schedule=schedule;
   request=modelRequest;memory=autoMemory;tools=engine;settings=config;record=onResult;Title="7RD // SUNDAY · 本機工具";Width=900;Height=780;MinWidth=700;MinHeight=620;Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=new SolidColorBrush(Color.FromRgb(22,25,43));Foreground=Ink;FontFamily=owner.FontFamily;FontSize=14;
   var root=new DockPanel{Margin=new Thickness(20)};Content=root;
   var header=new DockPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
   var enable=new CheckBox{Content="啟用本機工具",IsChecked=settings.LocalToolsEnabled,VerticalAlignment=VerticalAlignment.Center,Foreground=Ink};DockPanel.SetDock(enable,Dock.Right);header.Children.Add(enable);var title=new TextBlock{Text="本機工具",FontSize=25,FontWeight=FontWeights.Bold,Foreground=Ink};
   DockPanel.SetDock(title,Dock.Left);header.Children.Add(title);
   info=new StatusText{Text="開程式與找檔案都在這台電腦執行。",TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(225,202,165)),Margin=new Thickness(0,12,0,0)};var status=StatusArea(info);root.Children.Add(status);

   tabs=new TabControl{Background=Brushes.Transparent};root.Children.Add(tabs);
   BuildApps();BuildFiles();BuildRecent();BuildRoots();BuildMemory();BuildAppAliases();BuildFileLocations();Tab("經驗").Children.Add(new ExperiencePanel(this,ExperienceMemory.Current));var monitoring=Tab("系統監控");monitor=new SystemMonitor(tools,settings);monitoring.Children.Add(monitor);AddSecureTab("權限",()=>new SafetyPanel(this));AddSecureTab("程式工作區",()=>new WorkPanel(this));AddSecureTab("備份復原",()=>new BackupPanel(this));AddSecureTab("知識庫",()=>new KnowledgePanel(this,settings));AddSecureTab("Codex 協作",()=>new CodexPanel(this,settings));AddSecureTab("任務與技能",()=>new AgentPanel(this,settings));AddSecureTab("網路研究",()=>new WebResearchPanel(this,settings));AddSecureTab("Bilibili 影片",()=>new BilibiliPanel(this,settings));AddSecureTab("檔案整理",()=>new OrganizePanel(this));AddSecureTab("無人值守",()=>new AwayPanel());AddSecureTab("Discord",()=>new ScrollViewer{Content=new DiscordPanel(settings,schedule==null?null:schedule.Speech),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   header.Children.Add(Navigation(tabs));
   enable.Click+=(s,e)=>{try{settings.LocalToolsEnabled=enable.IsChecked==true;Storage.SaveSettings(settings);info.Text=settings.LocalToolsEnabled?"程式啟動與檔案開啟已開啟。":"程式啟動與檔案開啟已關閉；索引、記憶與監控仍可使用。";}catch(Exception ex){info.Text=ex.Message;}};
   Loaded+=async(s,e)=>{await LoadApps();if(show!=null&&show.Files!=null){fileList.ItemsSource=show.Files;tabs.SelectedIndex=1;info.Text=show.Text;}};
   Closing+=(s,e)=>{closing=true;if(cancellation!=null)cancellation.Cancel();monitor.DisposeCounters();};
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
  internal static FrameworkElement Navigation(TabControl pages){
   var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   var label=new TextBlock{Text="切換分頁",Foreground=Ink,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
   var jump=new ComboBox{Width=174,MaxDropDownHeight=300,Padding=new Thickness(6,4,6,4),
    ItemsSource=pages.Items.Cast<TabItem>().Select(x=>Convert.ToString(x.Header)).ToArray(),
    SelectedIndex=pages.SelectedIndex,ToolTip="選擇工具分頁，可輸入名稱的開頭快速定位"};
   System.Windows.Automation.AutomationProperties.SetName(jump,"切換工具分頁");
   bar.Children.Add(label);bar.Children.Add(jump);
   jump.SelectionChanged+=(s,e)=>{
    if(jump.SelectedIndex>=0&&pages.SelectedIndex!=jump.SelectedIndex)pages.SelectedIndex=jump.SelectedIndex;
   };
   pages.SelectionChanged+=(s,e)=>{
    if(e.OriginalSource==pages&&jump.SelectedIndex!=pages.SelectedIndex)jump.SelectedIndex=pages.SelectedIndex;
   };
   return bar;
  }
  void AddSecureTab(string name,Func<UIElement> create){var panel=Tab(name);try{panel.Children.Add(create());}catch(Exception e){panel.Children.Add(SecurePanel.Label("此頁無法載入："+e.Message+"。原檔保留，其他頁仍可使用。"));}}
  Panel Tab(string name){var panel=new DockPanel{Margin=new Thickness(14),LastChildFill=true};tabs.Items.Add(new TabItem{Header=name,Content=panel});return panel;}
  Button Btn(string label,Action action){var b=new Button{Content=label,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,0)};b.Click+=(s,e)=>{try{action();}catch(Exception ex){ExperienceMemory.Current.TryObserve("tools",label,settings,"failed","工具面板操作未完成。",ex.Message);info.Text=ex.Message;}};return b;}
  Button AsyncBtn(string label,Func<Task> action){var b=new Button{Content=label,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,0)};b.Click+=async(s,e)=>{try{await action();}catch(Exception ex){info.Text=ex.Message;}};return b;}
  TextBox Box(){return new TextBox{Padding=new Thickness(8),MinWidth=200,Margin=new Thickness(0,0,8,10)};}
  ListBox List(){return new ListBox{Background=new SolidColorBrush(Color.FromRgb(241,247,247)),BorderThickness=new Thickness(0),Padding=new Thickness(5),HorizontalContentAlignment=HorizontalAlignment.Stretch};}
  void BuildApps(){var p=Tab("開啟程式");var top=new DockPanel();DockPanel.SetDock(top,Dock.Top);p.Children.Add(top);var refresh=Btn("重新整理",async()=>await LoadApps());DockPanel.SetDock(refresh,Dock.Right);top.Children.Add(refresh);appQuery=Box();appQuery.ToolTip="依名稱篩選程式";top.Children.Add(appQuery);
   var bottom=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);p.Children.Add(bottom);
   bottom.Children.Add(Btn("開啟所選程式",()=>{var app=appList.SelectedItem as AppEntry;if(app==null){info.Text="請先選擇程式。";return;}if(request!=null){Close();request("開啟 "+app.Name);return;}var result=tools.BeginLaunch(app.Id,ActionOrigin.UserInterface);info.Text=result.Text;record("開啟 "+app.Name,result);}));
   bottom.Children.Add(AsyncBtn("加入 .exe",async()=>{var picker=new OpenFileDialog{Title="選擇要加入的Sunday程式",Filter="Windows 程式 (*.exe)|*.exe",CheckFileExists=true};if(picker.ShowDialog(this)==true){tools.AddApp(picker.FileName);await LoadApps();}}));
   appList=List();appList.DisplayMemberPath="Name";p.Children.Add(appList);appQuery.TextChanged+=(s,e)=>appList.ItemsSource=tools.FindApps(appQuery.Text);
  }
  async Task LoadApps(){try{info.Text="正在整理開始功能表與桌面捷徑…";await tools.RefreshApps();if(closing)return;appList.ItemsSource=tools.FindApps(appQuery.Text);info.Text="已找到 "+tools.FindApps("").Count+" 個程式；可在「程式別名」設定中文名稱。";}catch(Exception e){info.Text="無法整理程式："+e.Message;}}
  void BuildAppAliases(){
   var p=Tab("程式別名");var tab=(TabItem)tabs.Items[tabs.Items.Count-1];var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);p.Children.Add(top);
   top.Children.Add(new TextBlock{Text="讓 Sunday 記住你對程式的稱呼。聊天可輸入「ZzzSignalSearchExport 就是絕區零抽卡紀錄」。成功存檔才會顯示已記住；重開後仍可用。",Foreground=Brushes.LightGray,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
   top.Children.Add(new TextBlock{Text="目標程式",Foreground=Brushes.White,Margin=new Thickness(0,0,0,4)});var selected=new ComboBox{DisplayMemberPath="Name",Margin=new Thickness(0,0,0,8),Padding=new Thickness(6)};top.Children.Add(selected);var target=new TextBlock{Text="請先選擇目標程式",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Wheat,Margin=new Thickness(0,0,0,8)};top.Children.Add(target);
   selected.SelectionChanged+=(s,e)=>{var app=selected.SelectedItem as AppEntry;target.Text=app==null?"請選擇目標程式":app.Path+(String.IsNullOrEmpty(app.Arguments)?"":"\n"+app.Arguments);};
   top.Children.Add(new TextBlock{Text="要記住的名稱",Foreground=Brushes.White,Margin=new Thickness(0,0,0,4)});var name=Box();name.ToolTip="輸入要記住的名稱，例如：絕區零抽卡紀錄";top.Children.Add(name);var list=List();var item=new FrameworkElementFactory(typeof(TextBlock));item.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding());item.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);list.ItemTemplate=new DataTemplate{VisualTree=item};ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
   Func<Task> reload=async()=>{await tools.RefreshApps();if(closing)return;selected.ItemsSource=tools.FindApps("");list.ItemsSource=AppAliasStore.Read();};
   var buttons=new WrapPanel{Margin=new Thickness(0,0,0,10)};top.Children.Add(buttons);
   buttons.Children.Add(Btn("儲存別名",()=>{var app=selected.SelectedItem as AppEntry;if(app==null){info.Text="請先選擇目標程式。";return;}var result=tools.RememberAppAlias(app.Id,name.Text.Trim(),"user-interface");info.Text=result.Text;list.ItemsSource=AppAliasStore.Read();}));
   buttons.Children.Add(Btn("刪除所選別名",()=>{var row=list.SelectedItem as AppAlias;if(row==null){info.Text="請先選擇要刪除的別名。";return;}tools.ForgetAppAlias(row.Alias);list.ItemsSource=AppAliasStore.Read();info.Text="已刪除別名；程式與捷徑仍保留。";}));buttons.Children.Add(AsyncBtn("重新整理",reload));p.Children.Add(list);
   tabs.SelectionChanged+=async(s,e)=>{if(e.OriginalSource!=tabs||!tab.IsSelected)return;try{await reload();}catch(Exception ex){info.Text=ex.Message;}};
  }
  void BuildFileLocations(){var panel=Tab("檔案位置");var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);top.Children.Add(new TextBlock{Text="你在求助對話中確認的檔案位置。只允許這些檔案，不會自動加入整個資料夾。刪除對應會撤回額外的單一檔案存取；若原本就在搜尋範圍內，仍可搜尋。",Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});var list=List();var template=new FrameworkElementFactory(typeof(TextBlock));template.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding());template.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);list.ItemTemplate=new DataTemplate{VisualTree=template};Action refresh=()=>list.ItemsSource=FileLocationStore.Read();var buttons=new WrapPanel();top.Children.Add(buttons);buttons.Children.Add(Btn("重新整理",refresh));buttons.Children.Add(Btn("移除所選位置",()=>{var value=list.SelectedItem as FileLocation;if(value==null)return;FileLocationStore.Forget(value.Name);refresh();info.Text="已移除記住的位置，原始檔案保留。";}));panel.Children.Add(list);try{refresh();}catch(Exception e){info.Text=e.Message;}}
  void BuildFiles(){var p=Tab("搜尋檔案");var top=new DockPanel();DockPanel.SetDock(top,Dock.Top);p.Children.Add(top);
   search=Btn("搜尋",async()=>await Search());DockPanel.SetDock(search,Dock.Right);top.Children.Add(search);stop=Btn("停止",()=>{if(cancellation!=null)cancellation.Cancel();});stop.IsEnabled=false;DockPanel.SetDock(stop,Dock.Right);top.Children.Add(stop);
   fileQuery=Box();fileQuery.ToolTip="檔名關鍵字或 *.pdf；空白分隔表示同時符合";top.Children.Add(fileQuery);fileQuery.KeyDown+=async(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter)await Search();};
   var hint=new TextBlock{Text="依檔名搜尋；可輸入 報告、*.pdf 或 會議 *.docx",Foreground=Brushes.LightGray,Margin=new Thickness(0,0,0,10),TextWrapping=TextWrapping.Wrap};DockPanel.SetDock(hint,Dock.Top);p.Children.Add(hint);
   var bottom=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);p.Children.Add(bottom);
   bottom.Children.Add(Btn("預覽圖片",()=>{var f=fileList.SelectedItem as FileHit;if(f!=null)FilePreview.Show(f,tools,this);}));bottom.Children.Add(Btn("開啟檔案",()=>UseFile(false)));bottom.Children.Add(Btn("顯示位置",()=>UseFile(true)));bottom.Children.Add(Btn("複製路徑",()=>{var f=fileList.SelectedItem as FileHit;if(f==null){info.Text="請先選擇檔案。";return;}Clipboard.SetText(f.Path);info.Text="已複製路徑。";}));
   fileList=List();fileList.ItemTemplate=FilePreview.Template(tools);ScrollViewer.SetHorizontalScrollBarVisibility(fileList,ScrollBarVisibility.Disabled);p.Children.Add(fileList);
  }
  void BuildRecent(){var p=Tab("新檔案");var heading=new TextBlock{Text="背景偵測新增與更名的檔案。首次建立索引時，既有檔案不標為新檔。",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(heading,Dock.Top);p.Children.Add(heading);
   var bar=new WrapPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(bar,Dock.Bottom);p.Children.Add(bar);
   Action refresh=()=>{var result=tools.Index.Recent("all");recentList.ItemsSource=result.Files;info.Text=result.Text;};
   bar.Children.Add(Btn("重新整理",()=>refresh()));bar.Children.Add(Btn("預覽圖片",()=>{var f=recentList.SelectedItem as FileHit;if(f!=null)FilePreview.Show(f,tools,this);}));bar.Children.Add(Btn("顯示位置",()=>{var f=recentList.SelectedItem as FileHit;if(f!=null){if(request!=null){Close();request("顯示檔案位置 "+f.Path);}else info.Text=tools.OpenFile(f.Path,true);}}));bar.Children.Add(Btn("標記所選為已看過",()=>{var f=recentList.SelectedItem as FileHit;if(f!=null){tools.Index.MarkSeen(new[]{f});refresh();}}));
   recentList=List();recentList.ItemTemplate=FilePreview.Template(tools);ScrollViewer.SetHorizontalScrollBarVisibility(recentList,ScrollBarVisibility.Disabled);p.Children.Add(recentList);
   var tab=(TabItem)tabs.Items[tabs.Items.Count-1];tabs.SelectionChanged+=(s,e)=>{if(e.OriginalSource==tabs&&tab.IsSelected)refresh();};
  }
  void BuildMemory(){var p=Tab("記憶");p.Children.Add(new MemoryPanel(this,memory,settings,schedule));}
  void UseFile(bool reveal){var f=fileList.SelectedItem as FileHit;if(f==null){info.Text="請先選擇檔案。";return;}if(request!=null){Close();request((reveal?"顯示檔案位置 ":"開啟檔案 ")+f.Path);return;}string result=tools.OpenFile(f.Path,reveal);info.Text=result;record((reveal?"顯示位置 ":"開啟檔案 ")+f.Name,new ToolOutcome{Success=true,Text=result+"\n"+f.Path});}
  async Task Search(){if(cancellation!=null)return;string query=fileQuery.Text;if(request!=null){Close();request("找檔案 "+query);return;}search.IsEnabled=false;stop.IsEnabled=true;cancellation=new CancellationTokenSource();info.Text="正在搜尋檔名…";
   try{var result=await tools.Search(query,"all",cancellation.Token);if(closing)return;fileList.ItemsSource=result.Files;info.Text=result.Text;record("找檔案 "+query,result);}catch(OperationCanceledException){info.Text="搜尋已停止。";}catch(Exception e){ExperienceMemory.Current.TryObserve("search_files","all:"+query,settings,"failed","搜尋操作未完成。",e.Message);info.Text="搜尋失敗："+e.Message;}finally{cancellation.Dispose();cancellation=null;search.IsEnabled=true;stop.IsEnabled=false;}
  }
  void BuildRoots(){var p=Tab("搜尋範圍");var text=new TextBlock{Text="只搜尋下面資料夾中的檔名。可加入專案資料夾；移除範圍不會刪除檔案。",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(text,Dock.Top);p.Children.Add(text);
   var bottom=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);p.Children.Add(bottom);
   bottom.Children.Add(Btn("加入資料夾",()=>{using(var picker=new Forms.FolderBrowserDialog{Description="選擇可搜尋的本機資料夾",ShowNewFolderButton=false}){if(picker.ShowDialog()==Forms.DialogResult.OK){tools.AddFolder(picker.SelectedPath);rootList.ItemsSource=tools.Folders();info.Text="已加入搜尋範圍。";}}}));
   bottom.Children.Add(Btn("移除範圍",()=>{string selected=rootList.SelectedItem as string;if(selected!=null){tools.RemoveFolder(selected);rootList.ItemsSource=tools.Folders();info.Text="已移除搜尋範圍；檔案未變更。";}}));
   rootList=List();rootList.ItemsSource=tools.Folders();p.Children.Add(rootList);
  }
 }
}
