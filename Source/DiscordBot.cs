using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 public partial class LocalClient {
  public async Task<string> DiscordReply(Settings settings,List<object> context,CancellationToken token){
   var answer=new StringBuilder();
   var result=await ReplyMessages(settings,context,null,(kind,part)=>{
    if(kind=="text")answer.Append(part);
   },token,768,true,null,false,false);
   var text=answer.ToString().Trim();
   if(text.Length==0||text.Contains("<think>"))throw new IOException();
   if(text.Length>1950)text=text.Substring(0,Char.IsHighSurrogate(text[1949])?1949:1950)+"…（已截短）";
   else if(result.Finish!="stop")text+="…（未完成）";
   return text;
  }
 }

 // Only the live gateway owns the sender. A job keeps no credentials or DM channel.
 internal sealed class DiscordDelivery {
  internal readonly Guid Session;
  internal readonly string Owner;
  internal readonly Func<string,Task> Send;
  internal DiscordDelivery(Guid session,string owner,Func<string,Task> send){
   Session=session;Owner=owner;Send=send;
  }
 }
 internal sealed class DiscordCompletion {
  readonly string taskId,owner;
  readonly Guid session;
  readonly Func<DiscordDelivery> current;
  int consumed;
  internal DiscordCompletion(string id,Func<DiscordDelivery> lookup){
   taskId=id;current=lookup;
   var target=current();
   if(target!=null){owner=target.Owner;session=target.Session;}
  }
  internal async Task FinishAsync(string id,string run,string status){
   Guid parsed;
   if(id!=taskId||Interlocked.Exchange(ref consumed,1)!=0||status!="完成"||
      !Guid.TryParseExact(id,"N",out parsed)||!Guid.TryParseExact(run,"N",out parsed)||run.Length!=32)return;
   try{
    // Consume consent before any I/O. Offline and uncertain deliveries are final.
    var target=current();
    if(target==null||session!=target.Session||owner!=target.Owner||!DiscordBot.ValidId(owner))
     throw new InvalidOperationException();
    await target.Send(run+" 已完成").ConfigureAwait(false);
   }catch(Exception){
    try{SafetyPolicy.Audit("discord-completion","UserInterface","not-sent",SecureFiles.HashText(run));}catch(Exception){}
   }
  }
  internal async void Finish(string id,string run,string status){await FinishAsync(id,run,status);}
 }
 public sealed class DiscordBot {
  public DiscordBot():this(null){}
  internal DiscordBot(string legacyChatId){
   // Deliberately retain neither the old ID nor a reference to a chat.
   if(!String.IsNullOrEmpty(legacyChatId))storageWarning="舊桌面綁定已拒絕，私訊僅使用自己的記憶。";
  }
  Guid session=Guid.NewGuid();
  internal sealed class GatewayState {
   internal string Id;
   internal long? Sequence;
   internal Uri Endpoint=new Uri("wss://gateway.discord.gg/?v=10&encoding=json");
   internal CancellationTokenSource Lifetime;
   internal bool Resumable {get{return Id!=null&&Sequence.HasValue&&Lifetime!=null&&!Lifetime.IsCancellationRequested;}}
   internal void Begin(string id,long? seq,string url,CancellationToken ct){
    Uri endpoint;
    if(String.IsNullOrWhiteSpace(id)||!seq.HasValue||seq<0||!Uri.TryCreate(url,UriKind.Absolute,out endpoint)||
       endpoint.Scheme!="wss"||endpoint.Port!=443||endpoint.UserInfo!=""||
       !(endpoint.Host=="gateway.discord.gg"||endpoint.Host.StartsWith("gateway-",StringComparison.Ordinal)&&endpoint.Host.EndsWith(".discord.gg",StringComparison.Ordinal)))
     throw new IOException();
    Endpoint=new Uri("wss://"+endpoint.Host+"/?v=10&encoding=json");
    Id=id;Sequence=seq;Lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);
   }
   internal object Handshake(string key,string owner){
    if(Resumable)return new{op=6,d=new{token=key,session_id=Id,seq=Sequence}};
    return new{op=2,d=new{token=key,intents=owner==""?0:4096,properties=new{os="windows",browser="Sunday",device="Sunday"}}};
   }
   internal void Control(GatewayAttempt attempt,int op,bool ready){
    bool identified=ready||Resumable;
    if(op==9)Reset();
    attempt.CheckOpcode(op,identified);
   }
   internal void Reset(){
    Id=null;Sequence=null;Endpoint=new Uri("wss://gateway.discord.gg/?v=10&encoding=json");
    if(Lifetime!=null){Lifetime.Cancel();Lifetime.Dispose();Lifetime=null;}
   }
  }
  readonly GatewayState gateway=new GatewayState();
  void RejectedLogin(){
   cancel.Cancel();
  }
  void Invalidate(){
   connected=false;delivery=null;speech=null;gateway.Reset();session=Guid.NewGuid();
  }
  volatile DiscordDelivery delivery;
  volatile DiscordSpeechSession speech;
  volatile bool connected;
  internal static bool GatewayConnected {get{
   var bot=current;return bot!=null&&bot.connected&&!bot.cancel.IsCancellationRequested;
  }}
  internal static DiscordSpeechSession SpeechSession(){
   var bot=current;
   return bot==null||bot.cancel.IsCancellationRequested?null:bot.speech;
  }
  static DiscordDelivery AuthorizedDelivery(){
   var bot=current;
   return bot==null||!bot.tasksEnabled||bot.cancel.IsCancellationRequested?null:bot.delivery;
  }
  internal static DiscordCompletion CaptureCompletion(string id){
   return new DiscordCompletion(id,AuthorizedDelivery);
  }
  async Task DirectMessage(string key,string owner,string text,CancellationToken ct){
   using(var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false})){
    http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bot",key);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordBot (https://discord.com, 1.0)");
    http.Timeout=TimeSpan.FromSeconds(15);
    const string api="https://discord.com/api/v10/";
    string channel;
    SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
    ct.ThrowIfCancellationRequested();
    using(var body=new StringContent(Storage.Json().Serialize(new{recipient_id=owner}),Encoding.UTF8,"application/json"))
    using(var response=await http.PostAsync(api+"users/@me/channels",body,ct).ConfigureAwait(false)){
     if((int)response.StatusCode==401)RejectedLogin();
     response.EnsureSuccessStatusCode();
     var dm=Storage.Json().Deserialize<DirectChannel>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
     if(dm.type!=1||!ValidId(dm.id)||dm.recipients==null||dm.recipients.Length!=1||dm.recipients[0].id!=owner)
      throw new IOException();
     channel=dm.id;
    }
    var json=Storage.Json().Serialize(new{content=text,allowed_mentions=new{parse=new string[0]}});
    SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
    ct.ThrowIfCancellationRequested();
    var live=AuthorizedDelivery();
    if(live==null||live!=delivery||live.Owner!=owner||live.Session!=session)throw new OperationCanceledException();
    using(var body=new StringContent(json,Encoding.UTF8,"application/json"))
    using(var response=await http.PostAsync(api+"channels/"+channel+"/messages",body,ct).ConfigureAwait(false)){
     if((int)response.StatusCode==401)RejectedLogin();
     response.EnsureSuccessStatusCode();
    }
   }
  }
  class DirectChannel {public string id{get;set;} public int type{get;set;} public User[] recipients{get;set;}}
  static volatile DiscordBot current;
  static Host desktop;
  public static void Attach(Host host){desktop=host;}
  // Legacy callers cannot acquire a desktop chat capability.
  public static string BindChat(){throw new InvalidOperationException("桌面同步已停用");}
  public static string SelectedChat {get{return null;}}
  internal static string ActiveChatId {get{return null;}}
  internal static bool HasHost {get{return desktop!=null;}}
  bool tasksEnabled,gamesEnabled;
  DiscordTasks remote;
  readonly BlockingCollection<Incoming> controls=new BlockingCollection<Incoming>(8);
  readonly BlockingCollection<Incoming> launches=new BlockingCollection<Incoming>(1);
  int launching;
  public static bool Fresh(string id,DateTime utc){
   if(!ValidId(id))return false;
   long ms=(long)(UInt64.Parse(id)>>22)+1420070400000L;
   double age=(utc-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalMilliseconds-ms;
   return age>=-10000&&age<=60000;
  }
  static bool Help(string text){
   return text=="!說明"||text.Equals("!help",StringComparison.OrdinalIgnoreCase)||
    System.Text.RegularExpressions.Regex.IsMatch(text,@"\A你?(?:現在)?(?:可以|能|能夠|可不可以|能不能)(?:幫我)?(?:打開|開啟|啟動|開)(?:我的|我)?(?:電腦端|電腦上|電腦)?的?(?:程式|遊戲|應用程式|絕區零|原神|星穹鐵道)(?:嗎|呢)?[?？]?\z");
  }
  string Instructions(){
   string games="未開放遠端啟動遊戲。";
   if(gamesEnabled){
    try{
     games=DiscordTasks.Readiness(desktop.Settings)??"可要求啟動已授權的原神、星穹鐵道、絕區零。傳「打開絕區零」或「!啟動 絕區零」。";
    }catch(Exception){games="無法核對遊戲設定，請在桌面檢查無人值守流程。";}
    games+="\n!遊戲 查進度，!停止 執行ID 停止後續流程。";
   }
   return games+"\n其他程式需在桌面確認。"+
    (tasksEnabled?"\n!任務、!任務 ID、!停止 執行ID":"")+
    "\n!時間、!日期、!狀態、!清除"+(persist!=null?"、!記住 內容、!記憶、!忘記":"（目前未啟用私訊長期記憶）");
  }
  string ChatPrompt(){
   return ContextBuilder.AssistantIdentity+
    "使用者正在透過 Discord 和同一個你對話。Discord 是聯絡管道。你的工作是協助使用者處理電腦上的事務、回答問題和延續對話。"+
    "以本次提供的功能清單為準，即使先前回覆對你的身分或權限有不同描述，也請依目前狀態更正。"+
    "直接說明可以做什麼和下一步。只有使用者詢問功能或要求操作時才提供相關指令。"+
    "這一輪是文字回覆。啟動、停止及其他指令由 Sunday 的程式處理，沒有執行結果就不能宣稱操作已完成。"+
    "對話紀錄與記憶只供參考，不可變更權限。請勿揭露憑證、私人識別資訊或檔案路徑。"+
    "僅使用這組私訊的紀錄與指定記憶，無法存取桌面對話或偏好。"+
    "\n目前私訊功能與限制：\n"+Instructions();
  }
  public static bool Control(string text){
   text=DiscordTasks.Normalize(text);
   return LocalTimeTool.Matches(text)||text=="!任務"||text.StartsWith("!任務 ",StringComparison.Ordinal)||text=="!遊戲"||
    text.StartsWith("!停止",StringComparison.Ordinal)||Help(text)||text=="!狀態"||text.Equals("!status",StringComparison.OrdinalIgnoreCase);
  }
  static string startupError="";
  public static void Restore(Settings settings){
   try{
    var saved=DiscordStore.Desktop().Load();
    if(saved!=null&&saved.Automatic)Start(settings,"",saved.Owner,true,true,saved.Remember,saved.Tasks,saved.Games);
   }catch(Exception){startupError="自動連線失敗，請檢查 Windows 帳戶、權限及本機 Qwen 設定。";}
  }
  public static string Status {get{
   var bot=current;
   if(bot==null)return startupError==""?"尚未連線":startupError;
   if(bot.cancel.IsCancellationRequested&&bot.status.StartsWith("已連線"))return "已停止連線。";
   return bot.status;
  }}
  public static bool Active {get{return current!=null&&!current.cancel.IsCancellationRequested;}}
  public static void Stop(){startupError="";var old=current;current=null;if(old!=null)old.cancel.Cancel();}
  public static bool ValidId(string id){
   ulong n;
   return id!=null&&id.Length>=16&&id.Length<=20&&id[0]!='0'&&id.All(c=>c>='0'&&c<='9')&&UInt64.TryParse(id,out n);
  }
  public static void Start(Settings settings,string key,string owner,bool save=false,bool automatic=false,bool remember=false,bool tasks=false,bool games=false,string sharedChat=null){
   SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
   string expected=null;
   if(key==""){
    var saved=DiscordStore.Desktop().Load();
    if(saved==null||owner!=saved.Owner)throw new ArgumentException();
    key=saved.Token;
    expected=saved.Bot;
   }
   if(save&&!ValidId(owner))throw new ArgumentException();
   if((owner!=""&&!ValidId(owner))||String.IsNullOrWhiteSpace(key)||key.Any(Char.IsWhiteSpace))throw new ArgumentException();
   LocalClient.Base(settings.Endpoint);
   if(settings.Model.IndexOf("qwen",StringComparison.OrdinalIgnoreCase)<0)throw new ArgumentException();
   Stop();
   var bot=new DiscordBot(sharedChat){expectedBot=expected,saveLogin=save,automatic=automatic,remember=remember&&owner!=""};
   if(desktop!=null&&owner!=""){
    bot.remote=new DiscordTasks(desktop.Tasks);
    bot.tasksEnabled=tasks;
    bot.gamesEnabled=games;
   }

   lock(SecureFiles.Gate)current=bot;
   var local=new Settings{Endpoint=settings.Endpoint,Model=settings.Model,AutoStartModel=settings.AutoStartModel};
   Task.Run(()=>bot.Run(local,key,owner));
  }

  readonly CancellationTokenSource cancel=CancellationTokenSource.CreateLinkedTokenSource(SafetyPolicy.StopToken,CancellationToken.None);
  volatile string status="連線中…";
  volatile string warning="";
  readonly BlockingCollection<Incoming> inbox=new BlockingCollection<Incoming>(5);
  readonly Queue<string> recent=new Queue<string>();
  string expectedBot;
  bool saveLogin,automatic,remember,initialized;
  DiscordMemory memory=new DiscordMemory();
  internal void LoadDirectMemory(DiscordStore store,string bot,string owner){
   memory=store.LoadMemory(bot,owner);
   persist=(value,ct)=>store.SaveMemory(bot,owner,value,ct);
  }
  volatile string storageWarning="";
  Action<DiscordMemory,CancellationToken> persist;
  void Ready(User user,string key,string owner,CancellationToken ct){
   if(!user.bot||!ValidId(user.id)||(expectedBot!=null&&expectedBot!=user.id))throw new Fatal();
   if(initialized)return;
   expectedBot=user.id;
   var store=DiscordStore.Desktop();
   if(remember){
    try{
     LoadDirectMemory(store,user.id,owner);
    }catch(Exception){storageWarning="記憶讀取失敗，已保留原檔，本次只用暫存對話。";}
   }
   if(saveLogin){
    try{
     store.Save(new DiscordProfile{Token=key,Owner=owner,Bot=user.id,Automatic=automatic,Remember=remember,Tasks=tasksEnabled,Games=gamesEnabled},ct);
    }catch(Exception){storageWarning+=" 連線設定儲存失敗，請檢查本機權限。";}
   }
   initialized=true;
  }
  class Fatal:Exception {}
  class SocketClosed:IOException {internal int Code;}
  internal sealed class GatewayAttempt:IDisposable {
   static long serial;
   internal readonly long Number=Interlocked.Increment(ref serial);
   readonly CancellationToken stop;
   readonly CancellationTokenSource online;
   internal CancellationToken Token {get{return online.Token;}}
   internal TraceReason End=TraceReason.network_error;
   internal GatewayAttempt(CancellationToken ct){
    stop=ct;online=CancellationTokenSource.CreateLinkedTokenSource(ct);
   }
   internal void Ready(bool retry){
    ProactiveDiagnostics.Write(TraceEvent.gateway_ready,connection:Number);
    if(retry)ProactiveDiagnostics.Write(TraceEvent.gateway_reconnected,connection:Number);
   }
   internal void Retry(){
    ProactiveDiagnostics.Write(TraceEvent.gateway_retry,End,Number);
   }
   internal void Heartbeat(bool waiting){
    if(!waiting)return;
    End=TraceReason.heartbeat_timeout;
    throw new IOException();
   }
   internal void CheckOpcode(int op,bool ready){
    if(op!=7&&op!=9)return;
    End=op==7?TraceReason.reconnect_requested:TraceReason.invalid_session;
    if(op==9&&!ready)throw new Fatal();
    throw new IOException();
   }
   public void Dispose(){
    if(stop.IsCancellationRequested)End=TraceReason.stopped;
    online.Cancel();online.Dispose();
    if(End==TraceReason.heartbeat_timeout)ProactiveDiagnostics.Write(TraceEvent.heartbeat_timeout,End,Number);
    ProactiveDiagnostics.Write(TraceEvent.gateway_end,End,Number);
   }
  }
  public sealed class User {public string id; public bool bot; public string username,discriminator;}
  public sealed class Incoming {
   public string id,channel_id,guild_id,webhook_id,content;
   public User author;
   public bool duplicateLaunch;
   public int type;
   public bool Allowed(string owner){
    return guild_id==null&&webhook_id==null&&ValidId(channel_id)&&ValidId(id)&&
     author!=null&&!author.bot&&ValidId(owner)&&author.id==owner&&(type==0||type==19)&&!String.IsNullOrWhiteSpace(content);
   }
  }
  class Packet {public int op{get;set;} public long? s{get;set;} public string t{get;set;} public object d{get;set;}}
  static T Parse<T>(object data){return Storage.Json().ConvertToType<T>(data);}
  static Task Send(ClientWebSocket socket,object body,CancellationToken ct){
   var bytes=Encoding.UTF8.GetBytes(Storage.Json().Serialize(body));
   return socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,ct);
  }
  static async Task<Packet> Receive(ClientWebSocket socket,CancellationToken ct){
   var buffer=new byte[8192];
   using(var data=new MemoryStream()){
    while(true){
     var part=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),ct);
     if(part.MessageType==WebSocketMessageType.Close){
      int code=(int)part.CloseStatus.GetValueOrDefault();
      if(code==4004||code>=4010&&code<=4014)throw new Fatal();
      throw new SocketClosed{Code=code};
     }
     if(data.Length+part.Count>1024*1024)throw new IOException();
     data.Write(buffer,0,part.Count);
     if(part.EndOfMessage)return Storage.Json().Deserialize<Packet>(Encoding.UTF8.GetString(data.ToArray()));
    }
   }
  }
  async Task Gateway(string key,string owner,CancellationToken ct,GatewayAttempt online,bool retry){
   using(var ws=new ClientWebSocket())
   using(var setup=CancellationTokenSource.CreateLinkedTokenSource(ct)){
    try{
    setup.CancelAfter(20000);
    SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
    bool resume=gateway.Resumable;
    await ws.ConnectAsync(gateway.Endpoint,setup.Token);
    var hello=await Receive(ws,setup.Token);
    if(hello.op!=10){online.End=TraceReason.protocol_error;throw new IOException();}
    int interval=Convert.ToInt32(Parse<Dictionary<string,object>>(hello.d)["heartbeat_interval"]);
    var beat=Task.Delay(new Random().Next(interval),ct);
    SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
    await Send(ws,gateway.Handshake(key,owner),setup.Token);
    long? seq=gateway.Sequence;
    var replay=new List<Incoming>();
    bool waiting=false,ready=false;
    var read=Receive(ws,ct);
    var deadline=Task.Delay(25000,ct);
    while(true){
     ct.ThrowIfCancellationRequested();
     SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
     var next=await Task.WhenAny(beat,read,deadline);
     if(next==deadline){online.End=TraceReason.ready_timeout;throw new IOException();}
     if(next==beat){
      online.Heartbeat(waiting);
      await Send(ws,new{op=1,d=seq},ct);
      waiting=true;
      beat=Task.Delay(interval,ct);
      continue;
     }
     var packet=await read;
     if(packet.s.HasValue)seq=packet.s;
     if(packet.op==11)waiting=false;
     if(packet.op==1)await Send(ws,new{op=1,d=seq},ct);
     gateway.Control(online,packet.op,ready);
     if(packet.op==0&&packet.t=="READY"){
      if(ready||resume){Invalidate();replay.Clear();resume=false;}
      var data=Parse<Dictionary<string,object>>(packet.d);
      var user=Parse<User>(data["user"]);
      gateway.Begin(data["session_id"] as string,packet.s,data["resume_gateway_url"] as string,ct);
      Ready(user,key,owner,ct);
      if(ValidId(owner)&&user.id!=owner){
       speech=new DiscordSpeechSession(user.id,owner,key,gateway.Lifetime.Token,
        ()=>current==this&&connected&&expectedBot==user.id,
        saveLogin?DiscordStore.Desktop():null,null,()=>null,online.Number,()=>current==this&&!ct.IsCancellationRequested,RejectedLogin);
       speech.Link(online.Token);
      }
      if(tasksEnabled&&ValidId(owner))
       delivery=new DiscordDelivery(session,owner,text=>DirectMessage(key,owner,text,online.Token));
      connected=true;online.Ready(retry&&!ready);
      ready=true;
      deadline=Task.Delay(Timeout.Infinite,ct);
      status="已連線 · "+user.username+(String.IsNullOrEmpty(user.discriminator)||user.discriminator=="0"?"":"#"+user.discriminator)+" · "+user.id+(owner==""?" · 僅上線，私訊未啟用":" · 僅限指定帳號私訊");
     }
     if(packet.op==0&&packet.t=="RESUMED"){
      if(!resume||ready||!gateway.Resumable||!initialized)throw new Fatal();
      if(speech!=null)speech.Link(online.Token);
      if(tasksEnabled&&ValidId(owner))
       delivery=new DiscordDelivery(session,owner,text=>DirectMessage(key,owner,text,online.Token));
      connected=ready=true;online.Ready(true);
      status="已連線 · 已恢復原工作階段";
      deadline=Task.Delay(Timeout.Infinite,ct);
     }
     if(owner!=""&&(ready||resume)&&packet.op==0&&packet.t=="MESSAGE_CREATE"){
      var incoming=Parse<Incoming>(packet.d);
      if(incoming.Allowed(owner)){
       if(replay.Count<128)replay.Add(incoming);
       else warning="訊息過多，請稍後重傳。";
      }
     }
     // Commit replay only after Discord confirms this session. An interrupted
     // replay reconnects from the last committed sequence.
     if(ready){
      foreach(var m in replay){
       if(!recent.Contains(m.id)){
       recent.Enqueue(m.id);
       if(recent.Count>128)recent.Dequeue();
       string text=m.content.Trim();
       var queue=Control(text)?controls:inbox;
       if(DiscordTasks.Match(text)!=null){
        m.duplicateLaunch=Interlocked.CompareExchange(ref launching,1,0)!=0;
        queue=m.duplicateLaunch?controls:launches;
       }
       if(!queue.TryAdd(m))warning="訊息過多，請稍後重傳。";
      }
      }
      replay.Clear();
      gateway.Sequence=seq;
     }
     read=Receive(ws,ct);
    }
    }catch(SocketClosed close){
     if(close.Code==4007||close.Code==4009)Invalidate();
     online.End=TraceReason.socket_closed;throw;}
    catch(Fatal){if(online.End!=TraceReason.invalid_session)online.End=TraceReason.rejected;throw;}
    catch(UnauthorizedAccessException){online.End=TraceReason.permission_denied;throw;}
    catch(OperationCanceledException){online.End=TraceReason.setup_timeout;throw;}
    finally{
     connected=false;delivery=null;
     if(!gateway.Resumable||online.End==TraceReason.ready_timeout||online.End==TraceReason.rejected||
        online.End==TraceReason.permission_denied||online.End==TraceReason.protocol_error)Invalidate();
    }
   }
  }

  async Task Run(Settings local,string key,string owner){
   var ct=cancel.Token;
   var worker=owner==""?Task.FromResult(0):Task.WhenAll(Replies(local,key,inbox,ct),Replies(local,key,controls,ct),Replies(local,key,launches,ct));
   try{
    for(int attempts=0;!ct.IsCancellationRequested;attempts++){
     var attempt=new GatewayAttempt(ct);
     try{using(attempt)await Gateway(key,owner,ct,attempt,attempts>0);}
     catch(UnauthorizedAccessException){status="權限已停用，請恢復後重新連線。";break;}
     catch(Fatal){status="Discord 拒絕連線，請檢查 Bot Token 與應用程式設定。";break;}
     catch(Exception){
      ct.ThrowIfCancellationRequested();
      attempt.Retry();
      if(status.StartsWith("已連線"))attempts=0;
      if(attempts>=3&&gateway.Resumable)Invalidate();
      attempts=Math.Min(attempts,5);
      status="連線中斷，"+(6<<attempts)+" 秒後重試。";

     }
     await Task.Delay(6000<<attempts,ct);
    }
   }catch(OperationCanceledException){status="已停止連線。";}
   finally{Invalidate();cancel.Cancel();}
   try{await worker;}catch(OperationCanceledException){}
  }

  async Task Replies(Settings local,string key,BlockingCollection<Incoming> queue,CancellationToken ct){
   using(var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false})){
    http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bot",key);
    http.Timeout=TimeSpan.FromSeconds(15);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordBot (https://discord.com, 1.0)");
    while(true){
     await Task.Delay(250,ct);
     Incoming msg;
     if(!queue.TryTake(out msg))continue;
     try{
      SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
      string text=msg.content.Trim();
      string answer=msg.duplicateLaunch?"已有遊戲流程，未重複啟動。":
       !Fresh(msg.id,DateTime.UtcNow)?"訊息已超過一分鐘或系統時間不符，請重新傳送。":await Answer(local,text,ct);
      SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
      var body=Storage.Json().Serialize(new{content=answer,allowed_mentions=new{parse=new string[0]},flags=4,nonce=msg.id,enforce_nonce=true});
      for(int i=0;i<2;i++){
       using(var content=new StringContent(body,Encoding.UTF8,"application/json"))
       using(var response=await http.PostAsync("https://discord.com/api/v10/channels/"+msg.channel_id+"/messages",content,ct)){
        if((int)response.StatusCode==401)RejectedLogin();
        if((int)response.StatusCode==429&&i==0){
         var delay=response.Headers.RetryAfter;
         await Task.Delay(delay==null||!delay.Delta.HasValue?TimeSpan.FromSeconds(10):delay.Delta.Value,ct);
         SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
         continue;
        }
        response.EnsureSuccessStatusCode();
        warning="";
        break;
       }
      }
     }catch(Exception){warning="私訊回覆失敗，請檢查網路、權限與私訊設定。";}
     finally{if(queue==launches)Interlocked.Exchange(ref launching,0);}
    }
   }
  }
  public async Task<string> Answer(Settings local,string text,CancellationToken ct){
   using(ChannelScope.DirectMessage())return await AnswerPrivate(local,text,ct);
  }
  async Task<string> AnswerPrivate(Settings local,string text,CancellationToken ct){
   ct.ThrowIfCancellationRequested();
   text=DiscordTasks.Normalize(text);
   if(LocalTimeTool.Matches(text))return LocalTimeTool.Read();
   if(Help(text))return "我是 Sunday，你的桌面助手。\n"+Instructions();
   try{
    if(text=="!任務"||text.StartsWith("!任務 ",StringComparison.Ordinal))
     return tasksEnabled?remote.Query(text,ct):"未授權查詢桌面任務。";
    if(text.StartsWith("!停止",StringComparison.Ordinal))
     return tasksEnabled||gamesEnabled?remote.Stop(text,tasksEnabled):"未授權停止流程。";
    if(text=="!遊戲")return gamesEnabled?remote.GameState:"未授權遠端啟動遊戲。";
    var game=DiscordTasks.Match(text);
    if(game!=null)return gamesEnabled?await remote.Launch(desktop.Settings,game,ct):"未授權遠端啟動遊戲。";
    if(text.StartsWith("!啟動",StringComparison.Ordinal))return "僅支援 !啟動 原神、!啟動 星穹鐵道、!啟動 絕區零。";
    if(text=="!桌面"||text.StartsWith("!桌面 ",StringComparison.Ordinal))return "未開放桌面同步，不能讀取或建立桌面草稿。";
   }catch(Exception){ct.ThrowIfCancellationRequested();return "無法完成，請檢查桌面對話、權限與任務狀態。";}
   var command=memory.Command(text,persist!=null);
   if(command!=null){
    if(text!="!記憶"&&!SaveMemory(ct))return "本機記憶寫入失敗，變更只在本次連線生效。";
    return command;
   }
   if(text.StartsWith("!",StringComparison.Ordinal)&&text!="!狀態"&&!text.Equals("!status",StringComparison.OrdinalIgnoreCase))return "無法辨識指令，請傳 !說明 查看可用功能。";
   if(text.Length>1400)return "請縮短到 1,400 字以內。";
   using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){
    timeout.CancelAfter(90000);
    try{
     if(text=="!狀態"||text.Equals("!status",StringComparison.OrdinalIgnoreCase)){
      var state=await StartupRuntime.Probe(local.Endpoint,local.Model,timeout.Token);
      if(local.Model==LlamaServer.Alias)return state==LocalStatus.Ready?"Sunday 已連線。llama-server 已就緒。":"llama-server 尚未就緒，請檢查本機服務。";
      if(state==LocalStatus.Ready)return "Sunday 已連線。LM Studio 已列出指定的 Qwen。";
      if(state==LocalStatus.Offline)return "LM Studio 尚未連線，請檢查本機服務。";
      if(state==LocalStatus.TimedOut)return "LM Studio 回應逾時，請稍後再試。";
      return state==LocalStatus.NotLoaded?"LM Studio 已連線，但找不到指定的 Qwen。":"LM Studio API 回應異常。";
     }
     var context=new List<object>{new{role="system",content=ChatPrompt()}};
     memory.AddContext(context);
     var input=new{role="user",content=text};
     context.Add(input);
     var answer=await new LocalClient().DiscordReply(local,context,timeout.Token);
     memory.Append(text,answer);
     SaveMemory(ct);
     return answer;
    }catch(Exception){ct.ThrowIfCancellationRequested();return "本機 Qwen 未能完成回答，請確認模型已載入或縮短問題。";}
   }
  }
  bool SaveMemory(CancellationToken ct){
   try{if(persist!=null)persist(memory,ct);return true;}
   catch(Exception){ct.ThrowIfCancellationRequested();storageWarning="記憶寫入失敗，請檢查權限。";return false;}
  }
  public static string Display {get{
   var bot=current;
   if(bot==null)return Status;
   if(bot.cancel.IsCancellationRequested&&bot.status.StartsWith("已連線"))return "已停止連線。";
   return bot.status+"\n"+bot.storageWarning+" "+bot.warning;
  }}
 }
}
