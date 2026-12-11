using System;using System.IO;using System.Linq;using System.Diagnostics;using System.Collections.Generic;using System.IO.Pipes;using System.Security.Principal;using System.Security.AccessControl;using System.Threading;
namespace WhaleDesk {
 public class AwayJob {public string Id,State,GameId;public bool Started,Clicked,Cancelled;public DateTime Created;}
 public sealed class AwayEngine:IDisposable {
  readonly AwayConfig config;readonly string records;readonly Action<string> validate;readonly Func<string,AwayReply> game;readonly Action<string> launch;readonly Func<AwayObservation> capture;readonly Action<AwayObservation,int,int> click;readonly Dictionary<string,AwayObservation> observations=new Dictionary<string,AwayObservation>();
  public AwayEngine(AwayConfig config,string records,Action validate,Func<AwayReply> game,Action launch,Func<AwayObservation> capture,Action<AwayObservation,int,int> click):this(config,records,id=>validate(),id=>game(),id=>launch(),capture,click){}
  public AwayEngine(AwayConfig config,string records,Action<string> validate,Func<string,AwayReply> game,Action<string> launch,Func<AwayObservation> capture,Action<AwayObservation,int,int> click){this.config=config;this.records=records;this.validate=validate;this.game=game;this.launch=launch;this.capture=capture;this.click=click;}
  public AwayReply Handle(AwayRequest r){AwayPolicy.ValidateRequest(r);var id=AwayGames.Id(r.GameId);var reply=HandleCore(r,id);reply.GameId=id;return reply;}
  AwayReply HandleCore(AwayRequest r,string gameId){string file=SecureFiles.Inside(records,r.RunId+".json");var job=File.Exists(file)?SecureFiles.Load<AwayJob>(file,16384):null;
   if(job!=null&&AwayGames.Id(job.GameId)!=gameId)return new AwayReply{State="game_mismatch",Text="此請求已綁定另一款遊戲，不可改用或取消。"};
   if(r.Action=="cancel"){if(job!=null){job.Cancelled=true;job.State="cancelled";SecureFiles.Save(file,job);}Clear(r.RunId);return new AwayReply{Ok=true,State="cancelled",Text="後續步驟已取消；沒有關閉已啟動的遊戲。"};}
   validate(gameId);if(job!=null&&job.Cancelled)return new AwayReply{State="cancelled",Text="此流程已取消，不會繼續。"};if(job!=null&&(DateTime.UtcNow-job.Created).TotalMinutes>10)return new AwayReply{State="expired",Text="此流程已逾時，不會重播。"};
   var seen=game(gameId);if(seen!=null){if(AwayGames.Id(seen.GameId)!=gameId)throw new IOException("遊戲驗證器回傳了其他遊戲，未視為成功。");if(job!=null){job.State="completed";SecureFiles.Save(file,job);}Clear(r.RunId);return seen;}
   if(r.Action=="start"){
    if(job!=null)return new AwayReply{Ok=true,State=job.Clicked?"game_wait":"already_requested",Text="沿用原請求，不重複啟動。"};
    if(Directory.Exists(records)&&Directory.GetFiles(records,"*.json").Any(p=>{var other=SecureFiles.Load<AwayJob>(p,16384);return other!=null&&!other.Cancelled&&other.State!="completed"&&(DateTime.UtcNow-other.Created).TotalMinutes<5;}))return new AwayReply{State="busy",Text="有其他遊戲流程尚在執行，未重複啟動。"};
    job=new AwayJob{Id=r.RunId,GameId=gameId,Started=true,Created=DateTime.UtcNow,State="launch_requested"};SecureFiles.Save(file,job);launch(gameId);job.State="launcher_wait";SecureFiles.Save(file,job);return new AwayReply{Ok=true,State=job.State,Text="已呼叫「"+AwayGames.Get(gameId).Name+"」的預先授權啟動流程，尚未確認遊戲。"};
   }
   if(job==null)return new AwayReply{State="missing_request",Text="沒有可接續的啟動請求。"};
   if(r.Action=="status")return new AwayReply{Ok=true,State=job.State,Text="尚未觀察到指定遊戲視窗。"};
   if(r.Action=="observe"){if(job.Clicked)return new AwayReply{Ok=true,State="game_wait",Text="開始按鈕已送出一次；等待遊戲，不重複點擊。"};Clear(r.RunId);var o=capture();if(o==null)return new AwayReply{Ok=true,State="launcher_wait",Text="啟動器視窗尚未出現，等待後重新觀察；沒有重複啟動。"};observations.Add(r.RunId,o);return new AwayReply{Ok=true,State="observed",Text="最新啟動器畫面，只供本機模型判斷。",Observation=o.Token,Image=AwayNative.Png(o),Width=o.Picture.Width,Height=o.Picture.Height};}
   if(r.Action=="click_start"){AwayObservation o;if(job.Clicked||!observations.TryGetValue(r.RunId,out o)||o.Token!=r.Observation)return new AwayReply{State="stale_observation",Text="畫面識別不符或已操作，沒有點擊。"};if((DateTime.UtcNow-o.Created).TotalSeconds>120){Clear(r.RunId);return new AwayReply{State="stale_observation",Text="畫面已逾時，沒有點擊。"};}
    job.Clicked=true;job.State="click_submitted";SecureFiles.Save(file,job);try{click(o,r.X,r.Y);}finally{Clear(r.RunId);}return new AwayReply{Ok=true,State="game_wait",Text="已送出一次開始遊戲操作；仍需核對遊戲視窗。"};
   }throw new IOException("未支援的操作。");
  }
  void Clear(string id){AwayObservation o;if(observations.TryGetValue(id,out o)){o.Dispose();observations.Remove(id);}}
  public void Dispose(){foreach(var o in observations.Values)o.Dispose();observations.Clear();}
 }
 public static class AwayBroker {
  static AwayObservation Observe(AwayConfig c){foreach(string path in c.UiPrograms.Keys){try{var o=AwayNative.Capture(path);o.SourcePath=path;return o;}catch(AwayWindowPendingException){}}return null;}
  static void Click(AwayConfig c,AwayObservation o,int x,int y){if(!c.UiPrograms.ContainsKey(o.SourcePath??""))throw new IOException("畫面程序不在本次固定授權內。");AwayNative.Click(o.SourcePath,o,x,y);}
  public static AwayReply Game(AwayConfig c,string gameId="zzz"){var profile=AwayGames.Get(gameId);var grant=AwayGames.Grant(c,gameId);using(var p=AwayNative.Find(grant.Path,true)){return p==null?null:new AwayReply{Ok=true,State="game_window_observed",GameId=profile.Id,Text="已觀察到設定路徑的「"+profile.Name+"」遊戲視窗；不代表已登入或載入主畫面。",ProcessId=p.Id,StartedUtc=p.StartTime.ToUniversalTime()};}}
  public static void Serve(){AwayPolicy.CheckProtectedPath(AwayPolicy.ConfigFile);AwayPolicy.CheckProtectedPath(AwayPolicy.Executable);var c=SecureFiles.Load<AwayConfig>(AwayPolicy.ConfigFile,16384);AwayNative.Dpi();using(var mutex=new Mutex(false,"Local\\SundayApproved-"+SecureFiles.HashText(c.Sid).Substring(0,20))){if(!mutex.WaitOne(0))return;try{
   using(var engine=new AwayEngine(c,Path.Combine(AwayPolicy.InstallRoot,"Runs"),id=>{AwayPolicy.Validate(c,true,id);AwayNative.RequireDesktop();},id=>Game(c,id),id=>AwayProcess.Launch(c,id),()=>Observe(c),(o,x,y)=>Click(c,o,x,y))){
    DateTime deadline=DateTime.UtcNow.AddMinutes(15);while(DateTime.UtcNow<deadline){var acl=new PipeSecurity();acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(c.Sid),PipeAccessRights.ReadWrite,AccessControlType.Allow));acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),PipeAccessRights.FullControl,AccessControlType.Allow));acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
     using(var pipe=new NamedPipeServerStream(AwayPolicy.PipeName(c.Sid),PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,acl)){var wait=pipe.BeginWaitForConnection(null,null);if(!wait.AsyncWaitHandle.WaitOne(90000))break;pipe.EndWaitForConnection(wait);using(var timeout=new Timer(s=>{try{pipe.Dispose();}catch{}},null,30000,Timeout.Infinite)){AwayReply reply;try{string sid="";pipe.RunAsClient(()=>sid=WindowsIdentity.GetCurrent().User.Value);if(sid!=c.Sid)throw new UnauthorizedAccessException("來源帳戶不符。");string raw=AwayPolicy.ReadFrame(pipe);if(raw.Length>2048)throw new IOException("請求過長。");var map=SecureFiles.Json().Deserialize<Dictionary<string,object>>(raw);if(map==null||map.Keys.Any(k=>!new[]{"Action","RunId","Observation","X","Y","GameId"}.Contains(k)))throw new IOException("請求包含未允許欄位。");reply=engine.Handle(SecureFiles.Json().Deserialize<AwayRequest>(raw));}catch(Exception e){reply=new AwayReply{State="blocked",Text=e.Message};}try{AwayPolicy.WriteFrame(pipe,SecureFiles.Json().Serialize(reply));}catch(IOException){}catch(ObjectDisposedException){}}
     }
    }
   }
  }finally{mutex.ReleaseMutex();}}}
 }
}
