using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Forms=System.Windows.Forms;

namespace WhaleDesk {
 // Construct and project on the dispatcher. Never enumerate live messages on HTTP threads.
 internal sealed class MobileView {
  internal const int PageSize=24;
  readonly DesktopSessions sessions;
  readonly Conversation[] all,visible;
  internal MobileView(DesktopSessions rooms,bool privateMode){
   ChannelScope.DesktopWrite();
   if(rooms.ReadOnly||privateMode)throw new MobileError(409,"busy");
   sessions=rooms;
   Guid id;
   all=rooms.Chats.Where(c=>Guid.TryParse(c.Id,out id)).GroupBy(c=>Guid.Parse(c.Id))
    .Where(g=>g.Count()==1).Select(g=>g.First())
    .Where(c=>Guid.TryParseExact(c.Id,"N",out id))
    .OrderByDescending(c=>c.IsMain).ToArray();
   visible=all.Where(c=>!rooms.Archived(c)).ToArray();
  }
  internal object Manage(string action,string room,string name){
   if(action==null)return new{active=ActiveRooms(),rooms=all.OrderBy(sessions.Archived).Select(c=>new{
    id=c.Id,main=c.IsMain,name=sessions.MobileName(c),archived=sessions.Archived(c)
   }).ToArray()};
   if(action=="create"){
    var created=new Conversation();
    Storage.Save(created);
    sessions.Chats.Insert(0,created);
    return new{id=created.Id};
   }
   var target=all.SingleOrDefault(c=>c.Id==room);
   if(target==null||target.IsMain)throw new MobileError(404,"target");
   switch(action){
    case "rename":sessions.Rename(target,name);break;
    case "archive":
     if(sessions.Main==null)throw new MobileError(409,"busy");
     sessions.Archive(target,true);break;
    case "restore":sessions.Archive(target,false);break;
    default:throw new MobileError(400,"invalid");
   }
   return new{id=target.Id};
  }
  internal Conversation Find(string room){
   var target=visible.SingleOrDefault(c=>c.Id==room);
   if(target==null)throw new MobileError(404,"room");
   return target;
  }
  Dictionary<string,string> Names(){
   var rows=visible.Select(c=>new{id=c.Id,main=c.IsMain,
    name=sessions.MobileName(c).Replace('\r',' ').Replace('\n',' ').Trim()}).ToArray();
   var names=rows.ToLookup(r=>r.name,StringComparer.OrdinalIgnoreCase);
   return rows.ToDictionary(r=>r.id,r=>{
    var group=names[r.name];
    string name=r.name;
    if(!r.main&&group.Count()>1){
     int length=8;
     while(group.Any(other=>other!=r&&other.id.StartsWith(r.id.Substring(0,length),StringComparison.OrdinalIgnoreCase)))length++;
     name+=" · "+r.id.Substring(0,length);
    }
    return name;
   });
  }
  object ActiveRooms(){
   var names=Names();
   return visible.Select(c=>new{id=c.Id,name=names[c.Id],main=c.IsMain}).ToArray();
  }
  internal object List(){return new{rooms=ActiveRooms()};}
  static string Label(string value,string fallback){
   if(String.IsNullOrWhiteSpace(value)||value.Length>80||
    System.Text.RegularExpressions.Regex.IsMatch(value,@"(?i)[^\p{L}\p{N} ._·:+-]|token|bearer|secret|password|api[ _-]?key|sk-|密碼|金鑰|[a-z0-9_-]{32,}"))return fallback;
   return value;
  }
  internal static object Status(bool online,bool ready,bool busy,string model,int? attempts,int? seconds,bool? quiet){
   return new{online,ready,busy,model=Label(model,"未顯示"),attempts,attemptLimit=ProactiveClockPolicy.Limit,
    seconds,secondsLimit=ProactiveClockPolicy.DailySeconds,quiet};
  }
  static string Preview(string text){
   // Check the entire value before shortening it. Never project source messages.
   if(System.Text.RegularExpressions.Regex.IsMatch(text,
    @"(?i)[^\p{L}\p{N} ，。！？、；：·._+-]|token|bearer|sk-|草稿|私人|私密|日記|discord|[a-z0-9_-]{32,}|\d{7,}")||
    MemoryPolicy.Sensitive(text))return null;
   return text.Length>64?text.Substring(0,64)+"…":text;
  }
  internal object Candidates(ChatRoomStore store,string id,bool approve,CancellationToken stop){
   var cards=new List<object>();
   var names=Names();
   var rooms=store==null?new RoomInfo[0]:store.ListRooms(false);
   var journal=store==null?new Recall[0]:store.DesktopHistory();
   var active=journal.Where(r=>r.State==RecallState.Confirmed).ToLookup(r=>r.Topic);
   var sources=rooms.Where(r=>names.ContainsKey(r.Id.ToString("N"))).ToDictionary(r=>r.Id,r=>{
    string key=r.Id.ToString("N");
    string fallback=r.IsMain?"主室":"副室 "+key.Substring(0,8);
    return Preview(names[key])==null?fallback:Label(names[key],fallback);
   });
   foreach(var r in journal.Reverse()){
    if(r.State!=RecallState.Candidate||!sources.ContainsKey(r.Room))continue;
    string key=SecureFiles.HashText(r.Room.ToString("N")+":"+r.Version+":"+r.CreatedUtc);
    if(id!=null&&id!=key)continue;
    string summary=Preview(r.Text);
    // Match RecallWindow's conflict hint. DecideRecall also checks replace=0 under lock.
    bool reviewable=summary!=null&&r.Parent==0&&!active[r.Topic].Any(x=>x.Visible(r.Room)&&
     (r.Scope==ContextScope.Room||x.Scope==ContextScope.DesktopShared));
    if(id!=null){
     if(!reviewable)throw new MobileError(409,"desktop");
     try{
      store.RecallSource(r.Room,r.Version);
      stop.ThrowIfCancellationRequested();
      store.DecideRecall(r.Version,approve);
     }catch(InvalidOperationException){throw new MobileError(404,"candidate");}
     return new{result=approve?"approved":"rejected"};
    }
    cards.Add(new{id=key,kind="記憶",room=sources[r.Room],summary=summary??"內容已遮蔽",
     scope=r.Scope==ContextScope.Room?"僅本室":"桌面共用",status="待確認",reviewable,
     created=new DateTime(r.CreatedUtc,DateTimeKind.Utc).ToString("o")});
    if(cards.Count>PageSize)break;
   }
   if(id!=null)throw new MobileError(404,"candidate");
   // RecallWindow.ShowSummaries is read-only, even for a pending summary.
   foreach(var source in sources){
    if(cards.Count>PageSize)break;
    foreach(var s in store.Summaries(source.Key).Reverse()){
     if(s.State!=SummaryState.Candidate)continue;
     cards.Add(new{id=(string)null,kind="摘要",room=source.Value,summary=Preview(s.Text)??"內容已遮蔽",
      scope="僅本室",status="待確認",reviewable=false,
      created=new DateTime(s.CreatedUtcTicks,DateTimeKind.Utc).ToString("o")});
     if(cards.Count>PageSize)break;
    }
   }
   return new{candidates=cards.Take(PageSize).ToArray(),limited=cards.Count>PageSize};
  }
  internal const int TaskLimit=24;
  static string CardId(Conversation c){
   return SecureFiles.HashText(c.Id+":"+c.PendingTaskId);
  }
  static bool Linked(Conversation c,Message m){
   return Visible(m)&&m.Source=="tool"&&!m.Incomplete&&m.AutonomousTaskId!=null&&m.AutonomousTaskId==c.PendingTaskId;
  }
  static string StepName(AgentStep s){
   switch(s.Kind){
    case "analyze":case "codex_analyze":return "分析資料";
    case "write_report":return "撰寫報告";
    case "research":case "read_page":return "查閱網頁";
    case "knowledge":return "查閱知識";
    case "organize":case "organize_selected":return "整理檔案";
    case "read_selected":return "讀取檔案";
    case "select_files":case "search_files":return "尋找檔案";
    case "open_app":return "開啟應用程式";
    default:return "程式工作";
   }
  }
  static object Card(Conversation c,string name){
   var task=ChatTaskService.Bound(c);
   string status=task.Status;
   switch(status){
    case "待核准":status="等待批准";break;
    case "排隊中":case "執行中":case "等待補充":case "完成":case "未完成":
    case "失敗":case "已停止":case "中斷，需確認後繼續":break;
    default:return null;
   }
   bool pending=task.Status=="待核准";
   var verified=task.Steps.Where(s=>s.Verified&&s.Status=="完成").ToArray();
   // Never project goal, question, arguments, results or evidence text.
   string summary=String.Join("、",verified.Select(StepName));
   if(summary.Length>32)summary=summary.Substring(0,summary.LastIndexOf('、',31))+"…";
   var stamp=System.IO.File.GetLastWriteTimeUtc(AutonomousTasks.RecordPath(task.Id));
   return new{id=CardId(c),room=Label(name,c.IsMain?"主室":"副室 "+c.Id.Substring(0,8)),
    title=pending?"背景任務":StepName(task.Steps.First()),status,
    created=task.Created.ToUniversalTime().ToString("o"),updated=stamp.Year<=1601?null:stamp.ToString("o"),
    verified=pending?(int?)null:verified.Length,total=pending?(int?)null:task.Steps.Count,
    failed=pending?(int?)null:task.Steps.Count(s=>s.Status=="失敗"),
    summary=pending||summary.Length==0?null:summary};
  }
  internal object Tasks(string id){
   var names=Names();
   var cards=new List<object>();
   bool limited=false,unavailable=false;
   int count=0;
   foreach(var c in visible){
    Guid key;
    if(!Guid.TryParseExact(c.PendingTaskId,"N",out key)||(id!=null&&id!=CardId(c))||
       !c.Messages.Any(m=>Linked(c,m)))continue;
    if(count++>=TaskLimit){limited=true;break;}
    object card;
    try{card=Card(c,names[c.Id]);}
    catch(System.IO.IOException){card=null;}
    catch(UnauthorizedAccessException){card=null;}
    catch(ArgumentException){card=null;}
    catch(InvalidOperationException){card=null;}
    if(card==null){unavailable=true;continue;}
    if(id!=null)return new{task=card};
    cards.Add(card);
   }
   if(id!=null)throw new MobileError(404,"task");
   return new{tasks=cards,limited,unavailable};
  }
  static string Kind(Message m){
   string kind;
   if(m.ImageId!=null||m.Source=="vision")kind="image";
   else if(m.TaskId!=null||m.AutonomousTaskId!=null)kind="task";
   else if(m.Files!=null||m.Knowledge!=null)kind="attachment";
   else if(m.Source=="tool"||m.Role=="tool"||m.Apps!=null||m.Help!=null||m.LaunchEvidence!=null||
           m.LaunchedAppId!=null||m.LaunchProcessId!=0)kind="tool";
   else if(String.IsNullOrEmpty(m.Text)||m.Text.Length>12000||
           System.Text.RegularExpressions.Regex.IsMatch(m.Text,@"(?i)[a-z]:\\|(?<![a-z])[a-z]:/|\\\\|file:/{1,3}"))kind="other";
   else kind="text";
   return kind;
  }
  static string Created(Message m){
   return m.CreatedUtc.HasValue?m.CreatedUtc.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ",System.Globalization.CultureInfo.InvariantCulture):null;
  }
  static object Project(Conversation c,Message m){
   string kind=Kind(m),created=Created(m);
   if(kind=="task"&&Linked(c,m))return new{role=m.Role,kind,created,text=(string)null,incomplete=false,card=CardId(c)};
   return new{role=m.Role,kind,created,text=kind=="text"?m.Text:null,incomplete=m.Incomplete};
  }
  static string Cursor(Conversation c,int index){
   string offset=index.ToString(System.Globalization.CultureInfo.InvariantCulture);
   return offset+"."+SecureFiles.HashText(c.Id+":"+offset+":"+c.Messages[index].Id);
  }
  static bool Visible(Message m){
   return m!=null&&m.Completion==null&&(m.Role=="user"||m.Role=="assistant"||m.Role=="tool")&&
    (String.IsNullOrEmpty(m.Source)||m.Source=="tool"||m.Source=="vision");
  }
  internal object Search(string room,string query){
   var c=Find(room);
   var results=new List<object>();
   for(int i=c.Messages.Count-1;i>=0;i--){
    var m=c.Messages[i];
    // Only search text that history would expose, before clipping any snippet.
    if(!Visible(m)||Kind(m)!="text")continue;
    int hit=m.Text.IndexOf(query,StringComparison.OrdinalIgnoreCase);
    if(hit<0)continue;
    if(results.Count==PageSize)return new{results,limited=true};
    int start=Math.Max(0,hit-32),end=Math.Min(m.Text.Length,hit+query.Length+32);
    if(Char.IsLowSurrogate(m.Text[start]))start++;
    if(end<m.Text.Length&&Char.IsLowSurrogate(m.Text[end]))end--;
    string snippet=(start>0?"…":"")+m.Text.Substring(start,end-start)+(end<m.Text.Length?"…":"");
    results.Add(new{role=m.Role,created=Created(m),snippet,cursor="at:"+Cursor(c,i)});
   }
   return new{results,limited=false};
  }
  internal object History(string room,string cursor){
   var c=Find(room);
   int end=c.Messages.Count,target=-1;
   bool jump=cursor.StartsWith("at:",StringComparison.Ordinal);
   if(jump)cursor=cursor.Substring(3);
   if(jump||cursor.Length!=0){
    int dot=cursor.IndexOf('.');
    if(dot<1||dot>10||!Int32.TryParse(cursor.Substring(0,dot),out end)||end<(jump?0:1)||
       end>=c.Messages.Count||!Visible(c.Messages[end])||cursor!=Cursor(c,end))throw new MobileError(404,"room");
    if(jump){
     target=end++;
     int newer=PageSize/2;
     while(end<c.Messages.Count&&newer>0)if(Visible(c.Messages[end++]))newer--;
    }
   }
   var items=new List<object>();
   int after=0;
   while(end>0&&items.Count<PageSize){
    var m=c.Messages[--end];
    if(end==target)after=items.Count;
    if(Visible(m))items.Add(Project(c,m));
   }
   items.Reverse();
   int anchor=end;
   while(end>0&&!Visible(c.Messages[end-1]))end--;
   string next=end>0?Cursor(c,anchor):null;
   if(jump)return new{messages=items,next,focus=items.Count-1-after};
   return new{messages=items,next};
  }
 }

 internal static class MobileTurn {
  internal static async Task<string> Run(SundayRuntime runtime,Settings settings,Conversation target,string text,CancellationToken stop){
   ChannelScope.DesktopWrite();
   stop.ThrowIfCancellationRequested();
   var user=new Message("user"){Text=text};
   var run=await runtime.RunText(settings,target,user,stop);
   stop.ThrowIfCancellationRequested();
   if(run.State!="completed"||run.Incomplete||run.UserMessageId!=user.Id||run.ConversationId!=target.Id)
    throw new MobileError(503,"incomplete");
   var answer=target.Messages.SingleOrDefault(m=>m.RuntimeTaskId==run.Id&&m.Role=="assistant"&&!m.Incomplete&&String.IsNullOrEmpty(m.Source));
   if(answer==null||String.IsNullOrWhiteSpace(answer.Text))throw new MobileError(503,"incomplete");
   return answer.Text;
  }
 }

 public partial class ChatWindow:IMobileChat {
  MobileController mobile;
  MobilePanel mobilePanel;
  internal void StopMobile(){
   if(mobile!=null)mobile.Dispose();
  }
  internal void AddMobileSwitch(Forms.ContextMenuStrip menu){
   mobile=new MobileController(this,host.Settings,17871,Storage.SaveSettings);
   var item=new Forms.ToolStripMenuItem();
   menu.Items.Insert(menu.Items.Count-1,item);
   menu.Opening+=delegate{item.Text="手機連線與配對 · "+(mobile.Active?"已啟用":mobile.Error==null?"已關閉":"啟用失敗");};
   item.Click+=delegate{ShowMobile();};
  }
  void ShowMobile(){
   if(host.Quitting)return;
   if(mobilePanel!=null){mobilePanel.Activate();return;}
   mobilePanel=new MobilePanel(mobile);
   mobilePanel.Closed+=delegate{mobilePanel=null;};
   mobilePanel.Show();
  }
  bool MobileBusy(){
   var state=ScheduleActivity();
   return state.Chat||state.Model||state.Jobs>0||preparingImage||questionWindow!=null||!Window.IsEnabled||host.Quitting;
  }
  MobileView MobileRooms(){
   return new MobileView(rooms,questionWindow!=null||questionRunning!=0);
  }
  Task<object> IMobileChat.History(string room,string cursor){
   return Window.Dispatcher.InvokeAsync<object>(()=>MobileRooms().History(room,cursor)).Task;
  }
  Task<object> IMobileChat.Search(string room,string query){
   return Window.Dispatcher.InvokeAsync<object>(()=>MobileRooms().Search(room,query)).Task;
  }
  Task<object> IMobileChat.Tasks(string id){
   return Window.Dispatcher.InvokeAsync<object>(()=>MobileRooms().Tasks(id)).Task;
  }
  Task<object> IMobileChat.Candidates(string id,bool approve,CancellationToken stop){
   return Window.Dispatcher.InvokeAsync<object>(()=>{
    stop.ThrowIfCancellationRequested();
    if(MobileBusy())throw new MobileError(409,"busy");
    var view=MobileRooms();
    ChatRoomStore store;
    try{store=new ChatRoomStore(DesktopRecall.DirectoryPath,initialize:false);}
    catch(System.IO.DirectoryNotFoundException){store=null;}
    return view.Candidates(store,id,approve,stop);
   }).Task;
  }
  Task<object> IMobileChat.Status(){
   return Window.Dispatcher.InvokeAsync<object>(()=>{
    var clock=host.Schedule==null||host.Schedule.Proactive==null?null:host.Schedule.Proactive.Last;
    return MobileView.Status(!host.Quitting,ready&&!connectionFailed,MobileBusy(),host.Settings.Model,
     clock==null?(int?)null:clock.Attempts,clock==null?(int?)null:clock.Seconds,clock==null?(bool?)null:clock.Quiet);
   }).Task;
  }
  Task<object> IMobileChat.Rooms(){
   return Window.Dispatcher.InvokeAsync<object>(()=>MobileRooms().List()).Task;
  }
  Task<object> IMobileChat.Manage(string action,string room,string name,CancellationToken stop){
   return Window.Dispatcher.InvokeAsync<object>(()=>{
    stop.ThrowIfCancellationRequested();
    if(action!=null&&(MobileBusy()||editing!=null||roomMenu.IsOpen))throw new MobileError(409,"busy");
    var result=MobileRooms().Manage(action,room,name);
    if(action!=null){
     if(rooms.Archived(current)){SwitchConversation(rooms.Main);Render();}
     RefreshSessions();
    }
    return result;
   }).Task;
  }
  Task<string> IMobileChat.Send(string room,string text,CancellationToken stop){
   return Window.Dispatcher.InvokeAsync<Task<string>>(()=>SendMobile(room,text,stop)).Task.Unwrap();
  }
  async Task<string> SendMobile(string room,string text,CancellationToken stop){
   stop.ThrowIfCancellationRequested();
   if(MobileBusy())throw new MobileError(409,"busy");
   if(!ready||connectionFailed)throw new MobileError(503,"offline");
   var target=MobileRooms().Find(room);
   if(host.Schedule!=null&&host.Schedule.Conversation!=null)host.Schedule.Conversation.Interacted();
   cancellation=CancellationTokenSource.CreateLinkedTokenSource(stop,SafetyPolicy.StopToken);
   cancellation.CancelAfter(TimeSpan.FromMinutes(4));
   busy=true;
   bool completed=false;
   try{
    BusyControls(true);
    host.Pet.BeginThinking();
    await host.Memory.Foreground();
    var answer=await MobileTurn.Run(runtime,host.Settings,target,text,cancellation.Token);
    completed=true;
    return answer;
   }finally{
    Interlocked.Exchange(ref lastChat,DateTime.UtcNow.Ticks);
    host.Memory.Idle();
    busy=false;
    bool cancelled=cancellation.IsCancellationRequested;
    cancellation.Dispose();cancellation=null;
    if(!host.Quitting){
     host.Pet.Finish(completed,cancelled);
     BusyControls(false);
     RefreshSessions();
     if(current==target)Render();
    }
   }
  }
 }
}
