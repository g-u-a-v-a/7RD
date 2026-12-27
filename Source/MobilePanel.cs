using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace WhaleDesk {
 // Owned by the desktop dispatcher. Each pairing has its own cancellation and replay scope.
 internal sealed class MobileController:IDisposable {
  readonly Settings settings;
  readonly Action<Settings> save;
  readonly IMobileChat chat;
  readonly int port;
  readonly MobilePairingStore store=new MobilePairingStore();
  MobileHttp server;
  string error;
  internal string Error {get{return store.CleanupFailed?"配對檔清除失敗，請關閉 API 並重試，確認清除後再重新啟動。":error;}private set{error=value;}}
  internal bool Active {get{return server!=null;}}
  internal bool Requested {get{return settings.MobileEnabled;}}
  internal string HostName {get{return settings.MobileServeHost??"";}}
  internal string Origin {get{return Active?server.Origin:"";}}
  internal MobileApi Session {get{return Active?server.Session:null;}}
  internal MobileController(IMobileChat service,Settings state,int localPort,Action<Settings> persist){
   chat=service;settings=state;port=localPort;save=persist;
   if(Requested)Start(HostName,true);
   else store.Clear();
  }
  bool Start(string name,bool restore=false){
   var api=new MobileApi(chat,null,store,restore);
   try{server=new MobileHttp(api,port,name);return true;}
   catch(ArgumentException){Error="請留白或填入完整主機名稱，例如 guava.example.ts.net。";}
   catch(Exception){Error="無法監聽本機埠，請檢查是否已被占用。";}
   api.Dispose();return false;
  }
  internal void Set(bool enable,string name){
   Error=null;
   if(enable&&Active)return;
   name=name.Trim().ToLowerInvariant();
   if(enable){
    bool retry=Requested&&name==HostName;
    if(!retry&&!store.Clear())return;
    if(!Start(name,retry))return;
   }else{Dispose();store.Clear();}
   string previous=HostName;
   settings.MobileEnabled=enable;
   if(enable)settings.MobileServeHost=name;
   try{save(settings);}
   catch{
    Dispose();
    store.Clear();
    settings.MobileEnabled=false;settings.MobileServeHost=previous;
    Error="目前已停止，設定未存入。下次啟動可能沿用舊設定，請重試儲存關閉。";
   }
  }
  internal string Generate(){
   if(!Active||Session.Current!=null)return null;
   // Expired credentials must never share a replay cache with the next device.
   if(Session.Expired)server.Reset(new MobileApi(chat,null,store));
   return Session.Issue();
  }
  internal void Revoke(bool confirmed){
   if(confirmed&&Active){
    server.Reset(new MobileApi(chat,null,store));
    store.Clear();
   }
  }
  public void Dispose(){
   if(!Active)return;
   server.Dispose();server=null;
  }
 }

 internal sealed class MobilePanel:ConnectionPage {
  readonly MobileController service;
  readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  internal readonly Button Enable,Disable,Generate,Revoke,Confirm,Cancel;
  internal readonly TextBlock State,Code,Devices,Notice;
  internal readonly TextBox HostName=new TextBox{MaxLength=134,Margin=new Thickness(4)};
  readonly StackPanel warning;
  bool confirming;
  internal MobilePanel(MobileController controller):base("手機連線與配對"){
   service=controller;
   var network=Card(LeftPane,"桌面 API");
   State=NightPage.Label(network,"","Ink","Section");
   NightPage.Label(network,"僅監聽 IPv4 本機回送。重啟後自動監聽，配對自建立起有效 30 天。關閉 API 即撤銷。");
   NightPage.Label(network,"Serve 主機名稱（選填）","Ink","Section");
   HostName.Text=service.HostName;
   System.Windows.Automation.AutomationProperties.SetName(HostName,"Serve 主機名稱");
   network.Children.Add(HostName);
   NightPage.Label(network,"留白限本機。僅填自己的完整 .ts.net 名稱，不含 https://。此處不設定代理。");
   var switches=new WrapPanel();network.Children.Add(switches);
   Enable=NightPage.Button(switches,"啟用 API","Primary");
   Disable=NightPage.Button(switches,"關閉並撤銷","Destructive");
   var scope=Card(LeftPane,"僅限自己的裝置");
   NightPage.Label(scope,"配對後可新增、改名、封存及取消封存副室，讀取未封存的聊天紀錄、任務、狀態與候選摘要，傳送訊息、取得含記憶脈絡的回覆，並批准或拒絕記憶（含桌面共用）。","Ink");
   var pairing=Card(RightPane,"一次性配對碼");
   NightPage.Label(pairing,"2 分鐘內有效，最多試 5 次。重新產生或關閉視窗會取消未用的碼，請勿分享。");
   Code=NightPage.Label(pairing,"","Accent","Section");Code.FontSize=26;
   Generate=NightPage.Button(pairing,"產生配對碼");
   var list=Card(RightPane,"已配對裝置 · 上限 1 台");
   Devices=NightPage.Label(list,"","Ink");
   Revoke=NightPage.Button(list,"撤銷配對…","Destructive");
   warning=new StackPanel();list.Children.Add(warning);
   NightPage.Label(warning,"確定撤銷這台裝置？現有連線會失效，下次需重新配對。","Warning");
   var actions=new WrapPanel();warning.Children.Add(actions);
   Cancel=NightPage.Button(actions,"取消");
   Confirm=NightPage.Button(actions,"確認撤銷","Destructive");
   Notice=NightPage.Label(Footer,"","Warning");
   NightPage.Button(Footer,"關閉視窗").Click+=delegate{Close();};
   Enable.Click+=delegate{service.Set(true,HostName.Text);Refresh();};
   Disable.Click+=delegate{if(service.Session!=null&&service.Session.Current!=null){
    if(MessageBox.Show(this,"關閉會立即撤銷裝置配對。確定關閉？","手機連線",MessageBoxButton.YesNo,
      MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   }service.Set(false,"");Refresh();};
   Generate.Click+=delegate{Code.Text=service.Generate();Refresh();};
   Revoke.Click+=delegate{confirming=true;Refresh();Cancel.Focus();};
   Cancel.Click+=delegate{confirming=false;Refresh();Revoke.Focus();};
   Confirm.Click+=delegate{service.Revoke(confirming);confirming=false;Refresh();};
   timer.Tick+=delegate{Refresh();};
   Loaded+=delegate{timer.Start();};
   Closed+=delegate{
    timer.Stop();Code.Text="";
    if(service.Active)service.Session.CancelCode();
   };
   Refresh();
  }
  static string Time(DateTime value){return value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");}
  internal void Refresh(){
   bool on=service.Active;
   var device=on?service.Session.Current:null;
   State.Text=on?"已啟用 · "+service.Origin:"未啟用 · 未監聽";
   Notice.Text=service.Error??"";
   HostName.IsEnabled=!on;
   Enable.IsEnabled=!on;
   Disable.Visibility=on||service.Requested||service.Error!=null?Visibility.Visible:Visibility.Collapsed;
   Disable.Content=on?"關閉並撤銷":"儲存關閉";
   if(!on||!service.Session.Pending)Code.Text="";
   Code.Visibility=String.IsNullOrEmpty(Code.Text)?Visibility.Collapsed:Visibility.Visible;
   Generate.IsEnabled=on&&device==null;
   Generate.Content=on&&service.Session.Pending?"重新產生配對碼":"產生配對碼";
   Devices.Text=device==null?"尚無配對裝置":device.Name+"\n配對時間　"+Time(device.Paired)+
    "\n最後使用　"+(device.Last.HasValue?Time(device.Last.Value):"本次啟動後尚未使用")+"\n有效期限　"+Time(device.Expires);
   if(device==null)confirming=false;
   Revoke.Visibility=device!=null&&!confirming?Visibility.Visible:Visibility.Collapsed;
   warning.Visibility=confirming?Visibility.Visible:Visibility.Collapsed;
  }
 }
}
