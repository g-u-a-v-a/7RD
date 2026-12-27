using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Forms=System.Windows.Forms;

namespace WhaleDesk {
 internal sealed class ScreenshotPage {
  internal const string Title="整理截圖（唯讀盤點）";
  readonly ListBox list=new ListBox{Height=300};
  readonly CheckBox recursive=new CheckBox{Content="含子資料夾",VerticalAlignment=VerticalAlignment.Center};
  readonly TextBlock location,summary;
  readonly Button scan;
  string folder;
  ScreenshotPlan plan=new ScreenshotPlan();

  internal ScreenshotPage(Panel host,CancellationToken lifetime){
   var page=new ToolPage(host,Title);
   var scope=page.Section("盤點範圍");
   NightPage.Label(scope,"只讀取所選資料夾內的圖片，最多 "+ScreenshotPlan.Limit+" 張。計畫只留在記憶體，勾選不會更動檔案。");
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
   summary=NightPage.Label(results,plan.Summary,"Ink");
   var check=new FrameworkElementFactory(typeof(CheckBox));
   check.SetBinding(CheckBox.ContentProperty,new Binding("Detail"));
   check.SetBinding(CheckBox.IsCheckedProperty,new Binding("Selected"){Mode=BindingMode.TwoWay,NotifyOnSourceUpdated=true});
   list.ItemTemplate=new DataTemplate{VisualTree=check};
   Binding.AddSourceUpdatedHandler(list,(s,e)=>summary.Text=plan.Summary);
   ToolPage.List(results,list,"盤點後會在這裡列出圖片與建議。","Detail");

   browse.Click+=delegate{
    using(var picker=new Forms.FolderBrowserDialog{Description="選擇要唯讀盤點的本機資料夾",ShowNewFolderButton=false}){
     if(picker.ShowDialog()==Forms.DialogResult.OK)Choose(picker.SelectedPath);
    }
   };
   recursive.Checked+=delegate{Display(new ScreenshotPlan());};
   recursive.Unchecked+=delegate{Display(new ScreenshotPlan());};
   scan.Click+=async delegate{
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
