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
 class Offline:IMemoryExtractor {public Task<List<MemoryFact>> Extract(Settings s,string text,CancellationToken t){throw new ModelNotLoadedException();}}
 static async Task Run(string directory,bool live){
  Storage.Root=Path.Combine(Path.GetFullPath(directory),"memory-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Storage.Root);var store=new MemoryStore(Storage.Root);
  var name=User("請叫我阿海");Check(store.Observe(name,"conversation-a")==1,"explicit name captured immediately");
  store.Observe(name,"conversation-a");Check(store.Snapshot().Facts.Count==1,"same source deduplicated");
  store.Observe(User("以後請叫我小海"),"conversation-a");Check(store.Snapshot().Facts.Single().Text=="以後請叫我小海","new name replaces obsolete preference");
  store.Observe(User("請用繁體中文回答"),"conversation-a");store.Observe(User("請用英文回答"),"conversation-a");Check(store.Snapshot().Facts.Single(f=>f.Key=="language").Text=="請用英文回答","language correction uses same memory category");
  store.Observe(User("請回答簡短一點"),"conversation-a");Check(store.Snapshot().Facts.Any(f=>f.Key=="answer_style"),"explicit answer style captured");
  var newStore=new MemoryStore(Storage.Root);Check(newStore.Snapshot().Facts.Count==3,"facts survive store reload");
  var c=new Conversation();c.Messages.Add(User("你應該怎麼稱呼我？"));Check(Storage.Json().Serialize(ContextBuilder.Build(c)).Contains("以後請叫我小海"),"new conversation receives persisted memory");
  int count=store.Snapshot().Facts.Count;
  foreach(var msg in new[]{new Message{Role="assistant",Text="請叫我模型幻想"},new Message{Role="user",Text="請叫我工具輸出",Source="tool"},new Message{Role="user",Text="請叫我未完成",Incomplete=true}})store.Observe(msg,"ignored");
  Check(store.Snapshot().Facts.Count==count&&!store.Snapshot().Facts.Any(f=>f.Text.Contains("幻想")),"assistant, tools and incomplete messages excluded");
  foreach(string text in new[]{"如果我的顯卡是 AMD RX 7650 GRE", "例如：請叫我阿海", "翻譯：我的顯卡是 AMD", "我的顯卡是 AMD？", "不要記住我的顯卡是 AMD", "我的密碼是 example-test，請叫我阿海", "我的 API Key 是 FAKE_EXAMPLE，請叫我阿海", "他說我的顯卡是 AMD", "「我的顯卡是 AMD」"}){
   Check(!MemoryPolicy.Eligible(text),"non-personal, opted-out or sensitive input rejected: "+text.Substring(0,Math.Min(9,text.Length)));
  }
  string gpu="我的顯卡是 AMD RX 7650 GRE";var gpuMessage=User(gpu);store.Observe(gpuMessage,"hardware-chat");var state=store.Snapshot();var job=state.Pending.Single();Check(job.Text==gpu,"background candidate stores original user statement");
  var facts=MemoryPolicy.Parse(Json("gpu",gpu),job.Text);Check(store.Apply(job,state.Revision,facts),"validated model classification committed");
  Rejected(()=>MemoryPolicy.Parse(Json("gpu","我的顯卡是 NVIDIA RTX 5090"),gpu),"hallucinated fact without source evidence rejected");
  Rejected(()=>MemoryPolicy.Parse(Json("occupation",gpu),gpu),"incompatible classification rejected");
  Rejected(()=>MemoryPolicy.Parse("{\"items\":[",gpu),"truncated JSON rejected");
  Rejected(()=>MemoryPolicy.Parse("```json\n"+Json("gpu",gpu)+"\n```",gpu),"unvalidated markdown wrapper rejected");
  Rejected(()=>MemoryPolicy.Parse("{\"items\":[],\"run\":\"command\"}",gpu),"unexpected output fields rejected");
  string goal="我正在學習 Java";store.Observe(User(goal),"goals");state=store.Snapshot();job=state.Pending.Single();facts=MemoryPolicy.Parse(Json("learning_goal",goal),goal);
  store.Delete("gpu");Check(!store.Apply(job,state.Revision,facts)&&store.Snapshot().Pending.Count==0,"delete invalidates queued and in-flight extraction");
  store.Observe(gpuMessage,"hardware-chat");Check(!store.Snapshot().Facts.Any(f=>f.Key=="gpu")&&store.Snapshot().Pending.Count==0,"deleted fact not restored by identical old source");
  store.Observe(User(gpu),"hardware-new");state=store.Snapshot();job=state.Pending.Single();store.Apply(job,state.Revision,MemoryPolicy.Parse(Json("gpu",gpu),gpu));Check(store.Snapshot().Facts.Any(f=>f.Key=="gpu"),"explicit new user statement can be learned again");
  store.Observe(User(goal),"goals");state=store.Snapshot();job=state.Pending.Single();store.SetEnabled(false);Check(!store.Apply(job,state.Revision,facts),"disable rejects in-flight writes");
  Check(MemoryStore.Context("顯卡")==""&&store.Observe(User("請叫我不該記住"),"disabled")==0,"disabled automatic memory neither learns nor enters context");
  MemoryNotes.Save("保留的手動背景");Check(MemoryStore.Context("any")=="保留的手動背景","manual notes remain independent when automatic memory disabled");
  store.SetEnabled(true);store.Edit("gpu","我的顯卡是 AMD，優先使用相容方案");Check(MemoryStore.Context("我的顯卡").Contains("相容方案"),"manual correction takes effect in future prompts");
  MemoryNotes.Save(new string('手',600));Check(MemoryStore.Context("gpu").Length==600,"context budget preserves manual notes and caps total at 600 characters");MemoryNotes.Save("");
  store.Observe(User("我的顯卡是舊的 AMD"),"old");store.Observe(User("我的顯卡是新的 AMD"),"new");Check(store.Snapshot().Pending.Count==1&&store.Snapshot().Pending[0].Text.Contains("新的"),"newer topic supersedes stale queued correction");
  new MemoryStore(Storage.Root).Clear();
  var waiting=new Waiting();using(var service=new AutoMemoryService(new Settings(),waiting,false)){
   service.Observe(User(goal),"priority");Task background=service.ProcessNow();for(int i=0;i<50&&!waiting.Started;i++)await Task.Delay(10);await service.Foreground();Check(waiting.Cancelled&&background.IsCompleted&&service.Store.Snapshot().Pending.Count==1,"foreground chat cancels extraction while retaining candidate");
   await service.ProcessNow();Check(service.Store.Snapshot().Pending.Count==1,"no background inference while foreground active");service.Idle();service.Change(()=>service.Store.Clear());
  }
  using(var service=new AutoMemoryService(new Settings(),new Offline(),false)){service.Observe(User(gpu),"offline");await service.ProcessNow();Check(service.Store.Snapshot().Pending.Count==1&&service.Status.Contains("載入"),"unloaded model keeps candidate without auto-loading");service.Store.Clear();}
  Check(!File.Exists(Path.Combine(Storage.Root,"auto-memory.json.bak")),"automatic memory does not retain deleted facts in rotating backup");
  string corrupt=Path.Combine(Storage.Root,"corrupt");Directory.CreateDirectory(corrupt);File.WriteAllText(Path.Combine(corrupt,"auto-memory.json"),"broken");var broken=new MemoryStore(corrupt);Check(!broken.Snapshot().Enabled&&broken.Warning.Length>0,"corrupt memory fails closed and preserves original");Rejected(()=>broken.SetEnabled(true),"corrupt file cannot be silently overwritten");
  if(live){using(var service=new AutoMemoryService(new Settings(),null,false)){service.Store.Clear();service.Observe(User(gpu+"。"+goal),"live-isolated");await service.ProcessNow();var actual=service.Store.Snapshot();Check(actual.Pending.Count==0&&actual.Facts.Any(f=>f.Key=="gpu")&&actual.Facts.Any(f=>f.Key=="learning_goal"),"LIVE Qwen extracts grounded hardware and learning goal");
    report.Add("LIVE facts: "+Storage.Json().Serialize(actual.Facts));var question=new Conversation();question.Messages.Add(User("根據你收到的背景，我用哪張顯卡、正在學習什麼？用一句話回答。"));string answer="";using(var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(90))){await new LocalClient().Reply(new Settings(),question,(kind,chunk)=>{if(kind=="text")answer+=chunk;},cancel.Token);}Check(answer.Contains("7650")&&answer.IndexOf("Java",StringComparison.OrdinalIgnoreCase)>=0,"LIVE new conversation recalls isolated persisted facts");report.Add("LIVE answer: "+answer);
   }}
 }
}
