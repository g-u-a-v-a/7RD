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
  internal static string StartupFailure(Exception error){
   if(error is TimeoutException)return "FAILED timeout";
   if(error is UnauthorizedAccessException)return "FAILED access";
   if(error is HttpRequestException)return "FAILED connection";
   if(error is System.IO.IOException)return "FAILED IO";
   return "FAILED other";
  }
  internal static string Summary(string model,LoadState state){
   string name=KnownModel(model)??"（自訂或未設定，已隱藏）";
   string label;
   switch(state){
    case LoadState.Loaded:label="已載入";break;
    case LoadState.Unloaded:label="未載入";break;
    case LoadState.Missing:label="清單中找不到";break;
    case LoadState.Timeout:label="查詢逾時";break;
    case LoadState.Unavailable:label="無法取得本機清單";break;
    default:label="無法判定";break;
   }
   return Versions()+"\nLM Studio  "+name+"\n載入狀態  "+label;
  }
  internal static void Show(Window owner,string summary,string local){
   var dialog=new Window{Owner=owner,Title="連線診斷",Width=550,Height=490,WindowStartupLocation=WindowStartupLocation.CenterOwner};
   dialog.Content=Content(summary,local,Clipboard.SetText);
   dialog.ShowDialog();
  }
  internal static DockPanel Content(string summary,string local,Action<string> write){
   var panel=new DockPanel{Margin=new Thickness(18)};
   var copy=new Button{Content="複製診斷文字",Padding=new Thickness(12,6,12,6),HorizontalAlignment=HorizontalAlignment.Left};
   DockPanel.SetDock(copy,Dock.Bottom);panel.Children.Add(copy);
   var status=new TextBlock{Text="只複製上方摘要，略過路徑和自訂模型名稱。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)};
   DockPanel.SetDock(status,Dock.Bottom);panel.Children.Add(status);
   panel.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=new TextBlock{TextWrapping=TextWrapping.Wrap,
    Text=summary+"\n\n僅供本機查看（不複製）\n"+local,Padding=new Thickness(10)}});
   copy.Click+=(s,e)=>{
    try{write(summary);status.Text="已複製診斷摘要。";}
    catch(Exception){status.Text="剪貼簿無法使用，請稍後再試。";}
   };
   return panel;
  }
 }
}
