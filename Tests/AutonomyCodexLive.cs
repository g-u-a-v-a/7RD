using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using WhaleDesk;
class AutonomyCodexLive {
 static async Task Run(string root){SecureFiles.Home=root;Storage.Root=Path.Combine(root,"Data");Directory.CreateDirectory(Storage.Root);var settings=new Settings{Model="qwen3.5-9b-q4",AutoStartModel=false,ExtraApps=new List<string>(),SearchFolders=new List<string>()};string model;
  using(var limit=new CancellationTokenSource(TimeSpan.FromMinutes(4))){var token=limit.Token;using(var connection=new CodexConnection()){await connection.Start(token);var account=await connection.Call("account/read",new{refreshToken=true},token);if(CodexJson.Text(CodexJson.Get(account,"account"),"type")!="chatgpt")throw new IOException("No authenticated Codex account; nothing sent");var list=CodexJson.Array(CodexJson.Get(await connection.Call("model/list",new{limit=100},token),"data")).Select(x=>CodexJson.Text(x,"model")).ToList();model=list.FirstOrDefault(x=>x=="gpt-6.2-sol")??list.First();}
   const string question="Sunday 核心整合驗證：2+3 等於多少？請只回覆阿拉伯數字 5。";
   var task=new AgentTask{Version=1,Id=Guid.NewGuid().ToString("N"),Goal="透過 Codex 計算 2+3，回覆數字 5。",Model=settings.Model,AllowCodex=true,CodexModel=model,Status="待核准",Created=DateTime.UtcNow,Steps=new List<AgentStep>{new AgentStep{Kind="codex_analyze",Argument=question,Path="",Status="待執行"}}};
   Func<ActionReview,CancellationToken,Task<bool>> reviewer=(r,t)=>Task.FromResult(r.Title=="執行多步驟任務"||(r.Kind=="cloud"&&r.Code.Contains(question)));
   var brain=new LocalTaskBrain(settings);await new AutonomousTasks(brain,new AgentActions(brain,reviewer,settings)).Run(task,reviewer,()=>Console.WriteLine(task.Status+" / "+task.Steps[0].Status),token);
   if(task.Status!="完成"||!task.Steps[0].Verified)throw new IOException(task.Question);var child=LocalSundayRunStore.Read(task.Steps[0].EvidenceId);var native=CodexTasks.List().Single(x=>x.Id==child.ExecutorTaskId);
   if(!child.ResultVerified||native.Answer.Trim()!="5"||native.Files.Count!=0)throw new IOException("Unexpected scoped analysis result");
   SecureFiles.Save(Path.Combine(root,"live-verification.json"),new{autonomousTask=task.Id,autonomousRun=task.RuntimeTaskId,delegateRun=child.Id,nativeTask=native.Id,model=model,localModel=settings.Model,result=native.Answer,verified=true});Console.WriteLine("PASS: actual Qwen gate -> autonomous task -> optional Codex -> verified result -> Qwen goal check; no user files attached");
  }
 }
 static int Main(string[] args){try{Run(args[0]).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine("FAIL: "+e.Message);return 1;}}
}
