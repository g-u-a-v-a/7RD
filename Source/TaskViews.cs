using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal static class TaskViews {
  internal static Window WindowFor(Window owner,string title,double width,double height){
   return new Window{Owner=owner,Title=title,Width=width,Height=height,
    WindowStartupLocation=WindowStartupLocation.CenterOwner};
  }
  internal static Window Preview(Window owner,string title,string kind,string summary,FrameworkElement content,double width,double height){
   var window=WindowFor(owner,title,width,height);
   var root=NightPage.Create(window);
   var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
   DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
   NightPage.Button(actions,"關閉預覽").Click+=delegate{window.Close();};
   var header=new StackPanel();
   DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
   NightPage.Label(header,kind,"Accent","Section").FontSize=18;
   Summary(header,summary);
   NightPage.Label(header,"明細","Muted","Section");
   if(content is TextBox)content.Height=Double.NaN;
   if(content is ScrollViewer)content.SetResourceReference(Control.FocusVisualStyleProperty,"Ring");
   root.Children.Add(content);
   return window;
  }
  internal static Expander More(Panel parent,string title,string text){
   var more=new Expander{Header=title,Margin=new Thickness(4,6,4,6)};
   more.Expanded+=delegate{if(more.Content==null)more.Content=SecurePanel.ReadBox(text,140);};
   more.SetResourceReference(Control.ForegroundProperty,"Accent");
   more.SetResourceReference(Control.FocusVisualStyleProperty,"Ring");
   parent.Children.Add(more);
   return more;
  }
  internal static void Summary(Panel parent,string value,string color="Ink"){
   value=value??"";
   var line=NightPage.Label(parent,value.Replace('\r',' ').Replace('\n',' '),color,"Section");
   line.TextWrapping=TextWrapping.NoWrap;
   line.TextTrimming=TextTrimming.CharacterEllipsis;
   line.ToolTip=value;
   var more=More(parent,"查看完整內容",value);
   more.Visibility=Visibility.Collapsed;
   // Include narrow cards and manual line breaks even for short values.
   double width=-1;
   line.SizeChanged+=delegate{
    if(width<0){
     var probe=new TextBlock{Text=value,FontSize=line.FontSize,FontFamily=line.FontFamily,FontWeight=line.FontWeight};
     probe.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
     width=probe.DesiredSize.Width;
    }
    more.Visibility=width>line.ActualWidth||value.Contains("\n")||value.Contains("\r")?
     Visibility.Visible:Visibility.Collapsed;
   };
  }
  internal static TextBlock Badge(Panel parent){
   var badge=NightPage.Label(parent,"","Accent","Feedback");
   badge.HorizontalAlignment=HorizontalAlignment.Left;
   return badge;
  }
  internal static void Progress(TextBlock badge,AgentTask task,bool running=false){
   badge.Text=task==null?"尚未選擇任務":task.Status+(running?" · 背景處理中":"")+
    "   ·   已核對 "+task.Steps.Count(x=>x.Verified)+" / "+task.Steps.Count+" 步";
   string state=task==null?"":task.Status;
   badge.SetResourceReference(TextBlock.ForegroundProperty,state=="完成"?"Success":
    state=="未完成"||state=="失敗"?"Danger":state=="已停止"?"Muted":"Accent");
  }
  internal static void Header(Panel body,AgentTask task,bool running){
   Progress(Badge(body),task,running);
   Summary(body,task.Goal);
   if(task.Steps.Count==0)NightPage.Label(body,"尚無計畫步驟。");
  }
  internal static void Step(Panel body,AgentTask task,AgentStep step){
   Summary(body,(task.Steps.IndexOf(step)+1)+". "+step.Status+" · "+TaskDisplay.Step(step,task.Created.ToLocalTime().Date),"Muted");
   if(String.IsNullOrWhiteSpace(step.Result)&&String.IsNullOrWhiteSpace(step.Error))return;
   var result=(step.Result??"")+"\n"+step.Error;
   var line=NightPage.Label(body,SecureFiles.Clip(result.Trim(),100).Replace('\r',' ').Replace('\n',' '),String.IsNullOrWhiteSpace(step.Error)?"Ink":"Danger");
   line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;
   More(body,step.Verified?"查看已核對結果":"查看目前結果（未驗證）",result);
  }
  internal static WrapPanel Actions(Panel parent,string title,bool danger=false){
   var group=danger?ToolPage.Card(parent,true):parent;
   NightPage.Label(group,title,danger?"Danger":"Accent","Section");
   var bar=new WrapPanel();
   group.Children.Add(bar);return bar;
  }
  internal static void Risk(Panel parent,Button button,string effect){
   button.SetResourceReference(FrameworkElement.StyleProperty,"Destructive");
   Actions(parent,"危險操作 · "+effect,true).Children.Add(button);
  }
  internal static void Research(Panel parent,string title,string url){
   parent.Children.Clear();
   if(String.IsNullOrEmpty(url)){NightPage.Label(parent,"尚未讀取公開頁面。");return;}
   Summary(parent,title??"","Accent");Summary(parent,url,"Muted");
  }
 }

 internal sealed class TaskCenterView {
  internal readonly ListBox List=new ListBox{Height=150};
  internal readonly TextBox Details=SecurePanel.ReadBox("選擇任務查看進度。",150);
  internal readonly TextBlock Feedback=new TextBlock{Text="選擇任務查看進度。"};
  readonly TextBlock badge,warning;
  internal readonly WrapPanel Actions,Stop;
  internal TaskCenterView(Window window){
   var page=new ToolPage(NightPage.Create(window),"背景任務",Feedback);
   var history=page.Section("歷史任務");
   NightPage.Label(history,"收起聊天後繼續執行。離開 Sunday 或重新開機後保留進度，等待你接續。");
   ToolPage.List(history,List,"尚無背景任務。",null,new System.Windows.Data.Binding("Goal"){Mode=System.Windows.Data.BindingMode.OneWay});
   warning=NightPage.Label(history,"","Warning");
   var summary=page.Section("進度與結果");
   badge=TaskViews.Badge(summary);TaskViews.Progress(badge,null);
   summary.Children.Add(Details);
   Actions=new WrapPanel();page.Section("任務操作").Children.Add(Actions);
   Stop=page.Danger("停止不會撤銷已完成的步驟");
   List.SelectionChanged+=delegate{if(!refreshing)ShowSelection();};
  }
  bool refreshing;
  void ShowSelection(){
    var t=List.SelectedItem as AgentTask;
    TaskViews.Progress(badge,t);
    var text=t==null?"選擇任務查看進度。":t.Goal+"\n"+t.Question+"\n"+
     String.Join("\n",t.Steps.Select(x=>x.Status+" · "+TaskDisplay.Step(x,t.Created.ToLocalTime().Date)+
      (String.IsNullOrWhiteSpace(x.Result)&&String.IsNullOrWhiteSpace(x.Error)?"":"\n"+(x.Verified?"已核對":"未驗證")+" · "+x.Result+" "+x.Error)));
    if(Details.Text!=text)Details.Text=text;
  }
  internal void Update(List<AgentTask> valid,int invalid,string id){
   refreshing=true;
   try{
    List.ItemsSource=valid;
    List.SelectedItem=valid.FirstOrDefault(t=>t.Id==id);
   }finally{refreshing=false;}
   warning.Text=invalid>0?invalid+" 筆任務無法核對，原始紀錄已保留。":"";
   warning.Visibility=invalid>0?Visibility.Visible:Visibility.Collapsed;
   ShowSelection();
  }
 }
}
