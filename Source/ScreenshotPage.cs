using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Forms=System.Windows.Forms;

namespace WhaleDesk {
 internal sealed class ScreenshotPage {
  internal const string Title="整理截圖";
  readonly ListBox list=new ListBox{Height=300};
  internal readonly ScreenshotPreview Preview=new ScreenshotPreview();
  readonly CheckBox recursive=new CheckBox{Content="含子資料夾",VerticalAlignment=VerticalAlignment.Center};
  readonly TextBlock location,summary,classification;
  readonly Button scan,classify,clear,filter,applyBatch,undoBatch;
  readonly ComboBox batchChoice=new ComboBox{ItemsSource=ScreenshotClassifier.Choices(),MinWidth=98};
  bool lowOnly;
  CancellationTokenSource running;
  internal bool Running {get{return running!=null;}}
  internal string Progress {get;private set;}
  internal void Cancel(){if(running!=null)running.Cancel();}
  string folder;
  ScreenshotPlan plan=new ScreenshotPlan();

  internal ScreenshotPage(Panel host,CancellationToken lifetime,Func<string,bool> confirm=null,Settings settings=null,
   ScreenshotClassifier classifier=null,ScreenshotAuto auto=null){
   var page=new ToolPage(host,Title);
   if(confirm==null)confirm=message=>MessageBox.Show(Window.GetWindow(host),message,Title,
    MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;
   var controls=new WrapPanel();
   var actions=new WrapPanel();
   var bar=new WrapPanel();
   bool occupied=false;
   var autoControls=auto==null?null:Automatic(page,auto,confirm,working=>{
    if(!occupied)controls.IsEnabled=actions.IsEnabled=bar.IsEnabled=!working;
   });
   var scope=page.Section("盤點範圍");
   NightPage.Label(scope,"盤點最多 "+ScreenshotPlan.Limit+" 張，略過根目錄下的「整理後」。勾選不會更動檔案，確認搬移後才會寫入復原紀錄。");
   location=NightPage.Label(scope,"尚未選擇資料夾","Ink");
   scope.Children.Add(controls);
   var browse=NightPage.Button(controls,"選擇資料夾");
   controls.Children.Add(recursive);
   scan=NightPage.Button(controls,"開始盤點");
   scan.IsEnabled=false;
   var results=page.Section("整理計畫");
   var conflict=NightPage.Label(results,"","Accent");
   NightPage.Label(results,"盤點與內容分類會先套用快取，本機 4B 只判讀未命中的圖片。手動改類別只更新本次建議，不寫入快取。重新盤點、內容分類或清除分類會重設手動修改。");
   results.Children.Add(bar);
   classify=NightPage.Button(bar,"內容分類");
   var cancel=NightPage.Button(bar,"取消分類");
   clear=NightPage.Button(bar,"清除分類");
   classify.IsEnabled=cancel.IsEnabled=clear.IsEnabled=false;
   classification=NightPage.Label(results,"","Ink");
   results.Children.Add(actions);
   filter=NightPage.Button(actions,"只看低信心");
   filter.IsEnabled=false;
   filter.Click+=delegate{ShowItems(!lowOnly);};
   NightPage.Button(actions,"全選").Click+=delegate{SelectAll(true);};
   NightPage.Button(actions,"全不選").Click+=delegate{SelectAll(false);};
   var move=NightPage.Button(actions,"執行搬移");
   var undo=NightPage.Button(actions,"復原上一批");
   var history=new MoveHistoryPanel(results,actions,ScreenshotMove.History,lifetime);
   var edits=new WrapPanel();
   results.Children.Add(edits);
   edits.SetBinding(UIElement.IsEnabledProperty,new Binding("IsEnabled"){Source=actions});
   NightPage.Label(edits,"批次類別","Ink").VerticalAlignment=VerticalAlignment.Center;
   System.Windows.Automation.AutomationProperties.SetName(batchChoice,"批次類別");
   edits.Children.Add(batchChoice);
   applyBatch=NightPage.Button(edits,"套用至勾選項目");
   undoBatch=NightPage.Button(edits,"復原批次改類別");
   batchChoice.SelectionChanged+=delegate{UpdateBatchButtons();};
   applyBatch.Click+=delegate{
    plan.ApplyBatch((string)batchChoice.SelectedItem,lowOnly);
    UpdateBatchButtons();
   };
   undoBatch.Click+=delegate{
    plan.UndoBatch();
    UpdateBatchButtons();
   };
   UpdateBatchButtons();
   var report=new TextBlock{TextWrapping=TextWrapping.Wrap};
   report.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
   var feedback=new ScrollViewer{Content=report,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   results.Children.Add(feedback);
   summary=NightPage.Label(results,plan.Summary,"Ink");
   var check=new FrameworkElementFactory(typeof(CheckBox));
   check.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Top);
   check.SetValue(FrameworkElement.MarginProperty,new Thickness(0,2,6,0));
   check.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,new Binding("Name"));
   check.SetBinding(CheckBox.IsCheckedProperty,new Binding("Selected"){Mode=BindingMode.TwoWay,NotifyOnSourceUpdated=true});
   var row=new FrameworkElementFactory(typeof(DockPanel));
   row.AppendChild(check);
   var choice=new FrameworkElementFactory(typeof(ComboBox));
   choice.SetResourceReference(FrameworkElement.StyleProperty,"ToolPicker");
   choice.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Top);
   choice.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,8,0));
   choice.SetValue(FrameworkElement.MinWidthProperty,98.0);
   choice.SetValue(ItemsControl.ItemsSourceProperty,ScreenshotClassifier.Choices());
   choice.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,new Binding("Name"){StringFormat="類別 {0}"});
   choice.SetBinding(ComboBox.SelectedItemProperty,new Binding("Choice"){Mode=BindingMode.TwoWay,NotifyOnSourceUpdated=true});
   row.AppendChild(choice);
   var text=new FrameworkElementFactory(typeof(TextBlock));
   text.SetBinding(TextBlock.TextProperty,new Binding("Detail"));
   text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
   row.AppendChild(text);
   list.ItemTemplate=new DataTemplate{VisualTree=row};
   VirtualizingStackPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
   ScrollViewer.SetCanContentScroll(list,true);
   Binding.AddSourceUpdatedHandler(list,(s,e)=>{
    UpdateSummary();
   });
   NightPage.Label(results,"篩選時只對顯示的項目全選、全不選、套用類別或搬移。可復原最近一次批次改類別，保留之後的逐張修改。選「未分類」恢復月份建議。點選列文字可在下方預覽，點圖片開啟原圖。");
   ToolPage.List(results,list,"盤點後會在這裡列出圖片與建議。","Detail");
   Preview.Attach(results,settings);
   list.SelectionChanged+=(s,e)=>{if(e.OriginalSource==list)Preview.Select(plan.Root,list.SelectedItem as ScreenshotItem);};
   Action<string> operation=reason=>{
    bool free=reason==null;
    occupied=!free;
    conflict.Text=reason;
    conflict.Visibility=free?Visibility.Collapsed:Visibility.Visible;
    controls.IsEnabled=actions.IsEnabled=list.IsEnabled=free;
    if(auto!=null){autoControls.IsEnabled=free;auto.Manual(!free);}
   };
   conflict.Visibility=Visibility.Collapsed;
   cancel.Click+=delegate{if(running!=null){cancel.IsEnabled=false;running.Cancel();}};
   clear.Click+=delegate{
    foreach(var item in plan.Items)item.Suggest();
    Display(plan);
   };
   classify.Click+=async delegate{
    if(running!=null||plan.Items.Count==0)return;
    running=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
    operation("內容分類中，暫停盤點、搬移、復原與修改建議。可收合到系統匣繼續。");
    if(lowOnly)ShowItems(false);
    classify.IsEnabled=clear.IsEnabled=false;
    cancel.IsEnabled=true;
    report.Text="";
    try{
     var worker=classifier??new ScreenshotClassifier(settings);
     Progress="手動分類 0/"+plan.Items.Count;
     classification.Text=await worker.Run(plan,running.Token,s=>classification.Text=s,auto,
      (done,status)=>Progress="手動分類 "+done+"/"+plan.Items.Count+" · "+status);
    }catch(Exception){classification.Text="分類中斷，請核對建議或清除分類。";}
    finally{
     running.Dispose();running=null;
     Progress=String.Join(" · ",classification.Text.Split(new[]{" · "},StringSplitOptions.None).Take(2));
     operation(null);
     cancel.IsEnabled=false;
     classify.IsEnabled=clear.IsEnabled=true;
     ShowItems(false);
    }
   };
   Func<bool,MoveHistoryItem,Task> execute=async (restore,selected)=>{
    operation((restore?"復原":"搬移")+"中，暫停盤點、分類與其他檔案操作。");
    bar.IsEnabled=false;
    feedback.ScrollToHome();
    try{
     var batch=selected!=null?null:restore?await Task.Run(()=>ScreenshotMove.Last(),lifetime):ScreenshotBatch.Prepare(plan,lowOnly);
     if(selected==null&&batch==null){report.Text="沒有可復原的批次。";return;}
     string message=selected!=null?selected.Prompt:restore?
      "復原上一批剩餘 "+batch.Remaining.Count+" 項？\n搬回原始位置："+batch.Root+" 及其子資料夾":
      "搬移"+(lowOnly?"低信心清單中":"")+"勾選的 "+batch.Entries.Length+" 項（"+batch.Entries.Sum(i=>i.Bytes).ToString("N0")+" B）？\n目的地："+Path.Combine(batch.Root,"整理後")+
      "\n可從搬移歷史選擇批次復原。";
     if(lifetime.IsCancellationRequested||!confirm(message+"\n同名或已變更的檔案會跳過。"))return;
     report.Text=restore?"正在復原…":"正在寫入復原紀錄並搬移…";
     var result=await Task.Run(()=>selected==null?ScreenshotMove.Run(batch,restore):ScreenshotMove.Restore(selected));
     await history.Refresh();
     report.Text=(restore?"復原":"搬移")+"結果　"+result.Summary;
     if(!restore)Preview.Reset();
     if(result.Success>0){
      if(!restore)report.Text+="\n已搬移 "+result.Success+" 項至「整理後」，下方只列剩餘圖片。";
      var previous=plan;
      Display(new ScreenshotPlan());
      if(folder!=null){
       bool include=recursive.IsChecked==true;
       try{
        var next=await Task.Run(()=>ScreenshotPlan.Scan(folder,include,lifetime,auto:auto),lifetime);
        if(!restore){
         var old=previous.Items.ToDictionary(i=>i.Relative);
         foreach(var item in next.Items){
          ScreenshotItem prior;
          if(old.TryGetValue(item.Relative,out prior))item.KeepSuggestion(prior);
         }
        }
        Display(next);
       }
       catch(Exception ex){summary.Text="重新盤點未完成。"+ex.Message;}
      }
     }
     if(!restore){
      foreach(var item in plan.Items){
       string status;
       result.Issues.TryGetValue(item.Relative,out status);
       item.MarkMove(status);
      }
      Preview.Select(plan.Root,list.SelectedItem as ScreenshotItem);
     }
    }catch(Exception ex){report.Text=(restore?"無法讀取紀錄或復原。":"無法準備搬移或寫入復原紀錄。")+ex.Message;}
    finally{operation(null);bar.IsEnabled=true;}
   };
   move.Click+=async delegate{await execute(false,null);};
   undo.Click+=async delegate{await execute(true,null);};
   history.Execute=item=>execute(true,item);

   browse.Click+=delegate{
    using(var picker=new Forms.FolderBrowserDialog{Description="選擇要唯讀盤點的本機資料夾",ShowNewFolderButton=false}){
     if(picker.ShowDialog()==Forms.DialogResult.OK)Choose(picker.SelectedPath);
    }
   };
   recursive.Checked+=delegate{Display(new ScreenshotPlan());};
   recursive.Unchecked+=delegate{Display(new ScreenshotPlan());};
   scan.Click+=async delegate{
    report.Text="";
    operation("盤點中，暫停重複盤點、分類、搬移與復原。");
    Display(new ScreenshotPlan());
    summary.Text="正在盤點圖片與比對重複內容…";
    bool include=recursive.IsChecked==true;
    try{Display(await Task.Run(()=>ScreenshotPlan.Scan(folder,include,lifetime,auto:auto),lifetime));}
    catch(OperationCanceledException){summary.Text="盤點已取消。";}
    catch(Exception ex){summary.Text="盤點未完成。"+ex.Message;}
    finally{operation(null);}
   };
  }

  WrapPanel Automatic(ToolPage page,ScreenshotAuto auto,Func<string,bool> confirm,Action<bool> activity){
   var section=page.Section("空閒自動分類");
   NightPage.Label(section,"閒置 5 分鐘後才開始，只讀取指定資料夾第一層，最多 2,000 張。只分類，不搬移。開啟時也會保存手動分類結果。");
   var bar=new WrapPanel();
   section.Children.Add(bar);
   var choose=NightPage.Button(bar,"選擇盯的資料夾");
   var toggle=new CheckBox{Content="空閒自動分類",VerticalAlignment=VerticalAlignment.Center};
   bar.Children.Add(toggle);
   var erase=NightPage.Button(bar,"清除快取");
   var stop=NightPage.Button(bar,"取消自動分類");
   var status=NightPage.Label(section,"","Ink");
   var error=NightPage.Label(section,"","Ink");
   Action refresh=()=>{
    string detail;bool enabled,canEnable,canCancel,working;
    if(!auto.TryView(out detail,out enabled,out canEnable,out canCancel,out working))return;
    activity(working);
    toggle.IsChecked=enabled;
    toggle.IsEnabled=canEnable;
    stop.IsEnabled=canCancel;
    status.Text=detail+(working?"\n自動分類中，暫停手動盤點、分類、搬移及復原。可取消自動分類。":"");
   };
   Action<string,bool> set=(path,on)=>{
    try{auto.Configure(path,on);error.Text="";}
    catch(Exception ex){error.Text="設定未變更。"+ex.Message;}
    refresh();
   };
   choose.Click+=delegate{
    using(var picker=new Forms.FolderBrowserDialog{Description="選擇空閒時分類的本機資料夾",ShowNewFolderButton=false}){
     if(picker.ShowDialog()==Forms.DialogResult.OK)set(picker.SelectedPath,auto.Enabled);
    }
   };
   toggle.Click+=delegate{set(auto.Folder,toggle.IsChecked==true);};
   stop.Click+=delegate{auto.CancelAutomatic();refresh();};
   erase.Click+=delegate{
    if(!confirm("清除所有資料夾的分類快取？目前清單保留，開啟自動分類時會在空閒後重新分類。"))return;
    try{auto.Clear();error.Text="";}catch(Exception){error.Text="無法清除快取。";}
    refresh();
   };
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
   timer.Tick+=delegate{refresh();};
   status.IsVisibleChanged+=delegate{
    if(status.IsVisible){refresh();timer.Start();}else timer.Stop();
   };
   refresh();
   return bar;
  }
  internal void Choose(string path){
   location.Text=folder=path;
   scan.IsEnabled=true;
   Display(new ScreenshotPlan());
  }
  void Display(ScreenshotPlan result){
   if(result!=plan)Preview.Reset();
   plan=result;
   Progress=null;classification.Text="";
   classify.IsEnabled=plan.Items.Count>0;
   batchChoice.SelectedIndex=-1;
   ShowItems(false);
  }
  void ShowItems(bool onlyLow){
   lowOnly=onlyLow;
   filter.IsEnabled=plan.Items.Any(i=>i.LowConfidence);
   filter.Content=lowOnly?"顯示全部":"只看低信心";
   list.ItemsSource=lowOnly?plan.Items.Where(i=>i.LowConfidence).ToList():plan.Items;
   UpdateSummary();
  }
  void UpdateSummary(){
   summary.Text=plan.Summary+(lowOnly?"\n只看原判定低信心 "+list.Items.Count+" 張 · 其中已勾選 "+list.Items.Cast<ScreenshotItem>().Count(i=>i.Selected):"");
   UpdateBatchButtons();
  }
  void UpdateBatchButtons(){
   clear.IsEnabled=!Running&&plan.Items.Any(i=>i.HasSuggestion);
   batchChoice.IsEnabled=plan.Items.Count>0;
   var choice=batchChoice.SelectedItem as string;
   applyBatch.IsEnabled=choice!=null&&plan.CheckedItems(lowOnly).Any(i=>i.Choice!=choice);
   undoBatch.IsEnabled=plan.CanUndoBatch;
  }
  void SelectAll(bool value){
   foreach(ScreenshotItem item in list.Items)item.Selected=value;
   list.Items.Refresh();
   UpdateSummary();
  }
 }
}
