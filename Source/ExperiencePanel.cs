using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace WhaleDesk {
 public class ExperiencePanel:DockPanel {
  readonly ExperienceMemory store;readonly Window owner;ListBox list;TextBox detail,lesson,evidence;TextBlock status;CheckBox enabled;ComboBox filter;
  public ExperiencePanel(Window parent,ExperienceMemory memory){owner=parent;store=memory;
   var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);Children.Add(header);header.Children.Add(Text("操作經驗",21));header.Children.Add(Text("記錄失敗與結果，供下次參考。可能原因仍待確認；已驗證只代表列出的驗證範圍，不會修改模型權重。",12));
   var row=new DockPanel{Margin=new Thickness(0,10,0,8)};header.Children.Add(row);filter=new ComboBox{ItemsSource=new[]{"全部","待確認","已驗證","已停用"},SelectedIndex=0,Width=105,Margin=new Thickness(10,0,0,0)};DockPanel.SetDock(filter,Dock.Right);row.Children.Add(filter);enabled=new CheckBox{Content="自動記錄並參考操作經驗",Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(enabled);
   status=Text("",11);DockPanel.SetDock(status,Dock.Bottom);Children.Add(status);var panel=new StackPanel{Margin=new Thickness(0,0,8,0)};Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
   list=new ListBox{Height=140,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=new SolidColorBrush(Color.FromRgb(241,247,247))};var template=new DataTemplate();var label=new FrameworkElementFactory(typeof(TextBlock));label.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Display"));label.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);label.SetValue(TextBlock.MarginProperty,new Thickness(4));template.VisualTree=label;list.ItemTemplate=template;panel.Children.Add(list);
   detail=Box(120,0);detail.IsReadOnly=true;detail.FontSize=11;panel.Children.Add(detail);panel.Children.Add(Text("下次可參考的方法（最多 200 字）",12));lesson=Box(60,200);panel.Children.Add(lesson);panel.Children.Add(Text("實際驗證結果（確認經驗時必填，至少 8 字）",12));evidence=Box(55,350);panel.Children.Add(evidence);
   var buttons=new WrapPanel{Margin=new Thickness(0,8,0,8)};panel.Children.Add(buttons);
   buttons.Children.Add(Button("儲存為待確認",()=>WithCase(c=>store.SaveCandidate(c.Id,lesson.Text))));buttons.Children.Add(Button("我已驗證此方法",()=>WithCase(c=>store.Confirm(c.Id,lesson.Text,evidence.Text))));buttons.Children.Add(Button("停用所選",()=>WithCase(c=>store.Reject(c.Id))));buttons.Children.Add(Button("刪除所選",()=>WithCase(c=>store.Delete(c.Id))));buttons.Children.Add(Button("匯出經驗",Export));buttons.Children.Add(Button("重新整理",Refresh));
   enabled.Click+=(s,e)=>Run(()=>{store.SetEnabled(enabled.IsChecked==true);Refresh();});filter.SelectionChanged+=(s,e)=>Refresh();list.SelectionChanged+=(s,e)=>Select();Refresh();
  }
  TextBlock Text(string value,double size){return new TextBlock{Text=value,FontSize=size,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,6)};}
  TextBox Box(double height,int max){return new TextBox{Height=height,MaxLength=max,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(7),Margin=new Thickness(0,4,0,6)};}
  Button Button(string label,Action action){var b=new Button{Content=label,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,7,7)};b.Click+=(s,e)=>Run(action);return b;}
  void Run(Action action){try{action();}catch(Exception e){status.Text=e.Message;}}
  void WithCase(Action<ExperienceCase> action){var c=list.SelectedItem as ExperienceCase;if(c==null){status.Text="請先選擇一筆經驗。";return;}action(c);Refresh();}
  void Refresh(){var snapshot=store.Snapshot();enabled.IsChecked=snapshot.Enabled;string id=list.SelectedItem is ExperienceCase?((ExperienceCase)list.SelectedItem).Id:"";var rows=snapshot.Cases.Where(c=>filter.SelectedIndex==0||(filter.SelectedIndex==1&&!c.Verified&&!c.Rejected)||(filter.SelectedIndex==2&&c.Verified&&!c.Rejected)||(filter.SelectedIndex==3&&c.Rejected)).OrderByDescending(c=>c.Updated).ToList();list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(c=>c.Id==id)??rows.FirstOrDefault();Select();status.Text=store.Error.Length>0?store.Error:"共 "+snapshot.Cases.Count+" 筆；最多保存最近 150 組操作條件。關閉後不記錄，也不引用。";}
  void Select(){var c=list.SelectedItem as ExperienceCase;lesson.Text=c==null?"":c.Lesson;evidence.Text=c==null?"":c.Evidence;detail.Text=c==null?"執行操作後會自動出現紀錄。取消操作不算失敗。":"狀態："+c.StatusLabel+"／最近結果："+c.ResultLabel+"\n可能原因（未確認）："+c.CauseLabel+"\n最近觀測："+c.Observation+"\n觀測細節："+c.Diagnostic+"\n驗證來源："+(String.IsNullOrEmpty(c.VerifiedBy)?"尚無":c.VerifiedBy)+"\n環境：僅對相同模型／服務或工具範圍引用。";}
  void Export(){var picker=new SaveFileDialog{Title="匯出 Sunday 操作經驗",FileName="Sunday_操作經驗_"+DateTime.Now.ToString("yyyyMMdd")+".md",Filter="Markdown (*.md)|*.md"};if(picker.ShowDialog(owner)==true){File.WriteAllText(picker.FileName,store.Export(),new UTF8Encoding(false));status.Text="已匯出操作經驗。";}}
 }
}
