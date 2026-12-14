using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;

// Explicit local-only regression test. No Host, Discord login or external tools.
class AutonomyTextLive {
 static async Task Run(string root,CancellationToken ct){
  SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);
  var settings=new Settings{AutoStartModel=false};
  var brain=new LocalTaskBrain(settings);
  Func<ActionReview,CancellationToken,Task<bool>> review=(r,t)=>Task.FromResult(true);
  var engine=new AutonomousTasks(brain,new AgentActions(brain,review,settings));
  var cases=new[]{
   new[]{"請使用 create_task 建立背景任務，先顯示任務卡，只有一個 analyze 分析整理步驟：將「春、夏、秋、冬」依序用頓號連成一行。只需文字結果，不開程式、不讀寫檔案、不上網。","將「春、夏、秋、冬」依序用頓號連成一行，只輸出文字結果。","春、夏、秋、冬"},
   new[]{"請建立背景任務計畫：分析「蘋果、香蕉、橘子」三者的共同點。只需一個文字分析步驟，答案一句話即可。","分析蘋果、香蕉、橘子的共同點","水果"},
   new[]{"請建立背景任務：僅分析以下原始資料，列出最高分者。資料來源為本訊息的成績表：「小明 80 分，小華 90 分」。只用分析整理（analyze）一步，純文字回答。","分析「小明 80 分，小華 90 分」，列出最高分者。","小華"},
   new[]{"只根據指定的本班成績表，找出最高分者。尚未提供成績表。","根據指定的本班成績表找出最高分者。",""}
  };
  int failed=0;
  foreach(var test in cases){
   AgentTask task;
   if(test[2]!=""){
    var preview=await engine.Plan(test[0],null,false,false,settings.Model,ct);
    bool pure=preview.Steps.Count==1&&preview.Steps[0].Kind=="analyze";
    Console.WriteLine("{0} preview {1}",pure?"PASS":"FAIL",String.Join(",",preview.Steps.Select(x=>x.Kind)));
    if(!pure){failed++;continue;}
    task=preview;
   }else task=new AgentTask{Version=1,Id=Guid.NewGuid().ToString("N"),Created=DateTime.UtcNow,Goal=test[0],Model=settings.Model,Status="待核准",Steps=new System.Collections.Generic.List<AgentStep>{new AgentStep{Kind="analyze",Argument=test[1],Status="待執行"}}};
   task.UserReply="執行計畫";
   await engine.Run(task,review,null,ct);
   var run=LocalSundayRunStore.Read(task.RuntimeTaskId);
   string result=(task.Steps.Single().Result??"").Trim();
   bool ok=test[2]==""?run.State=="needs_input"&&!run.ResultVerified&&!String.IsNullOrWhiteSpace(task.Question):
    task.Status=="完成"&&run.State=="completed"&&run.ResultVerified&&(test==cases[0]?result==test[2]:result.Contains(test[2]));
   Console.WriteLine("{0} {1} {2} {3}",ok?"PASS":"FAIL",run.State,SecureFiles.Clip(result,120),SecureFiles.Clip(task.Question??"",120));
   if(!ok)failed++;
  }
  if(failed>0)throw new Exception("Text cases failed: "+failed);
 }
 static int Main(string[] args){
  try{using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10)))Run(args[0],timeout.Token).GetAwaiter().GetResult();return 0;}
  catch(Exception e){Console.WriteLine(e.Message);return 1;}
 }
}
