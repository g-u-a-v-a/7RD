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
 internal sealed class DocumentPage {
  internal bool Occupied {get;private set;}
  internal const string Title="整理檔案";
  readonly ListBox list=new ListBox{Height=300};
  readonly ListBox duplicates=new ListBox{Height=300};
  readonly CheckBox onlyDuplicates=new CheckBox{Content="只看重複項目（唯讀）",IsEnabled=false};
  readonly StackPanel inspection=new StackPanel{Visibility=Visibility.Collapsed};
  readonly StackPanel results=new StackPanel();
  readonly TextBlock location,summary;
  readonly Button scan,move;
  string folder;
  DocumentPlan plan=new DocumentPlan();

  internal DocumentPage(Panel host,CancellationToken lifetime,Func<string,bool> confirm=null){
   if(confirm==null)confirm=message=>MessageBox.Show(Window.GetWindow(host),message,Title,
    MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;
   var page=new ToolPage(host,Title);
   var scope=page.Section("唯讀盤點");
   NightPage.Label(scope,"限本機資料夾，最多 "+DocumentPlan.Limit+" 筆。只列出 "+DocumentPlan.Extensions+"。");
   NightPage.Label(scope,"略過根目錄的「整理後」、連結、離線或無法讀取的項目。其他格式不計入統計。");
   location=NightPage.Label(scope,"尚未選擇資料夾","Ink");
   var controls=new WrapPanel();
   scope.Children.Add(controls);
   var browse=NightPage.Button(controls,"選擇資料夾");
   var recursive=new CheckBox{Content="含子資料夾",VerticalAlignment=VerticalAlignment.Center};
   controls.Children.Add(recursive);
   scan=NightPage.Button(controls,"開始盤點");
   scan.IsEnabled=false;

   var section=page.Section("整理計畫");
   summary=NightPage.Label(section,plan.Summary,"Ink");
   section.Children.Add(onlyDuplicates);
   section.Children.Add(inspection);
   section.Children.Add(results);
   NightPage.Label(inspection,"每組建議保留修改時間最早的一份，同時則依相對路徑字元順序取第一份。僅供核對，不會變更勾選。");
   NightPage.Label(inspection,"預估以每組保留一份計算，硬連結不重複計算。實際空間依磁碟配置而異，搬移不會釋放空間。");
   var text=new FrameworkElementFactory(typeof(TextBlock));
   text.SetBinding(TextBlock.TextProperty,new Binding());
   text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
   duplicates.ItemTemplate=new DataTemplate{VisualTree=text};
   ToolPage.List(inspection,duplicates,"本次盤點範圍內沒有重複檔案。");
   onlyDuplicates.Checked+=delegate{
    results.Visibility=Visibility.Collapsed;
    inspection.Visibility=Visibility.Visible;
    duplicates.ItemsSource=plan.Groups.SelectMany(g=>g.Rows()).ToArray();
   };
   onlyDuplicates.Unchecked+=delegate{
    duplicates.ItemsSource=null;
    inspection.Visibility=Visibility.Collapsed;
    results.Visibility=Visibility.Visible;
   };
   NightPage.Label(results,"依類型分組，保留原目錄層級。只搬移確認過的勾選項目。可從搬移歷史選擇批次復原。");
   var actions=new WrapPanel();
   results.Children.Add(actions);
   NightPage.Button(actions,"全選").Click+=delegate{SelectAll(true);};
   NightPage.Button(actions,"全不選").Click+=delegate{SelectAll(false);};
   move=NightPage.Button(actions,"搬移勾選項目");
   move.IsEnabled=false;
   var undo=NightPage.Button(actions,"復原上一批");
   var history=new MoveHistoryPanel(results,actions,DocumentMove.History,lifetime);
   var report=new TextBlock{TextWrapping=TextWrapping.Wrap};
   var feedback=new ScrollViewer{Content=report,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   results.Children.Add(feedback);
   var check=new FrameworkElementFactory(typeof(CheckBox));
   check.SetBinding(ContentControl.ContentProperty,new Binding("Detail"));
   check.SetBinding(CheckBox.IsCheckedProperty,new Binding("Selected"){Mode=BindingMode.TwoWay,NotifyOnSourceUpdated=true});
   list.ItemTemplate=new DataTemplate{VisualTree=check};
   VirtualizingStackPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
   Binding.AddSourceUpdatedHandler(list,(s,e)=>RefreshSelection());
   ToolPage.List(results,list,"盤點後會在這裡列出文件與建議。","Detail");

   Func<bool,MoveHistoryItem,Task> execute=async (restore,selected)=>{
    Occupied=true;
    onlyDuplicates.IsEnabled=controls.IsEnabled=actions.IsEnabled=list.IsEnabled=false;
    feedback.ScrollToHome();
    try{
     var batch=selected!=null?null:restore?await Task.Run(()=>DocumentMove.Last(),lifetime):DocumentMove.Prepare(plan);
     if(selected==null&&batch==null){report.Text="沒有可復原的批次。";return;}
     string message=selected!=null?selected.Prompt:restore?
      "復原上一批剩餘 "+batch.Remaining.Count+" 項？\n搬回原始位置："+batch.Root+" 及其子資料夾。空資料夾會保留。":
      "搬移勾選的 "+batch.Entries.Length+" 項（"+batch.Entries.Sum(i=>(decimal)i.Bytes).ToString("N0")+" B）？\n目的地："+Path.Combine(batch.Root,"整理後")+
      "\n可從搬移歷史選擇批次復原。";
     if(lifetime.IsCancellationRequested||!confirm(message+"\n同名或已變更的檔案會跳過。"))return;
     report.Text=restore?"正在復原…":"正在寫入復原紀錄並搬移…";
     var result=await Task.Run(()=>selected==null?DocumentMove.Run(batch,restore):DocumentMove.Restore(selected));
     await history.Refresh();
     report.Text=(restore?"復原":"搬移")+"結果　"+result.Summary;
     if(result.Success>0){
      Display(new DocumentPlan());
      summary.Text="檔案位置已變更，請重新盤點。";
     }
    }catch(Exception ex){report.Text=(restore?"無法復原。":"無法搬移。")+ex.Message;}
    finally{Occupied=false;
     onlyDuplicates.IsEnabled=plan.Root!=null;
     controls.IsEnabled=actions.IsEnabled=list.IsEnabled=true;
    }
   };
   move.Click+=async delegate{await execute(false,null);};
   undo.Click+=async delegate{await execute(true,null);};
   history.Execute=item=>execute(true,item);
   browse.Click+=delegate{
    using(var picker=new Forms.FolderBrowserDialog{Description="選擇要唯讀盤點的本機資料夾",ShowNewFolderButton=false}){
     if(picker.ShowDialog()==Forms.DialogResult.OK)Choose(picker.SelectedPath);
    }
   };
   recursive.Checked+=delegate{Display(new DocumentPlan());};
   recursive.Unchecked+=delegate{Display(new DocumentPlan());};
   scan.Click+=async delegate{
    Occupied=true;
    controls.IsEnabled=actions.IsEnabled=false;
    report.Text="";
    Display(new DocumentPlan());
    summary.Text="正在盤點文件與比對重複內容…";
    bool include=recursive.IsChecked==true;
    try{Display(await Task.Run(()=>DocumentPlan.Scan(folder,include,lifetime),lifetime));}
    catch(OperationCanceledException){summary.Text="盤點已取消。";}
    catch(Exception ex){summary.Text="盤點未完成。"+ex.Message;}
    finally{Occupied=false;controls.IsEnabled=actions.IsEnabled=true;}
   };
  }
  internal void Choose(string path){
   location.Text=folder=path;
   scan.IsEnabled=true;
   Display(new DocumentPlan());
  }
  void Display(DocumentPlan next){
   onlyDuplicates.IsChecked=false;
   onlyDuplicates.IsEnabled=next.Root!=null;
   plan=next;
   list.ItemsSource=plan.Items;
   RefreshSelection();
  }
  void RefreshSelection(){
   summary.Text=plan.Summary;
   move.IsEnabled=plan.Items.Any(i=>i.Selected);
  }
  void SelectAll(bool value){
   foreach(var item in plan.Items)item.Selected=value;
   list.Items.Refresh();
   RefreshSelection();
  }
 }
}
