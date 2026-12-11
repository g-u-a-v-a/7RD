using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WhaleDesk;
class SundayTaskEngineLive {
 static async Task Run(string root){
  SecureFiles.Home=Path.GetFullPath(root);Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);string model="";
  using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4))){
   using(var connection=new CodexConnection()){
    await connection.Start(timeout.Token);var account=await connection.Call("account/read",new{refreshToken=true},timeout.Token);
    if(CodexJson.Text(CodexJson.Get(account,"account"),"type")!="chatgpt")throw new Exception("Sunday Codex login is not ready; no inference sent.");
    var available=CodexJson.Array(CodexJson.Get(await connection.Call("model/list",new{limit=100},timeout.Token),"data")).Select(x=>CodexJson.Text(x,"model")).ToList();
    model=available.FirstOrDefault(x=>x=="gpt-6.2-sol")??available.FirstOrDefault();if(String.IsNullOrEmpty(model))throw new Exception("No model available.");Console.WriteLine("Authenticated; selected model: "+model);
   }
   var request=new SundayTaskRequest{Model=model,Develop=true,Question="這是 Sunday 委派引擎的隔離驗證。請在目前工作資料夾建立 result.txt，內容只有整數 5（2+3 的答案），然後讀回檔案核對。不要存取其他資料夾或連網，不要修改其他檔案。最後用繁體中文簡短回報實際完成的操作。",Draft="測試資料全部由開發者建立，不含使用者檔案。"};
   var result=await new SundayTaskEngine(new LocalSundayRunStore()).Run(new CodexTaskExecutor((review,token)=>Task.FromResult(review.Kind=="cloud"&&review.Code.Contains("result.txt"))),request,e=>{if(e.Kind=="state")Console.WriteLine(e.Run.State+": "+e.Text);},timeout.Token);
   if(result.Run.State!="completed"||!result.Run.ResultVerified)throw new Exception(result.Run.Notice);
   var file=result.Result.Files.Single(x=>x.Name=="result.txt");var native=CodexTasks.List().Single(x=>x.Id==result.Run.ExecutorTaskId);
   if(CodexTasks.ReadResult(native,file).Trim()!="5")throw new Exception("Generated result.txt differs from the expected result.");
   SecureFiles.Save(Path.Combine(SecureFiles.Home,"live-verification.json"),new{runtimeTask=result.Run.Id,providerTask=result.Run.ExecutorTaskId,model=model,verified=true,result="5",hash=file.Sha256,thread=native.ThreadId,turn=native.TurnId});
   Console.WriteLine("PASS: real Codex created a scoped result file; core verified turn identity, artifact hash and exact contents");
  }
 }
 static int Main(string[] args){try{Run(args[0]).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine("FAIL: "+e.Message);return 1;}}
}
