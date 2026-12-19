using System;
namespace WhaleDesk {
 // Only a typed status may cross this boundary. No titles, user strings or conversation IDs.
 internal static class DiscordConversation {
  internal const string Fact="桌面任務已完成";
  internal static string Input(bool authorized,bool finished,bool notified,bool local){
   return authorized&&finished&&!notified&&local?ConversationText.Input(Fact):null;
  }
  internal static bool Safe(string text){
   return !ConversationText.Block(text)&&!System.Text.RegularExpressions.Regex.IsMatch(text,@"[0-9０-９]|日記|記憶|聊天紀錄|私訊|提醒我|提醒你");
  }
 }
}
namespace WhaleDesk {
 internal sealed partial class DesktopConversation {
  internal SpeechGate Remote {get;private set;}
  internal volatile bool DiscordTasks;
  internal Action DiscordReminder;
  int remoteNotices;
  internal void ConnectRemote(SpeechGate gate){
   if(Remote!=null||!gate.HasDiscord)throw new InvalidOperationException();
   Remote=gate;
   gate.GeneratedOutcome=result=>{
    if(result=="approved")displayedSource=null;
    Outcome(result);
   };
   gate.Changed+=Signal;
  }
  internal bool TaskCompleted(string id){
   if(!DiscordTasks)return Offer(ConversationItem.TaskDone(id,"完成",false));
   var session=Remote.Bound;
   if(session==null||String.IsNullOrWhiteSpace(id))return false;
   return Offer(new ConversationItem{Key="T"+id,Kind="任務",Route=session});
  }
  bool RouteValid(ConversationItem source){
   return !closed&&!broken&&Enabled&&Tasks&&DiscordTasks&&Clock.Last.Enabled&&
    !SafetyPolicy.StopToken.IsCancellationRequested&&Remote.Bound==source.Route&&source.Route.Active;
  }
  void TickRemote(ConversationItem source){
   if(!RouteValid(source)){
    Cancel();Remote.Revoke();
    if(generation==null){Drop();Remote.Recheck();}
    Status="Discord 工作階段或授權已撤銷";return;
   }
   if(Remote.Sending)return;
   var p=Clock.Last;
   if(Remote.Pending!=null){
    if(p.Candidate!=source.Id){Remote.Revoke();return;}
    if(remoteNotices!=Remote.Notifications){
     remoteNotices=Remote.Notifications;
     if(DiscordReminder!=null)DiscordReminder();
    }
    Status="Discord · 待審 1 則";return;
   }
   if(generation!=null){if(p.Candidate!=source.Id)Cancel();return;}
   if(p.Candidate!=source.Id){item=null;Status=Remote.Status;return;}
   if(!Ready(true)){Drop();Status="Discord 冷卻或配額限制";return;}
   if(p.Permit>0)Start(p);else Status=p.Reason;
  }
 }
}
