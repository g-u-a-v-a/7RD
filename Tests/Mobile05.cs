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
   string body=json.Serialize(new{code=page.Code.Text});
   var result=service.Session.Handle("POST /api/pair","","",body).GetAwaiter().GetResult();
   string credential=json.Deserialize<Dictionary<string,string>>(json.Serialize(result))["token"];
   service.Session.Handle("GET /api/status","Bearer "+credential,"","").GetAwaiter().GetResult();
   page.Refresh();return credential;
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
