using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace WhaleDesk {
 internal sealed class MoveHistoryPanel {
  readonly StackPanel panel=new StackPanel{Visibility=Visibility.Collapsed};
  readonly ListBox rows=new ListBox{MaxHeight=240};
  readonly TextBlock status;
  readonly Button load,restore;
  readonly Func<MoveHistory> read;
  readonly CancellationToken lifetime;
  int version;

  internal MoveHistoryPanel(Panel parent,Panel actions,Func<MoveHistory> read,CancellationToken lifetime){
   this.read=read;
   this.lifetime=lifetime;
   load=NightPage.Button(actions,"搬移歷史");
   int position=parent.Children.Count;
   panel.SetBinding(UIElement.IsEnabledProperty,new Binding("IsEnabled"){Source=actions});
   status=NightPage.Label(panel,"","Ink");
   var text=new FrameworkElementFactory(typeof(TextBlock));
   text.SetBinding(TextBlock.TextProperty,new Binding("Detail"));
   text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
   rows.ItemTemplate=new DataTemplate{VisualTree=text};
   System.Windows.Automation.AutomationProperties.SetName(rows,"搬移批次");
   ToolPage.List(panel,rows,"尚無批次。","Detail");
   var bar=new WrapPanel();
   panel.Children.Add(bar);
   restore=NightPage.Button(bar,"復原所選批次");
   restore.IsEnabled=false;
   rows.SelectionChanged+=delegate{
    var item=rows.SelectedItem as MoveHistoryItem;
    restore.IsEnabled=item!=null&&item.Remaining>0;
   };
   restore.Click+=async delegate{
    var item=rows.SelectedItem as MoveHistoryItem;
    if(item!=null&&item.Remaining>0)await Execute(item);
   };
   NightPage.Button(bar,"收合歷史").Click+=delegate{panel.Visibility=Visibility.Collapsed;};
   load.Click+=async delegate{
    if(panel.Parent==null)parent.Children.Insert(position,panel);
    panel.Visibility=Visibility.Visible;
    await Refresh();
   };
  }
  internal Func<MoveHistoryItem,Task> Execute;
  internal async Task Refresh(){
   if(panel.Visibility!=Visibility.Visible||lifetime.IsCancellationRequested)return;
   int current=++version;
   load.IsEnabled=false;
   rows.ItemsSource=null;
   status.Text="正在讀取搬移歷史…";
   try{
    var history=await Task.Run(read,lifetime);
    if(current!=version||lifetime.IsCancellationRequested)return;
    rows.ItemsSource=history.Items;
    status.Text="搬移歷史 · "+history.Items.Count+" 批（新到舊）"+
     (history.Errors.Count==0?"":"\n"+String.Join("\n",history.Errors));
   }catch(Exception ex){if(current==version)status.Text="無法讀取搬移歷史。"+ex.Message;}
   finally{if(current==version)load.IsEnabled=true;}
  }
 }
}
