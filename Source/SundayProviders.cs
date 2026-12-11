using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 public sealed class LocalSundayModel:ISundayModel {
  readonly LocalClient client;
  public LocalSundayModel(LocalClient client){this.client=client;}
  public Task<ModelReply> Plan(Settings s,Conversation c,object[] tools,Action<string,string> delta,CancellationToken token){return client.ReplyWithTools(s,c,tools,delta,token);}
  public Task<ModelReply> Continue(Settings s,Conversation c,ToolCall call,ToolOutcome outcome,object[] tools,Action<string,string> delta,CancellationToken token){return client.ReplyAfterTool(s,c,call,outcome,tools,delta,token);}
  public Task<ModelReply> Ground(Settings s,ToolOutcome outcome,Action<string,string> delta,CancellationToken token){return client.ReplyGrounded(s,outcome.KnowledgeQuestion,outcome.Knowledge,delta,token);}
  public Task<string> Ask(Settings s,ToolOutcome outcome,CancellationToken token){return client.TaskText(s,"根據本次工具結果，用一至三句繁體中文向使用者說明還缺什麼，並提出一個有用問題。找不到程式或檔案可詢問正確名稱或位置；已列出候選目標則請確認，不要再問已提供的路徑在哪。權限或服務錯誤要說實際原因，不得誤說路徑錯誤。不得聲稱已啟動、已記住或已完成尚未成功的操作。不要要求密碼或金鑰。",Storage.Json().Serialize(new{result=outcome.Text,pending=outcome.Help}),token);}
 }
 public sealed class LocalSundayTools:ISundayTools {
  readonly LocalTools tools;readonly ChatTaskService tasks;
  public LocalSundayTools(LocalTools tools,ChatTaskService tasks=null){this.tools=tools;this.tasks=tasks;}
  public object[] Offered(string text,bool pending){var offered=tasks==null||pending?ToolDefinitions.ForRequest(text,pending):ToolDefinitions.ForRequest(text,pending).Concat(ChatTaskService.Definitions()).ToArray();return pending?offered:offered.Concat(new[]{LaunchFlow.Definition()}).ToArray();}
  public async Task<ToolOutcome> Execute(ToolCall call,Conversation conversation,Message user,OperationHelp pending,CancellationToken token){
   token.ThrowIfCancellationRequested();if(tasks!=null&&ChatTaskService.Handles(call.Name))return await tasks.Execute(call,conversation,user,token);LocalTools.Validate(call);if(call.Name=="check_launch"){if(!tools.Enabled)throw new IOException("本機工具已停用。");return LaunchFlow.Recheck(conversation);}
   if(call.Name=="remember_app_alias")return await tools.TryRememberAppAlias(user,conversation.Messages,token)??new ToolOutcome{Text="沒有找到你明確提供的程式對照，請用「程式名稱就是別名」說明。"};
   if(call.Name=="resolve_help")return await tools.ResolveHelp(pending,user,token);
   if(call.Name=="open_file"||call.Name=="reveal_file"){
    string path=(string)LocalTools.Validate(call)["path"];
    if(user.Text.IndexOf(path,StringComparison.OrdinalIgnoreCase)<0&&!conversation.Messages.AsEnumerable().Reverse().Take(6).Any(m=>m.Source=="tool"&&m.Files!=null&&m.Files.Any(f=>String.Equals(f.Path,path,StringComparison.OrdinalIgnoreCase))))throw new IOException("沒有你指定或搜尋結果可核對的完整路徑，請先搜尋檔案。");
   }return await tools.Execute(call,token);
  }
  public Task Verify(ToolOutcome outcome,CancellationToken token){return tools.VerifyLaunch(outcome,token);}
 }
}
