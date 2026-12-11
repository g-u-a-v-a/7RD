using System;using System.IO;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using WhaleDesk;
class AwayWaitingCheck {
 class Decline:IAwayBrain {public Task<AwayDecision> Decide(AwayReply observation,CancellationToken token){return Task.FromResult(new AwayDecision{decision="ask_user",game="",reason="Test-only refusal; no input authorized",x=0,y=0});}}
 static async Task Run(string folder,string data,string png){
  Storage.Root=data;var settings=Storage.LoadSettings();SecureFiles.Home=folder;Storage.Root=Path.Combine(folder,"Data");Directory.CreateDirectory(Storage.Root);var lines=new List<string>();
  using(var timeout=new CancellationTokenSource(180000)){
   var decision=await new AwayModel(settings,"zzz").Decide(new AwayReply{Ok=true,State="observed",GameId="zzz",Image=Convert.ToBase64String(File.ReadAllBytes(png))},timeout.Token);
   if(decision.decision!="wait")throw new IOException("Waiting-screen decision was "+decision.decision+": "+decision.reason);
   lines.Add("PASS: real local model treats the captured waiting screen as bounded waiting instead of premature user intervention");
  }
  var transport=new AwayTransport();string id=Guid.NewGuid().ToString("N");
  using(var timeout=new CancellationTokenSource(45000)){
   var result=await AwayFlow.Execute(id,transport,new Decline(),(state,detail)=>File.AppendAllText(Path.Combine(folder,"events.txt"),state+" · "+detail+Environment.NewLine),timeout.Token,"zzz");
   if(result.State!="needs_input")throw new IOException("Unexpected refusal result: "+result.State);
   lines.Add("PASS: real protected flow reports a pre-click model refusal without sending game input");
   var status=await transport.Call(new AwayRequest{Action="status",RunId=id,GameId="zzz"},timeout.Token);
   if(status.State!="cancelled")throw new IOException("Pre-click request is still reserved: "+status.State);
   lines.Add("PASS: protected broker confirms the declined request was released, so it cannot leave a five-minute busy reservation");
  }
  File.WriteAllLines(Path.Combine(folder,"AwayWaitingCheck.txt"),lines);
 }
 static int Main(string[] a){try{Run(a[0],a[1],a[2]).GetAwaiter().GetResult();return 0;}catch(Exception e){Directory.CreateDirectory(a[0]);File.AppendAllText(Path.Combine(a[0],"AwayWaitingCheck.txt"),"FAIL: "+e+Environment.NewLine);return 1;}}
}
