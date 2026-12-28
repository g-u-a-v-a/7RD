using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 // The preview supplies only in-memory callbacks. No fallback to desktop services.
 internal sealed class SettingsServices {
  internal Func<string,Task<List<string>>> Catalog;
  internal Action<string> Record,Copy;
  internal Func<string,string,Task<LoadState>> Probe;
  internal Func<Task<string>> Report;
  internal Func<string,LoadState,string> Summary;
  internal Action<string,string,bool> Save;
  internal Action<bool> Login;
  internal Func<bool,Task<bool>> Connect;
  internal Func<string> ConnectionDetail;
  internal Action Stop,Mobile;
  internal Action<Window> CloudTrial;
 }

 internal abstract class ConnectionPage : Window {
  internal readonly StackPanel LeftPane=new StackPanel(),RightPane=new StackPanel(),Footer=new StackPanel();
  internal readonly ScrollViewer Reader=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
   HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(5)};
  protected ConnectionPage(string title){
   Title="7RD // SUNDAY · "+title;
   WindowStartupLocation=WindowStartupLocation.CenterOwner;
   var area=SystemParameters.WorkArea;
   Width=Math.Min(780,area.Width);Height=Math.Min(620,area.Height);
   MinWidth=Math.Min(430,area.Width);MinHeight=Math.Min(550,area.Height);
   var root=NightPage.Create(this);
   Reader.Focusable=false;
   var heading=NightPage.Label(root,title,"Accent","Section");
   heading.FontSize=22;DockPanel.SetDock(heading,Dock.Top);
   var layout=new Grid();root.Children.Add(layout);
   layout.RowDefinitions.Add(new RowDefinition());
   layout.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var grid=new Grid();
   grid.ColumnDefinitions.Add(new ColumnDefinition());
   grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});
   grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   grid.Children.Add(LeftPane);grid.Children.Add(RightPane);Grid.SetRow(RightPane,1);
   Reader.Content=grid;layout.Children.Add(Reader);Grid.SetRow(Footer,1);layout.Children.Add(Footer);
   double narrowOffset=0,wideOffset=0;
   Reader.SizeChanged+=(s,e)=>{
    bool wide=Reader.ActualWidth>=680;
    if(wide==(Grid.GetColumn(RightPane)==1))return;
    if(wide)narrowOffset=Reader.VerticalOffset;else wideOffset=Reader.VerticalOffset;
    grid.ColumnDefinitions[1].Width=wide?new GridLength(1,GridUnitType.Star):new GridLength(0);
    Grid.SetColumn(RightPane,wide?1:0);Grid.SetRow(RightPane,wide?0:1);
    Reader.ScrollToVerticalOffset(wide?wideOffset:narrowOffset);
   };
  }
  internal static StackPanel Card(Panel parent,string title){
   var body=new StackPanel();
   var frame=new Border{Child=body,Padding=new Thickness(12),Margin=new Thickness(4),
    BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9)};
   frame.SetResourceReference(Border.BackgroundProperty,"Surface");
   frame.SetResourceReference(Border.BorderBrushProperty,"Divider");
   parent.Children.Add(frame);
   NightPage.Label(body,title,"Accent","Section").FontSize=16;
   return body;
  }
  internal static void Toggle(CheckBox box,string name){
   var caption=new TextBlock{TextWrapping=TextWrapping.Wrap};
   box.Content=caption;box.Margin=new Thickness(5,10,5,5);
   box.SetResourceReference(ForegroundProperty,"Ink");
   box.SetResourceReference(FocusVisualStyleProperty,"Ring");
   Action update=()=>caption.Text=name+" · "+(box.IsChecked==true?"已開啟":"已關閉");
   box.Checked+=delegate{update();};box.Unchecked+=delegate{update();};update();
  }
  internal static void Feedback(TextBlock label,string text,string color){
   label.Text=text;label.SetResourceReference(TextBlock.ForegroundProperty,color);
  }
 }

 internal sealed class SettingsWindow : ConnectionPage {
  readonly SettingsServices services;
  readonly CatalogChecks checks=new CatalogChecks();
  readonly DiagnosticHistory history=new DiagnosticHistory();
  internal readonly TextBox Address=new TextBox();
  internal readonly ComboBox Model=new ComboBox{IsEditable=true};
  internal readonly CheckBox Auto=new CheckBox(),Login=new CheckBox();
  internal readonly TextBlock Status,CatalogStatus;
  readonly TextBlock LoginWarning;
  internal readonly Button Save,Start,Check,Details,Stop;
  string savedAddress,savedModel;
  bool savedAuto,savedLogin,connecting,checking;
  internal SettingsWindow(SettingsServices api,string endpoint,string model,bool auto,bool login,bool loginUnknown=false):base("本機設定"){
   services=api;
   var local=Card(LeftPane,"連線與模型");
   Field(local,Address,"服務位址","本機 HTTP 位址，僅填主機與連接埠。");
   Address.Text=endpoint;
   Field(local,Model,"模型識別名稱","用於本機對話。可選清單中的模型或自行輸入。");
   Model.SetResourceReference(StyleProperty,"ModelPicker");
   Model.ItemsSource=new[]{LlamaServer.Alias,ModelStartup.ExecutorIdentifier,ModelStartup.Identifier};Model.Text=model;
   var tools=new WrapPanel{Margin=new Thickness(0,8,0,0)};local.Children.Add(tools);
   Check=NightPage.Button(tools,"檢查連線");
   Details=NightPage.Button(tools,"連線診斷");
   CatalogStatus=NightPage.Label(local,"檢查連線會更新模型清單，保留內建選項。兩項檢查都不儲存。");
   if(api.Mobile!=null)NightPage.Button(tools,"手機連線與配對").Click+=delegate{api.Mobile();};
   if(api.CloudTrial!=null)NightPage.Button(tools,"雲端試作（僅模擬）").Click+=delegate{api.CloudTrial(this);};
   var preferences=Card(RightPane,"啟動偏好");
   Auto.IsChecked=auto;Login.IsChecked=login;
   Toggle(Auto,"啟動時自動載入模型並連線");preferences.Children.Add(Auto);
   NightPage.Label(preferences,"開啟 Sunday 或儲存設定時套用。支援 llama-server 4B、LM Studio 9B / 35B，沿用已載入模型，不卸載其他模型。");
   Toggle(Login,"登入 Windows 時啟動 Sunday");preferences.Children.Add(Login);
   NightPage.Label(preferences,"只影響目前 Windows 帳戶。登入後先顯示桌面精靈。");
   LoginWarning=NightPage.Label(preferences,"無法讀取原登入啟動狀態，儲存前請確認勾選值。","Warning","Section");
   LoginWarning.Visibility=loginUnknown?Visibility.Visible:Visibility.Collapsed;
   var launch=Card(RightPane,"立即連線");
   NightPage.Label(launch,"先儲存所有設定，再載入模型並連線，即使自動載入已關閉。");
   var commands=new WrapPanel();launch.Children.Add(commands);
   Start=NightPage.Button(commands,"載入模型並連線");
   Status=NightPage.Label(Footer,"尚未變更設定","Muted","Feedback");
   var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};Footer.Children.Add(actions);
   Stop=NightPage.Button(actions,"停止等待");Stop.Visibility=Visibility.Collapsed;
   NightPage.Button(actions,"關閉").Click+=delegate{Close();};
   Save=NightPage.Button(actions,"儲存設定","Primary");
   savedAddress=Address.Text;savedModel=Model.Text;savedAuto=auto;savedLogin=login;
   Address.TextChanged+=delegate{
    checks.Invalidate();Feedback(CatalogStatus,"位址已變更，請重新檢查連線。","Muted");Changed();
   };
   Model.SelectionChanged+=delegate{
    string selected=Model.SelectedItem as string;
    if(selected==LlamaServer.Alias)Address.Text=LlamaServer.Endpoint;
    else if((selected==ModelStartup.ExecutorIdentifier||selected==ModelStartup.Identifier)&&Address.Text.TrimEnd('/')==LlamaServer.Endpoint)Address.Text="http://127.0.0.1:1234";
   };
   Model.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((s,e)=>Changed()));

   Auto.Checked+=Edited;Auto.Unchecked+=Edited;Login.Checked+=Edited;Login.Unchecked+=Edited;
   Check.Click+=async delegate{await RefreshCatalog();};
   Details.Click+=delegate{
    var dialog=new DiagnosticsWindow(api,Address.Text,Model.Text,history){Owner=this,Width=Width,Height=Height};
    dialog.ShowDialog();Details.Focus();
   };
   Save.Click+=async delegate{await Persist(false);};
   Start.Click+=async delegate{await Persist(true);};
   Stop.Click+=delegate{Stop.IsEnabled=false;services.Stop();};
   Closed+=delegate{checks.Invalidate();history.Enable(false);};
  }
  static void Field(Panel parent,Control control,string title,string description){
   NightPage.Label(parent,title,"Ink","Section");
   AutomationProperties.SetName(control,title);
   control.Padding=new Thickness(7);control.Margin=new Thickness(5,4,5,6);
   control.SetResourceReference(FocusVisualStyleProperty,"Ring");
   parent.Children.Add(control);NightPage.Label(parent,description);
  }
  void Edited(object sender,RoutedEventArgs e){Changed();}
  void Changed(){
   if(connecting)return;
   bool dirty=Address.Text!=savedAddress||Model.Text!=savedModel||Auto.IsChecked!=savedAuto||Login.IsChecked!=savedLogin;
   Feedback(Status,dirty?"有未儲存的變更":"尚未變更設定",dirty?"Warning":"Muted");
  }
  internal async Task RefreshCatalog(){
   if(checking||connecting)return;
   checking=true;Check.IsEnabled=Details.IsEnabled=false;
   string endpoint=Address.Text;
   Feedback(CatalogStatus,"連線中 · 正在讀取模型清單…","Accent");
   try{
    await checks.Run(()=>services.Catalog(endpoint),list=>{
     string selected=Model.Text;var choices=list.Concat(new[]{LlamaServer.Alias,ModelStartup.ExecutorIdentifier,ModelStartup.Identifier}).Distinct().ToList();
     Model.ItemsSource=choices;Model.Text=choices.Contains(selected)?selected:list.FirstOrDefault();
     string count=list.Count+" 個模型可選。";
     Feedback(CatalogStatus,"已連線 · "+count+"尚未確認載入狀態，請開啟連線診斷。","Success");
     services.Record("設定測試已連線 · "+count);
    },error=>{
     services.Record("設定測試無法取得模型清單");
     Feedback(CatalogStatus,ManualDiagnostics.CatalogFailure(endpoint,error),"Warning");
    });
   }finally{checking=false;Check.IsEnabled=Details.IsEnabled=true;}
  }
  internal async Task Persist(bool force){
   if(connecting)return;
   string endpoint;
   try{endpoint=LocalClient.Base(Address.Text);}
   catch{Feedback(Status,"設定錯誤 · 請使用本機位址，例如 http://127.0.0.1:1234。尚未儲存。","Danger");Address.Focus();return;}
   if(String.IsNullOrWhiteSpace(Model.Text)){
    Feedback(Status,"設定錯誤 · 請填入模型名稱。尚未儲存。","Danger");Model.Focus();return;
   }
   if((Model.Text.Trim()==LlamaServer.Alias)!=(endpoint==LlamaServer.Endpoint)){
    Feedback(Status,"4B 請使用 "+LlamaServer.Endpoint+"，LM Studio 請填入原本的服務位址。尚未儲存。","Danger");return;
   }
   bool auto=Auto.IsChecked==true,load=force||auto;
   try{services.Save(endpoint,Model.Text.Trim(),auto);}
   catch{Feedback(Status,"儲存失敗 · 請檢查磁碟空間與寫入權限，再按儲存設定。","Danger");return;}
   // File and Windows login are separate writes. Keep the file baseline even if the second fails.
   savedAddress=Address.Text;savedModel=Model.Text;savedAuto=auto;
   try{services.Login(Login.IsChecked==true);}
   catch{Feedback(Status,"本機設定已寫入，登入啟動更新失敗。請確認 Windows 權限後重新儲存。","Danger");return;}
   savedLogin=Login.IsChecked==true;LoginWarning.Visibility=Visibility.Collapsed;
   checks.Invalidate();connecting=true;
   if(checking)Feedback(CatalogStatus,"先前的清單查詢已略過，請視需要重新檢查。","Muted");
   Feedback(Status,"設定已儲存 · "+(load?"正在載入並連線…":"正在檢查連線…"),"Success");
   LeftPane.IsEnabled=RightPane.IsEnabled=Save.IsEnabled=false;
   Stop.Visibility=load?Visibility.Visible:Visibility.Collapsed;Stop.IsEnabled=true;
   bool ready=false;
   try{ready=await services.Connect(load);}
   catch(Exception){ready=false;}
   finally{
    connecting=false;LeftPane.IsEnabled=RightPane.IsEnabled=Save.IsEnabled=true;Stop.Visibility=Visibility.Collapsed;
    string detail=!ready&&Model.Text==LlamaServer.Alias&&services.ConnectionDetail!=null?services.ConnectionDetail():"連線未完成，請開啟連線診斷。";
    Feedback(Status,ready?"設定已儲存 · 模型已就緒":"設定已儲存 · "+detail,ready?"Success":"Warning");
   }
  }
 }
}
