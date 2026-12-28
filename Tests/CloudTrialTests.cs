using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal static class CloudTrialTests {
  sealed class Fake : ITrialTransport {
   internal int calls;
   internal byte[] bytes;
   internal TrialProvider target;
   internal bool fail;
   public string Send(TrialProvider provider,byte[] payload){
    calls++;bytes=payload;target=provider;
    if(fail)throw new Exception("private-error");
    return "synthetic-answer";
   }
  }
  static int passed;
  static void Check(bool ok,string label){
   if(!ok)throw new Exception(label);
   Console.WriteLine("PASS "+label);passed++;
  }
  static bool Denied(Action action){
   try{action();return false;}
   catch(ArgumentException){return true;}
   catch(InvalidOperationException){return true;}
  }
  static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
  [STAThread] static int Main(){
   try{Run();Console.WriteLine("{0} passed",passed);return 0;}
   catch(Exception ex){Console.WriteLine(ex);return 1;}
  }
  static void Run(){
   string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
   var fake=new Fake();
   var now=TimeSpan.Zero;
   var trial=new CloudTrial(fake,dir,()=>now);
   const string topic="如何比較字串？",code="var a = \"測試\";\r\nreturn a == b;";
   var data=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase){
    {"publicTopic",topic},{"code",code},{"memory","secret-m"},{"filePath",@"X:\hidden"},
    {"screenshot","secret-s"},{"privateChat","secret-c"},{"unknown","secret-u"}};
   var denied=data.Skip(2).SelectMany(p=>new[]{p.Key,(string)p.Value}).ToArray();
   Func<string> preview=()=>trial.Preview(TrialProvider.Gemini,"code-qa",data);
   Func<bool> blocked=()=>Denied(()=>trial.Send())&&fake.calls==0;
   Check(Denied(()=>preview())&&!trial.Confirm()&&blocked(),"opt-in required at dispatcher");
   trial.Enable(true);
   Check(Denied(()=>trial.Preview(TrialProvider.Gemini,"chat",data))&&blocked(),"unknown task");
   Check(Denied(()=>trial.Preview((TrialProvider)99,"code-qa",data))&&blocked(),"unknown target");
   string json=preview();
   var decoded=Storage.Json().Deserialize<Dictionary<string,string>>(json);
   Check(decoded.Count==2&&decoded["code"]==code&&decoded["publicTopic"]==topic,"exact public projection");
   foreach(var pair in data.Skip(2))
    Check(!json.Contains(pair.Key)&&!json.Contains((string)pair.Value),"strip "+pair.Key);
   Check(Denied(()=>CloudRoute.Serialize("code-qa",new Dictionary<string,object>{{"PublicTopic",topic}})),"exact case");
   Check(Denied(()=>CloudRoute.Serialize("code-qa",new Dictionary<string,object>{{"publicTopic",data}})),"no nested fields");
   Check(Denied(()=>CloudRoute.Serialize("code-qa",new Dictionary<string,object>{{"publicTopic",@"read X:\hidden"}})),"reject embedded drive path");
   foreach(string path in new[]{"src/demo.cs","/home/test","../demo","C:/test","//demo/share"})
    Check(Denied(()=>CloudRoute.Serialize("code-qa",new Dictionary<string,object>{{"publicTopic",path}})),"reject "+path);
   Check(CloudRoute.Serialize("code-qa",new Dictionary<string,object>{{"publicTopic","a / b"}}).Contains("a / b"),"spaced division");
   Check(blocked(),"preview alone");
   Check(trial.Confirm()&&fake.calls==0&&!trial.Confirm(),"first approval only");
   trial.Cancel();Check(blocked(),"cancel");
   preview();trial.Confirm();trial.Enable(false);trial.Enable(true);
   Check(blocked(),"disable discards approval");
   preview();trial.Confirm();now+=TimeSpan.FromMinutes(2);
   Check(blocked(),"timeout at send");
   preview();trial.Confirm();preview();Check(blocked(),"replace preview");
   var w=new CloudTrialWindow(trial){Width=430,Height=550};
   w.Show();w.UpdateLayout();
   Check(!w.Preview.IsEnabled&&!w.OptIn.IsChecked.Value&&blocked(),"window starts off");
   w.OptIn.IsChecked=true;w.Topic.Text=topic;w.Code.Text=code;
   Click(w.Preview);Click(w.Confirm);w.Target.SelectedIndex=1;
   Check(!w.Send.IsEnabled&&blocked(),"target change");
   Click(w.Preview);Click(w.Confirm);w.Code.Text+=" ";
   Check(w.PreviewText.Text==""&&blocked(),"edit invalidates approval");
   Click(w.Preview);Click(w.Confirm);Click(w.Cancel);Click(w.Send);
   Check(blocked(),"UI cancel");
   Click(w.Preview);Click(w.Confirm);w.Close();
   Check(blocked()&&Denied(()=>preview())&&!Directory.Exists(dir),"close revokes and no dispatch records");
   trial.Enable(true);json=preview();trial.Confirm();trial.Send();
   Check(fake.calls==1&&fake.bytes.SequenceEqual(Encoding.UTF8.GetBytes(json)),"dispatch exact preview bytes");
   Check(Denied(()=>trial.Send())&&fake.calls==1,"single use");
   string record=File.ReadAllText(Directory.GetFiles(dir,"*.json").Single());
   var row=Storage.Json().Deserialize<Dictionary<string,string>>(record);
   DateTime stamp;
   using(var sha=SHA256.Create())
    Check(row.Count==5&&DateTime.TryParse(row["time"],out stamp)&&row["task"]=="code-qa"&&
     row["sha256"]==BitConverter.ToString(sha.ComputeHash(fake.bytes)).Replace("-","")&&
     row["endpoint"]=="mock://Gemini"&&row["result"]=="success","audit schema and hash");
   Check(!denied.Any(record.Contains)&&!record.Contains(topic)&&!record.Contains("測試"),"audit excludes private fields and body");
   w=new CloudTrialWindow(trial);w.Show();w.OptIn.IsChecked=true;
   w.Topic.Text=topic;w.Code.Text=code;w.Target.SelectedIndex=1;
   Click(w.Preview);string visible=w.PreviewText.Text;
   Check(w.PreviewText.IsReadOnly&&visible==json&&!w.Send.IsEnabled,"read-only actual preview");
   Click(w.Confirm);Check(w.Send.IsEnabled&&fake.calls==1,"UI first confirmation");
   Click(w.Send);
   Check(fake.calls==2&&fake.target==TrialProvider.DeepSeekFlash&&fake.bytes.SequenceEqual(Encoding.UTF8.GetBytes(visible))
    &&w.Status.Text=="synthetic-answer","UI second confirmation, bytes and answer");
   w.Close();
   fake.fail=true;trial.Enable(true);preview();trial.Confirm();trial.Send();
   Check(Directory.GetFiles(dir,"*.json").Select(File.ReadAllText).Any(s=>s.Contains("failed")&&!s.Contains("private-error")),"sanitized failure record");
   trial=new CloudTrial(fake,Directory.GetFiles(dir,"*.json").First());
   trial.Enable(true);preview();trial.Confirm();
   bool failed=false;
   try{trial.Send();}catch(IOException){failed=true;}
   Check(failed&&fake.calls==3,"audit unavailable fails closed");
   w=new CloudTrialWindow(new CloudTrial(new LocalTrialTransport(),dir));w.Show();
   w.OptIn.IsChecked=true;w.Topic.Text=topic;Click(w.Preview);Click(w.Confirm);Click(w.Send);
   Check(w.Status.Text.StartsWith("模擬回覆"),"built-in fake endpoint");w.Close();
  }
 }
}
