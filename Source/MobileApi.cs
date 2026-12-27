using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal interface IMobileChat {
  Task<object> Status();
  Task<object> Tasks(string id);
  Task<object> Candidates(string id,bool approve,CancellationToken stop);
  Task<object> Rooms();
  Task<object> Manage(string action,string room,string name,CancellationToken stop);
  Task<object> History(string room,string cursor);
  Task<object> Search(string room,string query);
  Task<string> Send(string room,string text,CancellationToken stop);
 }

 internal sealed class MobileError:Exception {
  internal readonly int Status;
  internal MobileError(int status,string code):base(code){Status=status;}
 }

 internal sealed class MobileApi:IDisposable {
  readonly object gate=new object();
  readonly IMobileChat chat;
  readonly Func<DateTime> now;
  readonly MobilePairingStore store;
  Timer expiryTimer;
  bool expired;
  readonly CancellationTokenSource stop=new CancellationTokenSource();
  DateTime deadline,paired;
  DateTime? last;
  internal sealed class Device {
   public string Name {get{return "手機瀏覽器";}}
   public DateTime Paired,Expires;
   public DateTime? Last;
  }
  internal Device Current {
   get{lock(gate){Expire();return tokenHash==null?null:new Device{Paired=paired,Last=last,Expires=expires};}}
  }
  internal bool Expired {get{lock(gate){Expire();return expired;}}}
  void Expire(){
   if(tokenHash==null||now()<expires)return;
   expired=true;
   tokenHash=null;
   if(store!=null)store.Clear();
  }
  void ScheduleExpiry(){
   lock(gate){
    Expire();
    if(tokenHash==null||store==null)return;
    if(expiryTimer==null)expiryTimer=new Timer(_=>ScheduleExpiry());
    // Recheck wall time after clock changes and keep timer intervals bounded.
    expiryTimer.Change(Math.Max(1,(int)Math.Min(3600000,(expires-now()).TotalMilliseconds)),Timeout.Infinite);
   }
  }
  internal bool Pending {
   get{lock(gate)return codeHash!=null&&attempts>0&&now()<deadline;}
  }
  internal void CancelCode(){lock(gate)codeHash=null;}
  DateTime expires;
  byte[] codeHash,tokenHash;
  int attempts=5;
  sealed class Turn {
   internal string Room,Text;
   internal Lazy<Task<string>> Answer;
  }
  readonly Dictionary<string,Turn> turns=new Dictionary<string,Turn>();
  sealed class Edit {
   internal string Action,Room,Name;
   internal Lazy<Task<object>> Result;
  }
  readonly Dictionary<string,Edit> edits=new Dictionary<string,Edit>();

  static byte[] RandomBytes(int size){
   var bytes=new byte[size];
   using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
   return bytes;
  }
  internal MobileApi(IMobileChat service,Func<DateTime> clock=null,MobilePairingStore persistence=null,bool restore=false){
   chat=service;
   now=clock??(()=>DateTime.UtcNow);
   store=persistence;
   if(restore&&store!=null){
    tokenHash=store.Load(out paired);
    if(tokenHash!=null){
     expires=paired.AddDays(30);
     ScheduleExpiry();
    }
   }
  }
  internal MobileApi(IMobileChat service,out string code,Func<DateTime> clock=null):this(service,clock){
   code=Issue();
  }
  internal string Issue(){
   lock(gate){
    if(expired||tokenHash!=null||stop.IsCancellationRequested)return null;
    deadline=now().AddMinutes(2);
    attempts=5;
    string code=(BitConverter.ToUInt32(RandomBytes(4),0)%100000000).ToString("D8");
    codeHash=Hash(code);
    return code;
   }
  }
  static byte[] Hash(string value){
   using(var sha=SHA256.Create())return sha.ComputeHash(Encoding.UTF8.GetBytes(value));
  }
  static bool Matches(byte[] expected,string value){
   if(expected==null)return false;
   byte[] actual=Hash(value);
   int diff=0;
   for(int i=0;i<32;i++)diff|=expected[i]^actual[i];
   return diff==0;
  }
  public void Dispose(){
   lock(gate){
    Expire();
    if(expiryTimer!=null)expiryTimer.Dispose();
    tokenHash=codeHash=null;turns.Clear();edits.Clear();
   }
   stop.Cancel();
  }
  object Pair(string code){
   lock(gate){
    if(now()>=deadline||attempts<=0||!Matches(codeHash,code)){
     if(attempts>0)attempts--;
     throw new MobileError(401,"pair_failed");
    }
    codeHash=null;
    var token=Convert.ToBase64String(RandomBytes(32));
    var digest=Hash(token);
    paired=now();expires=paired.AddDays(30);
    try{if(store!=null)store.Save(digest,paired);}
    catch(Exception){throw new MobileError(503,"unavailable");}
    tokenHash=digest;
    ScheduleExpiry();
    return new{token};
   }
  }
  void Check(string auth){
   lock(gate){
    Expire();
    if(tokenHash==null||String.IsNullOrEmpty(auth)||!auth.StartsWith("Bearer ",StringComparison.Ordinal)||!Matches(tokenHash,auth.Substring(7)))
     throw new MobileError(401,"unauthorized");
    last=now();
   }
  }

  // Only flat string objects are valid. Reject duplicates before deserialization.
  const string Literal="\"(?:[^\"\\\\\\x00-\\x1f]|\\\\(?:[\"\\\\/bfnrt]|u[0-9a-fA-F]{4}))*\"";
  const string Space=@"[ \r\n\t]*";
  static readonly Regex Field=new Regex(@"\G"+Space+"\"([a-z]+)\""+Space+":"+Space+"("+Literal+")"+Space+@"([,}])");
  static Dictionary<string,string> Parse(string body,params string[] names){
   var values=new Dictionary<string,string>();
   var json=new JavaScriptSerializer();
   string s=body.Trim(' ','\r','\n','\t');
   if(!s.StartsWith("{",StringComparison.Ordinal))throw new MobileError(400,"json");
   int pos=1;
   for(int i=0;i<names.Length;i++){
    var m=Field.Match(s,pos);
    var key=m.Groups[1].Value;
    if(!m.Success||!names.Contains(key)||values.ContainsKey(key)||m.Groups[3].Value!=(i==names.Length-1?"}":","))
     throw new MobileError(400,"json");
    string value=json.Deserialize<string>(m.Groups[2].Value);
    if(value==null)throw new MobileError(400,"json");
    new UTF8Encoding(false,true).GetByteCount(value);
    values.Add(key,value);
    pos+=m.Length;
   }
   if(pos!=s.Length)throw new MobileError(400,"json");
   return values;
  }
  internal async Task<object> Handle(string route,string auth,string key,string body){
   if(route=="POST /api/pair")return Pair(Parse(body,"code")["code"]);
   Check(auth);
   object result;
   switch(route){
    case "GET /api/status":result=await chat.Status();break;
    case "GET /api/tasks":result=await chat.Tasks(null);break;
    case "GET /api/candidates":result=await chat.Candidates(null,false,stop.Token);break;
    case "POST /api/candidate":
     var choice=Parse(body,"id","action","confirm");
     if((choice["action"]!="approve"&&choice["action"]!="reject")||choice["confirm"]!="yes")
      throw new MobileError(400,"confirmation");
     result=await chat.Candidates(choice["id"],choice["action"]=="approve",stop.Token);
     break;
    case "POST /api/task":result=await chat.Tasks(Parse(body,"id")["id"]);break;
    case "GET /api/rooms":result=await chat.Rooms();break;
    case "GET /api/manage":result=await chat.Manage(null,null,null,stop.Token);break;
    case "POST /api/manage":
     var edit=Parse(body,"action","room","name");
     string action=edit["action"],target=edit["room"],name=edit["name"];
     Guid targetId;
     if(!Regex.IsMatch(key,@"\A[a-f0-9]{32}\z")||
        (action!="create"&&action!="rename"&&action!="archive"&&action!="restore")||
        (action=="create"?target!="":!Guid.TryParseExact(target,"N",out targetId)||targetId==Guid.Empty)||
        (action!="rename"&&name!=""))throw new MobileError(400,"invalid");
     Edit operation;
     lock(gate){
      if(!edits.TryGetValue(key,out operation)){
       if(edits.Count>=256)throw new MobileError(429,"limit");
       operation=new Edit{Action=action,Room=target,Name=name,
        Result=new Lazy<Task<object>>(()=>chat.Manage(action,target,name,stop.Token))};
       edits.Add(key,operation);
      }else if(operation.Action!=action||operation.Room!=target||operation.Name!=name)
       throw new MobileError(409,"conflict");
     }
     result=await operation.Result.Value;
     break;
    case "POST /api/search":
     var search=Parse(body,"room","query");
     string query=search["query"];
     if(query.Length>80||String.IsNullOrWhiteSpace(query)||query.Contains("\0"))
      throw new MobileError(400,"invalid");
     result=await chat.Search(search["room"],query.Trim());
     break;
    case "POST /api/history":
     var page=Parse(body,"room","cursor");
     result=await chat.History(page["room"],page["cursor"]);
     break;
    case "POST /api/messages":
     var data=Parse(body,"room","text");
     string room=data["room"],text=data["text"].Trim();
     Guid id;
     if(!Guid.TryParseExact(room,"N",out id)||!Regex.IsMatch(key,@"\A[a-f0-9]{32}\z")||
        text.Length<1||text.Length>1000||text.Contains("\0"))throw new MobileError(400,"invalid");
     Turn turn;
     lock(gate){
      if(!turns.TryGetValue(key,out turn)){
       if(turns.Count>=256)throw new MobileError(429,"limit");
       turn=new Turn{Room=room,Text=text,Answer=new Lazy<Task<string>>(()=>chat.Send(room,text,stop.Token))};
       turns.Add(key,turn);
      }else if(turn.Room!=room||turn.Text!=text)throw new MobileError(409,"conflict");
     }
     result=new{reply=await turn.Answer.Value};
     break;
    default:throw new MobileError(404,"missing");
   }
   Check(auth);
   return result;
  }
 }
}
