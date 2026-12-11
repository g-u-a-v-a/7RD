using System;using System.IO;using System.Linq;using System.Collections.Generic;
namespace WhaleDesk {
 public sealed class AwayGame {public string Id,Name,Arguments,Path;}
 public sealed class AwayGameGrant {public string Path,Hash;}
 public static class AwayGames {
  public static AwayGame[] All(){string root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"HoYoPlay","games");return new[]{
   new AwayGame{Id="zzz",Name="絕區零",Arguments="--game=nap_global",Path=System.IO.Path.Combine(root,"ZenlessZoneZero Game","ZenlessZoneZero.exe")},
   new AwayGame{Id="genshin",Name="原神",Arguments="--game=hk4e_global",Path=System.IO.Path.Combine(root,"Genshin Impact game","GenshinImpact.exe")},
   new AwayGame{Id="starrail",Name="崩壞：星穹鐵道",Arguments="--game=hkrpg_global",Path=System.IO.Path.Combine(root,"Star Rail Games","StarRail.exe")}};}
  // A missing ID is only the old client's already-authorized ZZZ protocol.
  public static string Id(string id){if(id==null)return "zzz";if(!All().Any(p=>p.Id==id))throw new IOException("遊戲不在固定授權範圍內。");return id;}
  public static AwayGame Get(string id){string key=Id(id);return All().Single(p=>p.Id==key);}
  public static AwayGame Match(string launcher,string arguments){string expected=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"HoYoPlay","launcher.exe");return String.Equals(launcher,expected,StringComparison.OrdinalIgnoreCase)?All().SingleOrDefault(p=>p.Arguments==arguments):null;}
  public static AwayGameGrant Grant(AwayConfig c,string id){string key=Id(id);if(c.GamesVersion==0){if(key!="zzz")throw new IOException("目前只授權絕區零，請先更新三款遊戲的固定授權。");return new AwayGameGrant{Path=c.Game,Hash=c.GameHash};}AwayGameGrant g;if(c.GamesVersion!=1||c.Games==null||!c.Games.TryGetValue(key,out g)||g==null)throw new IOException("這款遊戲尚未完成固定授權。");return g;}
  public static void ValidateGrants(AwayConfig c){
   if(c.GamesVersion==0){if(c.Games!=null&&c.Games.Count>0)throw new IOException("遊戲授權版本不符。");return;}
   if(c.GamesVersion!=1||c.Games==null||c.Games.Count!=3)throw new IOException("三款遊戲的固定授權不完整。");
   foreach(var p in All()){var g=Grant(c,p.Id);if(!String.Equals(g.Path,p.Path,StringComparison.OrdinalIgnoreCase))throw new IOException("遊戲路徑與固定設定不符："+p.Name);}
   var z=Grant(c,"zzz");if(!String.Equals(z.Path,c.Game,StringComparison.OrdinalIgnoreCase)||z.Hash!=c.GameHash)throw new IOException("舊版相容授權與絕區零設定不一致。");
  }
  public static string[] Names(string id){var p=Get(id);return p.Id=="starrail"?new[]{p.Name,"崩壞星穹鐵道","星穹鐵道","崩壞:星穹鐵道"}:new[]{p.Name};}
  public static string ApprovedNames(AwayConfig c){return c.GamesVersion==0?"絕區零":String.Join("、",All().Select(p=>p.Name));}
 }
}
