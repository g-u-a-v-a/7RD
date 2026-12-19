using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 // Preserve the previous public signatures for callers compiled against older builds.
 // No handler may access current, the dispatcher, storage, or the memory observer.
 public partial class ChatWindow {
  public string DiscordConversation {get{return null;}}
  public string BindDiscord(){throw new InvalidOperationException("桌面同步已停用");}
  public static void AddChatContext(List<object> context,Conversation chat){}
  public Task<string> DiscordContext(string id,string text,List<object> context,CancellationToken ct){
   throw new InvalidOperationException("桌面同步已停用");
  }
  public Task DiscordAppend(string id,string last,string question,string answer,CancellationToken ct){
   throw new InvalidOperationException("桌面同步已停用");
  }
  public Task<string> DiscordDraft(string id,string text,CancellationToken ct){
   return Task.FromResult("未開放桌面同步");
  }
 }
}
