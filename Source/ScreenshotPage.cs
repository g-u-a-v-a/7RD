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
  readonly TextBlock location,summary;
  readonly Button scan;
  string folder;
  ScreenshotPlan plan=new ScreenshotPlan();

  internal ScreenshotPage(Panel host,CancellationToken lifetime,Func<string,bool> confirm=null){
   var page=new ToolPage(host,Title);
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
   if(confirm==null)confirm=message=>MessageBox.Show(Window.GetWindow(host),message,Title,
    MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;
   Func<bool,Task> execute=async restore=>{
    controls.IsEnabled=actions.IsEnabled=list.IsEnabled=false;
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
       try{Display(await Task.Run(()=>ScreenshotPlan.Scan(folder,include,lifetime),lifetime));}
       catch(Exception ex){summary.Text="重新盤點未完成。"+ex.Message;}
      }
     }
    }catch(Exception ex){report.Text=(restore?"無法讀取紀錄或復原。":"無法準備搬移或寫入復原紀錄。")+ex.Message;}
    finally{controls.IsEnabled=actions.IsEnabled=list.IsEnabled=true;}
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
    try{Display(await Task.Run(()=>ScreenshotPlan.Scan(folder,include,lifetime),lifetime));}
    catch(OperationCanceledException){summary.Text="盤點已取消。";}
    catch(Exception ex){summary.Text="盤點未完成。"+ex.Message;}
    finally{controls.IsEnabled=actions.IsEnabled=true;}
   };
  }

  internal void Choose(string path){
   location.Text=folder=path;
   scan.IsEnabled=true;
   Display(new ScreenshotPlan());
  }
  void Display(ScreenshotPlan result){
   plan=result;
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
