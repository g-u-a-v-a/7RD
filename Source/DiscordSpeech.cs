using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 // This address is safe to bind in memory. The credential stays with the connection.
 internal sealed class SpeechAddress {
  internal readonly string Bot,Owner;
  internal readonly Guid Session=Guid.NewGuid();
  internal SpeechAddress(string bot,string owner){
   if(!DiscordBot.ValidId(bot)||!DiscordBot.ValidId(owner)||owner==bot)throw new ArgumentException();
   Bot=bot;Owner=owner;
  }
 }
 internal sealed class SpeechBlocked:Exception {
  internal SpeechBlocked(string reason):base(reason){}
 }
 internal enum DiscordReceipt { Confirmed,Rejected,Unknown }
 internal sealed class DiscordSpeechSession {
  internal readonly SpeechAddress Address;
  internal readonly CancellationToken Lifetime;
  readonly Func<bool> online,resumable;
  readonly Action rejectedLogin;
  void CheckLogin(HttpResponseMessage response){
   if((int)response.StatusCode==401&&rejectedLogin!=null)rejectedLogin();
  }
  sealed class Transport {internal CancellationToken Token;}
  volatile Transport transport;
  internal void Link(CancellationToken token){transport=new Transport{Token=token};}
  internal CancellationToken TransportToken {get{return transport.Token;}}
  internal bool Suspended {get{return !Lifetime.IsCancellationRequested&&resumable!=null&&resumable()&&!Active;}}
  readonly string key;
  readonly DiscordStore saved;
  string verifiedChannel;
  readonly string binding;
  readonly Func<string> readBinding;
  internal readonly long Number;
  internal TraceReason BindingIssue(){
   try{
    if(readBinding!=null&&readBinding()!=binding||saved!=null&&saved.BindingProfile().ChatId!=binding)
     return TraceReason.binding_mismatch;
    return TraceReason.none;
   }catch{return TraceReason.verification_failed;}
  }
  internal bool BindingCurrent(){return BindingIssue()==TraceReason.none;}
  readonly HttpMessageHandler fixture;
  const string api="https://discord.com/api/v10/";
  internal DiscordSpeechSession(string bot,string owner,string secret,CancellationToken lifetime,Func<bool> connected,
                               DiscordStore profile=null,HttpMessageHandler testHandler=null,Func<string> chat=null,long number=0,Func<bool> canResume=null,Action rejected=null){
   rejectedLogin=rejected;
   resumable=canResume;Link(lifetime);
   Number=number;
   readBinding=chat;binding=chat!=null?chat():profile==null?null:profile.BindingProfile().ChatId;
   Address=new SpeechAddress(bot,owner);
   if(String.IsNullOrWhiteSpace(secret)||connected==null)throw new ArgumentException();
   key=secret;online=connected;Lifetime=lifetime;saved=profile;fixture=testHandler;
  }
  internal bool Active {get{return !Lifetime.IsCancellationRequested&&!TransportToken.IsCancellationRequested&&online();}}
  internal void Validate(CancellationToken ct){
   ct.ThrowIfCancellationRequested();
   if(!BindingCurrent())throw new SpeechBlocked("對話綁定已變更");
   if(!Active)throw new SpeechBlocked("Bot 連線已中斷");
   SafetyPolicy.Demand("discord-speech",ActionOrigin.UserInterface);
   SafetyPolicy.Demand("web",ActionOrigin.UserInterface);
   if(saved!=null){
    var p=saved.BindingProfile();
    if(p==null||p.Bot!=Address.Bot||p.Owner!=Address.Owner||p.Token!=key)
     throw new SpeechBlocked("指定帳號或 Bot 登入資料已變更");
   }
  }
  HttpClient Client(){
   var client=fixture==null?new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false}):
      new HttpClient(fixture,false);
   client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bot",key);
   client.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordBot (https://discord.com, 1.0)");
   client.Timeout=TimeSpan.FromSeconds(10);client.MaxResponseContentBufferSize=128*1024;
   return client;
  }
  sealed class Channel {
   public string id{get;set;} public int? type{get;set;} public string guild_id{get;set;}
   public DiscordBot.User[] recipients{get;set;}
  }
  sealed class Receipt {
   public string id{get;set;} public string channel_id{get;set;} public string content{get;set;}
   public DiscordBot.User author{get;set;}
  }
  static StringContent Json(object data){
   return new StringContent(SecureFiles.Json().Serialize(data),Encoding.UTF8,"application/json");
  }
  // Shared by the optional preview preflight and the mandatory check after approval.
  // Never display the response body, HTTP headers or exception message.
  internal async Task VerifyIdentity(CancellationToken ct){
   Validate(ct);
   using(var client=Client()){
    using(var response=await client.GetAsync(api+"users/@me",ct).ConfigureAwait(false)){
     CheckLogin(response);
     if(!response.IsSuccessStatusCode){
      int code=(int)response.StatusCode;
      string reason=code==401?"登入憑證遭拒，請核對安裝位置與 Bot 登入設定":
       code==403?"Discord 拒絕存取，請檢查連線環境":
       code==429?"Discord 限流，請稍後再手動檢查":
       code>=500?"Discord 服務暫時異常，請稍後再手動檢查":"請求未成功，請檢查連線";
      throw new SpeechBlocked("Bot 身分核對 HTTP "+code+" · "+reason);
     }
     var body=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
     DiscordBot.User user;
     try{user=SecureFiles.Json().Deserialize<DiscordBot.User>(body);}
     catch{throw new SpeechBlocked("Bot 身分回應格式錯誤");}
     if(user==null||!user.bot||!DiscordBot.ValidId(user.id)||user.id!=Address.Bot)
      throw new SpeechBlocked("Bot 身分不符，請重新選擇正確的安裝位置");
    }
   }
   Validate(ct);
  }
  internal async Task<string> Resolve(CancellationToken ct){
   await VerifyIdentity(ct).ConfigureAwait(false);
   using(var client=Client()){
    Validate(ct);
    using(var body=Json(new{recipient_id=Address.Owner}))
    using(var response=await client.PostAsync(api+"users/@me/channels",body,ct).ConfigureAwait(false)){
     CheckLogin(response);
     if(!response.IsSuccessStatusCode)throw new SpeechBlocked("無法取得指定私訊通道");
     var dm=SecureFiles.Json().Deserialize<Channel>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
     if(dm==null||dm.type!=1||dm.guild_id!=null||!DiscordBot.ValidId(dm.id)||dm.recipients==null||
        dm.recipients.Length!=1||dm.recipients[0]==null||dm.recipients[0].bot||dm.recipients[0].id!=Address.Owner)
      throw new SpeechBlocked("通道或指定收件者不符");
     Interlocked.Exchange(ref verifiedChannel,dm.id);
     return dm.id;
    }
   }
  }
  internal async Task<DiscordReceipt> PostOnce(SpeechDraft draft,ActionPermit permit,string channel,CancellationToken approvedSession,CancellationToken ct,Action beforeSend=null){
   // A live transport never accepts arbitrary text from a legacy preview or an edited draft.
   if(fixture==null&&(!draft.GeneratedDiscord||draft.Text!=DiscordConversation.Fact||draft.Background!=DiscordConversation.Fact))
    throw new SpeechBlocked("僅允許核准的固定任務狀態");
   if(draft.Address!=Address||!DiscordBot.ValidId(channel)||Interlocked.Exchange(ref verifiedChannel,null)!=channel)throw new SpeechBlocked("批准目的地已變更");
   using(var client=Client())
   using(var body=Json(new{content=draft.Text,allowed_mentions=new{parse=new string[0]},flags=4,
     nonce=Convert.ToBase64String(draft.Id.ToByteArray()).TrimEnd('='),enforce_nonce=true})){
    Validate(ct);
    SafetyPolicy.ConsumeSpeech(permit,draft.Request(),approvedSession);
    ct.ThrowIfCancellationRequested();
    // Exactly one POST. No gateway reply loop or 429 retry here.
    if(beforeSend!=null)beforeSend();
    using(var response=await client.PostAsync(api+"channels/"+channel+"/messages",body,ct).ConfigureAwait(false)){
     CheckLogin(response);
     int status=(int)response.StatusCode;
     if(status>=400&&status<500&&status!=408)return DiscordReceipt.Rejected;
     if(!response.IsSuccessStatusCode)return DiscordReceipt.Unknown;
     var ack=SecureFiles.Json().Deserialize<Receipt>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
     return ack!=null&&DiscordBot.ValidId(ack.id)&&ack.channel_id==channel&&ack.author!=null&&
      ack.author.bot&&ack.author.id==Address.Bot&&ack.content==draft.Text?DiscordReceipt.Confirmed:DiscordReceipt.Unknown;
    }
   }
  }
 }
}
