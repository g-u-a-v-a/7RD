using System;
namespace WhaleDesk {
 // Only a typed status may cross this boundary. No titles, user strings or conversation IDs.
 internal static class DiscordConversation {
  internal const string Fact="桌面任務已完成";
  internal static string Status(TaskOutcome outcome){
   switch(outcome){
    case TaskOutcome.Completed:return Fact;
    case TaskOutcome.Blocked:return "桌面任務受阻";
    case TaskOutcome.Failed:return "桌面任務失敗";
    case TaskOutcome.NeedsDecision:return "桌面任務需用戶決策";
    default:return null;
   }
  }
  internal static bool Fixed(string text,string background){
   return text!=null&&text==background&&(text==Fact||text==Status(TaskOutcome.Blocked)||
    text==Status(TaskOutcome.Failed)||text==Status(TaskOutcome.NeedsDecision));
  }
  internal static string Input(bool authorized,TaskOutcome outcome,bool notified,bool local){
   var fact=Status(outcome);
   return authorized&&fact!=null&&!notified&&local?ConversationText.Input(fact):null;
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
  internal bool SourceCompleted(string id,bool? bound){
   return SourceOutcome(id,TaskOutcome.Completed,bound);
  }
  internal bool SourceOutcome(string id,TaskOutcome outcome,bool? bound){
   if(outcome==TaskOutcome.Incomplete)return false;
   var result=!bound.HasValue?TraceReason.source_unknown:bound.Value?TraceReason.source_bound:TraceReason.source_unbound;
   ProactiveDiagnostics.Write(TraceEvent.task_binding,result);
   return bound==false?TaskEvent(id,outcome):Clock.Reject(result);
  }
  // Desktop dispatcher only. Observe the original key after admission, never the remote branch.
  internal MoodSession Mood;
  internal bool TaskCompleted(string id){
   return TaskEvent(id,TaskOutcome.Completed);
  }
  bool TaskEvent(string id,TaskOutcome outcome){
   var candidate=ConversationItem.FromTask(id,outcome);
   if(candidate==null)return Clock.Reject(TraceReason.invalid_source);
   if(!DiscordTasks){
    var accepted=Offer(candidate);
    if(accepted&&outcome==TaskOutcome.Completed&&Mood!=null&&Mood.Enabled)Mood.Complete(candidate.Key);
    return accepted;
   }
   TraceReason issue;long grant,number;
   var session=Remote.GetBound(out issue,out grant,out number);
   if(session==null)return Clock.Reject(issue,number);
   candidate.Route=session;candidate.Authorization=grant;
   return Offer(candidate);
  }
  bool RouteValid(ConversationItem source){
   return !closed&&!broken&&Enabled&&Tasks&&DiscordTasks&&Clock.Last.Enabled&&
    !SafetyPolicy.StopToken.IsCancellationRequested&&Remote.Matches(source.Route,source.Authorization);
  }
  void TickRemote(ConversationItem source){
   if(!RouteValid(source)){
    Cancel();Remote.Revoke();
    if(generation==null){Drop(TraceReason.route_invalid);Remote.Recheck();}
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
   var issue=Readiness(true);
   if(issue!=TraceReason.none){Drop(issue);Status="Discord 冷卻或配額限制";return;}
   if(p.Permit>0)Start(p);else Status=p.Reason;
  }
 }
}
