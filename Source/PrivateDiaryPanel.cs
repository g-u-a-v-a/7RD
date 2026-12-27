using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal sealed class PrivateDiaryPanel:StackPanel {
  readonly Window owner;
  readonly DiaryStore.PrivateDiary session;
  readonly StackPanel body=new StackPanel();
  readonly HashSet<string> expanded=new HashSet<string>();
  readonly CheckBox toggle;
  readonly TextBlock status;
  internal bool Active {get{return session.Active;}}
  internal PrivateDiaryPanel(Window owner,MoodSession mood){
   this.owner=owner;
   session=new DiaryStore.PrivateDiary(mood,()=>DateTimeOffset.Now);
   var card=JournalLayout.Card(this,"私人日記 · 試作");
   toggle=InteractionPage.Option(card,"只寫不發 · 離開記憶工具後重新授權",false);
   NightPage.Label(card,"需先啟用本機日記。只在此頁手動寫入，使用 Windows 帳戶加密。關閉保留原稿，重新開啟後可清除。");
   status=NightPage.Label(card,"","Ink","Feedback");
   Children.Add(body);
   toggle.Click+=delegate{
    bool requested=toggle.IsChecked==true;
    Close();
    if(requested)Run(()=>{
     if(!JournalLayout.CanWrite())throw new InvalidOperationException("唯讀 · 請檢查寫入權限。");
     session.Open();toggle.IsChecked=true;
     if(IsVisible)DiaryStore.ReferenceChanged+=SourceChanged;
     Refresh();
    });
   };
   IsVisibleChanged+=delegate{
    if(!IsVisible){
     DiaryStore.ReferenceChanged-=SourceChanged;
     ResetBody();
    }else if(session.Active){
     DiaryStore.ReferenceChanged+=SourceChanged;
     Run(Refresh);
    }
   };
  }
  // Notifications may run under the diary writer lock on another thread.
  void SourceChanged(string name){
   if(Dispatcher.HasShutdownStarted)return;
   Dispatcher.BeginInvoke(new Action(()=>{
    if(!IsVisible||!session.Active)return;
    if(name=="enabled")Close();
    else if(session.Affects(name)||expanded.Contains(name)||expanded.Any(d=>name=="Summaries/"+d))
     Run(Refresh);
   }));
  }
  internal void Close(){
   DiaryStore.ReferenceChanged-=SourceChanged;
   session.Close();toggle.IsChecked=false;ResetBody();status.Text="";
  }
  void Run(Action action){
   try{status.Text="";action();}
   catch(InvalidOperationException ex){
    if(!session.Active)Close();
    status.Text=ex.Message;
   }catch{
    Close();status.Text="無法安全讀寫，已關閉試作。請檢查權限與本機檔案。";
   }
  }
  Button Command(Panel panel,string title,Action action,string style=null){
   return JournalLayout.Command(panel,title,()=>Run(action),style);
  }
  void ResetBody(){expanded.Clear();body.Children.Clear();}
  void Refresh(){
   ResetBody();
   var card=JournalLayout.Card(body,"昨日回顧 · 本機固定句型");
   Command(card,"重新整理",Refresh);
   int[] choices=session.Choices();
   if(choices.Length==0)NightPage.Label(card,"無可寫素材或昨日已處理。只採用來源相符、已確認且全為手寫紀錄的摘要項目。");
   else{
    NightPage.Label(card,"依昨日摘要編號選取，只計不重複的手寫件數，不取原文。");
    var boxes=choices.Select(i=>InteractionPage.Option(card,"摘要第 "+(i+1)+" 項",false)).ToArray();
    var tone=InteractionPage.Option(card,"加上目前模擬語氣標籤與取樣時間（需另開模擬語氣）",false);
    var preview=NightPage.Label(card,"","Ink");
    var bar=new WrapPanel();card.Children.Add(bar);
    Button save=null;
    Action reset=()=>{preview.Text="";save.IsEnabled=false;};
    Command(bar,"預覽一篇",()=>{
     reset();
     preview.Text=session.Preview(choices.Where((i,k)=>boxes[k].IsChecked==true).ToArray(),tone.IsChecked==true);
     save.IsEnabled=true;
    });
    save=Command(bar,"寫入待確認稿",()=>{reset();session.Save();Refresh();status.Text="已寫入私人待確認稿。";},"Primary");
    reset();
    foreach(var option in boxes.Concat(new[]{tone}))option.Click+=delegate{reset();};
   }
   var history=JournalLayout.Card(body,"依來源日期查閱 · 新到舊");
   var dates=session.Dates();
   if(dates.Length==0)NightPage.Label(history,"尚無私人日記。");
   foreach(var day in dates){
    var detail=new StackPanel();
    string date=day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    var expand=new Expander{Header=date,Content=detail,Margin=new Thickness(4)};
    expand.SetResourceReference(Control.ForegroundProperty,"Ink");
    history.Children.Add(expand);
    expand.Collapsed+=delegate{expanded.Remove(date);detail.Children.Clear();};
    expand.Expanded+=delegate{expanded.Add(date);Run(()=>ShowEntry(detail,day));};
   }
  }
  void ShowEntry(Panel detail,DateTime day){
   detail.Children.Clear();
   var entry=session.Get(day);
   if(entry==null){NightPage.Label(detail,"已清除，當日不重建。");return;}
   bool confirmed=entry.State=="Confirmed";
   NightPage.Label(detail,entry.Valid?(confirmed?"私人已確認 · 僅此頁保留":"私人待確認"):
    confirmed?"來源失效 · 私人已確認副本":"來源失效 · 待確認稿已作廢","Accent");
   var bar=new WrapPanel();
   if(entry.Text!=null){
    var edit=JournalLayout.Field("私人回顧",90,600);
    edit.IsUndoEnabled=false;edit.IsReadOnly=!entry.Valid;edit.Text=entry.Text;detail.Children.Add(edit);
    if(entry.Valid){
     Command(bar,"儲存修改",()=>{session.Review(entry,edit.Text);ShowEntry(detail,day);});
     if(!confirmed)Command(bar,"確認保留",()=>{
      if(edit.Text.Replace("\r\n","\n")!=entry.Text.Replace("\r\n","\n"))throw new InvalidOperationException("請先儲存修改。");
      session.Review(entry,null);ShowEntry(detail,day);
     },"Primary");
    }
   }
   detail.Children.Add(bar);
   Command(bar,confirmed?"清除這篇":"拒絕並清除",()=>{if(AskClear(owner,entry))Refresh();},"Destructive");
  }
  bool AskClear(Window window,DiaryStore.PrivateDiary.Entry entry){
   if(MessageBox.Show(window,"清除 "+entry.Date.ToString("yyyy-MM-dd")+" 私人試作日記 1 篇？一般日記、摘要與記憶不受影響。昨日稿清除後今日無法重建。",
    "清除私人副本",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
   session.Clear(entry);return true;
  }
  internal void SourceRemoved(Window window,DateTime day){
   if(!session.Active)return;
   Run(()=>{
    var entry=session.Get(day);
    if(entry!=null)AskClear(window,entry);
   });
  }
 }
}
