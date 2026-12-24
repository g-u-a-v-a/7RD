using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WhaleDesk;

// Only the navigation, theme and layout are real. No Toolbox or service constructors.
internal static class ToolPages04c {
 static readonly string[][] samples={
  new[]{"檔案整理","選擇資料夾","產生整理預覽","歷史與衝突","搬移檔案","核准並整理"},
  new[]{"經驗","重新整理","儲存為待確認","經驗清單","停用或刪除經驗","刪除所選"},
  new[]{"任務與技能","產生任務計畫","取得 Codex 可用模型","步驟與結果","執行計畫","核准並執行／繼續"},
  new[]{"無人值守","檢查環境","重新整理紀錄","執行紀錄","撤銷授權與還原權限","撤銷並還原目錄權限"},
  new[]{"備份復原","建立完整備份","驗證所選備份","單檔版本","取代目前檔案","還原所選檔案版本"}
 };
 static Window window;
 static ToolNavigation nav;
 static int count;
 static void Check(bool ok,string label){
  if(!ok)throw new Exception(label);
  Console.WriteLine("PASS "+label);count++;
 }
 static IEnumerable<T> All<T>(DependencyObject root) where T:DependencyObject{
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
   var child=VisualTreeHelper.GetChild(root,i);
   if(child is T)yield return (T)child;
   foreach(var item in All<T>(child))yield return item;
  }
 }
 static void Layout(){
  window.UpdateLayout();
  window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
  window.UpdateLayout();
 }
 static bool Hit(FrameworkElement item){
  item.BringIntoView();Layout();
  var pt=item.TranslatePoint(new Point(item.ActualWidth/2,item.ActualHeight/2),window);
  var hit=window.InputHitTest(pt) as DependencyObject;
  return item.IsVisible&&item.ActualHeight>=32&&hit!=null&&(hit==item||item.IsAncestorOf(hit));
 }
 static void Build(Panel host,string name,bool empty){
  var spec=samples.FirstOrDefault(s=>s[0]==name);
  var feedback=new Toolbox.StatusText{Text="合成預覽 · 不會執行操作或儲存變更"};
  var page=new ToolPage(host,name,feedback);
  if(name=="程式別名"){
   var aliases=new ListBox{Height=245};
   Toolbox.AliasList(page,aliases);
   if(!empty)aliases.Items.Add(new AppAlias{Alias="合成別名",Name="範例",Path="示意／"+new string('長',90),Arguments="--sample"});
   var remove=NightPage.Button(page.Danger("刪除別名"),"刪除所選別名");
   remove.Click+=delegate{feedback.Text="僅模擬 · 未刪除";};
   return;
  }
  if(spec==null){
   NightPage.Label(page.Section("此頁未載入服務"),"本分類示範頁 · "+samples.Single(s=>ToolNavigation.Groups.Single(g=>g.Contains(name)).Contains(s[0]))[0]);
   return;
  }
  Action<Panel,string> add=(panel,label)=>{
   var button=NightPage.Button(panel,label);
   button.Click+=delegate{feedback.Text="僅模擬 · "+label+" · 未執行";};
  };
  var main=page.Section("主要操作");
  if(name=="任務與技能")main.Children.Add(new TextBox{Text="整理本週的合成資料",Padding=new Thickness(8)});
  if(name=="檔案整理")NightPage.Label(main,"尚未選擇資料夾");
  var bar=new WrapPanel();main.Children.Add(bar);add(bar,spec[1]);
  var options=page.Section(name=="任務與技能"?"本次任務授權":name=="檔案整理"?"分類方式":
   name=="經驗"?"記錄設定與篩選":name=="無人值守"?"執行紀錄與環境":"備份驗證");
  if(name=="經驗")options.Children.Add(new CheckBox{Content="自動記錄並參考操作經驗"});
  if(name=="無人值守")NightPage.Label(main,"需要登入且未鎖定的桌面。此預覽不檢查環境、不申請授權。");
  if(name=="備份復原")NightPage.Label(main,"合成快照 · 12 月 24 日 · 8 個檔案 · 1.5 MB");
  if(name=="經驗"||name=="檔案整理")
   options.Children.Add(new ComboBox{ItemsSource=name=="經驗"?new[]{"全部","待確認","已驗證","已停用"}:new[]{"類型","月份"},SelectedIndex=0});
  if(name=="任務與技能")options.Children.Add(new CheckBox{Content="此任務可提出 Codex 委派（送出前仍可預覽）"});
  var other=new WrapPanel();options.Children.Add(other);add(other,spec[2]);
  var list=new ListBox{Height=180};
  ToolPage.List(page.Section(spec[3]),list,"尚無紀錄。");
  if(!empty)list.ItemsSource=Enumerable.Range(1,120).Select(i=>spec[3]+" · "+i.ToString("000")+"  "+String.Concat(Enumerable.Repeat("合成資料／",18))+"明細.txt").ToArray();
  add(page.Danger(spec[4]),spec[5]);
 }
 static void Open(string scenario){
  bool compact=scenario=="Compact",small=scenario=="Minimum";
  window=new Window{Title="04c · 隔離預覽 · 全部操作僅模擬",Width=compact?430:small?700:900,
   Height=compact?550:small?620:780,MinWidth=compact?430:700,MinHeight=compact?550:620};
  var root=NightPage.Create(window);root.Margin=new Thickness(20);
  var title=NightPage.Label(root,"本機工具 · 合成預覽","Ink","Section");title.FontSize=24;
  DockPanel.SetDock(title,Dock.Top);
  var hint=NightPage.Label(root,"示範頁 · "+String.Join("、",samples.Select(s=>s[0])),"Muted","Feedback");
  DockPanel.SetDock(hint,Dock.Bottom);
  var builders=new Dictionary<string,Action<Panel>>();
  foreach(string key in ToolNavigation.Groups.SelectMany(g=>g.Skip(1))){
   string name=key;builders.Add(name,p=>Build(p,name,scenario=="Empty"));
  }
  nav=new ToolNavigation(builders);root.Children.Add(nav);nav.Select(samples[0][0]);
 }
 static void Test(string scenario){
  Open(scenario);window.Show();window.Activate();Layout();
  foreach(var s in samples){
   nav.Select(s[0]);Layout();
   var tag=scenario+" "+s[0]+" ";
   var page=All<ToolPage>(nav).Single();
   var buttons=All<Button>(page).Where(b=>b.Content is string).ToList();
   var first=buttons.Single(b=>(string)b.Content==s[1]);
   var second=buttons.Single(b=>(string)b.Content==s[2]);
   var risk=buttons.Single(b=>(string)b.Content==s[5]);
   Check(All<TextBlock>(page).Any(t=>t.Text==s[3])&&Hit(first)&&Hit(second),tag+"sections and hits");
   Check(first.Focus()&&first.IsKeyboardFocused&&first.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next))
     &&!first.IsKeyboardFocused&&page.IsKeyboardFocusWithin,tag+"keyboard traversal");
   var ring=(ControlTemplate)((Setter)first.FocusVisualStyle.Setters[0]).Value;
   Check(((Border)ring.LoadContent()).BorderThickness==new Thickness(2),tag+"2 DIP focus");
   Check(All<TextBlock>(page).Any(t=>t.Text=="危險操作 · "+s[4])&&risk.Style==page.Resources["Destructive"]&&Hit(risk),tag+"danger section and hit");
   risk.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();
   var status=All<Toolbox.StatusText>(page).Single();
   Check(status.Text.Contains(s[5])&&status.IsVisible&&!page.Reader.IsAncestorOf(status),tag+"persistent feedback");
   var list=All<ListBox>(page).Single();
   var empty=All<TextBlock>(page).Single(t=>t.Text=="尚無紀錄。");
   Check(empty.IsVisible==(scenario=="Empty"),tag+"empty state");
   if(scenario!="Empty"){
    list.SelectedIndex=119;list.ScrollIntoView(list.SelectedItem);Layout();
    var more=All<Expander>(page).Single();more.IsExpanded=true;Layout();
    Check(All<TextBlock>(list).Any(t=>t.TextTrimming==TextTrimming.CharacterEllipsis&&Object.Equals(t.ToolTip,list.SelectedItem))
      &&((TextBox)more.Content).Text==(string)list.SelectedItem,tag+"last row and full value");
    if(scenario=="Compact")Check(page.Reader.ScrollableHeight>0&&Hit(risk),tag+"scroll reachability");
    list.ItemsSource=null;Layout();Check(empty.IsVisible&&!more.IsVisible,tag+"empty after clear");
   }
   var original=page.Resources["Danger"];
   page.Resources["Danger"]=SystemColors.WindowTextBrush;page.Resources["Canvas"]=SystemColors.WindowBrush;
   Layout();Check(risk.Foreground==SystemColors.WindowTextBrush&&list.Background==SystemColors.WindowBrush,tag+"system brushes");
   page.Resources["Danger"]=original;Layout();Check(risk.Foreground==original,tag+"resource restore");
  }
  nav.Select("程式別名");Layout();
  var aliasPage=All<ToolPage>(nav).Single();
  var aliases=All<ListBox>(aliasPage).Single();
  if(scenario=="Empty")Check(All<TextBlock>(aliasPage).Any(t=>t.Text=="尚未儲存別名。"&&t.IsVisible),"empty alias");
  else{
   aliases.SelectedIndex=0;Layout();
   var more=All<Expander>(aliasPage).Single();more.IsExpanded=true;Layout();
   var full=((TextBox)more.Content).Text;
   Check(full.EndsWith("--sample")&&All<TextBlock>(aliases).Any(t=>Object.Equals(t.ToolTip,full)),scenario+" alias arguments");
  }
  window.Close();
 }
 [STAThread] static int Main(string[] args){
  try{
   if(args.Length==2&&args[0]=="--preview"){Open(args[1]);window.ShowDialog();return 0;}
   foreach(var scenario in new[]{"Wide","Minimum","Compact","Empty"})Test(scenario);
   Console.WriteLine(count+" passed");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
