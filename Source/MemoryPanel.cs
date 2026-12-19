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
   var hint=Text("從往後的新訊息擷取明確偏好與背景，供新對話使用。模型自己的回答不會變成你的記憶。可修改、刪除；這不會訓練模型。",0);DockPanel.SetDock(hint,Dock.Top);Children.Add(hint);
   enabled=new CheckBox{Content="自動記錄並使用背景記憶",Foreground=Brushes.White,Margin=new Thickness(0,10,0,8)};DockPanel.SetDock(enabled,Dock.Top);Children.Add(enabled);
   enabled.Click+=(s,e)=>Run(()=>{service.Change(()=>service.Store.SetEnabled(enabled.IsChecked==true));Refresh(true);});
   status=Text("",0);status.FontSize=11;DockPanel.SetDock(status,Dock.Bottom);Children.Add(status);
   var tabs=new TabControl{Background=new SolidColorBrush(Color.FromRgb(22,25,43))};Children.Add(tabs);var automatic=new DockPanel{Margin=new Thickness(10)};tabs.Items.Add(new TabItem{Header="自動記憶",Content=automatic});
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
   var manual=new DockPanel{Margin=new Thickness(10)};tabs.Items.Add(new TabItem{Header="手動補充",Content=manual});var manualHint=Text("原有的背景筆記保留在這裡。此筆記獨立於自動記憶開關；留空並儲存可清除。每次聊天合計最多帶入 600 字，手動筆記優先。",0);DockPanel.SetDock(manualHint,Dock.Top);manual.Children.Add(manualHint);
   var notes=new TextBox{Text=MemoryNotes.Read(),AcceptsReturn=true,MaxLength=600,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10),Margin=new Thickness(0,10,0,0)};var save=Button("儲存手動筆記",()=>{MemoryNotes.Save(notes.Text.Trim());MessageBox.Show(owner,"手動筆記已儲存。","Sunday");});DockPanel.SetDock(save,Dock.Bottom);manual.Children.Add(save);manual.Children.Add(notes);
   tabs.Items.Add(new TabItem{Header="本機日記",Content=new ScrollViewer{Content=new DiaryPanel(owner,settings),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Speech!=null)tabs.Items.Add(new TabItem{Header="發言審核",Content=new ScrollViewer{Content=new SpeechReviewPanel(schedule.Speech,schedule.Speech.Desktop),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Proactive!=null)tabs.Items.Add(new TabItem{Header="生物鐘",Content=new ScrollViewer{Content=new ProactiveClockPanel(schedule.Proactive),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null&&schedule.Conversation!=null)tabs.Items.Add(new TabItem{Header="主動搭話",Content=new ScrollViewer{Content=new ConversationPanel(schedule.Conversation),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   if(schedule!=null)tabs.Items.Add(new TabItem{Header="空閒整理",Content=new ScrollViewer{Content=new DiarySchedulePanel(schedule),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   var about=new StackPanel{Margin=new Thickness(10)};tabs.Items.Add(new TabItem{Header="記錄方式",Content=new ScrollViewer{Content=about,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
   about.Children.Add(Text("• 即時記錄：稱呼、回答語言、回答方式、圖片預覽偏好。\n\n• 空閒時交由本機 Qwen 整理：主機規格、工作背景、學習目標、目前專案、工作習慣。相同類別以新內容更新。\n\n• 每類最多一筆；不是每句話都會保存。問句、假設、引用、含私密憑證的訊息會略過。\n\n• 關閉後停止自動記錄與引用；既有記憶仍保留。修改、刪除或切換開關會清除待整理內容，避免舊結果寫回。\n\n• 不回頭掃描舊聊天。刪除記憶不會刪除原始聊天紀錄；同一對話裡仍可能出現在短期上下文。\n\n• 上限：12 類背景、20 則待整理訊息。新聊天最多帶入 600 字背景，依相關程度選取。\n\n• 資料儲存在程式旁的 Data 資料夾；沒有傳給雲端 GPT。此功能增加助手的外部記憶，不改動模型權重。",0));
   about.Children.Add(Button("清空自動記憶",()=>{if(MessageBox.Show(owner,"清空自動記憶與待整理內容？原始聊天、手動筆記仍會保留。","清空記憶",MessageBoxButton.YesNo)==MessageBoxResult.Yes){service.Change(()=>service.Store.Clear());Refresh(true);}}));
   Refresh(true);timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};timer.Tick+=(s,e)=>Refresh(false);Loaded+=(s,e)=>timer.Start();Unloaded+=(s,e)=>timer.Stop();
  }
  static TextBlock Text(string value,int margin){return new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(0,margin,0,6),LineHeight=20};}
  Button Button(string title,Action action){var b=new Button{Content=title,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,0,6,5)};b.Click+=(s,e)=>Run(action);return b;}
  void Run(Action action){try{action();}catch(Exception e){MessageBox.Show(owner,e.Message,"記憶未變更");}}
  void Refresh(bool force){var d=service.Store.Snapshot();enabled.IsChecked=d.Enabled;status.Text=(d.Enabled?"已開啟":"已關閉")+" · "+d.Facts.Count+" 筆背景 · "+d.Pending.Count+" 則待整理\n"+service.Status;string sig=Storage.Json().Serialize(d.Facts);if(force||sig!=signature){string key=list.SelectedItem is MemoryFact?((MemoryFact)list.SelectedItem).Key:null;list.ItemsSource=d.Facts.OrderBy(f=>Array.IndexOf(MemoryPolicy.Keys,f.Key)).ToList();signature=sig;if(key!=null)list.SelectedItem=((System.Collections.Generic.List<MemoryFact>)list.ItemsSource).FirstOrDefault(f=>f.Key==key);}}
  void Export(){var dialog=new SaveFileDialog{Title="匯出Sunday記憶",Filter="Markdown (*.md)|*.md",FileName="Sunday記憶_"+DateTime.Now.ToString("yyyyMMdd")+".md"};if(dialog.ShowDialog(owner)!=true)return;var d=service.Store.Snapshot();var text=new StringBuilder("# Sunday背景記憶\n\n這是本機助手的外部記憶，不是模型權重或 ChatGPT 內部記憶。\n\n");foreach(var f in d.Facts){text.Append("## "+f.Label+"\n\n"+f.Text+"\n\n來源原句："+f.Quote+"\n\n更新："+f.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm")+"\n\n");}string manual=MemoryNotes.Read();if(manual.Length>0)text.Append("## 手動背景筆記\n\n"+manual+"\n");File.WriteAllText(dialog.FileName,text.ToString(),new UTF8Encoding(false));}
 }
}
