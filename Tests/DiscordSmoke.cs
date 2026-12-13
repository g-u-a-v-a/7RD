using System;
using System.Threading;
using WhaleDesk;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
class DiscordSmoke {
 static void Check(bool pass,string title){
  if(!pass)throw new Exception(title);
  Console.WriteLine("PASS "+title);
 }
 static void Main(string[] args){
  const string id="123456789012345678";
  const string other="123456789012345679",app="222222222222222222";
  if(args.Length==2&&args[0]=="verify"){
   var reopened=new DiscordStore(args[1]);
   var p=reopened.Load();
   Check(p.Token=="fixture-only"&&p.Automatic&&p.Owner==id&&p.Bot==app&&p.Remember,"second process decrypts profile");
   Check(reopened.LoadMemory(app,id).Notes.Single()=="fixture-note","second process remembers");
   return;
  }
  string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-"+Guid.NewGuid().ToString("N"));
  var store=new DiscordStore(dir);
  var fixture=new DiscordProfile{Token="fixture-only",Bot=app,Owner=id,Automatic=true,Remember=true};
  var memory=new DiscordMemory();
  Check(memory.Command("!記住 fixture-note",true).Contains("已記住"),"persistent note");
  for(int i=0;i<10;i++)memory.Append("question"+i,"reply");
  Check(memory.Turns.Count==6&&memory.Turns[0].Question=="question4","bounded conversation");
  store.Save(fixture,CancellationToken.None);
  store.SaveMemory(app,id,memory,CancellationToken.None);
  Check(Directory.GetFiles(dir).All(f=>!File.ReadAllText(f).Contains("fixture")),"no plaintext");
  using(var process=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"verify \""+dir+"\""){UseShellExecute=false})){
   process.WaitForExit();Check(process.ExitCode==0,"restart");
  }
  Check(store.LoadMemory(app,other).Notes.Count==0&&store.LoadMemory(other,id).Turns.Count==0,"owner and bot isolation");
  var context=new List<object>();
  store.LoadMemory(app,id).AddContext(context);
  Check(Storage.Json().Serialize(context).Contains("fixture-note")&&context.Count==13,"restored Qwen context");
  memory.Command("!清除",true);
  Check(memory.Turns.Count==0&&memory.Notes.Count==1,"clear conversation only");
  memory.Command("!忘記",true);
  store.SaveMemory(app,id,memory,CancellationToken.None);
  Check(store.LoadMemory(app,id).Notes.Count==0,"forget persists");
  fixture.Automatic=false;
  try{store.Save(fixture,new CancellationToken(true));throw new Exception("saved after stop");}catch(OperationCanceledException){}
  Check(store.Load().Automatic,"cancel preserves profile");
  store.Save(fixture,CancellationToken.None);
  Check(!store.Load().Automatic,"disable automatic login");
  store.Forget();
  Check(store.Load()==null,"forget login");
  Directory.Delete(dir,true);
  Check(!DiscordBot.ValidId("")&&!DiscordBot.ValidId("12345678901234567/")&&!DiscordBot.ValidId("000000000000000000"),"invalid IDs");
  var json=Storage.Json();
  var type=typeof(DiscordBot).GetNestedType("Packet",BindingFlags.NonPublic);
  var packet=json.Deserialize("{\"op\":0,\"t\":\"MESSAGE_CREATE\",\"s\":123,\"d\":{\"author\":{\"id\":\"123456789012345678\"},\"id\":\"222222222222222222\",\"channel_id\":\"333333333333333333\",\"content\":\"hello\",\"type\":0}}",type);
  var msg=json.ConvertToType<DiscordBot.Incoming>(type.GetProperty("d").GetValue(packet,null));
  Check(msg.Allowed(id),"DM event");
  Check(!msg.Allowed("")&&!msg.Allowed("123456789012345679"),"offline and other account");
  msg.guild_id=id;
  Check(!msg.Allowed(id),"guild");
  msg.guild_id=null;msg.author.bot=true;
  Check(!msg.Allowed(id),"bot");
  msg.author.bot=false;msg.webhook_id=id;
  Check(!msg.Allowed(id),"webhook");
  msg.webhook_id=null;msg.type=19;
  Check(msg.Allowed(id),"DM reply");
  var bot=new DiscordBot();
  var settings=new Settings();
  var promptMethod=typeof(DiscordBot).GetMethod("ChatPrompt",BindingFlags.NonPublic|BindingFlags.Instance);
  var dmPrompt=(string)promptMethod.Invoke(bot,null);
  Check(ContextBuilder.SystemPrompt.StartsWith(ContextBuilder.AssistantIdentity)&&dmPrompt.StartsWith(ContextBuilder.AssistantIdentity),"shared Sunday desktop identity");
  Check(dmPrompt.Contains("未開放遠端啟動遊戲")&&!dmPrompt.Contains("!任務")&&!dmPrompt.Contains("!記住"),"prompt follows inactive capabilities");
  var enabled=new DiscordBot();
  typeof(DiscordBot).GetField("tasksEnabled",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(enabled,true);
  Check(((string)promptMethod.Invoke(enabled,null)).Contains("!任務"),"prompt reflects enabled task tools");
  var now=DateTime.UtcNow;
  var snowflake=(((ulong)(now-new DateTime(2015,1,1,0,0,0,DateTimeKind.Utc)).TotalMilliseconds)<<22).ToString();
  Check(DiscordBot.Fresh(snowflake,now)&&!DiscordBot.Fresh(snowflake,now.AddSeconds(61))&&!DiscordBot.Fresh(snowflake,now.AddMinutes(-1)),"expiry and clock skew");
  Check(DiscordTasks.Match("!啟動 星穹鐵道").Id=="starrail"&&DiscordTasks.Match("啟動原神").Id=="genshin"&&DiscordTasks.Match("開啟絕區零").Id=="zzz","fixed game commands");
  Check(DiscordTasks.Match("!啟動 原神 /arg")==null&&DiscordTasks.Match("!啟動 cmd")==null,"no arbitrary commands");
  Check(DiscordTasks.Outcome("test",new ToolOutcome{Success=true,Text="private"}).Contains("未驗證"),"success alone is not evidence");
  foreach(string command in new[]{"打開絕區零","請幫我打開 絕區零。","！啟動　絕區零","! 開啟 絕區零"})
   Check(DiscordTasks.Match(command).Id=="zzz"&&bot.Answer(settings,command,CancellationToken.None).Result.Contains("未授權"),"guarded command "+command);
  foreach(string question in new[]{"！說明","! 說明","！　說明","你現在能幫我開電腦的程式嗎","能打開絕區零嗎？"})
   Check(DiscordBot.Control(question)&&DiscordTasks.Match(question)==null&&bot.Answer(settings,question,CancellationToken.None).Result.Contains("!狀態"),"direct capability reply "+question);
  foreach(string invalid in new[]{"不要打開絕區零","打開絕區零嗎","打開絕區零？","打開絕區零 並刪除","打開絕區零\n開啟原神","!桌面 打開絕區零"})
   Check(DiscordTasks.Match(invalid)==null,"reject ambiguous request "+invalid.Replace("\n"," "));
  Check(DiscordTasks.Readiness(new Settings{LocalToolsEnabled=false}).Contains("啟用本機工具"),"specific local tool diagnostic");
  Check(bot.Answer(settings,"！錯誤指令",CancellationToken.None).Result.Contains("!說明"),"unknown commands do not reach chat");
  var shared=new Conversation();
  shared.Messages.Add(new Message{Role="user",Text="ordinary"});
  shared.Messages.Add(new Message{Role="assistant",Text="private result",Source="tool"});
  shared.Messages.Add(new Message{Role="user",Text="password: fixture"});
  shared.Messages.Add(new Message{Role="assistant",Text="partial",Incomplete=true});
  var safeContext=new List<object>();
  ChatWindow.AddChatContext(safeContext,shared);
  Check(safeContext.Count==1&&json.Serialize(safeContext).Contains("ordinary"),"desktop context filtering");
  foreach(var cmd in new[]{"!任務","!啟動 原神","!停止 1234","!桌面 hello"})
   Check(bot.Answer(settings,cmd,CancellationToken.None).Result.StartsWith("未"),"no default permission "+cmd);
  var ct=CancellationToken.None;
  Check(bot.Answer(settings,new string('X',1401),ct).Result.Contains("1,400"),"length");
  Check(bot.Answer(settings,"!清除",ct).Result.Contains("清除"),"reset");
  if(Array.IndexOf(args,"gateway")>=0){
   using(var ws=new System.Net.WebSockets.ClientWebSocket())
   using(var limit=new CancellationTokenSource(10000)){
    ws.ConnectAsync(new Uri("wss://gateway.discord.gg/?v=10&encoding=json"),limit.Token).GetAwaiter().GetResult();
    var read=(System.Threading.Tasks.Task)typeof(DiscordBot).GetMethod("Receive",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{ws,limit.Token});
    read.GetAwaiter().GetResult();
    var hello=read.GetType().GetProperty("Result").GetValue(read,null);
    Check((int)type.GetProperty("op").GetValue(hello,null)==10,"live Discord Gateway Hello (no credentials)");
   }
  }
  if(Array.IndexOf(args,"live")<0)return;
  var status=bot.Answer(settings,"!狀態",ct).Result;
  Check(status.Contains("已列出"),"live LM Studio");
  var prior=(DiscordMemory)typeof(DiscordBot).GetField("memory",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(bot);
  prior.Append("你能做什麼？","我只是 Discord 機器人，只能管理伺服器。");
  var identity=bot.Answer(settings,"請用一句話自我介紹，你是誰，在哪裡運作？",ct).Result;
  Console.WriteLine("Identity: "+identity);
  Check(identity.Contains("Sunday")&&identity.Contains("助手")&&(identity.Contains("桌面")||identity.Contains("電腦")),"live Qwen identity after misleading history");
  var restored=new DiscordMemory();
  restored.Command("!記住 測試用代號為 LYNX2468",true);
  var prompt=new List<object>{new{role="system",content="使用已提供的背景回答。"}};
  restored.AddContext(prompt);
  prompt.Add(new{role="user",content="測試用代號是什麼？僅回答代號。"});
  Check(new LocalClient().DiscordReply(settings,prompt,new CancellationTokenSource(45000).Token).Result.Contains("LYNX2468"),"live Qwen note recall");
  var answer=bot.Answer(settings,"請只回答數字，二加三等於多少？",ct).Result;
  Check(answer.Contains("5"),"live Qwen");
 }
}
