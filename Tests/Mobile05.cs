using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WhaleDesk {
 internal sealed partial class Mobile01 {
  static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
  static void Capture(MobilePanel page,string scenario){
   var root=(FrameworkElement)page.Content;
   page.Content=null;
   root.Resources=page.Resources;
   var canvas=new Border{Child=root,Background=page.Background,Width=780,Height=580};
   TextBlock.SetFontFamily(canvas,page.FontFamily);
   TextBlock.SetFontSize(canvas,page.FontSize);
   canvas.Measure(new Size(780,580));canvas.Arrange(new Rect(0,0,780,580));canvas.UpdateLayout();
   var bitmap=new RenderTargetBitmap(780,580,96,96,PixelFormats.Pbgra32);
   bitmap.Render(canvas);
   var png=new PngBitmapEncoder();
   png.Frames.Add(BitmapFrame.Create(bitmap));
   string file=Path.Combine(Storage.Root,scenario+".png");
   using(var stream=File.Create(file))png.Save(stream);
   Console.WriteLine(file);
  }
  static string PairDesktop(MobileController service,MobilePanel page){
   Click(page.Generate);
   string credential=Exchange(service.Session,page.Code.Text);
   service.Session.Handle("GET /api/status","Bearer "+credential,"","").GetAwaiter().GetResult();
   page.Refresh();return credential;
  }
  static string Exchange(MobileApi api,string code){
   var result=api.Handle("POST /api/pair","","",json.Serialize(new{code})).GetAwaiter().GetResult();
   return json.Deserialize<Dictionary<string,string>>(json.Serialize(result))["token"];
  }
  static int StatusCode(MobileApi api,string auth){
   try{api.Handle("GET /api/status",auth,"","").GetAwaiter().GetResult();return 200;}
   catch(MobileError e){return e.Status;}
  }
  static void PairingPersistence(){
   string old=SecureFiles.Home;
   SecureFiles.Home=Path.Combine(Storage.Root,"pairing-test");
   try{
    var chat=new Mobile01();
    var state=chat.settings;
    state.MobileEnabled=true;
    Func<MobileController> start=()=>new MobileController(chat,state,0,s=>{});
    string path=SecureFiles.Area("Data/Mobile/pairing.dpapi");
    string code,credential,auth;
    DateTime paired;
    using(var first=start()){
     Check(first.Active&&first.Session.Current==null&&!File.Exists(path),"legacy opt-in has no device");
     code=first.Generate();
     Check(!File.Exists(path),"pending code stays in memory");
     credential=Exchange(first.Session,code);
     auth="Bearer "+credential;
     paired=first.Session.Current.Paired;
     Check(File.Exists(path)&&StatusCode(first.Session,auth)==200,"persist before returning credential");
    }
    byte[] hash;
    using(var sha=SHA256.Create())hash=sha.ComputeHash(Encoding.UTF8.GetBytes(credential));
    foreach(string file in Directory.GetFiles(SecureFiles.Home,"*",SearchOption.AllDirectories)){
     byte[] bytes=File.ReadAllBytes(file);
     string raw=Encoding.UTF8.GetString(bytes);
     Check(!raw.Contains(credential)&&!raw.Contains(code)&&!raw.Contains(Convert.ToBase64String(hash))&&
      !Encoding.Unicode.GetString(bytes).Contains(credential),"synthetic tree contains no plaintext credential, code or digest");
    }
    var data=ProtectedData.Unprotect(Convert.FromBase64String(json.Deserialize<string>(File.ReadAllText(path))),
     Encoding.UTF8.GetBytes("Sunday.Mobile.Pairing.v1"),DataProtectionScope.CurrentUser);
    Check(data.Length==40&&BitConverter.ToInt64(data,0)==paired.Ticks&&data.Skip(8).SequenceEqual(hash),"DPAPI payload contains only UTC ticks and digest");
    var backups=new BackupService(SecureFiles.Home);
    var snapshot=backups.Create("synthetic",System.Threading.CancellationToken.None);
    Check(backups.Verify(snapshot.Id,System.Threading.CancellationToken.None).Files.Count==0,"snapshot excludes pairing");
    using(var next=start()){
     var device=next.Session.Current;
     Check(device!=null&&device.Paired==paired&&device.Expires==paired.AddDays(30)&&next.Generate()==null,"restart preserves original expiry and single device");
     Check(StatusCode(next.Session,"")==401&&StatusCode(next.Session,"Bearer wrong")==401&&
      StatusCode(next.Session,credential)==401&&StatusCode(next.Session,auth)==200,"restored session requires correct Bearer");
     next.Revoke(true);
     Check(!File.Exists(path)&&StatusCode(next.Session,auth)==401,"revoke clears file and session");
    }
    using(var next=start()){
     Check(StatusCode(next.Session,auth)==401,"revocation survives restart");
     auth="Bearer "+Exchange(next.Session,next.Generate());
     next.Set(false,"");
     Check(!File.Exists(path)&&!next.Active,"disable clears live pairing");
    }
    using(var next=start()){
     next.Set(true,"");
     Check(StatusCode(next.Session,auth)==401,"re-enable cannot revive disabled credential");
     auth="Bearer "+Exchange(next.Session,next.Generate());
     using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
      next.Revoke(true);
      Check(next.Error!=null&&StatusCode(next.Session,auth)==401,"locked file revocation warns and blocks access");
     }
    }
    using(var next=start()){
     Check(StatusCode(next.Session,auth)==401&&!File.Exists(path),"pending cleanup blocks restoration and retries");
     auth="Bearer "+Exchange(next.Session,next.Generate());
    }
    var cipher=Convert.FromBase64String(json.Deserialize<string>(File.ReadAllText(path)));
    cipher[cipher.Length-1]^=1;
    SecureFiles.Save(path,Convert.ToBase64String(cipher));
    using(var next=start())Check(next.Active&&next.Session.Current==null&&StatusCode(next.Session,auth)==401,"DPAPI tampering fails closed");
    File.WriteAllText(path,"{");
    using(var next=start()){
     Check(next.Active&&next.Session.Current==null&&StatusCode(next.Session,auth)==401,"broken file fails closed");
     auth="Bearer "+Exchange(next.Session,next.Generate());
    }
    state.MobileEnabled=false;
    using(var next=start())Check(!next.Active&&!File.Exists(path),"disabled startup clears leftover credential");
    DateTime now=DateTime.UtcNow;
    Func<MobileApi> restore=()=>new MobileApi(chat,()=>now,new MobilePairingStore(),true);
    using(var api=restore())auth="Bearer "+Exchange(api,api.Issue());
    now=now.AddDays(29);
    using(var api=restore()){
     Check(StatusCode(api,auth)==200,"day 29 still valid");
     now=now.AddDays(1);
     Check(StatusCode(api,auth)==401&&api.Expired&&!File.Exists(path),"day 30 expires and removes file");
    }
    using(var api=restore()){
     Check(StatusCode(api,auth)==401,"expired credential stays invalid on restart");
     auth="Bearer "+Exchange(api,api.Issue());
    }
    now=now.AddDays(30);
    using(var api=restore())Check(!File.Exists(path)&&StatusCode(api,auth)==401,"expired while stopped is cleared at startup");
    using(var api=restore())Exchange(api,api.Issue());
    DateTime deadline=now.AddDays(30);
    var watch=System.Diagnostics.Stopwatch.StartNew();
    using(var idle=new MobileApi(chat,()=>deadline.AddMilliseconds(-300)+watch.Elapsed,new MobilePairingStore(),true)){
     Check(idle.Current!=null&&System.Threading.SpinWait.SpinUntil(()=>!File.Exists(path),5000),"idle expiry clears file without UI or requests");
    }
    SecureFiles.Save(SafetyPolicy.FilePath,new SafetySettings{ReadOnly=true});
    using(var api=restore()){
     int status=200;
     try{Exchange(api,api.Issue());}catch(MobileError e){status=e.Status;}
     Check(status==503&&api.Current==null&&!api.Pending&&!File.Exists(path),"write denied never issues a usable credential");
    }
   }finally{SecureFiles.Home=old;}
  }
  static void Desktop(string mode,string scenario){
   var chat=new Mobile01();
   var state=chat.settings;
   using(var service=new MobileController(chat,state,0,Storage.SaveSettings)){
    var page=new MobilePanel(service);
    if(mode!="test"){
     page.Title+=" · 合成預覽";
     if(scenario=="Error")page.HostName.Text="0.0.0.0";
     if(scenario!="Off")Click(page.Enable);
     if(scenario=="Paired"||scenario=="Confirm")PairDesktop(service,page);
     if(scenario=="Confirm")Click(page.Revoke);
     if(mode=="capture")Capture(page,scenario);else page.ShowDialog();
     return;
    }
    Check(!state.MobileEnabled&&!service.Active&&service.Session==null&&!page.Generate.IsEnabled,"default disabled");
    page.HostName.Text="0.0.0.0";Click(page.Enable);
    Check(!service.Active&&page.Notice.Text.Length>0,"invalid host fails closed");
    const string name="guava.example.ts.net";
    page.HostName.Text=name;Click(page.Enable);
    Check(service.Origin.StartsWith("http://127.0.0.1:")&&page.Generate.IsEnabled&&page.Devices.Text.Contains("尚無"),"enabled loopback empty");
    var file=Path.Combine(Storage.Root,"settings.json");
    var saved=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file));
    Check((bool)saved["MobileEnabled"]&&(string)saved["MobileServeHost"]==name,"persist opt-in in fixture");
    Check(!service.Session.Pending,"no automatic code");
    using(var restored=new MobileController(chat,state,0,Storage.SaveSettings)){
     Check(restored.Active&&restored.Session.Current==null&&!restored.Session.Pending,"startup restores only listener");
     var other=new MobilePanel(restored);
     Click(other.Generate);
     Check(restored.Session.Pending&&other.Code.Text.Length==8,"explicit eight digit code");
     other.Close();
     Check(!restored.Session.Pending,"close window invalidates unused code");
    }
    string credential=PairDesktop(service,page);
    var hash=(byte[])Field(service.Session,"tokenHash");
    using(var sha=SHA256.Create())Check(hash.SequenceEqual(sha.ComputeHash(Encoding.UTF8.GetBytes(credential))),"only token digest retained");
    string metadata=json.Serialize(service.Session.Current);
    Check(json.Deserialize<Dictionary<string,object>>(metadata).Keys.OrderBy(x=>x).SequenceEqual("Expires Last Name Paired".Split(' '))&&
     service.Session.Current.Last.HasValue&&page.Code.Text==""&&!page.Generate.IsEnabled,"device metadata allowlist and code hidden");
    string projection=metadata+page.Devices.Text+File.ReadAllText(file);
    Check(!projection.Contains(credential)&&!projection.Contains(Convert.ToBase64String(hash)),"no credential or digest in device list or settings");
    var listener=(TcpListener)Field(Field(service,"server"),"listener");
    using(var client=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri(service.Origin)}){
     Func<string,string,int> status=(host,origin)=>{
      using(var request=new HttpRequestMessage(HttpMethod.Post,"/api/history")){
       request.Headers.Host=host;
       request.Headers.Add("Authorization","Bearer "+credential);
       if(origin!=null)request.Headers.Add("Origin",origin);
       request.Content=new StringContent(json.Serialize(new{room=chat.main.Id,cursor=""}),Encoding.UTF8,"application/json");
       using(var response=client.SendAsync(request).GetAwaiter().GetResult())return (int)response.StatusCode;
      }
     };
     Check(status(name,"https://"+name)==200&&status(name,null)==403&&status(name,"http://"+name)==403&&
      status("other.example.ts.net","https://"+name)==403,"pinned proxy host and HTTPS origin on loopback");
     Click(page.Revoke);Click(page.Cancel);Click(page.Confirm);
     Check(status(name,"https://"+name)==200,"cancel and unarmed confirmation preserve pairing");
     Click(page.Revoke);Click(page.Confirm);
     Check(status(name,"https://"+name)==401&&page.Generate.IsEnabled&&service.Active,"confirmed revoke immediate");
    }
    Click(page.Disable);
    Check(!service.Active&&!listener.Server.IsBound&&!(bool)json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file))["MobileEnabled"],"disable stops listener and persists");
    page.Close();
    using(var local=new MobileController(chat,state,0,Storage.SaveSettings)){
     local.Set(true,"");
     using(var client=new HttpClient(new HttpClientHandler{UseProxy=false})){
      client.DefaultRequestHeaders.Host=name;
      using(var response=client.GetAsync(local.Origin).GetAwaiter().GetResult())
       Check((int)response.StatusCode==403,"blank host rejects Serve requests");
     }
     local.Set(false,"");
    }
    using(var failure=new MobileController(chat,state,0,s=>{throw new IOException();})){
     failure.Set(true,"");
     Check(!failure.Active&&!state.MobileEnabled&&failure.Error!=null,"save error fails closed");
    }
   }
  }
 }
}
