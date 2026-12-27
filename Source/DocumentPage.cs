using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Forms=System.Windows.Forms;

namespace WhaleDesk {
 internal sealed class DocumentPage {
  internal const string Title="整理檔案";
  readonly ListBox list=new ListBox{Height=300};
  readonly TextBlock location,summary;
  readonly Button scan;
  string folder;
  DocumentPlan plan=new DocumentPlan();

  internal DocumentPage(Panel host,CancellationToken lifetime){
   var page=new ToolPage(host,Title);
   var scope=page.Section("唯讀盤點");
   NightPage.Label(scope,"限本機資料夾，最多 "+DocumentPlan.Limit+" 筆。只列出 "+DocumentPlan.Extensions+"。");
   NightPage.Label(scope,"略過連結、離線、無法讀取或比對時已變更的項目。其他格式不計入統計。");
   location=NightPage.Label(scope,"尚未選擇資料夾","Ink");
   var controls=new WrapPanel();
   scope.Children.Add(controls);
   var browse=NightPage.Button(controls,"選擇資料夾");
   var recursive=new CheckBox{Content="含子資料夾",VerticalAlignment=VerticalAlignment.Center};
   controls.Children.Add(recursive);
   scan=NightPage.Button(controls,"開始盤點");
   scan.IsEnabled=false;

   var results=page.Section("整理計畫");
   NightPage.Label(results,"依類型分組，保留原目錄層級。勾選只供本次檢視，不會搬移檔案或儲存計畫。");
   var actions=new WrapPanel();
   results.Children.Add(actions);
   NightPage.Button(actions,"全選").Click+=delegate{SelectAll(true);};
   NightPage.Button(actions,"全不選").Click+=delegate{SelectAll(false);};
   summary=NightPage.Label(results,plan.Summary,"Ink");
   var check=new FrameworkElementFactory(typeof(CheckBox));
   check.SetBinding(ContentControl.ContentProperty,new Binding("Detail"));
   check.SetBinding(CheckBox.IsCheckedProperty,new Binding("Selected"){Mode=BindingMode.TwoWay,NotifyOnSourceUpdated=true});
   list.ItemTemplate=new DataTemplate{VisualTree=check};
   VirtualizingStackPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
   Binding.AddSourceUpdatedHandler(list,(s,e)=>summary.Text=plan.Summary);
   ToolPage.List(results,list,"盤點後會在這裡列出文件與建議。","Detail");

   browse.Click+=delegate{
    using(var picker=new Forms.FolderBrowserDialog{Description="選擇要唯讀盤點的本機資料夾",ShowNewFolderButton=false}){
     if(picker.ShowDialog()==Forms.DialogResult.OK)Choose(picker.SelectedPath);
    }
   };
   recursive.Checked+=delegate{Display(new DocumentPlan());};
   recursive.Unchecked+=delegate{Display(new DocumentPlan());};
   scan.Click+=async delegate{
    controls.IsEnabled=actions.IsEnabled=false;
    Display(new DocumentPlan());
    summary.Text="正在盤點文件與比對重複內容…";
    bool include=recursive.IsChecked==true;
    try{Display(await Task.Run(()=>DocumentPlan.Scan(folder,include,lifetime),lifetime));}
    catch(OperationCanceledException){summary.Text="盤點已取消。";}
    catch(Exception ex){summary.Text="盤點未完成。"+ex.Message;}
    finally{controls.IsEnabled=actions.IsEnabled=true;}
   };
  }
  internal void Choose(string path){
   location.Text=folder=path;
   scan.IsEnabled=true;
   Display(new DocumentPlan());
  }
  void Display(DocumentPlan next){
   plan=next;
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
