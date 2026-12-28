using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace WhaleDesk {
 internal enum TrialProvider { Gemini, DeepSeekFlash }
 internal interface ITrialTransport {
  string Send(TrialProvider provider,byte[] payload);
 }

 internal sealed class LocalTrialTransport : ITrialTransport {
  public string Send(TrialProvider provider,byte[] payload){
   var fields=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(payload));
   return fields.ContainsKey(CloudRoute.Code)
    ?"模擬回覆 · 已收到程式碼與問題。建議先用最小輸入比對預期值和實際輸出。"
    :"模擬回覆 · 已收到問題。可附上最小程式碼範例，說明預期的輸出。";
  }
 }

 // One dispatcher, one window, one outstanding approval. No background or network sender.
 internal sealed class CloudTrial {
  readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
  readonly ITrialTransport transport;
  readonly string directory;
  readonly Func<TimeSpan> elapsed;
  TimeSpan deadline;
  TrialProvider provider;
  bool enabled,confirmed;
  internal string Payload {get;private set;}
  internal CloudTrial(ITrialTransport transport,string directory,Func<TimeSpan> clock=null){
   this.transport=transport;this.directory=directory;
   var watch=Stopwatch.StartNew();
   elapsed=clock??(()=>watch.Elapsed);
  }
  internal void Enable(bool value){
   Cancel();enabled=value;
  }
  internal void Cancel(){
   dispatcher.VerifyAccess();
   Payload=null;confirmed=false;
  }
  internal string Preview(TrialProvider target,string task,IDictionary<string,object> input){
   Cancel();
   if(!enabled||!Enum.IsDefined(typeof(TrialProvider),target))throw new InvalidOperationException();
   provider=target;
   Payload=CloudRoute.Serialize(task,input);
   deadline=elapsed()+TimeSpan.FromMinutes(2);
   return Payload;
  }
  internal bool Active(){
   dispatcher.VerifyAccess();
   if(!enabled||Payload==null||elapsed()>=deadline){Cancel();return false;}
   return true;
  }
  internal bool Confirm(){
   if(!Active()||confirmed)return false;
   confirmed=true;
   return true;
  }
  internal string Send(){
   if(!Active()||!confirmed)throw new InvalidOperationException();
   byte[] bytes=Encoding.UTF8.GetBytes(Payload);
   Cancel();
   string hash;
   using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
   var time=DateTime.UtcNow.ToString("o");
   string path=Path.Combine(directory,Guid.NewGuid().ToString("N")+".json");
   Action<string> record=result=>Storage.Write(path,new {
    time,task=CloudRoute.TaskName,sha256=hash,endpoint="mock://"+provider,result
   },false);
   // Reserve a durable record before dispatch. A failed final write leaves "pending".
   record("pending");
   if(elapsed()>=deadline){record("expired");throw new InvalidOperationException();}
   string answer;
   try{answer=transport.Send(provider,bytes);}
   catch{record("failed");return "模擬傳送失敗，已記錄。";}
   record("success");
   return answer;
  }
 }

 internal static class CloudRoute {
  internal const string TaskName="code-qa",Code="code",Topic="publicTopic";
  // Exact, case-sensitive projection. Never serialize the source object or nested values.
  internal static string Serialize(string task,IDictionary<string,object> input){
   if(task!=TaskName||input==null)throw new ArgumentException();
   var allowed=new Dictionary<string,string>(StringComparer.Ordinal);
   foreach(var pair in input){
    if(pair.Key!=Code&&pair.Key!=Topic)continue;
    string value=pair.Value as string;
    // Conservative trial guard: allow spaced division, reject path-like separators
    // and display controls. This cannot classify arbitrary pasted prose as private.
    if(String.IsNullOrWhiteSpace(value)||value.Length>8192||
       Regex.IsMatch(value,@"\\|(?<!\s)/|/(?!\s)|[\u202a-\u202e\u2066-\u2069]"))
     throw new ArgumentException();
    allowed.Add(pair.Key,value);
   }
   if(!allowed.ContainsKey(Topic))throw new ArgumentException();
   string payload=new JavaScriptSerializer().Serialize(allowed);
   new UTF8Encoding(false,true).GetByteCount(payload);
   return payload;
  }
 }
}
