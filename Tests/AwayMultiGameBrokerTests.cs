using System;using System.IO;using System.Linq;using System.Drawing;using System.Collections.Generic;using WhaleDesk;
class AwayMultiGameBrokerTests {
 static List<string> log=new List<string>();static void Check(bool ok,string text){if(!ok)throw new Exception(text);log.Add("PASS: "+text);}static void Reject(Action a,string text){try{a();}catch(IOException){Check(true,text);return;}throw new Exception("Accepted: "+text);}static AwayRequest R(string run,string game,string action){return new AwayRequest{RunId=run,GameId=game,Action=action};}
 static int Main(string[] a){try{Directory.CreateDirectory(a[0]);SecureFiles.Home=a[0];
  Check(AwayGames.All().Length==3&&AwayGames.Get("genshin").Arguments=="--game=hk4e_global"&&AwayGames.Get("starrail").Arguments=="--game=hkrpg_global","fixed profiles use the locally verified HoYoPlay game arguments");
  Reject(()=>AwayGames.Get("../genshin"),"profile IDs cannot be paths");Reject(()=>AwayGames.Get(""),"empty profile ID is not treated as legacy");Check(AwayGames.Get(null).Id=="zzz","only omitted game ID preserves the old ZZZ wire protocol");
  var c=AwayPolicy.DefaultConfig();AwayGames.ValidateGrants(c);Check(true,"new approval contains exactly three consistent fixed profiles");c.Games["genshin"].Path=c.Game;Reject(()=>AwayGames.ValidateGrants(c),"swapped executable path cannot grant another game's identity");
  c=AwayPolicy.DefaultConfig();c.Games["shell"]=new AwayGameGrant{Path=@"C:\Windows\System32\cmd.exe"};Reject(()=>AwayGames.ValidateGrants(c),"extra arbitrary executable grant is rejected");
  c=new AwayConfig{Game=AwayGames.Get("zzz").Path,GameHash="legacy"};AwayGames.ValidateGrants(c);Check(AwayGames.Grant(c,"zzz").Hash=="legacy","legacy approval still authorizes only its existing ZZZ target");Reject(()=>AwayGames.Grant(c,"genshin"),"legacy approval does not silently authorize Genshin");Reject(()=>AwayGames.Grant(c,"starrail"),"legacy approval does not silently authorize Star Rail");
  int launches=0,clicks=0;string visible="zzz",lastLaunch=null;var records=Path.Combine(a[0],"Runs");string id=Guid.NewGuid().ToString("N");
  Func<AwayEngine> make=()=>new AwayEngine(c,records,g=>AwayGames.Get(g),g=>g==visible?new AwayReply{Ok=true,State="game_window_observed",GameId=g,ProcessId=99}:null,g=>{launches++;lastLaunch=g;},()=>new AwayObservation{Created=DateTime.UtcNow,Token=Guid.NewGuid().ToString("N"),Picture=new Bitmap(1288,720)},(o,x,y)=>clicks++);
  using(var engine=make()){
   var start=engine.Handle(R(id,"genshin","start"));Check(start.State=="launcher_wait"&&start.GameId=="genshin"&&launches==1&&lastLaunch=="genshin","running ZZZ cannot satisfy or redirect a Genshin launch");
   var observation=engine.Handle(R(id,"genshin","observe"));Check(observation.GameId=="genshin","observation stays bound to the requested game");
   foreach(string action in new[]{"start","observe","status","cancel"})Check(engine.Handle(R(id,"starrail",action)).State=="game_mismatch","same run ID cannot switch game for "+action);
   var wrong=R(id,"starrail","click_start");wrong.Observation=observation.Observation;wrong.X=820;wrong.Y=880;Check(engine.Handle(wrong).State=="game_mismatch"&&clicks==0,"cross-game observation replay cannot click");
   Check(engine.Handle(R(Guid.NewGuid().ToString("N"),"starrail","start")).State=="busy"&&launches==1,"shared launcher serializes separate games before either can change the UI");
   var click=R(id,"genshin","click_start");click.Observation=observation.Observation;click.X=820;click.Y=880;Check(engine.Handle(click).State=="game_wait"&&clicks==1,"bound Genshin observation submits exactly one input");
   visible="starrail";Check(engine.Handle(R(id,"genshin","status")).State!="game_window_observed","another visible game never becomes target-game proof");visible="genshin";Check(engine.Handle(R(id,"genshin","status")).State=="game_window_observed","only the requested game's verifier completes the run");
  }
  using(var restart=make()){Check(restart.Handle(R(id,"starrail","status")).State=="game_mismatch","game binding survives broker restart");}
  string legacyId=Guid.NewGuid().ToString("N");SecureFiles.Save(Path.Combine(records,legacyId+".json"),new AwayJob{Id=legacyId,Started=true,Created=DateTime.UtcNow,State="launcher_wait"});using(var legacy=make()){Check(legacy.Handle(R(legacyId,"genshin","observe")).State=="game_mismatch","legacy durable receipts cannot be reused for newly authorized games");Check(legacy.Handle(R(legacyId,null,"cancel")).State=="cancelled","old ZZZ clients can still cancel their existing requests");}
 }catch(Exception e){log.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(a[1],log);return Environment.ExitCode;}
}
