using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 internal sealed class RecallWindow : Window {
  readonly ChatRoomStore store;
  readonly Guid room;
  readonly Conversation chat;
  readonly IEnumerable<Conversation> chats;
  internal readonly ListBox Rows=new ListBox();
  internal readonly TextBlock Status=new TextBlock{TextWrapping=TextWrapping.Wrap,Padding=new Thickness(9,6,9,6),
   Margin=new Thickness(0,3,0,6),FontWeight=FontWeights.SemiBold};
  internal readonly TextBox SourceText=Field(true),Edit=Field(false),Conflict=Field(true);
  internal readonly Button Confirm,Reject,Promote,Revoke,Extract,Import,ImportMonday;
  Recall selected,prior;
  static TextBox Field(bool readOnly){
   return new TextBox{TextWrapping=TextWrapping.Wrap,IsReadOnly=readOnly,MaxLength=180,
    Padding=new Thickness(8),Height=78,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  }
  static void Caption(Panel panel,string title){
   panel.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,5)});
  }
  // Never display raw exceptions: serializers can include the source text.
  static string FailureReason(Exception error){
   if(error is System.Security.Cryptography.CryptographicException)return "無法解密，請確認 Windows 帳戶與資料是否相符。";
   if(error is UnauthorizedAccessException)return "沒有讀寫資料的權限。";
   if(error is InvalidDataException || error is ArgumentException || error is FormatException)
    return "資料無法讀取或格式不正確，請檢查來源與記憶檔。";
   if(error is IOException)return "檔案使用中或讀寫失敗，請稍後再試。";
   if(error is InvalidOperationException)return "目前的聊天室或資料狀態不允許此操作。";
   return "處理資料時發生未預期的錯誤，請重新開啟視窗。";
  }
  void Report(string text,bool failed){
   Status.Text=text;
   Status.Background=failed?Brushes.MistyRose:Brushes.AliceBlue;
   Status.Foreground=failed?Brushes.DarkRed:Brushes.MidnightBlue;
  }
  Button ActionButton(Panel panel,string label,Func<string> action,string operation=null){
   int attempts=0;
   var b=new Button{Content=label,Margin=new Thickness(0,5,8,5),Padding=new Thickness(11,6,11,6)};
   b.Click+=delegate {
    string attempt=operation==null?"":"（第 "+(++attempts)+" 次"+operation+"）";
    string result;
    try{
     result=action()+attempt;
    }catch(Exception error){
     ClearSelection();
     Report(operation==null?"操作未完成。請檢查內容與版本，重新開啟視窗。":
      operation+"失敗。"+FailureReason(error)+attempt,true);
     return;
    }
    try{
     Reload();
     bool inspectFailed=Rows.Items.Count>0 && selected==null;
     Report(result+(inspectFailed?" 無法檢視來源，請重新開啟。":""),inspectFailed);
    }catch(Exception error){
     ClearSelection();
     Report(result+" 清單更新失敗。"+FailureReason(error),true);
    }
   };
   panel.Children.Add(b);return b;
  }
  internal void ShowDialogWithOwner(Window parent){Owner=parent;ShowDialog();}
  internal RecallWindow(Conversation current,IEnumerable<Conversation> all){
   chat=current;chats=all;room=Guid.Parse(chat.Id);
   store=DesktopRecall.Open();
   Title="Sunday  ·  長期記憶  /  "+(chat.IsMain?"主室":"副室 "+chat.Id.Substring(0,8));
   Width=820;Height=680;MinWidth=740;MinHeight=580;FontSize=14;
   WindowStartupLocation=WindowStartupLocation.CenterOwner;
   Background=new SolidColorBrush(Color.FromRgb(245,246,251));
   var root=new DockPanel{Margin=new Thickness(18)};Content=root;
   var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
   Caption(top,chat.IsMain?"主室  ·  確認後桌面共用":"副室  ·  確認後僅限本室，晉升共用須再次確認");
   var tools=new WrapPanel();top.Children.Add(tools);
   Extract=ActionButton(tools,"擷取本室最近 64 則",()=>{
    int count=store.ExtractDesktop(chat);
    return count==0?"擷取 0 筆。最近 64 則訊息中沒有符合條件的新候選。":"擷取 "+count+" 筆候選，待確認。";
   },"擷取");
   Import=ActionButton(tools,"匯入 S1 為候選",()=>{
    int skipped,repeated;
    int count=store.ImportS1(chats,out skipped,out repeated);
    var parts=new List<string>();
    if(count>0)parts.Add("匯入 "+count+" 筆候選。");
    if(repeated>0)parts.Add("已匯入過，略過 "+repeated+" 筆。");
    if(skipped>0)parts.Add("不符合匯入條件，略過 "+skipped+" 筆。");
    if(count>0)parts.Add("請在各來源室審核。");
    return parts.Count==0?"無可匯入的舊記憶。":String.Join(" ",parts);
   },"匯入");
   ImportMonday=ActionButton(tools,"匯入 Monday 種子記憶",()=>{
    int repeated;
    int count=store.ImportMonday(room,out repeated);
    string result=count>0?"匯入 "+count+" 筆候選，待確認。":"";
    if(repeated>0)result+="已匯入過，略過 "+repeated+" 筆。";
    return MondaySeeds.Origin+" · "+result;
   },"匯入");
   ImportMonday.Visibility=Import.Visibility=chat.IsMain?Visibility.Visible:Visibility.Collapsed;
   top.Children.Add(Status);
   if(chat.IsMain)top.Children.Add(new TextBlock{Text="S1 匯入涵蓋所有室，保留舊檔，匯入後暫停使用。Monday 種子在主室審核，確認後桌面共用。",TextWrapping=TextWrapping.Wrap});
   var actions=new WrapPanel();DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
   Confirm=ActionButton(actions,"確認生效",()=>{
    string text=Edit.Text.Trim();
    if(!RecallRules.Safe(text) && !(text==selected.Text && MondaySeeds.ApprovedLanguage(selected)))
     throw new ArgumentException();
    if(selected.State==RecallState.Confirmed){
     if(text==selected.Text)return "內容未變更。";
     store.EditActive(selected.Version,text);
    }else store.DecideRecall(selected.Version,true,prior==null?0:prior.Version,text==selected.Text?null:text);
    return "已確認。";
   });
   Reject=ActionButton(actions,"拒絕候選",()=>{store.DecideRecall(selected.Version,false);return "已拒絕候選。";});
   Promote=ActionButton(actions,"提出晉升共用",()=>{
    store.PromoteRecall(selected.Version);return "已建立共用候選，請再次檢視並確認。";
   });
   Revoke=ActionButton(actions,"撤銷生效",()=>{store.RevokeRecall(selected.Version);return "已撤銷。";});
   var detail=new StackPanel{Width=420,Margin=new Thickness(16,0,0,0)};
   DockPanel.SetDock(detail,Dock.Right);root.Children.Add(detail);
   Caption(detail,"來源與原句");detail.Children.Add(SourceText);
   Caption(detail,"目前生效的同主題版本");detail.Children.Add(Conflict);
   Caption(detail,"所選內容  ·  修正後另存版本（180 字內）");detail.Children.Add(Edit);
   Rows.Margin=new Thickness(0,12,0,0);
   ScrollViewer.SetHorizontalScrollBarVisibility(Rows,ScrollBarVisibility.Disabled);
   root.Children.Add(Rows);
   Rows.SelectionChanged+=delegate{
    try{Inspect();}
    catch(Exception){ClearSelection();Report("無法檢視來源，請重新開啟。",true);}
   };
   Reload();
  }
  void Reload(){
   Rows.Items.Clear();ClearSelection();
   foreach(var r in store.DesktopHistory().Where(x=>x.Room==room &&
    (x.State==RecallState.Candidate || x.State==RecallState.Confirmed))
    .OrderBy(x=>x.State).ThenByDescending(x=>x.Version)){
    var title=(r.State==RecallState.Candidate?"待確認":"已生效")+"  ·  "+
     (r.Scope==ContextScope.Room?"僅本室":"共用")+"  ·  v"+r.Version+"  "+r.Topic;
    Rows.Items.Add(new ListBoxItem{Tag=r,Content=new TextBlock{Text=title+"\n"+r.Text,
     TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)}});
   }
   if(Rows.Items.Count>0)Rows.SelectedIndex=0;
   if(Status.Text=="")Report(Rows.Items.Count==0?"本室尚無候選或生效版本。":"請選取記憶以檢視來源。",false);
  }
  void ClearSelection(){
   selected=prior=null;
   Confirm.IsEnabled=Reject.IsEnabled=Promote.IsEnabled=Revoke.IsEnabled=false;
   Edit.IsReadOnly=true;
   SourceText.Text=Conflict.Text=Edit.Text="";
  }
  void Inspect(){
   ClearSelection();
   var row=Rows.SelectedItem as ListBoxItem;
   if(row==null)return;
   selected=(Recall)row.Tag;
   bool candidate=selected.State==RecallState.Candidate;
   SourceText.Text=store.RecallSource(room,selected.Version);
   if(candidate)prior=store.ConflictFor(room,selected.Version);
   Conflict.Text=prior==null?"無":"v"+prior.Version+"  "+(prior.Scope==ContextScope.Room?"僅本室":"共用")+"\n"+prior.Text;
   Edit.Text=selected.Text;Edit.IsReadOnly=false;
   Confirm.Content=!candidate?"修正並取代 v"+selected.Version:prior!=null?(prior.Scope!=selected.Scope?"確認本室例外":"確認取代 v"+prior.Version):
    selected.Scope==ContextScope.Room?"確認僅本室":"確認桌面共用";
   Confirm.IsEnabled=true;Reject.IsEnabled=candidate;
   Promote.IsEnabled=!candidate && selected.Scope==ContextScope.Room;
   Revoke.IsEnabled=!candidate;
  }
 }
}
