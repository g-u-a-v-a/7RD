using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace WhaleDesk {
 public class MemoryPanel:DockPanel {
  readonly AutoMemoryService service;readonly Window owner;ListBox list;TextBox edit,source;TextBlock status;CheckBox enabled;DispatcherTimer timer;string signature="";
  public MemoryPanel(Window parent,AutoMemoryService memory):this(parent,memory,null){}
  public MemoryPanel(Window parent,AutoMemoryService memory,Settings settings):this(parent,memory,settings,null){}
  internal MemoryPanel(Window parent,AutoMemoryService memory,Settings settings,DiarySchedule schedule){owner=parent;service=memory;
   var intro=new TextBlock{Text="讓 Sunday 記得你",FontSize=21,FontWeight=FontWeights.Bold,Foreground=Brushes.White,Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(intro,Dock.Top);Children.Add(intro);
   var hint=Text("自動擷取已暫停。「記住：內容」存入舊背景。已匯入的版本請到聊天室「記憶」確認或撤銷。",0);DockPanel.SetDock(hint,Dock.Top);Children.Add(hint);
   enabled=new CheckBox{Content="使用既有背景記憶並允許明確「記住」",Foreground=Brushes.White,Margin=new Thickness(0,10,0,8)};DockPanel.SetDock(enabled,Dock.Top);Children.Add(enabled);
   enabled.Click+=(s,e)=>Run(()=>{service.Change(()=>service.Store.SetEnabled(enabled.IsChecked==true));Refresh(true);});
   var suppress=new CheckBox{Content="聊天停止使用所有長期記憶（含筆記、操作經驗及別名背景）",IsChecked=service.Store.Snapshot().SuppressContext,Foreground=Brushes.White};
   enabled.IsEnabled=suppress.IsChecked!=true;
   suppress.Click+=(s,e)=>Run(()=>{
    try{service.Change(()=>service.Store.SetSuppressed(suppress.IsChecked==true));}
    finally{suppress.IsChecked=service.Store.Snapshot().SuppressContext;enabled.IsEnabled=suppress.IsChecked!=true;Refresh(true);}
   });
   DockPanel.SetDock(suppress,Dock.Top);Children.Add(suppress);
   status=Text("",0);status.FontSize=11;DockPanel.SetDock(status,Dock.Bottom);Children.Add(status);
   var tabs=new TabControl{Background=new SolidColorBrush(Color.FromRgb(22,25,43))};Children.Add(tabs);var automatic=new DockPanel{Margin=new Thickness(10)};tabs.Items.Add(new TabItem{Header="背景記憶",Content=automatic});
   var detail=new StackPanel{Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(detail,Dock.Bottom);automatic.Children.Add(detail);
   detail.Children.Add(Text("所選記憶（最多 180 字）",0));edit=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=55,MaxLength=180,Padding=new Thickness(6),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};detail.Children.Add(edit);
   var bar=new WrapPanel{Margin=new Thickness(0,8,0,0)};detail.Children.Add(bar);
   bar.Children.Add(Button("儲存修改",()=>{var f=list.SelectedItem as MemoryFact;if(f==null)return;service.Change(()=>service.Store.Edit(f.Key,edit.Text));Refresh(true);}));
   bar.Children.Add(Button("刪除所選",()=>{var f=list.SelectedItem as MemoryFact;if(f==null)return;service.Change(()=>service.Store.Delete(f.Key));Refresh(true);}));
   bar.Children.Add(Button("匯出記憶",Export));bar.Children.Add(Button("重新整理",()=>Refresh(true)));
   source=new TextBox{Text="選擇一筆記憶可查看原句與時間。",IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=60,Background=Brushes.Transparent,Foreground=Brushes.LightGray,BorderThickness=new Thickness(0),FontSize=11,Margin=new Thickness(0,5,0,0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};detail.Children.Add(source);
   list=new ListBox{MinHeight=65,Background=new SolidColorBrush(Color.FromRgb(241,247,247)),Padding=new Thickness(5)};
   var template=new DataTemplate();var text=new FrameworkElementFactory(typeof(TextBlock));text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Display"));text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);text.SetValue(TextBlock.MarginProperty,new Thickness(3,5,3,5));template.VisualTree=text;list.ItemTemplate=template;list.HorizontalContentAlignment=HorizontalAlignment.Stretch;ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);automatic.Children.Add(list);
   list.SelectionChanged+=(s,e)=>{var f=list.SelectedItem as MemoryFact;edit.Text=f==null?"":f.Text;source.Text=f==null?"選擇一筆可查看原句與時間。":"來源：使用者原句「"+f.Quote+"」\n"+f.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+(f.Edited?" · 已手動修改":"")+" · 對話 "+f.ConversationId;};
   var manual=new DockPanel{Margin=new Thickness(10)};tabs.Items.Add(new TabItem{Header="手動補充",Content=manual});var manualHint=Text("原有的背景筆記保留在這裡。停止使用所有長期記憶時，此筆記不加入聊天；留空並儲存可清除。舊背景上限 600 字。啟用聊天室記憶後，確認版本優先，共用 450 tokens 配額。",0);DockPanel.SetDock(manualHint,Dock.Top);manual.Children.Add(manualHint);
   var notes=new TextBox{Text=MemoryNotes.Read(),AcceptsReturn=true,MaxLength=600,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10),Margin=new Thickness(0,10,0,0)};var save=Button("儲存手動筆記",()=>{MemoryNotes.Save(notes.Text.Trim());MessageBox.Show(owner,"手動筆記已儲存。","7RD");});DockPanel.SetDock(save,Dock.Bottom);manual.Children.Add(save);manual.Children.Add(notes);
   tabs.Items.Add(new TabItem{Header="本機日記",Content=new ScrollViewer{Content=new DiaryPanel(owner,settings),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Speech!=null)tabs.Items.Add(new TabItem{Header="發言審核",Content=new ScrollViewer{Content=new SpeechReviewPanel(schedule.Speech,schedule.Speech.Desktop),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Proactive!=null)tabs.Items.Add(new TabItem{Header="生物鐘",Content=new ScrollViewer{Content=new ProactiveClockPanel(schedule.Proactive),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Conversation!=null)tabs.Items.Add(new TabItem{Header="主動搭話",Content=new ScrollViewer{Content=new ConversationPanel(schedule.Conversation),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null)tabs.Items.Add(new TabItem{Header="空閒整理",Content=new ScrollViewer{Content=new DiarySchedulePanel(schedule),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   var about=new StackPanel{Margin=new Thickness(10)};tabs.Items.Add(new TabItem{Header="記錄方式",Content=new ScrollViewer{Content=about,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   about.Children.Add(Text("自動擷取與舊佇列已暫停。明確記住只接受一般桌面文字，最多 180 字，不會覆蓋原項目。\n\n停用背景記憶仍會使用手動筆記。勾選停止使用所有長期記憶後兩者均不會加入聊天。\n\n刪除所選項目可撤銷記憶，原始聊天仍保留。手動筆記留空儲存可清除。",0));
   about.Children.Add(Button("清空背景記憶（含明確記住）",()=>{if(MessageBox.Show(owner,"清空背景記憶（含明確記住）與待整理內容？原始聊天、手動筆記仍會保留。","清空記憶",MessageBoxButton.YesNo)==MessageBoxResult.Yes){service.Change(()=>service.Store.Clear());Refresh(true);}}));
   Refresh(true);timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};timer.Tick+=(s,e)=>Refresh(false);Loaded+=(s,e)=>timer.Start();Unloaded+=(s,e)=>timer.Stop();
  }
  static TextBlock Text(string value,int margin){return new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(0,margin,0,6),LineHeight=20};}
  Button Button(string title,Action action){var b=new Button{Content=title,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,6,5)};b.Click+=(s,e)=>Run(action);return b;}
  void Run(Action action){try{action();}catch(Exception e){MessageBox.Show(owner,e.Message,"記憶未變更");}}
  void Refresh(bool force){var d=service.Store.Snapshot();enabled.IsChecked=d.Enabled;status.Text="自動擷取已暫停 · "+(d.SuppressContext?"長期記憶全停用":d.Enabled?"背景記憶使用中":"只使用手動筆記")+" · "+d.AllFacts().Count()+" 筆背景 · "+d.Pending.Count+" 則舊工作已凍結\n"+service.Status;string sig=Storage.Json().Serialize(d.AllFacts().ToList());if(force||sig!=signature){string key=list.SelectedItem is MemoryFact?((MemoryFact)list.SelectedItem).Key:null;list.ItemsSource=d.AllFacts().OrderBy(f=>Array.IndexOf(MemoryPolicy.Keys,f.Key)).ToList();signature=sig;if(key!=null)list.SelectedItem=((System.Collections.Generic.List<MemoryFact>)list.ItemsSource).FirstOrDefault(f=>f.Key==key);}}
  void Export(){var dialog=new SaveFileDialog{Title="匯出Sunday記憶",Filter="Markdown (*.md)|*.md",FileName="Sunday記憶_"+DateTime.Now.ToString("yyyyMMdd")+".md"};if(dialog.ShowDialog(owner)!=true)return;var d=service.Store.Snapshot();var text=new StringBuilder("# Sunday背景記憶\n\n這是本機助手的外部記憶，不是模型權重或 ChatGPT 內部記憶。\n\n");foreach(var f in d.AllFacts()){text.Append("## "+f.Label+"\n\n"+f.Text+"\n\n來源原句："+f.Quote+"\n\n更新："+f.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"\n\n");}string manual=MemoryNotes.Read();if(manual.Length>0)text.Append("## 手動背景筆記\n\n"+manual+"\n");File.WriteAllText(dialog.FileName,text.ToString(),new UTF8Encoding(false));}
 }
}
