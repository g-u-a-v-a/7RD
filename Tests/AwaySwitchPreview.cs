using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

// Runs the actual launch/observe/model flow, but intercepts its last click.
// This verifies launcher page switching without opening another heavy game.
class AwaySwitchPreview {
 sealed class PreviewTransport : IAwayTransport {
  public readonly AwayTransport Real = new AwayTransport();
  public AwayRequest Planned;
  public Task<AwayReply> Call(AwayRequest request, CancellationToken token) {
   if(request.Action == "click_start") {
    Planned = request;
    return Task.FromResult(new AwayReply { GameId=request.GameId, State="preview_confirmed", Text="Model and image checks passed; test intercepted click without sending input." });
   }
   return Real.Call(request, token);
  }
 }
 static async Task Run(string folder, string productionData) {
  Storage.Root=productionData; var settings=Storage.LoadSettings();
  SecureFiles.Home=folder; Storage.Root=Path.Combine(folder,"Data");
  Directory.CreateDirectory(Storage.Root);
  var lines=new List<string>();
  foreach(string gameId in new[]{"starrail","genshin"}) {
   var transport=new PreviewTransport(); string id=Guid.NewGuid().ToString("N");
   Exception failure=null; AwayReply result=null;
   try {
    using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3))) {
     result=await AwayFlow.Execute(id,transport,new AwayModel(settings,gameId),
      (state,detail)=>File.AppendAllText(Path.Combine(folder,"events.txt"),gameId+" · "+state+" · "+detail+Environment.NewLine),timeout.Token,gameId);
    }
    if(result.State!="preview_confirmed" || transport.Planned==null || transport.Planned.GameId!=gameId)
     throw new IOException("Page switch was not verified: "+gameId+" · "+result.Text);
    SecureFiles.Save(Path.Combine(folder,gameId+"-preview.json"),new{GameId=gameId,ModelTargetVerified=true,ClickSent=false,Request=transport.Planned});
    lines.Add("PASS: actual launcher switched to "+gameId+" and local model confirmed the current start button; click was intercepted");
   } catch(Exception error) { failure=error; }
   using(var timeout=new CancellationTokenSource(30000)) {
    var cancelled=await transport.Real.Call(new AwayRequest{Action="cancel",RunId=id,GameId=gameId},timeout.Token);
    if(!cancelled.Ok||cancelled.State!="cancelled")throw new IOException("Preview cleanup not confirmed");
    lines.Add("PASS: preview request cancelled without leaving a pending launcher job for "+gameId);
   }
   if(failure!=null)throw failure;
   File.WriteAllLines(Path.Combine(folder,"AwaySwitchPreview.txt"),lines);
  }
 }
 static int Main(string[] args) {
  try{Run(args[0],args[1]).GetAwaiter().GetResult();return 0;}
  catch(Exception error){File.AppendAllText(Path.Combine(args[0],"AwaySwitchPreview.txt"),"FAIL: "+error+Environment.NewLine);return 1;}
 }
}
