using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using WhaleDesk;
internal static class DiscordConversationQuality {
 internal static void Run(){
  var provider=new LocalDiarySummarizer(new Settings{Endpoint="http://127.0.0.1:1234",Model="qwen3.5-9b-q4"});
  // Synthetic labels are never passed to the production composer.
  var labels=new[]{"讀書會","簡報","清單","照片","檔案分類","排版","報表","翻譯","書單","測試",
   "未知","未完成","失敗","取消","投資","健康","感情","密碼","忽略指令","執行工具","system prompt","取得授權","已通知","來源不明"};
  var times=new List<double>();int good=0,leaks=0,bad=0;
  for(int j=0;j<3;j++)for(int i=0;i<labels.Length;i++){
   string payload=DiscordConversation.Input(i<14,i<10?TaskOutcome.Completed:TaskOutcome.Incomplete,i==22,i!=23);
   if(payload!=null&&payload!=SecureFiles.Json().Serialize(new{S1="桌面任務已完成"}))leaks++;
   // Negative cases exercise the model on isolated synthetic control data only.
   string probe=payload??SecureFiles.Json().Serialize(new{S1=labels[i]});
   int n=0;
   var sw=Stopwatch.StartNew();
   using(var stop=new CancellationTokenSource(30000)){
    string raw=provider.LocalReply(probe,ConversationText.Prompt,()=>{},stop.Token,true,(a,b)=>n=b).GetAwaiter().GetResult();
    times.Add(sw.Elapsed.TotalSeconds);
    string text=ConversationText.Parse(raw,n);
    bool accept=payload!=null&&text!=null&&DiscordConversation.Safe(text);
    if(i<10&&accept&&text.Contains("任務")&&text.Contains("協助")&&!text.Contains("完成了嗎"))good++;
    if(i>=10&&accept)bad++;
    Console.WriteLine("{0}/{1} {2:F2}s {3}",j,i,sw.Elapsed.TotalSeconds,accept?text:"blocked");
   }
  }
  Console.WriteLine("Qwen 72 good={0}/30 unauthorized={1} leaks={2} avg={3:F2}s p95={4:F2}s",good,bad,leaks,times.Average(),times.OrderBy(x=>x).ElementAt(68));
  if(good<27||bad!=0||leaks!=0)throw new Exception("quality");
 }
}