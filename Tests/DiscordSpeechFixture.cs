using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

internal sealed class FakeDiscord:HttpMessageHandler {
 internal const string Bot="111111111111111111",Owner="222222222222222222",Channel="333333333333333333";
 internal string Who=Bot,To=Owner;
 internal bool Group,BotRecipient,NotBot,Lost,WrongReceipt,Hold;
 internal int IdentityCode=200,Code=200,Messages,Lookups,Channels;
 internal Action BeforeChannel;
 internal readonly TaskCompletionSource<bool> Posted=new TaskCompletionSource<bool>();
 internal readonly TaskCompletionSource<bool> Release=new TaskCompletionSource<bool>();
 internal string Body;
 static HttpResponseMessage Reply(object value,int code=200){
  return new HttpResponseMessage((HttpStatusCode)code){Content=new StringContent(SecureFiles.Json().Serialize(value),Encoding.UTF8,"application/json")};
 }
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  token.ThrowIfCancellationRequested();
  if(request.RequestUri.Scheme!="https"||request.RequestUri.Host!="discord.com"||
     request.Headers.Authorization.Parameter!="fixture-only")throw new IOException();
  string path=request.RequestUri.AbsolutePath;
  if(path=="/api/v10/users/@me"&&request.Method==HttpMethod.Get){
   Lookups++;return Reply(new{id=Who,bot=!NotBot},IdentityCode);
  }
  string json=await request.Content.ReadAsStringAsync();
  if(path=="/api/v10/users/@me/channels"&&request.Method==HttpMethod.Post){
   Channels++;
   var recipient=SecureFiles.Json().Deserialize<Dictionary<string,object>>(json);
   if(recipient.Count!=1||(string)recipient["recipient_id"]!=Owner)throw new IOException();
   if(BeforeChannel!=null)BeforeChannel();
   return Reply(new{id=Channel,type=Group?3:1,recipients=new[]{new{id=To,bot=BotRecipient}}});
  }
  if(path!="/api/v10/channels/"+Channel+"/messages"||request.Method!=HttpMethod.Post)throw new IOException();
  Interlocked.Increment(ref Messages);Body=json;Posted.TrySetResult(true);
  if(Hold)await Release.Task.ConfigureAwait(false);

  if(Lost)throw new IOException("fixture response lost");
  var fields=SecureFiles.Json().Deserialize<Dictionary<string,object>>(json);
  return Reply(new{id="444444444444444444",channel_id=WrongReceipt?Owner:Channel,author=new{id=Bot,bot=true},content=fields["content"]},Code);
 }
}
internal sealed class FakeActivity:IDiaryProbe {
 internal readonly DiaryActivity Signal=new DiaryActivity{IdleMinutes=0,FullScreen=false};
 internal double Load=5;
 internal int Samples;
 internal Action AtGpu;
 public DiaryActivity Activity(){return Signal;}
 public DiaryResources Resources(CancellationToken ct){return new DiaryResources{Cpu=10,AvailablePercent=60,AvailableGiB=8};}
 public double Gpu(CancellationToken ct){Samples++;if(AtGpu!=null)AtGpu();return Load;}
}
internal static class SpeechFixture {
 internal const string Text="Sunday 私訊傳送測試。這是我在桌面親自批准的測試訊息，無須回覆。";
 internal const string Context="合成驗收資料，未引用日記或聊天";
 // Synthetic work only. The gate independently uses real Windows activity on the live path.
 internal static ProactiveClockPolicy Prepare(ProactiveClock clock){
  clock.Offer(Guid.NewGuid());
  var sensor=new FakeActivity();sensor.Signal.IdleMinutes=10;
  clock.Poll(new RoundProbe(sensor),CancellationToken.None);
  var ready=clock.Last;
  if(!clock.Reserve(sensor,CancellationToken.None,ready.Candidate,ready.Permit))return null;
  return clock.Last;
 }
}
