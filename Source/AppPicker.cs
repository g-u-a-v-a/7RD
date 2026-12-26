using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace WhaleDesk {
 internal sealed class AppPicker : DockPanel {
  readonly Func<string,List<AppEntry>> find;
  readonly Func<string,string,Task<ToolOutcome>> launch;
  readonly HashSet<string> expanded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  readonly HashSet<string> collapsedHits=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  internal readonly TextBox Query=new TextBox{Margin=new Thickness(5),Padding=new Thickness(6)};
  internal readonly StackPanel Rows=new StackPanel();
  internal readonly TextBlock Selection,Feedback;
  internal readonly Button Open;
  internal AppEntry Selected{get;private set;}
  Button marked;
  bool busy;

  static string Short(string text,int length){
   if(String.IsNullOrEmpty(text))return "無";
   return text.Length<=length?text:text.Substring(0,length/2)+"…"+text.Substring(text.Length-length/2);
  }
  internal static string Summary(AppEntry app){
   return app.Name+" · "+Short(app.Id,8)+" · "+Short(app.Path,36)+" · 參數 "+Short(app.Arguments,26);
  }
  internal static string Details(AppEntry app){
   return app.Name+" · ID "+app.Id+"\n目標 "+app.Path+"\n參數 "+(String.IsNullOrEmpty(app.Arguments)?"無":app.Arguments);
  }
  internal static DataTemplate AliasTemplate(){
   var text=new FrameworkElementFactory(typeof(TextBlock));
   text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
   text.SetBinding(TextBlock.TextProperty,new MultiBinding{StringFormat="{0} · {1} · {2} {3}",
    Bindings={new Binding("Name"),new Binding("Id"),new Binding("Path"),new Binding("Arguments")}});
   return new DataTemplate{VisualTree=text};
  }
  internal AppPicker(Func<string,List<AppEntry>> find,Func<string,string,Task<ToolOutcome>> launch,
                    Func<Task> refresh,Func<Task> add){
   this.find=find;this.launch=launch;
   NightPage.Theme(this);
   SetResourceReference(BackgroundProperty,"Canvas");
   var top=new DockPanel();SetDock(top,Dock.Top);Children.Add(top);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal};SetDock(buttons,Dock.Right);top.Children.Add(buttons);
   NightPage.Button(buttons,"清除篩選").Click+=delegate{Query.Clear();Query.Focus();};
   NightPage.Button(buttons,"重新整理").Click+=async delegate{await Run(refresh);};
   var hint=NightPage.Label(top,"搜尋","Muted");
   hint.VerticalAlignment=VerticalAlignment.Center;
   Query.ToolTip="搜尋名稱、別名、路徑或參數";
   AutomationProperties.SetName(Query,(string)Query.ToolTip);
   top.Children.Add(Query);
   Query.TextChanged+=delegate{collapsedHits.Clear();Refresh();};

   var footer=new StackPanel();SetDock(footer,Dock.Bottom);Children.Add(footer);
   var details=new StackPanel{Margin=new Thickness(6)};
   Selection=NightPage.Label(details,"請選擇程式，展開群組可核對啟動方式。","Ink");
   footer.Children.Add(Reader(details,68));
   var actions=new WrapPanel();footer.Children.Add(actions);
   Open=NightPage.Button(actions,"開啟所選程式","Primary");Open.IsEnabled=false;
   Open.Click+=async delegate{
    var app=Selected;
    if(app==null||busy)return;
    await Run(async()=>{
     string target=Summary(app);
     Feedback.Text="正在請求啟動 · "+target;
     try{
      var result=await launch(app.Id,app.Name);
      Feedback.Text=(result.Success?"":"未完成 · ")+result.Text+"\n"+target+
       (result.Success?"":"\n請核對權限或重新整理後再試。");
     }catch(Exception ex){Feedback.Text=target+"\n"+ex.Message+" 請核對狀態與權限後再試。";}
    });
   };
   NightPage.Button(actions,"加入 .exe").Click+=async delegate{await Run(add);};
   var resultPanel=new StackPanel();
   Feedback=NightPage.Label(resultPanel,"","Accent","Feedback");
   footer.Children.Add(Reader(resultPanel,72));
   Children.Add(Reader(Rows,Double.PositiveInfinity));
   Rows.PreviewKeyDown+=(s,e)=>{
    var button=e.OriginalSource as Button;
    if(button!=null&&(e.Key==Key.Down||e.Key==Key.Up))
     e.Handled=button.MoveFocus(new TraversalRequest(e.Key==Key.Down?FocusNavigationDirection.Down:FocusNavigationDirection.Up));
   };
  }
  static ScrollViewer Reader(Panel content,double height){
   var reader=new ScrollViewer{Content=content,MaxHeight=height,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
   content.SizeChanged+=delegate{if(!Double.IsInfinity(height))reader.ScrollToTop();};
   return reader;
  }
  async Task Run(Func<Task> action){
   if(busy)return;
   var focus=Keyboard.FocusedElement as Button;
   busy=true;IsEnabled=false;
   try{await action();}
   catch(Exception ex){Feedback.Text=ex.Message+" 請重新整理後重試。";}
   finally{
    IsEnabled=true;busy=false;
    if(focus!=null&&focus.IsVisible&&Keyboard.FocusedElement==null)focus.Focus();
   }
  }
  void Select(Button row,AppEntry app){
   if(marked!=null)((TextBlock)marked.Content).Text=AutomationProperties.GetName(marked);
   marked=row;Selected=app;Open.IsEnabled=app!=null;
   Selection.Text=app==null?"請選擇程式，展開群組可核對啟動方式。":"✓ 已選取 · "+Details(app);
   if(row!=null)((TextBlock)row.Content).Text="✓ "+AutomationProperties.GetName(row);
  }
  Button Row(string label,bool child,bool group){
   var text=new TextBlock{Text=label,TextTrimming=TextTrimming.CharacterEllipsis};
   text.SetResourceReference(TextBlock.ForegroundProperty,group?"Accent":"Ink");
   var row=NightPage.Button(Rows,label,"ToolRow");
   row.Content=text;row.ToolTip=label;row.Margin=new Thickness(child?25:5,4,5,4);
   AutomationProperties.SetName(row,label);
   row.MouseEnter+=delegate{text.TextDecorations=TextDecorations.Underline;};
   row.MouseLeave+=delegate{text.TextDecorations=null;};
   return row;
  }
  static bool Contains(string value,string query){
   return (value??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
  }
  static bool Invalid(AppEntry app,HashSet<string> conflicts){
   return String.IsNullOrWhiteSpace(app.Id)||String.IsNullOrWhiteSpace(app.Path)||conflicts.Contains(app.Id);
  }
  static IEnumerable<AppEntry[]> Ways(IGrouping<string,AppEntry> group,HashSet<string> conflicts){
   foreach(var same in group.GroupBy(a=>a.Id)){
    if(group.Key==""||Invalid(same.First(),conflicts)||same.First().Arguments==null){
     foreach(var app in same)yield return new[]{app};
    }else yield return same.ToArray();
   }
  }
  internal void Refresh(){
   Select(null,null);Rows.Children.Clear();
   string query=Query.Text.Trim();
   List<AppEntry> all;
   HashSet<AppEntry> hits;
   try{
    all=find("");
    hits=new HashSet<AppEntry>(query.Length>0?find(query):all);
   }catch(Exception ex){
    NightPage.Label(Rows,"無法篩選程式，請重新整理。"+ex.Message,"Danger","Section");return;
   }
   bool searching=query.Length>0;
   if(searching)hits.UnionWith(all.Where(a=>Contains(a.Path,query)||Contains(a.Arguments,query)));
   // Keep every ambiguous identity visible. Only identical, complete catalogue records can share a row.
   var conflicts=new HashSet<string>(all.GroupBy(a=>a.Id).Where(g=>g.Any(a=>
    !String.Equals(a.Path,g.First().Path,StringComparison.OrdinalIgnoreCase)||a.Arguments!=g.First().Arguments)).Select(g=>g.Key));
   foreach(var group in all.GroupBy(a=>(a.Name??"").Trim(),StringComparer.OrdinalIgnoreCase)){
    if(!group.Any(hits.Contains))continue;
    var ways=Ways(group,conflicts).ToList();
    string name=group.Key;
    Button header=null;
    bool open=true;
    var children=new List<Button>();
    if(ways.Count>1){
     open=searching?!collapsedHits.Contains(name):expanded.Contains(name);
     Func<string> title=()=>(open?"▾ 收合  ":"▸ 展開  ")+name+"    "+ways.Count+" 種啟動方式"+
      (searching?" · "+ways.Count(w=>w.Any(hits.Contains))+" 種符合":"");
     header=Row(title(),false,true);
     header.Tag=name;
     Action toggle=()=>{
      Select(null,null);
      open=!open;
      if(searching){if(open)collapsedHits.Remove(name);else collapsedHits.Add(name);}
      else if(open)expanded.Add(name);else expanded.Remove(name);
      string label=title();
      AutomationProperties.SetName(header,label);
      ((TextBlock)header.Content).Text=label;header.ToolTip=label;
      header.Focus();
      foreach(var child in children)child.Visibility=open?Visibility.Visible:Visibility.Collapsed;
      header.BringIntoView();
     };
     header.Click+=delegate{toggle();};
     header.PreviewKeyDown+=(s,e)=>{if(e.Key==(open?Key.Left:Key.Right)){e.Handled=true;toggle();}};
    }
    foreach(var way in ways){
     var app=way.FirstOrDefault(hits.Contains)??way[0];
     string label=(searching&&way.Any(hits.Contains)?"符合 · ":"")+
      (way.Length>1?"重複 "+way.Length+" 筆 · ":"")+
      (LocalTools.GameUri(app.Path)?"遊戲連結 · ":"")+app.Name+" · "+Short(app.Id,8)+
      "\n"+Short(app.Path,48)+"\n參數 "+Short(app.Arguments,48);
     var row=Row(label,header!=null,false);row.Tag=app;row.ToolTip=Details(app);
     if(header!=null)children.Add(row);
     if(!open)row.Visibility=Visibility.Collapsed;
     if(Invalid(app,conflicts)){
      row.IsEnabled=false;((TextBlock)row.Content).Text="識別異常，請重新整理 · "+label;
     }
     row.Click+=delegate{if(open&&row.IsEnabled)Select(row,app);};
     if(header!=null)row.PreviewKeyDown+=(s,e)=>{
      if(e.Key==Key.Left){e.Handled=true;header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
     };
    }
   }
   if(Rows.Children.Count==0)NightPage.Label(Rows,all.Count==0?
    "清單是空的，請重新整理或加入 .exe。":"找不到相符程式，請清除篩選或換個關鍵字。","Muted","Section");
  }
 }
}
