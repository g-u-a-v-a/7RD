using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WhaleDesk {
 internal static class Settings03b {
  const string Endpoint="http://127.0.0.1:1234",Secret="fixture-token https://private.invalid?password=hidden";
  static int passed;
  static string copied;
  static SettingsServices Fake(string scenario){
   bool failOnce=scenario=="savefailure";
   var state=LoadState.Loaded;
   if(scenario=="offline")state=LoadState.Unavailable;
   if(scenario=="unloaded")state=LoadState.Unloaded;
   if(scenario=="failed")state=LoadState.Unknown;
   return new SettingsServices{
    Catalog=async endpoint=>{
     await Task.Delay(600);
     LocalClient.Base(endpoint);
     if(scenario=="offline")throw new System.Net.Http.HttpRequestException(Secret);
     return new List<string>{ModelStartup.ExecutorIdentifier,ModelStartup.Identifier};
    },
    Probe=async (endpoint,model)=>{
     await Task.Delay(scenario=="checking"?5000:800);
     try{LocalClient.Base(endpoint);}catch{return LoadState.Unknown;}
     return String.IsNullOrWhiteSpace(model)?LoadState.Unknown:state;
    },
    Summary=(model,result)=>"Sunday  03b 合成版\n.NET Framework  4.8\nWindows  測試版\nLM Studio  "+
     (ManualDiagnostics.KnownModel(model)??"（自訂或未設定，已隱藏）")+"\n載入狀態  "+ManualDiagnostics.Label(result),
    Report=()=>Task.FromResult("Codex CLI\nC:\\Demo\\codex.exe\n檔案版本  1.0\n架構  x64\n\nLM Studio\n合成紀錄"),
    Record=delegate{},Copy=value=>copied=value,
    Save=delegate{if(failOnce){failOnce=false;throw new Exception(Secret);}},
    Login=delegate{},Stop=delegate{},
    Connect=load=>Task.FromResult(state==LoadState.Loaded)
   };
  }
  static SettingsWindow Fixture(SettingsServices api){
   return new SettingsWindow(api,Endpoint,ModelStartup.ExecutorIdentifier,false,false);
  }
  static void Preview(string scenario){
   var window=Fixture(Fake(scenario));
   window.Title+=" · 合成預覽 / "+scenario;
   if(scenario=="minimum"){window.Width=430;window.Height=550;}
   window.Loaded+=delegate{
    if(scenario=="dirty"||scenario=="savefailure")window.Auto.IsChecked=true;
    if(scenario=="invalid")window.Address.Text="https://invalid.example";
    if(scenario=="invalid"||scenario=="savefailure")Click(window.Save);
    if(new[]{"ready","offline","unloaded","checking","failed"}.Contains(scenario))Click(window.Details);
   };
   window.ShowDialog();
  }
  static void Check(bool condition,string name){
   if(!condition)throw new Exception(name);
   Console.WriteLine("PASS "+name);passed++;
  }
  static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
  static void Layout(Window w){
   w.UpdateLayout();
   w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
   w.UpdateLayout();
  }
  static void Minimum(Window w){
   w.Width=430;w.Height=550;w.Show();Layout(w);
  }
  static void Hit(Window w,FrameworkElement element,string name){
   element.BringIntoView();Layout(w);
   var point=element.TranslatePoint(new Point(element.ActualWidth/2,element.ActualHeight/2),w);
   var hit=w.InputHitTest(point) as DependencyObject;
   Check(hit!=null&&(hit==element||element.IsAncestorOf(hit)),"430 hit "+name);
  }
  static void Smoke(){
   var api=Fake("normal");
   string calls="";
   api.Save=(endpoint,model,auto)=>calls+="save ";
   api.Login=enabled=>calls+="login ";
   api.Connect=load=>{calls+=load?"load":"check";return Task.FromResult(true);};
   var w=Fixture(api);Minimum(w);
   Check(w.LeftPane.Children.Count==1&&w.RightPane.Children.Count==2&&Grid.GetRow(w.RightPane)==1,"single column sections");
   Check(w.Status.Text.Contains("尚未變更"),"clean on load");
   Hit(w,w.Address,"address");Hit(w,w.Model,"model");Hit(w,w.Check,"catalog");Hit(w,w.Details,"diagnostics");
   Hit(w,w.Auto,"auto");Hit(w,w.Login,"login");Hit(w,w.Start,"load");Hit(w,w.Save,"save");
   Check(w.Save.FocusVisualStyle==w.Resources["Ring"]&&w.Model.FocusVisualStyle==w.Resources["Ring"]&&
    w.Login.FocusVisualStyle==w.Resources["Ring"]&&!w.Save.IsDefault&&!w.Start.IsDefault,"ring and no default submit");
   w.Address.Focus();Layout(w);
   Check(w.Address.IsKeyboardFocusWithin&&w.Address.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next))&&w.Model.IsKeyboardFocusWithin,"keyboard traversal");
   w.Model.IsDropDownOpen=true;Layout(w);
   Check(w.Model.IsDropDownOpen&&w.Model.ItemContainerGenerator.ContainerFromIndex(0)!=null,"model popup");
   w.Model.SelectedItem=LlamaServer.Alias;w.Model.IsDropDownOpen=false;Layout(w);
   Check(w.Status.Text.Contains("未儲存"),"model selection dirty");
   Check(w.Address.Text==LlamaServer.Endpoint,"4B endpoint");
   w.Model.SelectedItem=ModelStartup.ExecutorIdentifier;Layout(w);
   Check(w.Address.Text==Endpoint,"9B endpoint restored");
   Check(w.Status.Text.Contains("尚未變更"),"selection reverted");
   w.Model.Text="custom";Layout(w);
   Check(w.Status.Text.Contains("未儲存"),"editable model dirty");
   w.Address.Text=Secret;Click(w.Save);Layout(w);
   Check(calls==""&&w.Address.Text==Secret&&w.Status.Text.Contains("設定錯誤")&&!w.Status.Text.Contains("fixture"),"address validation retains input and masks errors");
   w.Address.Text=Endpoint;w.Model.Text=" ";Click(w.Start);Layout(w);
   Check(calls==""&&w.Status.Text.Contains("模型名稱"),"blank selection blocks load");
   w.Model.Text="demo";Layout(w);
   var save=api.Save;api.Save=delegate{throw new Exception(Secret);};Click(w.Save);Layout(w);
   Check(calls==""&&w.Status.Text.Contains("儲存失敗")&&!w.Status.Text.Contains("fixture")&&w.Model.Text=="demo","failed save retains draft");
   w.Reader.ScrollToVerticalOffset(80);Layout(w);double offset=w.Reader.VerticalOffset;
   w.Width=900;Layout(w);
   Check(Grid.GetColumn(w.RightPane)==1&&w.Status.Text.Contains("儲存失敗"),"wide feedback");
   w.Width=430;Layout(w);
   Check(offset>0&&Math.Abs(offset-w.Reader.VerticalOffset)<2&&w.Model.Text=="demo","resize restores scroll and draft");
   api.Save=save;var login=api.Login;api.Login=delegate{throw new Exception(Secret);};Click(w.Save);
   Check(calls=="save "&&w.Status.Text.Contains("登入啟動更新失敗"),"partial save");
   w.Model.Text=ModelStartup.ExecutorIdentifier;Layout(w);
   Check(w.Status.Text.Contains("未儲存"),"partial write retains updated file baseline");
   api.Login=login;calls="";Click(w.Save);Layout(w);
   Check(calls=="save login check"&&w.Status.Text.Contains("設定已儲存")&&w.IsVisible,"save then check");
   calls="";Click(w.Start);Check(calls=="save login load","explicit load saves first");
   calls="";w.Auto.IsChecked=true;Click(w.Save);Check(calls=="save login load","auto load");
   calls="";
   var connected=new TaskCompletionSource<bool>();
   api.Connect=load=>connected.Task;
   api.Stop=()=>connected.SetResult(false);
   Click(w.Save);Check(!w.Save.IsEnabled&&w.Stop.IsVisible&&w.Status.Text.Contains("設定已儲存"),"connecting after successful save");
   Click(w.Stop);Layout(w);
   Check(w.Save.IsEnabled&&w.Status.Text.Contains("設定已儲存")&&w.Status.Text.Contains("未完成"),"stop retains save result");
   calls="";
   var pending=new TaskCompletionSource<List<string>>();
   api.Catalog=address=>pending.Task;
   Click(w.Check);Check(!w.Check.IsEnabled&&w.CatalogStatus.Text.Contains("連線中"),"catalog busy");
   w.Address.Text=Endpoint+"/";pending.SetResult(new List<string>{"obsolete"});Layout(w);
   Check(w.Model.Text==ModelStartup.ExecutorIdentifier&&w.Check.IsEnabled,"stale catalog discarded");
   api.Catalog=address=>Task.FromResult(new List<string>{"one","two"});
   Click(w.Check);Layout(w);
   Check(calls==""&&w.Model.Text==ModelStartup.ExecutorIdentifier,"catalog keeps built-in selection without saving");
   api.Catalog=address=>{throw new Exception(Secret);};Click(w.Check);
   Check(!w.CatalogStatus.Text.Contains("fixture")&&w.CatalogStatus.Text.Contains("無法"),"catalog error masked");
   w.Resources["Canvas"]=SystemColors.WindowBrush;w.Resources["Ink"]=SystemColors.WindowTextBrush;Layout(w);
   Check(w.Background==SystemColors.WindowBrush&&w.Address.Foreground==SystemColors.WindowTextBrush,"dynamic high contrast colors");
   w.Close();
   var probe=new TaskCompletionSource<LoadState>();int count=0;
   api.Probe=(address,model)=>{count++;return probe.Task;};
   var history=new DiagnosticHistory();
   var d=new DiagnosticsWindow(api,Endpoint,"demo",history);Minimum(d);
   Click(d.Retry);Check(count==1&&!d.Retry.IsEnabled&&d.State.Text=="連線中","duplicate probe suppressed");
   probe.SetResult(LoadState.Loaded);Layout(d);
   Check(d.Retry.IsEnabled&&d.State.Text.Contains("就緒"),"ready");
   Hit(d,d.Retry,"retry");
   d.Width=900;Layout(d);
   Check(Grid.GetColumn(d.RightPane)==1&&d.State.Text.Contains("就緒")&&d.Summary.Text.Contains("4.8"),"wide diagnostic cards");
   d.Width=430;Layout(d);
   var report=(StackPanel)((Border)d.RightPane.Children[0]).Child;
   var panel=report.Children.OfType<DockPanel>().Single();
   var copy=panel.Children.OfType<Button>().Single();
   Hit(d,copy,"copy");Click(copy);
   Check(copied.Contains("隱藏")&&!copied.Contains("demo")&&!copied.Contains("codex.exe"),"summary only");
   var toggle=panel.Children.OfType<CheckBox>().Single();Hit(d,toggle,"history");toggle.IsChecked=true;
   foreach(var pair in new Dictionary<LoadState,string>{{LoadState.Unavailable,"無法連線"},{LoadState.Unloaded,"未載入"},
    {LoadState.Missing,"找不到"},{LoadState.Timeout,"逾時"},{LoadState.Unknown,"檢查失敗"}}){
    api.Probe=(address,model)=>Task.FromResult(pair.Key);Click(d.Retry);Layout(d);
    Check(d.State.Text.Contains(pair.Value)&&d.Advice.Text.Length>8&&history.Display().Contains(ManualDiagnostics.Label(pair.Key)),pair.Key.ToString());
   }
   api.Probe=(address,model)=>{throw new Exception(Secret);};Click(d.Retry);
   Check(d.State.Text=="檢查失敗"&&!d.Advice.Text.Contains("fixture")&&d.Retry.IsEnabled,"retry after masked failure");
   d.Close();
   api.Probe=(address,model)=>Task.FromResult(LoadState.Unknown);
   d=new DiagnosticsWindow(api,Secret,"demo",history);Minimum(d);
   Check(d.State.Text=="設定錯誤"&&!d.Advice.Text.Contains("fixture"),"invalid diagnostic settings");d.Close();
  }
  [STAThread] static int Main(string[] args){
   try{
    if(args.Length==2&&args[0]=="--preview")Preview(args[1].ToLowerInvariant());
    else{Smoke();Console.WriteLine("{0} passed",passed);}
    return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
 }
}
