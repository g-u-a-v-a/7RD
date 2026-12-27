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
  readonly CheckBox recursive=new CheckBox{Content="含子資料夾",VerticalAlignment=VerticalAlignment.Center};
  readonly TextBlock location,summary,classification;
  readonly Button scan,classify,clear;
  string folder;
  ScreenshotPlan plan=new ScreenshotPlan();

  internal ScreenshotPage(Panel host,CancellationToken lifetime,Func<string,bool> confirm=null,Settings settings=null,
   ScreenshotClassifier classifier=null,ScreenshotAuto auto=null){
   var page=new ToolPage(host,Title);
   if(confirm==null)confirm=message=>MessageBox.Show(Window.GetWindow(host),message,Title,
    MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;
   var autoControls=auto==null?null:Automatic(page,auto,confirm);
   var scope=page.Section("盤點範圍");
   NightPage.Label(scope,"盤點最多 "+ScreenshotPlan.Limit+" 張，略過根目錄下的「整理後」。勾選不會更動檔案，確認搬移後才會寫入復原紀錄。");
   location=NightPage.Label(scope,"尚未選擇資料夾","Ink");
   var controls=new WrapPanel();
   scope.Children.Add(controls);
   var browse=NightPage.Button(controls,"選擇資料夾");
   controls.Children.Add(recursive);
   scan=NightPage.Button(controls,"開始盤點");
   scan.IsEnabled=false;
   var results=page.Section("整理計畫");
   NightPage.Label(results,"盤點與內容分類會先套用快取，本機 4B 只判讀未命中的圖片。清除分類只還原本次月份建議。勾選只決定搬移對象。");
   var bar=new WrapPanel();
   results.Children.Add(bar);
   classify=NightPage.Button(bar,"內容分類");
   var cancel=NightPage.Button(bar,"取消分類");
   clear=NightPage.Button(bar,"清除分類");
   classify.IsEnabled=cancel.IsEnabled=clear.IsEnabled=false;
   classification=NightPage.Label(results,"","Ink");
   var actions=new WrapPanel();
   results.Children.Add(actions);
   NightPage.Button(actions,"全選").Click+=delegate{SelectAll(true);};
   NightPage.Button(actions,"全不選").Click+=delegate{SelectAll(false);};
   var move=NightPage.Button(actions,"執行搬移");
   var undo=NightPage.Button(actions,"復原上一批");
   var report=new TextBlock{TextWrapping=TextWrapping.Wrap};
   report.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
   var feedback=new ScrollViewer{Content=report,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   results.Children.Add(feedback);
   summary=NightPage.Label(results,plan.Summary,"Ink");
   var check=new FrameworkElementFactory(typeof(CheckBox));
   check.SetBinding(CheckBox.ContentProperty,new Binding("Detail"));
   check.SetBinding(CheckBox.IsCheckedProperty,new Binding("Selected"){Mode=BindingMode.TwoWay,NotifyOnSourceUpdated=true});
   list.ItemTemplate=new DataTemplate{VisualTree=check};
   Binding.AddSourceUpdatedHandler(list,(s,e)=>summary.Text=plan.Summary);
   ToolPage.List(results,list,"盤點後會在這裡列出圖片與建議。","Detail");
   CancellationTokenSource running=null;
   cancel.Click+=delegate{if(running!=null){cancel.IsEnabled=false;running.Cancel();}};
   clear.Click+=delegate{
    foreach(var item in plan.Items)item.Suggest();
    Display(plan);
   };
   classify.Click+=async delegate{
    if(running!=null||plan.Items.Count==0)return;
    running=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
    if(auto!=null){autoControls.IsEnabled=false;auto.Manual(true);}
    controls.IsEnabled=actions.IsEnabled=list.IsEnabled=classify.IsEnabled=clear.IsEnabled=false;
    cancel.IsEnabled=true;
    report.Text="";
    try{
     var worker=classifier??new ScreenshotClassifier(settings);
     classification.Text=await worker.Run(plan,running.Token,s=>classification.Text=s,auto);
    }catch(Exception){classification.Text="分類中斷，請核對建議或清除分類。";}
    finally{
     running.Dispose();running=null;
     if(auto!=null){auto.Manual(false);autoControls.IsEnabled=true;}
     cancel.IsEnabled=false;
     controls.IsEnabled=actions.IsEnabled=list.IsEnabled=classify.IsEnabled=clear.IsEnabled=true;
    }
   };
   Func<bool,Task> execute=async restore=>{
    controls.IsEnabled=actions.IsEnabled=list.IsEnabled=bar.IsEnabled=false;
    feedback.ScrollToHome();
    try{
     var batch=restore?await Task.Run(()=>ScreenshotMove.Last(),lifetime):ScreenshotBatch.Prepare(plan);
     if(batch==null){report.Text="沒有可復原的批次。";return;}
     string message=restore?
      "復原上一批剩餘 "+batch.Remaining.Count+" 項？\n搬回原始位置："+batch.Root+" 及其子資料夾":
      "搬移勾選的 "+batch.Entries.Length+" 項（"+batch.Entries.Sum(i=>i.Bytes).ToString("N0")+" B）？\n目的地："+Path.Combine(batch.Root,"整理後")+
      "\n僅能復原最近一次有搬移成功的批次。";
     if(lifetime.IsCancellationRequested||!confirm(message+"\n同名或已變更的檔案會跳過。"))return;
     report.Text=restore?"正在復原…":"正在寫入復原紀錄並搬移…";
     var result=await Task.Run(()=>ScreenshotMove.Run(batch,restore));
     report.Text=(restore?"復原":"搬移")+"結果　"+result.Summary;
     if(result.Success>0){
      Display(new ScreenshotPlan());
      if(folder!=null){
       bool include=recursive.IsChecked==true;
       try{Display(await Task.Run(()=>ScreenshotPlan.Scan(folder,include,lifetime,auto:auto),lifetime));}
       catch(Exception ex){summary.Text="重新盤點未完成。"+ex.Message;}
      }
     }
    }catch(Exception ex){report.Text=(restore?"無法讀取紀錄或復原。":"無法準備搬移或寫入復原紀錄。")+ex.Message;}
    finally{controls.IsEnabled=actions.IsEnabled=list.IsEnabled=bar.IsEnabled=true;}
   };
   move.Click+=async delegate{await execute(false);};
   undo.Click+=async delegate{await execute(true);};

   browse.Click+=delegate{
    using(var picker=new Forms.FolderBrowserDialog{Description="選擇要唯讀盤點的本機資料夾",ShowNewFolderButton=false}){
     if(picker.ShowDialog()==Forms.DialogResult.OK)Choose(picker.SelectedPath);
    }
   };
   recursive.Checked+=delegate{Display(new ScreenshotPlan());};
   recursive.Unchecked+=delegate{Display(new ScreenshotPlan());};
   scan.Click+=async delegate{
    report.Text="";
    controls.IsEnabled=actions.IsEnabled=false;
    Display(new ScreenshotPlan());
    summary.Text="正在盤點圖片與比對重複內容…";
    bool include=recursive.IsChecked==true;
    try{Display(await Task.Run(()=>ScreenshotPlan.Scan(folder,include,lifetime,auto:auto),lifetime));}
    catch(OperationCanceledException){summary.Text="盤點已取消。";}
    catch(Exception ex){summary.Text="盤點未完成。"+ex.Message;}
    finally{controls.IsEnabled=actions.IsEnabled=true;}
   };
  }

  WrapPanel Automatic(ToolPage page,ScreenshotAuto auto,Func<string,bool> confirm){
   var section=page.Section("空閒自動分類");
   NightPage.Label(section,"閒置 5 分鐘後才開始，只讀取指定資料夾第一層，最多 2,000 張。只分類，不搬移。開啟時也會保存手動分類結果。");
   var bar=new WrapPanel();
   section.Children.Add(bar);
   var choose=NightPage.Button(bar,"選擇盯的資料夾");
   var toggle=new CheckBox{Content="空閒自動分類",VerticalAlignment=VerticalAlignment.Center};
   bar.Children.Add(toggle);
   var erase=NightPage.Button(bar,"清除快取");
   var status=NightPage.Label(section,"","Ink");
   var error=NightPage.Label(section,"","Ink");
   Action refresh=()=>{
    toggle.IsChecked=auto.Enabled;
    toggle.IsEnabled=auto.Folder!=null||auto.Enabled;
    status.Text=auto.Status;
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
   erase.Click+=delegate{
    if(!confirm("清除所有資料夾的分類快取？目前清單保留，開啟自動分類時會在空閒後重新分類。"))return;
    try{auto.Clear();error.Text="";}catch(Exception){error.Text="無法清除快取。";}
    refresh();
   };
   var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
   timer.Tick+=delegate{refresh();};
   status.Loaded+=delegate{refresh();timer.Start();};
   status.Unloaded+=delegate{timer.Stop();};
   refresh();
   return bar;
  }
  internal void Choose(string path){
   location.Text=folder=path;
   scan.IsEnabled=true;
   Display(new ScreenshotPlan());
  }
  void Display(ScreenshotPlan result){
   plan=result;
   classification.Text="";
   classify.IsEnabled=plan.Items.Count>0;
   clear.IsEnabled=plan.Items.Any(i=>ScreenshotClassifier.IsCategory(i.Category));
   list.ItemsSource=plan.Items;
   summary.Text=plan.Summary;
  }
  void SelectAll(bool value){
   foreach(var item in plan.Items)item.Selected=value;
   list.Items.Refresh();
   summary.Text=plan.Summary;
  }
 }
}
