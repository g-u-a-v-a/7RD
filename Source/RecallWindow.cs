using System;
using System.Collections.Generic;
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
  readonly TextBlock status=new TextBlock{TextWrapping=TextWrapping.Wrap};
  internal readonly TextBox SourceText=Field(true),Edit=Field(false),Conflict=Field(true);
  internal readonly Button Confirm,Reject,Promote,Revoke,Extract,Import;
  Recall selected,prior;
  static TextBox Field(bool readOnly){
   return new TextBox{TextWrapping=TextWrapping.Wrap,IsReadOnly=readOnly,MaxLength=180,
    Padding=new Thickness(8),Height=78,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  }
  static void Caption(Panel panel,string title){
   panel.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,10,0,5)});
  }
  Button ActionButton(Panel panel,string label,Action action){
   var b=new Button{Content=label,Margin=new Thickness(0,5,8,5),Padding=new Thickness(11,6,11,6)};
   b.Click+=delegate {
    try{status.Text="";action();Reload();}
    catch(Exception){ClearSelection();status.Text="操作未完成。請檢查內容與版本，重新開啟視窗。";}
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
   Extract=ActionButton(tools,"擷取本室最近 64 則",()=>status.Text="新增 "+store.ExtractDesktop(chat)+" 筆候選。");
   Import=ActionButton(tools,"匯入 S1 為候選",()=>{
    int skipped;
    int count=store.ImportS1(chats,out skipped);
    status.Text="新增 "+count+" 筆，略過不合規 "+skipped+" 筆。請切換至各來源室審核。";
   });
   Import.Visibility=chat.IsMain?Visibility.Visible:Visibility.Collapsed;
   if(chat.IsMain)top.Children.Add(new TextBlock{Text="匯入涵蓋所有室。舊檔保留，匯入項目暫停用於聊天，確認後才生效。來源室不明者在此審核。",TextWrapping=TextWrapping.Wrap});
   DockPanel.SetDock(status,Dock.Bottom);status.Margin=new Thickness(0,8,0,0);root.Children.Add(status);
   var actions=new WrapPanel();DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
   Confirm=ActionButton(actions,"確認生效",()=>{
    string text=Edit.Text.Trim();
    if(!RecallRules.Safe(text))throw new ArgumentException();
    if(selected.State==RecallState.Confirmed){
     if(text==selected.Text){status.Text="內容未變更。";return;}
     store.EditActive(selected.Version,text);
    }else store.DecideRecall(selected.Version,true,prior==null?0:prior.Version,text==selected.Text?null:text);
    status.Text="已確認。";
   });
   Reject=ActionButton(actions,"拒絕候選",()=>store.DecideRecall(selected.Version,false));
   Promote=ActionButton(actions,"提出晉升共用",()=>{
    store.PromoteRecall(selected.Version);status.Text="已建立共用候選，請再次檢視並確認。";
   });
   Revoke=ActionButton(actions,"撤銷生效",()=>store.RevokeRecall(selected.Version));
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
    catch(Exception){ClearSelection();status.Text="無法檢視來源，請重新開啟。";}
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
   else if(status.Text=="")status.Text="本室尚無候選或生效版本。";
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
