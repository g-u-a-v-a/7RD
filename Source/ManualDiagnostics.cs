using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace WhaleDesk {
 internal enum LoadState { Unknown, Loaded, Unloaded, Missing, Timeout, Unavailable }
 // Each settings window owns one instance. All callbacks run on its dispatcher.
 internal sealed class CatalogChecks {
  object current;
  internal void Invalidate(){current=null;}
  internal async Task Run(Func<Task<List<string>>> read,Action<List<string>> apply,Action<Exception> failed){
   var request=new object();
   current=request;
   try{
    var models=await read();
    if(current==request)apply(models);
   }catch(Exception error){
    if(current==request)failed(error);
   }finally{
    if(current==request)current=null;
   }
  }
 }
 internal sealed class DiagnosticHistory {
  readonly Queue<KeyValuePair<DateTime,LoadState>> entries=new Queue<KeyValuePair<DateTime,LoadState>>();
  internal bool Enabled{get;private set;}
  internal void Enable(bool enabled){
   Enabled=enabled;
   if(!enabled)entries.Clear();
  }
  internal void Record(DateTime time,LoadState state){
   if(!Enabled)return;
   if(entries.Count==5)entries.Dequeue();
   entries.Enqueue(new KeyValuePair<DateTime,LoadState>(time,state));
  }
  internal string Display(){
   if(!Enabled)return "";
   string text="\n\n手動診斷紀錄（本機時間，僅本次設定視窗）";
   if(entries.Count==0)return text+"\n下次查詢開始記錄。";
   string format="HH:mm:ss";
   var firstDate=entries.Peek().Key.Date;
   foreach(var entry in entries)
    if(entry.Key.Date!=firstDate){format="yyyy-MM-dd HH:mm:ss";break;}
   foreach(var entry in entries)
    text+="\n"+entry.Key.ToString(format,System.Globalization.CultureInfo.InvariantCulture)+"  "+ManualDiagnostics.Label(entry.Value);
   return text;
  }
 }
 internal static class ManualDiagnostics {
  static string Field(object item,string key){
   var row=item as Dictionary<string,object>;object value;
   return row!=null&&row.TryGetValue(key,out value)?value as string:null;
  }
  // /v1/models can advertise downloaded models too. Only native instance IDs prove loading.
  internal static LoadState Parse(string json,string selected){
   if(String.IsNullOrWhiteSpace(selected))return LoadState.Unknown;
   var root=Storage.Json().DeserializeObject(json) as Dictionary<string,object>;
   object list;
   if(root==null||!root.TryGetValue("models",out list)||!(list is object[]))return LoadState.Unknown;
   var state=LoadState.Missing;
   foreach(var entry in (object[])list){
    string key=Field(entry,"key");object instances;
    if(String.IsNullOrWhiteSpace(key)||!((Dictionary<string,object>)entry).TryGetValue("loaded_instances",out instances)||!(instances is object[]))return LoadState.Unknown;
    if(key==selected&&state!=LoadState.Loaded)state=LoadState.Unloaded;
    foreach(var instance in (object[])instances){
     string id=Field(instance,"id");
     if(String.IsNullOrWhiteSpace(id))return LoadState.Unknown;
     if(id==selected||key==selected)state=LoadState.Loaded;
    }
   }
   return state;
  }
  internal static async Task<LoadState> Read(string endpoint,string selected,int timeoutMs=3000){
   try{
    if(String.IsNullOrWhiteSpace(selected))return LoadState.Unknown;
    string url=LocalClient.Base(endpoint)+"/api/v1/models";
    using(var client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false})){
     client.Timeout=TimeSpan.FromMilliseconds(timeoutMs);
     client.MaxResponseContentBufferSize=1024*1024;
     using(var response=await client.GetAsync(url).ConfigureAwait(false)){
      if(!response.IsSuccessStatusCode)return LoadState.Unavailable;
      return Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false),selected);
     }
    }
   }catch(OperationCanceledException){return LoadState.Timeout;}
   catch(HttpRequestException){return LoadState.Unavailable;}
   catch(Exception){return LoadState.Unknown;}
  }
  static string Versions(){
   string framework="未知",windows=Environment.OSVersion.Version.ToString();
   try{
    int release=(int)Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release",0);
    if(release>0)framework=(release>=533320?"4.8.1 以上":release>=528040?"4.8":"")+" (Release "+release+")";
   }catch(Exception){framework="無法讀取";}
   try{
    const string key=@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    int build;
    if(Int32.TryParse(Registry.GetValue(key,"CurrentBuildNumber",null) as string,out build)&&build>=10240)
     windows="10.0."+build+"."+(int)Registry.GetValue(key,"UBR",0);
   }catch(Exception){windows=Environment.OSVersion.Version.ToString();}
   var version=typeof(Entry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
   return "Sunday  "+(version==null?typeof(Entry).Assembly.GetName().Version.ToString():version.InformationalVersion)
    +"\n.NET Framework  "+framework+"  CLR "+Environment.Version+"\nWindows  "+windows;
  }
  // Construct the shareable text from trusted fields only. Never redact a full report after the fact.
  internal static string KnownModel(string model){
   return model==ModelStartup.Identifier||model==ModelStartup.ExecutorIdentifier?model:null;
  }
  internal static string CatalogFailure(string endpoint,Exception error){
   // Reuse the local address validator without displaying any user-supplied URL.
   try{LocalClient.Base(endpoint);}
   catch(Exception){return "請使用本機位址，例如 http://127.0.0.1:1234";}
   if(error is TimeoutException||error is OperationCanceledException)return "取得模型清單逾時，請稍後再試。";
   if(error is HttpRequestException||error is System.IO.IOException)return "無法取得模型清單，請確認 LM Studio 服務與連接埠。";
   if(error is ArgumentException||error is InvalidOperationException||error is InvalidCastException||error is KeyNotFoundException)
    return "模型清單格式異常，請確認服務位址與版本。";
   return "無法取得模型清單，請稍後再試。";
  }
  internal static string StartupFailure(Exception error){
   if(error is TimeoutException)return "FAILED timeout";
   if(error is UnauthorizedAccessException)return "FAILED access";
   if(error is HttpRequestException)return "FAILED connection";
   if(error is System.IO.IOException)return "FAILED IO";
   return "FAILED other";
  }
  internal static string Label(LoadState state){
   string label;
   switch(state){
    case LoadState.Loaded:label="已載入";break;
    case LoadState.Unloaded:label="未載入";break;
    case LoadState.Missing:label="清單中找不到";break;
    case LoadState.Timeout:label="查詢逾時";break;
    case LoadState.Unavailable:label="無法取得本機清單";break;
    default:label="無法判定";break;
   }
   return label;
  }
  internal static string Summary(string model,LoadState state){
   string name=KnownModel(model)??"（自訂或未設定，已隱藏）";
   return Versions()+"\nLM Studio  "+name+"\n載入狀態  "+Label(state);
  }
  internal static void Show(Window owner,string summary,string local,DiagnosticHistory history){
   var dialog=new Window{Owner=owner,Title="連線診斷",Width=550,Height=490,WindowStartupLocation=WindowStartupLocation.CenterOwner};
   dialog.Content=Content(summary,local,Clipboard.SetText,history);
   dialog.ShowDialog();
  }
  internal static DockPanel Content(string summary,string local,Action<string> write,DiagnosticHistory history){
   var panel=new DockPanel{Margin=new Thickness(18)};
   var copy=new Button{Content="複製診斷文字",Padding=new Thickness(12,6,12,6),HorizontalAlignment=HorizontalAlignment.Left};
   DockPanel.SetDock(copy,Dock.Bottom);panel.Children.Add(copy);
   var status=new TextBlock{Text="只複製上方摘要，略過路徑和自訂模型名稱。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)};
   DockPanel.SetDock(status,Dock.Bottom);panel.Children.Add(status);
   var toggle=new CheckBox{IsChecked=history.Enabled,Content=new TextBlock{Text="暫存接下來的診斷時間與狀態（最多 5 筆，取消勾選或關閉設定即清空）",TextWrapping=TextWrapping.Wrap}};
   DockPanel.SetDock(toggle,Dock.Bottom);panel.Children.Add(toggle);
   string text=summary+"\n\n僅供本機查看（不複製）\n"+local;
   var body=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=text+history.Display(),Padding=new Thickness(10)};
   RoutedEventHandler update=(s,e)=>{history.Enable(toggle.IsChecked==true);body.Text=text+history.Display();};
   toggle.Checked+=update;toggle.Unchecked+=update;
   panel.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=body});
   copy.Click+=(s,e)=>{
    try{write(summary);status.Text="已複製診斷摘要。";}
    catch(Exception){status.Text="剪貼簿無法使用，請稍後再試。";}
   };
   return panel;
  }
 }
}
