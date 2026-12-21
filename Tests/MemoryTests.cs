using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using WhaleDesk;

class MemoryTests {
 static List<string> report=new List<string>();
 static void Check(bool yes,string label){if(!yes)throw new Exception(label);report.Add("PASS: "+label);}
 static Message User(string text){return new Message{Role="user",Text=text};}
 static string Json(string key,string quote){return Storage.Json().Serialize(new{items=new[]{new{key=key,quote=quote}}});}
 static void Rejected(Action action,string label){bool bad=false;try{action();}catch{bad=true;}Check(bad,label);}
 static void Main(string[] args){try{Run(args[1],args.Length>2&&args[2]=="--live").GetAwaiter().GetResult();}catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],report,Encoding.UTF8);}
 class Waiting:IMemoryExtractor {
  public bool Started,Cancelled;public async Task<List<MemoryFact>> Extract(Settings s,string text,CancellationToken token){Started=true;try{await Task.Delay(60000,token);}catch(OperationCanceledException){Cancelled=true;throw;}return new List<MemoryFact>();}
 }
 static async Task Run(string directory,bool live){
  Storage.Root=Path.Combine(Path.GetFullPath(directory),"memory-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Storage.Root);var store=new MemoryStore(Storage.Root);
  var name=User("記住：稱呼我為阿海");
  Check(store.Observe(name,"conversation-a")==1,"explicit note accepted");
  store.Observe(name,"conversation-a");
  Check(store.Snapshot().Explicit.Count==1,"same source deduplicated");
  var key=store.Snapshot().Explicit.Single().Key;
  store.Edit(key,"稱呼我為小海");
  foreach(var msg in new[]{User("請叫我新名字"),User("請用英文回答"),User("請回答簡短一點"),
   new Message{Role="assistant",Text="記住猜測"},new Message{Role="user",Text="記住工具輸出",Source="tool"},
   new Message{Role="user",Text="記住未完成",Incomplete=true}})Check(store.Observe(msg,"ignored")==0,"no implicit update");
  Check(new MemoryStore(Storage.Root).Snapshot().Explicit.Single().Text=="稱呼我為小海","manual correction survives reload");
  var c=new Conversation();c.Messages.Add(User("怎麼稱呼我？"));
  Check(Storage.Json().Serialize(ContextBuilder.Build(c)).Contains("小海"),"new conversation receives persisted memory");
  foreach(string text in new[]{"如果我的顯卡是 AMD RX 7650 GRE", "例如：請叫我阿海", "翻譯：我的顯卡是 AMD", "我的顯卡是 AMD？", "不要記住我的顯卡是 AMD", "我的密碼是 example-test，請叫我阿海", "我的 API Key 是 FAKE_EXAMPLE，請叫我阿海", "他說我的顯卡是 AMD", "「我的顯卡是 AMD」"}){
   Check(!MemoryPolicy.Eligible(text),"non-personal, opted-out or sensitive input rejected: "+text.Substring(0,Math.Min(9,text.Length)));
  }
  string gpu="我的顯卡是 AMD RX 7650 GRE";  var job=new MemoryJob{Text=gpu,Id=Guid.NewGuid().ToString("N")};
  var facts=MemoryPolicy.Parse(Json("gpu",gpu),gpu);
  Check(!store.Apply(job,store.Snapshot().Revision,facts),"automatic classification cannot commit");
  Rejected(()=>MemoryPolicy.Parse(Json("gpu","我的顯卡是 NVIDIA RTX 5090"),gpu),"hallucinated fact without source evidence rejected");
  Rejected(()=>MemoryPolicy.Parse(Json("occupation",gpu),gpu),"incompatible classification rejected");
  Rejected(()=>MemoryPolicy.Parse("{\"items\":[",gpu),"truncated JSON rejected");
  Rejected(()=>MemoryPolicy.Parse("```json\n"+Json("gpu",gpu)+"\n```",gpu),"unvalidated markdown wrapper rejected");
  Rejected(()=>MemoryPolicy.Parse("{\"items\":[],\"run\":\"command\"}",gpu),"unexpected output fields rejected");
  store.SetEnabled(false);
  Check(MemoryStore.Context("顯卡")==""&&store.Observe(User("記住阿海"),"disabled")==0,"background disabled");
  MemoryNotes.Save("保留的手動背景");
  Check(MemoryStore.Context("any")=="保留的手動背景","manual notes remain independent");
  store.SetEnabled(true);store.SetSuppressed(true);
  Check(MemoryStore.Context("any")=="","suppress all long term context");
  store.SetSuppressed(false);
  MemoryNotes.Save(new string('手',600));
  Check(MemoryStore.Context("gpu").Length==600,"manual budget");
  MemoryNotes.Save("");
  store.Delete(key);
  Check(store.Observe(name,"conversation-a")==0&&MemoryStore.Context("any")=="","delete and prevent replay");
  var waiting=new Waiting();
  using(var service=new AutoMemoryService(new Settings(),waiting,false)){
   service.Observe(User(gpu),"priority");await service.ProcessNow();await service.Foreground();service.Idle();
   Check(!waiting.Started&&service.Store.Snapshot().Pending.Count==0,"no automatic background requests");
  }
  Check(!File.Exists(Path.Combine(Storage.Root,"auto-memory.json.bak")),"automatic memory does not retain deleted facts in rotating backup");
  string corrupt=Path.Combine(Storage.Root,"corrupt");Directory.CreateDirectory(corrupt);File.WriteAllText(Path.Combine(corrupt,"auto-memory.json"),"broken");var broken=new MemoryStore(corrupt);Check(!broken.Snapshot().Enabled&&broken.Warning.Length>0,"corrupt memory fails closed and preserves original");Rejected(()=>broken.SetEnabled(true),"corrupt file cannot be silently overwritten");
  if(live)throw new InvalidOperationException("S1 disables automatic extraction.");
 }
}
