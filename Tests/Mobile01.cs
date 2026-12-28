using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal sealed partial class Mobile01:IMobileChat,ISundayModel,ISundayTools,ISundayRunStore {
  readonly DesktopSessions sessions=new DesktopSessions();
  readonly Conversation main,side=new Conversation(),twin=new Conversation(),hidden=new Conversation(),plain=new Conversation{Title="首句秘密"};
  readonly SundayRuntime runtime;
  readonly Settings settings=(Settings)FormatterServices.GetUninitializedObject(typeof(Settings));
  int calls;
  volatile bool offline;
  void RequireOnline(){
   if(offline)throw new MobileError(503,"offline");
  }
  Mobile01(){
   main=sessions.Main;
   sessions.Chats.Insert(0,side);
   sessions.Chats.AddRange(new[]{twin,hidden,plain});
   sessions.Rename(side,"合成副室");
   sessions.Rename(twin,"合成副室");
   sessions.Archive(hidden,true);
   for(int i=1;i<=53;i++)twin.Messages.Add(new Message{Role=i%2==0?"assistant":"user",Text="航程 "+i});
   const string secret=@"C:\fixture\secret.txt";
   twin.Messages.AddRange(new[]{
    new Message{Role="user",Text=secret,ImageId=secret},
    new Message{Role="assistant",Text=secret,TaskId=secret},
    new Message{Role="assistant",Text=secret,Files=new List<FileHit>()},
    new Message{Role="assistant",Text=secret,Source="tool"},
    new Message{Role="assistant",Text=secret,Source="discord"},
    new Message{Role="system",Text=secret}
   });
   settings.Model="合成測試 · 無模型";
   settings.LocalToolsEnabled=true;
   runtime=new SundayRuntime(this,this,this);
  }
  volatile bool busy,quiet,empty;
  public Task<object> Status(){
   RequireOnline();
   return Task.FromResult(MobileView.Status(true,true,busy,settings.Model,3,42,quiet));
  }
  public Task<object> Tasks(string id){
   RequireOnline();
   if(empty){
    if(id!=null)throw new MobileError(404,"task");
    return Task.FromResult<object>(new{tasks=new object[0],limited=false,unavailable=false});
   }
   return Task.FromResult(new MobileView(sessions,false).Tasks(id));
  }
  ChatRoomStore db;
  readonly object reviewGate=new object();
  public Task<object> Candidates(string id,bool approve,CancellationToken stop){
   lock(reviewGate){
    RequireOnline();
    if(busy)throw new MobileError(409,"busy");
    return Task.FromResult(new MobileView(sessions,false).Candidates(db,id,approve,stop));
   }
  }
  void Suggest(Conversation room,string text){
   var source=new Conversation{Id=room.Id};
   source.Messages.Add(new Message{Role="user",Text=text});
   db.ExtractDesktop(source);
  }
  void CandidatesScenario(string mode){
   lock(reviewGate){
    if(mode=="race"){
     var row=db.DesktopHistory().LastOrDefault(x=>x.State==RecallState.Candidate&&x.Room!=Guid.Parse(hidden.Id));
     if(row!=null)db.DecideRecall(row.Version,false);
     return;
    }
    db=new ChatRoomStore(Path.Combine(Storage.Root,Guid.NewGuid().ToString("N")));
    if(mode=="clear")return;
    Suggest(hidden,"我偏好封存測試");
    Suggest(main,"我偏好條列回答");
    Suggest(side,"我偏好烏龍茶");
    db.Append(Guid.Empty,RoomSource.DesktopUser,"合成原文不可投影",false);
    db.GenerateSummary(Guid.Empty,1,1,_=>@"請參考 C:\fixture\private.txt");
    db.GenerateSummary(Guid.Empty,1,1,_=>"合成航程紀錄"+new string('星',120)+"最後一段");
   }
  }
  static void Seed(Conversation c,string status){
   const string secret=@"C:\fixture\secret.txt";
   if(c.PendingTaskId==null){
    c.PendingTaskId=Guid.NewGuid().ToString("N");
    var m=c.Messages.FirstOrDefault(x=>x.TaskId!=null);
    if(m==null){m=new Message{Role="assistant",Source="tool"};c.Messages.Add(m);}
    m.Source="tool";
    m.AutonomousTaskId=c.PendingTaskId;
   }
   var t=new AgentTask{Version=1,Id=c.PendingTaskId,ConversationId=c.Id,Created=DateTime.UtcNow.AddHours(-1),
    Status=status,Goal=secret,Question="secret draft",UserReply=secret,Steps=new List<AgentStep>()};
   for(int i=0;i<8;i++){
    bool done=status=="完成"||i<2;
    t.Steps.Add(new AgentStep{Kind=i%2==0?"analyze":"knowledge",Argument=secret,
     Status=done?"完成":status=="未完成"&&i==2?"失敗":"待執行",Verified=done,Result=secret+new string('x',5000),Error=secret});
   }
   SecureFiles.Save(AutonomousTasks.RecordPath(t.Id),t);
  }
  void Scenario(bool alternate){
   Seed(main,alternate?"排隊中":"執行中");
   Seed(twin,alternate?"等待補充":"待核准");
   Seed(side,alternate?"中斷，需確認後繼續":"完成");
   Seed(plain,alternate?"已停止":"未完成");
   empty=false;
  }
  public Task<object> Rooms(){
   RequireOnline();
   return Task.FromResult(new MobileView(sessions,false).List());
  }
  public Task<object> Manage(string action,string room,string name,CancellationToken stop){
   stop.ThrowIfCancellationRequested();
   RequireOnline();
   if(busy&&action!=null)throw new MobileError(409,"busy");
   return Task.FromResult(new MobileView(sessions,false).Manage(action,room,name));
  }
  public Task<object> History(string room,string cursor){
   RequireOnline();
   return Task.FromResult(new MobileView(sessions,false).History(room,cursor));
  }
  public Task<object> Search(string room,string query){
   RequireOnline();
   return Task.FromResult(new MobileView(sessions,false).Search(room,query));
  }
  public Task<string> Send(string room,string text,CancellationToken stop){
   RequireOnline();
   var target=new MobileView(sessions,false).Find(room);
   return MobileTurn.Run(runtime,settings,target,text,stop);
  }
  public async Task<ModelReply> Plan(Settings s,Conversation c,object[] tools,Action<string,string> delta,CancellationToken ct){
   if(tools!=null)throw new Exception();
   Interlocked.Increment(ref calls);
   await Task.Delay(80,ct);
   delta("text","合成回覆 · "+(c.IsMain?"主室":"副室")+" · "+c.Messages.Last().Text);
   if(c.Messages.Last().Text=="你好")delta("text","可核對的候選資料：{\"files\":[],\"apps\":[]}");
   return new ModelReply{Finish="stop"};
  }
  public Task<ModelReply> Continue(Settings s,Conversation c,ToolCall a,ToolOutcome o,object[] t,Action<string,string>d,CancellationToken ct){throw new Exception();}
  public Task<ModelReply> Ground(Settings s,ToolOutcome o,Action<string,string>d,CancellationToken ct){throw new Exception();}
  public Task<string> Ask(Settings s,ToolOutcome o,CancellationToken ct){throw new Exception();}
  public object[] Offered(string text,bool pending){throw new Exception();}
  public Task<ToolOutcome> Execute(ToolCall a,Conversation c,Message m,OperationHelp p,CancellationToken ct){throw new Exception();}
  public Task Verify(ToolOutcome o,CancellationToken ct){throw new Exception();}
  public void SaveConversation(Conversation c){}
  public void SaveRun(SundayRun r){}

  static int count;
  static void Check(bool ok,string label){
   if(!ok)throw new Exception(label);
   Console.WriteLine("PASS "+label);count++;
  }
  static object Field(object obj,string name){
   return obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(obj);
  }
  static readonly JavaScriptSerializer json=new JavaScriptSerializer();
  static string token;
  static HttpClient http;
  static async Task<string> Request(string path,int expected,string body=null,string key=null,bool foreign=false){
   using(var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,path)){
    if(body!=null)req.Content=new StringContent(body,Encoding.UTF8,"application/json");
    if(token!=null)req.Headers.Add("Authorization","Bearer "+token);
    if(key!=null)req.Headers.Add("Idempotency-Key",key);
    if(foreign)req.Headers.Add("Origin","https://invalid.invalid");
    using(var response=await http.SendAsync(req)){
     if((int)response.StatusCode!=expected||!response.Headers.CacheControl.NoStore||response.Headers.Contains("Access-Control-Allow-Origin"))
      throw new Exception(path+" status "+(int)response.StatusCode+" expected "+expected);
     var value=await response.Content.ReadAsStringAsync();
     if(expected>=400&&!System.Text.RegularExpressions.Regex.IsMatch(value,"^\\{\"error\":\"[a-z_]+\"\\}$"))throw new Exception("error format");
     return value;
    }
   }
  }
  static Task<string> Page(string room,string cursor="",int status=200){
   return Request("/api/history",status,json.Serialize(new{room,cursor}));
  }

  async Task CheckSearch(){
   const string path="/api/search";
   Func<string,string,string> body=(room,query)=>json.Serialize(new{room,query});
   Func<string,string,Task<string>> find=(room,query)=>Request(path,200,body(room,query));
   const string none="{\"results\":[],\"limited\":false}";
   await Request(path,403,body(main.Id,"航程"),null,true);
   await Request(path,404,body(hidden.Id,"航程"));
   Check(true,"search denies foreign origin and archived room");
   foreach(var q in new[]{" ","\0",new string('a',81)})await Request(path,400,body(main.Id,q));
   Check(await find(main.Id,new string('a',80))==none,"search query boundaries");
   main.Messages.Add(new Message("assistant"){Text="MainOnly"});
   side.Messages.Add(new Message("user"){Text="SideOnly"});
   Check(await find(main.Id,"SideOnly")==none&&await find(side.Id,"MainOnly")==none&&
    (await find(main.Id,"mainonly")).Contains("MainOnly")&&(await find(side.Id,"SideOnly")).Contains("SideOnly"),
    "search isolates main and side in both directions");
   main.Messages.Clear();
   side.Messages.Clear();
   foreach(string suffix in new[]{@"C:\secret",@"\\host\secret","file:///secret"})
    plain.Messages.Add(new Message("user"){Text="masked"+new string('x',100)+suffix});
   plain.Messages.Add(new Message("user"){Text="masked",Source="discord"});
   plain.Messages.Add(new Message("assistant"){Text="masked",Source="tool"});
   plain.Messages.Add(new Message("system"){Text="masked"});
   plain.Messages.Add(new Message("user"){Text="masked",Files=new List<FileHit>()});
   Check(await find(plain.Id,"masked")==none&&await find(twin.Id,"secret")==none,"search excludes paths outside snippet and hidden content");
   plain.Messages.Clear();
   plain.Messages.Add(new Message("assistant"){Text=new string('x',60)+"Needle"+new string('y',60)});
   string before=json.Serialize(plain.Messages),context=json.Serialize(ContextBuilder.Build(plain,settings));
   int prior=calls;
   var data=json.Deserialize<Dictionary<string,object>>(await find(plain.Id," needle "));
   var hit=(Dictionary<string,object>)((System.Collections.ArrayList)data["results"])[0];
   Check(hit.Count==4&&(string)hit["role"]=="assistant"&&hit["created"]!=null&&
    (string)hit["snippet"]=="…"+new string('x',32)+"Needle"+new string('y',32)+"…","search returns bounded snippet, role, timestamp and cursor");
   Check(before==json.Serialize(plain.Messages)&&context==json.Serialize(ContextBuilder.Build(plain,settings))&&calls==prior,
    "search leaves messages, context and model untouched");
   string cursor=(string)hit["cursor"];
   plain.Messages.Add(new Message("user"){Text="later"});
   Check((await Page(plain.Id,cursor)).Contains("\"focus\":0"),"search jump to first message survives append");
   plain.Messages[0].Id=Guid.NewGuid().ToString("N");
   await Page(plain.Id,cursor,404);
   plain.Messages.Clear();
   data=json.Deserialize<Dictionary<string,object>>(await find(twin.Id,"航程"));
   var rows=((System.Collections.ArrayList)data["results"]).Cast<Dictionary<string,object>>().ToArray();
   Check((bool)data["limited"]&&rows.Length==24&&(string)rows[0]["snippet"]=="航程 53"&&
    (string)rows[23]["snippet"]=="航程 30","search newest first and capped");
   cursor=(string)rows[23]["cursor"];
   await Page(side.Id,cursor,404);
   var page=json.Deserialize<Dictionary<string,object>>(await Page(twin.Id,cursor));
   var messages=(System.Collections.ArrayList)page["messages"];
   Check(messages.Count==24&&(string)((Dictionary<string,object>)messages[(int)page["focus"]])["text"]=="航程 30"&&
    (await Page(twin.Id,(string)page["next"])).Contains("航程 18"),"search denies stale or foreign cursors and locates paged history");
  }
  async Task CheckTimes(){
   var id=Guid.NewGuid().ToString("N");
   string path=Path.Combine(Storage.Root,"Chats",id+".json");
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   string legacy=json.Serialize(new{Id=id,Messages=new[]{new{Role="user",Text="舊問題"},new{Role="assistant",Text="舊回答"}}});
   File.WriteAllText(path,legacy);
   var chat=Storage.LoadChats().Single(c=>c.Id==id);
   Check(chat.Messages.Select(m=>m.Text).SequenceEqual(new[]{"舊問題","舊回答"})&&
    chat.Messages.All(m=>m.CreatedUtc==null)&&File.ReadAllText(path)==legacy,"legacy messages untouched, no invented time");
   var start=DateTime.UtcNow;
   chat.Messages.Add(new Message("user"){Text="新問題"});
   chat.Messages.Add(SundayRuntime.OutcomeMessage(new ToolOutcome{Text="結果"},"fixture"));
   chat.Messages.Add(new Message("assistant"){Text="新回答"});
   var times=chat.Messages.Skip(2).Select(m=>m.CreatedUtc.Value).ToArray();
   Check(times.All(t=>t.Kind==DateTimeKind.Utc&&t>=start&&t<=DateTime.UtcNow),"new user, tool and answer created in UTC");
   Storage.Save(chat);
   var saved=Storage.LoadChats().Single(c=>c.Id==id);
   Check(saved.Messages.Select(m=>m.Text).SequenceEqual(chat.Messages.Select(m=>m.Text))&&
    saved.Messages.Take(2).All(m=>m.CreatedUtc==null)&&saved.Messages.Skip(2).Select(m=>m.CreatedUtc.Value)
     .SequenceEqual(times.Select(t=>t.AddTicks(-(t.Ticks%TimeSpan.TicksPerMillisecond)))),"mixed chat round trip at serializer precision");
   var context=json.Serialize(ContextBuilder.Build(saved,settings));
   foreach(var m in saved.Messages)m.CreatedUtc=null;
   Check(context==json.Serialize(ContextBuilder.Build(saved,settings)),"timestamps do not affect model context");
   plain.Messages.AddRange(chat.Messages);
   var items=(System.Collections.ArrayList)json.Deserialize<Dictionary<string,object>>(await Page(plain.Id))["messages"];
   Check(items.Cast<Dictionary<string,object>>().Select(m=>(string)m["created"]).SequenceEqual(
    chat.Messages.Select(m=>m.CreatedUtc.HasValue?m.CreatedUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",System.Globalization.CultureInfo.InvariantCulture):null)),
    "history exposes UTC creation times and legacy nulls in order");
   plain.Messages.Clear();
  }
  async Task CheckPages(string rooms){
   Check(rooms.IndexOf(main.Id)<rooms.IndexOf(side.Id)&&rooms.IndexOf(side.Id)<rooms.IndexOf(twin.Id),"desktop order and pinned main");
   Check(new[]{side,twin}.All(c=>rooms.Contains("合成副室 · "+c.Id.Substring(0,8))),"duplicate labels");
   Check(!rooms.Contains(hidden.Id)&&!rooms.Contains(plain.Title)&&rooms.Contains("副室 "+plain.Id.Substring(0,8)),"archive and first line hidden");
   Check(await Page(main.Id)=="{\"messages\":[],\"next\":null}","empty page");
   plain.Messages.Add(new Message{Role="assistant",Text=@"結果 C:\fixture\secret.txt"});
   Check(!(await Page(plain.Id)).Contains("secret"),"local path in text withheld");
   plain.Messages.Clear();
   string first=await Page(twin.Id);
   Check(!first.Contains("secret")&&new[]{"image","task","attachment","tool"}.All(k=>first.Contains("\""+k+"\"")),"safe placeholders and source filtering");
   string cursor="";
   var texts=new List<string>();
   foreach(int size in new[]{24,24,9}){
    string data=await Page(twin.Id,cursor);
    var page=json.Deserialize<Dictionary<string,object>>(data);
    var items=(System.Collections.ArrayList)page["messages"];
    Check(items.Count==size,"page size "+size);
    texts.InsertRange(0,items.Cast<Dictionary<string,object>>().Where(m=>m["kind"].Equals("text")).Select(m=>(string)m["text"]));
    cursor=(string)page["next"];
    if(texts.Count==20){
     twin.Messages.Add(new Message{Role="user",Text="新訊息"});
     string error=await Page(hidden.Id,"",404);
     Check(error==await Page(Guid.NewGuid().ToString("N"),"",404)&&error==await Page("../","",404)&&
      error==await Page(twin.Id,"99999.bad",404)&&error==await Page(twin.Id,cursor+"x",404)&&
      error==await Page(side.Id,cursor,404),"identical unavailable errors");
     Check(await Page(twin.Id,cursor)==await Page(twin.Id,cursor),"stable cursor");
    }
   }
   Check(cursor==null&&texts.SequenceEqual(Enumerable.Range(1,53).Select(i=>"航程 "+i)),"no gaps or duplicates under append");
   string oldCursor=(string)json.Deserialize<Dictionary<string,object>>(first)["next"];
   plain.Messages.AddRange(twin.Messages.Take(53));
   Check((await Page(plain.Id,oldCursor,404))=="{\"error\":\"room\"}","same anchor cannot cross rooms");
   plain.Messages.Clear();
   plain.Messages.AddRange(twin.Messages.Take(MobileView.PageSize));
   Check(json.Deserialize<Dictionary<string,object>>(await Page(plain.Id))["next"]==null,"exact page boundary");
   plain.Messages.Clear();
   twin.Messages[53+4-MobileView.PageSize].Id=Guid.NewGuid().ToString("N");
   await Page(twin.Id,oldCursor,404);
   Check(true,"changed anchor rejected");
   bool blocked=false;
   try{new MobileView(sessions,true);}catch(MobileError e){blocked=e.Status==409;}
   Check(blocked,"private window blocks projection");
   await Request("/api/history",400,"{\"room\":\"x\"}");
   Check(true,"required cursor");
   foreach(var enter in new Func<IDisposable>[] {()=>ChannelScope.PrivateQuestion(),()=>ChannelScope.DirectMessage()}){
    using(enter()){
     bool denied=false;
     try{await History(main.Id,"");}catch(InvalidOperationException){denied=true;}
     Check(denied,"restricted scope denied");
    }
   }
  }
  static Dictionary<string,object>[] Rows(string data){
   return ((System.Collections.ArrayList)json.Deserialize<Dictionary<string,object>>(data)["candidates"])
    .Cast<Dictionary<string,object>>().ToArray();
  }
  async Task CheckCandidates(){
   const string list="/api/candidates",one="/api/candidate";
   var folder=Path.Combine(Storage.Root,"uninitialized");
   Directory.CreateDirectory(folder);
   bool blocked=false;
   try{new ChatRoomStore(folder,initialize:false);}catch(FileNotFoundException){blocked=true;}
   Check(blocked&&!Directory.EnumerateFiles(folder).Any(),"no mobile catalog initialization");
   new ChatRoomStore(folder);
   Check(new ChatRoomStore(folder,initialize:false).ListRooms(false).Single().IsMain,"mobile opens existing catalog");
   CandidatesScenario("clear");
   Check(Rows(await Request(list,200)).Length==0,"empty candidates");
   CandidatesScenario("candidates");
   foreach(var enter in new Func<IDisposable>[] {()=>ChannelScope.PrivateQuestion(),()=>ChannelScope.DirectMessage()}){
    using(enter()){
     bool denied=false;
     try{await Candidates(null,false,CancellationToken.None);}catch(InvalidOperationException){denied=true;}
     Check(denied,"candidate restricted scope denied");
    }
   }
   var data=await Request(list,200);
   var rows=Rows(data);
   Check(rows.Length==4&&rows.All(r=>r.Keys.OrderBy(k=>k).SequenceEqual("created id kind reviewable room scope status summary".Split(' '))&&
    r["status"].Equals("待確認"))&&!data.Contains("封存")&&!data.Contains("原文"),"pending only, archive and field allowlist");
   Check(data.Contains("…")&&!data.Contains("最後一段")&&!data.Contains("fixture")&&data.Contains("內容已遮蔽")&&
    rows.Skip(2).All(r=>!(bool)r["reviewable"]&&r["id"]==null),"clipped and masked read-only summaries");
   string id=(string)rows[0]["id"];
   string approve=json.Serialize(new{id,action="approve",confirm="yes"});
   string reject=json.Serialize(new{id=rows[1]["id"],action="reject",confirm="yes"});
   foreach(var action in new[]{"approve","reject"}){
    await Request(one,400,json.Serialize(new{id,action}));
    await Request(one,400,json.Serialize(new{id,action,confirm="no"}));
    await Request(one,400,json.Serialize(new{id,action,confirm="yes",edit="x"}));
   }
   await Request(one,400,approve.Replace("approve","edit"));
   Check(await Request(list,200)==data,"explicit confirmation both ways, no edit");
   offline=true;
   await Request(one,503,approve);
   offline=false;
   busy=true;
   await Request(one,409,reject);
   busy=false;
   db.BeforePublish=k=>{throw new IOException();};
   await Request(one,503,approve);
   db.BeforePublish=null;
   Check(await Request(list,200)==data,"offline, busy and persistence failures preserve candidates");
   Check((await Request(one,200,approve)).Contains("approved")&&(await Request(one,200,reject)).Contains("rejected"),"approve and reject");
   string error=await Request(one,404,approve.Replace(id,"unknown"));
   Check(error=="{\"error\":\"candidate\"}"&&await Request(one,404,approve)==error&&
    await Request(one,404,reject)==error&&await Request(one,404,approve.Replace("approve","reject"))==error,
    "unknown, repeat and opposite choice indistinguishable");
   var history=db.DesktopHistory();
   Check(history.Length==3&&history[1].State==RecallState.Rejected&&history[2].State==RecallState.Confirmed&&
    !history[2].Visible(Guid.Empty)&&Rows(await Request(list,200)).Length==2,"single effect and room isolation");
   Suggest(side,"我偏好合成草稿");
   var masked=Rows(await Request(list,200))[0];
   await Request(one,409,reject.Replace((string)rows[1]["id"],(string)masked["id"]));
   Check(!(bool)masked["reviewable"]&&masked["summary"].Equals("內容已遮蔽"),"masked memory cannot be decided");
   Suggest(side,"我偏好紅茶");
   var conflict=Rows(await Request(list,200))[0];
   await Request(one,409,approve.Replace(id,(string)conflict["id"]));
   Check(!(bool)conflict["reviewable"]&&db.DesktopHistory()[2].State==RecallState.Confirmed,"existing memory preserved");
   Suggest(twin,"我偏好合成範圍");
   string archivedId=(string)Rows(await Request(list,200))[0]["id"];
   sessions.Archive(twin,true);
   Check(await Request(one,404,approve.Replace(id,archivedId))==error,"archived after listing denied");
   sessions.Archive(twin,false);
   using(var cancelled=new CancellationTokenSource()){
    cancelled.Cancel();
    bool revoked=false;
    try{await Candidates(archivedId,true,cancelled.Token);}catch(OperationCanceledException){revoked=true;}
    Check(revoked&&db.DesktopHistory().Last().State==RecallState.Candidate,"revoked session cannot decide");
   }
   for(int i=0;i<25;i++)Suggest(side,"我偏好合成測試"+i);
   data=await Request(list,200);
   Check(Rows(data).Length==24&&data.Contains("\"limited\":true"),"candidate cap");
  }
  async Task CheckTasks(){
   const string list="/api/tasks",one="/api/task";
   var fields=json.Deserialize<Dictionary<string,object>>(await Request("/api/status",200));
   Check(fields.Keys.OrderBy(x=>x).SequenceEqual("attemptLimit attempts busy model online quiet ready seconds secondsLimit".Split(' ')),"status allowlist");
   Check(!json.Serialize(MobileView.Status(true,true,false,@"C:\secret",null,null,null)).Contains("secret"),"model path withheld");
   Check((await Request(list,200)).Contains("\"tasks\":[]"),"empty tasks");
   Seed(hidden,"完成");
   Scenario(false);
   var data=await Request(list,200);
   Check(!data.Contains("secret")&&!data.Contains("xxxxx")&&!data.Contains(main.PendingTaskId)&&
    new[]{"執行中","等待批准","完成","未完成"}.All(data.Contains),"safe task statuses and no raw data");
   var rows=(System.Collections.ArrayList)json.Deserialize<Dictionary<string,object>>(data)["tasks"];
   Check(rows.Count==4,"archive excluded");
   Check((int)((Dictionary<string,object>)rows[3])["failed"]==1,"step failure stays distinct from task status");
   var done=(Dictionary<string,object>)rows[1];
   string summary=(string)done["summary"];
   Check(summary.Length<=32&&summary.EndsWith("…")&&(int)done["verified"]==8&&done["updated"]!=null,"bounded verified summary and times");
   Check(done.Keys.OrderBy(x=>x).SequenceEqual("created failed id room status summary title total updated verified".Split(' ')),"task field allowlist");
   var pending=(Dictionary<string,object>)rows[2];
   string body=json.Serialize(new{id=pending["id"]});
   Check(pending["total"]==null&&pending["failed"]==null&&pending["summary"]==null&&(await Page(twin.Id)).Contains((string)pending["id"])&&
    await Request(one,200,body)==json.Serialize(new{task=pending}),"pending minimal detail and history link");
   await Request(one,400,"{}");
   await Request(one,400,body.Replace("{","{\"approve\":\"yes\","));
   await Request("/api/tasks",404,body);
   Check(true,"strict read only routes");
   Scenario(true);
   data=await Request(list,200);
   Check(new[]{"排隊中","等待補充","中斷，需確認後繼續","已停止"}.All(data.Contains),"alternate statuses");
   Seed(twin,"失敗");
   Check((await Request(one,200,body)).Contains("失敗"),"existing desktop failure badge");
   Seed(twin,"secret");
   await Request(one,404,body);
   Check(true,"unknown status withheld");
   Seed(twin,"完成");
   twin.Messages.Single(m=>m.AutonomousTaskId!=null).Incomplete=true;
   var error=await Request(one,404,body);
   Check(error=="{\"error\":\"task\"}"&&error==await Request(one,404,"{\"id\":\"../\"}")&&
    error==await Request(one,404,json.Serialize(new{id=SecureFiles.HashText(hidden.Id+":"+hidden.PendingTaskId)})),"unavailable detail indistinguishable");
   twin.PendingTaskId=main.PendingTaskId;
   twin.Messages.Add(new Message{Source="tool",Role="assistant",AutonomousTaskId=main.PendingTaskId});
   Check((await Request(list,200)).Contains("\"unavailable\":true")&&error==await Request(one,404,
    json.Serialize(new{id=SecureFiles.HashText(twin.Id+":"+main.PendingTaskId)})),"cross room binding denied");
   twin.PendingTaskId=null;
   for(int i=0;i<MobileView.TaskLimit;i++){
    var c=new Conversation();sessions.Chats.Add(c);Seed(c,"完成");
   }
   data=await Request(list,200);
   Check(data.Contains("\"limited\":true")&&((System.Collections.ArrayList)json.Deserialize<Dictionary<string,object>>(data)["tasks"]).Count==MobileView.TaskLimit,"task cap");
  }
  async Task CheckManagement(){
   const string path="/api/manage";
   Func<string> key=()=>Guid.NewGuid().ToString("N");
   Func<string,string,string,string> edit=(action,room,name)=>json.Serialize(new{action,room,name});
   string create=edit("create","",""),k=key();
   int before=sessions.Chats.Count;
   await Request(path,403,create,k,true);
   await Request(path,400,create);
   await Request(path,400,edit("delete",hidden.Id,""),key());
   await Request(path,400,create.Replace("{","{\"action\":\"create\","),key());
   Check(sessions.Chats.Count==before,"management origin, key, duplicate fields and no delete");
   foreach(var verb in new[]{"rename","archive","restore","delete"})
    await Request(path,400,edit(verb,main.Id,verb=="rename"?"新名稱":""),key());
   Check(!sessions.Archived(main)&&sessions.Name(main)=="主聊天室","main protected");
   offline=true;
   await Request(path,503,create,key());
   offline=false;
   busy=true;
   await Request(path,409,create,key());
   busy=false;
   Check(sessions.Chats.Count==before,"no creation during outage or busy");
   var results=await Task.WhenAll(Request(path,200,create,k),Request(path,200,create,k));
   string id=json.Deserialize<Dictionary<string,string>>(results[0])["id"];
   var c=sessions.Chats.Single(x=>x.Id==id);
   await Request(path,409,edit("archive",id,""),k);
   Check(results[0]==results[1]&&sessions.Chats.Count==before+1&&!c.IsMain&&c.Messages.Count==0&&
    Storage.LoadChats().Any(x=>x.Id==id),"create persisted once and conflict blocked");
   await Request(path,200,edit("rename",id,new string('字',128)),key());
   foreach(string invalid in new[]{""," 　",new string('字',128)+" "})
    await Request(path,400,edit("rename",id,invalid),key());
   Check(sessions.Name(c).Length==128,"desktop whitespace and raw length");
   await Request(path,200,edit("rename",id," 合成副室 "),key());
   Check(sessions.Name(c)==sessions.Name(side)&&(await Request("/api/rooms",200)).Contains("合成副室 · "+id.Substring(0,8)),"duplicate trimmed names distinguished");
   using(File.Open(Path.Combine(Storage.Root,"DesktopSessions.json"),FileMode.Open,FileAccess.Read,FileShare.None)){
    await Request(path,503,edit("rename",id,"寫入失敗"),key());
    await Request(path,503,edit("archive",id,""),key());
   }
   Check(!sessions.Archived(c)&&sessions.Name(c)==sessions.Name(side),"failed writes preserve name and archive state");
   await Request(path,200,edit("archive",id,""),key());
   string list=await Request(path,200);
   Check(list.Contains(id)&&!list.Contains(plain.Title)&&!list.Contains("Messages")&&
    !(await Request("/api/rooms",200)).Contains(id),"archived metadata only in management");
   int prior=calls;
   await Page(id,"",404);
   await Request("/api/messages",404,json.Serialize(new{room=id,text="封存測試"}),key());
   Check(calls==prior&&c.Messages.Count==0,"archived history and send denied before model");
   await Request(path,200,edit("rename",id,"封存改名"),key());
   var loaded=new DesktopSessions();
   var saved=loaded.Chats.Single(x=>x.Id==id);
   Check(loaded.Archived(saved)&&loaded.Name(saved)=="封存改名","archived rename survives reload");
   await Request(path,200,edit("restore",id,""),key());
   await Page(id);
   Check(!sessions.Archived(c)&&(await Request("/api/rooms",200)).Contains(id),"restore reopens chat");
  }
  static async Task Test(){
   var chat=new Mobile01();
   DateTime now=DateTime.UtcNow;
   for(int stage=0;stage<4;stage++){
    string code;
    var api=new MobileApi(chat,out code,()=>now);
    using(var server=new MobileHttp(api,0))
    using(http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new Uri(server.Origin),Timeout=TimeSpan.FromSeconds(10)}){
     string pair=json.Serialize(new{code});
     if(stage==0){
      now=now.AddMinutes(2);
      await Request("/api/pair",401,pair);
      Check(true,"expired code");
      continue;
     }
     if(stage==1){
      for(int i=0;i<5;i++)await Request("/api/pair",401,"{\"code\":\"wrong\"}");
      await Request("/api/pair",401,pair);
      Check(true,"attempt limit");
      continue;
     }
     if(stage==3){
      await Request("/api/status",401);
      Check(true,"old credential rejected by isolated in-memory instance");
      token=json.Deserialize<Dictionary<string,string>>(await Request("/api/pair",200,pair))["token"];
      await Request("/api/status",200);
      Check(true,"replacement credential accepted");
      now=now.AddDays(30);
      await Request("/api/status",401);
      Check(true,"token expiry");
      continue;
     }
     var endpoint=(IPEndPoint)((TcpListener)Field(server,"listener")).LocalEndpoint;
     Check(endpoint.Address.Equals(IPAddress.Loopback)&&endpoint.Port>0,"loopback only");
     foreach(string path in new[]{"/api/status","/api/rooms","/api/messages"})
      await Request(path,401,path.EndsWith("messages")?"{}":null);
     await Request("/api/history",401,"{}");
     await Request("/api/search",401,"{}");
     Check(true,"search requires bearer before parsing");
     await Request("/api/tasks",401);
     await Request("/api/task",401,"{}");
     await Request("/api/candidates",401);
     await Request("/api/candidate",401,"{}");
     await Request("/api/manage",401);
     await Request("/api/manage",401,"{}");
     Check(true,"management list and edits require bearer");
     Check(true,"candidate routes require bearer");
     Check(true,"task list and detail require bearer");
     Check(true,"all protected routes require bearer");
     await Request("/api/pair",403,pair,null,true);
     Check(true,"foreign origin blocked");
     var credentials=await Request("/api/pair",200,pair);
     token=json.Deserialize<Dictionary<string,string>>(credentials)["token"];
     Check(Convert.FromBase64String(token).Length==32,"pair and exchange");
     string valid=token;
     token=(token[0]=='A'?"B":"A")+token.Substring(1);
     await Request("/api/status",401);
     token=valid;
     Check(true,"wrong bearer rejected");
     using(var sha=System.Security.Cryptography.SHA256.Create())
      Check(sha.ComputeHash(Encoding.UTF8.GetBytes(token)).SequenceEqual((byte[])Field(api,"tokenHash"))&&
       !api.GetType().GetFields(BindingFlags.Instance|BindingFlags.NonPublic).Any(f=>f.FieldType==typeof(string)),"server hash only");
     await Request("/api/pair",401,pair);
     Check(true,"single use");
     Check((await Request("/api/status",200)).Contains(chat.settings.Model),"status");
     var rooms=await Request("/api/rooms",200);
     Check(rooms.Contains(chat.side.Id)&&!rooms.Contains("Messages"),"metadata");
     await chat.CheckSearch();
     await chat.CheckPages(rooms);
     await chat.CheckTimes();
     chat.offline=true;
     await Page(chat.main.Id,"",503);
     await Request("/api/status",503);
     chat.offline=false;
     Check(true,"preview outage");
     string key=Guid.NewGuid().ToString("N"),body=json.Serialize(new{room=chat.side.Id,text="你好"});
     var replies=await Task.WhenAll(Request("/api/messages",200,body,key),Request("/api/messages",200,body,key));
     Check(replies[0].Contains("合成回覆 · 副室 · 你好")&&chat.main.Messages.Count==0&&chat.side.Messages.Count==2,"runtime round trip and isolation");
     Check(!replies[0].Contains("候選資料")&&chat.side.Messages.Last().Text=="合成回覆 · 副室 · 你好","mobile response and stored history exclude candidate echo");
     Check((await Page(chat.side.Id)).Contains("你好")&&!(await Page(chat.twin.Id)).Contains("你好")&&!(await Page(chat.main.Id)).Contains("你好"),"device token reads only requested room");
     Check(replies[0]==replies[1]&&await Request("/api/messages",200,body,key)==replies[0]&&chat.calls==1,"concurrent and later retries");
     await Request("/api/messages",409,body.Replace("你好","不同"),key);
     Check(true,"conflicting key");
     await Request("/api/messages",404,body.Replace(chat.side.Id,Guid.NewGuid().ToString("N")),Guid.NewGuid().ToString("N"));
     Check(true,"unknown room");
     await Request("/api/messages",400,body);
     Check(true,"missing key");
     foreach(var bad in new[]{"{","[]","{}","{text:1}",body.Replace("你好",new string('a',1001)),body.Replace("{","{\"text\":\"x\","),body+"{}"})
      await Request("/api/messages",400,bad,key);
     Check(true,"malformed, duplicate and long input");
     await Request("/api/messages",413,new string('a',8193),key);
     Check(true,"body limit");
     await Request("/api/status?x=y",400);
     Check(true,"queries blocked");
     foreach(var path in new[]{"/","/app.css","/app.js","/icon.svg"})await Request(path,200);
     var manifest=json.Deserialize<Dictionary<string,object>>(await Request("/manifest.webmanifest",200));
     Check((string)manifest["display"]=="fullscreen"&&(string)manifest["start_url"]=="/","manifest and embedded assets");
     var sw=await Request("/sw.js",200);
     Check(sw.Contains("cache.addAll(shell)")&&sw.Contains("!shell.includes(url.pathname)")&&sw.Contains("r.headers.has('Authorization')")&&!sw.Contains("/api")&&!sw.Contains("cache.put"),"static cache allowlist");
     using(ChannelScope.PrivateQuestion()){
      bool denied=false;
      try{await chat.Send(chat.main.Id,"測試",CancellationToken.None);}
      catch(InvalidOperationException){denied=true;}
      Check(denied&&chat.main.Messages.Count==0,"private context blocked");
     }
     await chat.CheckCandidates();
     await chat.CheckTasks();
     await chat.CheckManagement();
    }
   }
  }
  [STAThread] static void Main(string[] args){
   SecureFiles.Home=AppDomain.CurrentDomain.BaseDirectory;
   Storage.Root=Path.Combine(SecureFiles.Home,"fixture");
   Directory.CreateDirectory(Storage.Root);
   if(args.Length==2){Desktop(args[0],args[1]);return;}
   if(args.Single()=="preview"){
    string code;
    var chat=new Mobile01();
    chat.Scenario(false);
    chat.CandidatesScenario("candidates");
    using(var server=new MobileHttp(new MobileApi(chat,out code),0)){
     Console.WriteLine("SYNTHETIC ONLY  "+server.Origin+"  code "+code+"  (120s)  Enter to stop");
     Console.WriteLine("offline / online, empty / tasks / alternate / failed, busy / idle, quiet / day, candidates / clear / race. Empty line stops preview.");
     string command;
     while(!String.IsNullOrEmpty(command=Console.ReadLine())){
      if(command=="offline"||command=="online")chat.offline=command=="offline";
      if(command=="revoke")server.Reset(new MobileApi(chat));
      if(command=="empty")chat.empty=true;
      if(command=="candidates"||command=="clear"||command=="race")chat.CandidatesScenario(command);
      if(command=="failed"){Seed(chat.plain,"失敗");chat.empty=false;}
      if(command=="tasks"||command=="alternate")chat.Scenario(command=="alternate");
      if(command=="busy"||command=="idle")chat.busy=command=="busy";
      if(command=="quiet"||command=="day")chat.quiet=command=="quiet";
      Console.WriteLine(chat.offline?"offline (503)":"online");
     }
    }
   }else{
    try{
     Test().GetAwaiter().GetResult();
     int mobile=count;
     Console.WriteLine("Mobile01 "+mobile+" passed");
     Desktop("test","Off");
     Console.WriteLine("Mobile05 "+(count-mobile)+" passed");
     int desktop=count;
     PairingPersistence();
     Console.WriteLine("MobilePairing "+(count-desktop)+" passed");
    }
    catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);Environment.ExitCode=1;return;}
    Console.WriteLine(count+" passed");
   }
  }
 }
}
