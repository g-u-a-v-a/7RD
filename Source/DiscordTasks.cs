using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace WhaleDesk {
 public sealed class DiscordTasks {
  readonly ChatTaskService service;
  public DiscordTasks(ChatTaskService tasks){service=tasks;}

  // Only fixed labels, generated identifiers and counters may leave the desktop.
  static readonly string[] States={"待核准","排隊中","執行中","等待補充","已停止","完成","未完成","中斷，需確認後繼續"};
  internal string Summary(AgentTask task){
   Guid parsed;
   if(task.Id==null||task.Id.Length!=32||!Guid.TryParseExact(task.Id,"N",out parsed))throw new InvalidDataException();
   string state=States.Contains(task.Status)?task.Status:"狀態未確認";
   if((state=="排隊中"||state=="執行中")&&!service.IsRunning(task.Id))state="沒有執行中的工作，請在桌面確認";
   string run=service.ActiveRun(task.Id);
   return task.Id+" · "+state+" · 已驗證 "+task.Steps.Count(s=>s.Verified)+"/"+task.Steps.Count+(run==null?"":"\n停止此輪：!停止 "+run);
  }
  readonly object gate=new object();
  CancellationTokenSource gameStop;
  string gameRun="",gameState="目前沒有 Discord 遊戲流程。";
  public string GameState {get{lock(gate)return gameState;}}
  public static string Normalize(string text){
   text=(text??"").Trim();
   if(text.Length==0||(text[0]!='!'&&text[0]!='！'))return text;
   return "!"+text.Substring(1).TrimStart(' ','\t','　');
  }
  public static AwayGame Match(string command){
   // Match the whole request. A question, a negation or extra arguments cannot launch a game.
   var match=Regex.Match(Normalize(command),@"\A!?(?:請)?(?:幫我)?(?:啟動|開啟|打開)[ \t　]*([^ \t　\r\n！!。]+)[！!。]?\z");
   if(!match.Success)return null;
   string name=match.Groups[1].Value;
   return AwayGames.All().FirstOrDefault(game=>AwayGames.Names(game.Id).Contains(name));
  }
  public static string Readiness(Settings settings){
   if(!settings.LocalToolsEnabled)return "請在 Sunday「工具」勾選「啟用本機工具」。";
   if(!AwayFlow.Settings().Enabled)return "請在 Sunday「工具 → 無人值守」按「啟用流程」。";
   return null;
  }
  public string Stop(string command,bool allowTasks){
   Guid id;
   if(!command.StartsWith("!停止 ",StringComparison.Ordinal)||!Guid.TryParseExact(command.Substring(4).Trim(),"N",out id))
    return "請先用 !任務 或 !遊戲 取得本次執行的停止指令。";
   string run=id.ToString("N");
   lock(gate){
    if(gameStop!=null&&gameRun==run&&!gameStop.IsCancellationRequested){
     gameStop.Cancel();return "已要求停止後續啟動流程，不會關閉已開啟的遊戲。";
    }
   }
   return allowTasks&&service.StopRun(run)?"已送出停止要求，請用 !任務 確認。":"找不到執行中的這一輪任務，未操作其他工作。";
  }
  public static string Outcome(string name,ToolOutcome result){
   var e=result==null?null:result.LaunchEvidence;
   if(e!=null&&e.State=="game_window_observed"&&e.GameProcessId>0)return name+"：已觀察到遊戲視窗，尚未確認登入。";
   if(e!=null&&e.State=="user_cancelled")return name+"：已停止後續操作，不會關閉已開啟的遊戲。";
   return name+"：未驗證遊戲視窗，請在桌面檢查授權與啟動器。";
  }
  public async Task<string> Launch(Settings settings,AwayGame game,CancellationToken token){
   SafetyPolicy.Demand("launch",ActionOrigin.LocalModel);
   string issue=Readiness(settings);
   if(issue!=null)return "未啟動遊戲。"+issue;
   using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token,SafetyPolicy.StopToken)){
    lock(gate){
     if(gameStop!=null)return "已有遊戲流程，未重複啟動。";
     gameStop=stop;gameRun=Guid.NewGuid().ToString("N");
     gameState=game.Name+"：核對中。停止此輪：!停止 "+gameRun;
    }
    string result=game.Name+"：無法確認本機授權，請在桌面檢查。";
    try{
     AwayTransport.CheckTask(game.Id);
     stop.Token.ThrowIfCancellationRequested();
     var app=new AppEntry{Id=game.Id,Name=game.Name,Arguments=game.Arguments,
      Path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"HoYoPlay","launcher.exe")};
     result=Outcome(game.Name,await AwayFlow.Run(settings,app,stop.Token));
    }catch(OperationCanceledException){result=game.Name+"：已停止後續流程。";}
    catch(Exception){}
    finally{lock(gate){gameStop=null;gameState=result;}}
    return result;
   }
  }
  public string Query(string command,CancellationToken token){
   token.ThrowIfCancellationRequested();
   SafetyPolicy.Demand("read",ActionOrigin.UserInterface);
   if(command!="!任務"){
    Guid id;
    if(!command.StartsWith("!任務 ",StringComparison.Ordinal)||!Guid.TryParseExact(command.Substring(4).Trim(),"N",out id))
     return "請輸入 !任務 或 !任務 完整任務ID。";
    try{return Summary(AutonomousTasks.Read(id.ToString("N")));}
    catch(Exception){return "找不到此背景任務，或紀錄無法核對。";}
   }
   var lines=new List<string>();
   var seen=new HashSet<string>();
   var active=service.ActiveIds();
   IEnumerable<string> recent=Enumerable.Empty<string>();
   if(Directory.Exists(AutonomousTasks.Root)){
    SecureFiles.NoLinks(AutonomousTasks.Root);
    recent=Directory.EnumerateFiles(AutonomousTasks.Root,"*.json").OrderByDescending(File.GetLastWriteTimeUtc)
     .Take(20).Select(Path.GetFileNameWithoutExtension);
   }
   foreach(string id in active.Concat(recent)){
    token.ThrowIfCancellationRequested();
    if(!seen.Add(id))continue;
    try{lines.Add(Summary(AutonomousTasks.Read(id)));}
    catch(Exception){continue;}
    if(lines.Count>=8)break;
   }
   return lines.Count==0?"目前沒有可核對的背景任務。":"背景任務（執行中優先，最多 8 筆）\n"+String.Join("\n",lines);
  }
 }
}
