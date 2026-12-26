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
  readonly Conversation[] visible;
  internal MobileView(DesktopSessions rooms,bool privateMode){
   ChannelScope.DesktopWrite();
   if(rooms.ReadOnly||privateMode)throw new MobileError(409,"busy");
   sessions=rooms;
   Guid id;
   visible=rooms.Chats.Where(c=>Guid.TryParse(c.Id,out id)).GroupBy(c=>Guid.Parse(c.Id))
    .Where(g=>g.Count()==1).Select(g=>g.First())
    .Where(c=>Guid.TryParseExact(c.Id,"N",out id)&&!rooms.Archived(c))
    .OrderByDescending(c=>c.IsMain).ToArray();
  }
  internal Conversation Find(string room){
   var target=visible.SingleOrDefault(c=>c.Id==room);
   if(target==null)throw new MobileError(404,"room");
   return target;
  }
  internal object List(){
   var rows=visible.Select(c=>new{id=c.Id,main=c.IsMain,
    name=sessions.MobileName(c).Replace('\r',' ').Replace('\n',' ').Trim()}).ToArray();
   var names=rows.ToLookup(r=>r.name,StringComparer.OrdinalIgnoreCase);
   return new{rooms=rows.Select(r=>{
    var group=names[r.name];
    string name=r.name;
    if(!r.main&&group.Count()>1){
     int length=8;
     while(group.Any(other=>other!=r&&other.id.StartsWith(r.id.Substring(0,length),StringComparison.OrdinalIgnoreCase)))length++;
     name+=" · "+r.id.Substring(0,length);
    }
    return new{r.id,name,r.main};
   }).ToArray()};
  }
  static object Project(Message m){
   string kind;
   if(m.ImageId!=null||m.Source=="vision")kind="image";
   else if(m.TaskId!=null||m.AutonomousTaskId!=null)kind="task";
   else if(m.Files!=null||m.Knowledge!=null)kind="attachment";
   else if(m.Source=="tool"||m.Role=="tool"||m.Apps!=null||m.Help!=null||m.LaunchEvidence!=null||
           m.LaunchedAppId!=null||m.LaunchProcessId!=0)kind="tool";
   else if(String.IsNullOrEmpty(m.Text)||m.Text.Length>12000||
           System.Text.RegularExpressions.Regex.IsMatch(m.Text,@"(?i)(?<![a-z])[a-z]:[\\/]|\\\\|file:/{1,3}"))kind="other";
   else kind="text";
   return new{role=m.Role,kind,text=kind=="text"?m.Text:null,incomplete=m.Incomplete};
  }
  static string Cursor(Conversation c,int index){
   string offset=index.ToString(System.Globalization.CultureInfo.InvariantCulture);
   return offset+"."+SecureFiles.HashText(c.Id+":"+offset+":"+c.Messages[index].Id);
  }
  static bool Visible(Message m){
   return m!=null&&m.Completion==null&&(m.Role=="user"||m.Role=="assistant"||m.Role=="tool")&&
    (String.IsNullOrEmpty(m.Source)||m.Source=="tool"||m.Source=="vision");
  }
  internal object History(string room,string cursor){
   var c=Find(room);
   int end=c.Messages.Count;
   if(cursor.Length!=0){
    int dot=cursor.IndexOf('.');
    if(dot<1||dot>10||!Int32.TryParse(cursor.Substring(0,dot),out end)||end<=0||
       end>=c.Messages.Count||!Visible(c.Messages[end])||cursor!=Cursor(c,end))throw new MobileError(404,"room");
   }
   var items=new List<object>();
   while(end>0&&items.Count<PageSize){
    var m=c.Messages[--end];
    if(Visible(m))items.Add(Project(m));
   }
   items.Reverse();
   int anchor=end;
   while(end>0&&!Visible(c.Messages[end-1]))end--;
   return new{messages=items,next=end>0?Cursor(c,anchor):null};
  }
 }

 internal static class MobileTurn {
  internal static async Task<string> Run(SundayRuntime runtime,Settings settings,Conversation target,string text,CancellationToken stop){
   ChannelScope.DesktopWrite();
   stop.ThrowIfCancellationRequested();
   var user=new Message{Role="user",Text=text};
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
  MobileHttp mobile;
  internal void StopMobile(){
   if(mobile==null)return;
   mobile.Dispose();
   mobile=null;
  }
  internal void AddMobileSwitch(Forms.ContextMenuStrip menu){
   var toggle=new Forms.ToolStripMenuItem();
   menu.Items.Insert(menu.Items.Count-1,toggle);
   menu.Opening+=delegate{toggle.Text=mobile==null?"啟用本次手機連線…":"關閉手機連線並撤銷配對";};
   toggle.Click+=delegate{
    if(mobile!=null){StopMobile();return;}
    if(MessageBox.Show("只在本機開放。配對的瀏覽器可查看所有可選聊天室的名稱與訊息歷史、發問與取得含記憶脈絡的回覆。要啟用至本次結束嗎？",
     "7RD · 手機連線",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    string code;
    var service=new MobileApi(this,out code);
    try{mobile=new MobileHttp(service,17871);}
    catch{service.Dispose();MessageBox.Show("無法開啟本機連線。");return;}
    MessageBox.Show(mobile.Origin+"\n配對碼　"+code+"\n兩分鐘內有效，最多五次。請勿分享。\n重新配對請先在系統匣關閉連線。","7RD · 本機配對");
   };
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
  Task<object> IMobileChat.Status(){
   return Window.Dispatcher.InvokeAsync<object>(()=>new{online=!host.Quitting,ready=ready&&!connectionFailed,model=host.Settings.Model,busy=MobileBusy()}).Task;
  }
  Task<object> IMobileChat.Rooms(){
   return Window.Dispatcher.InvokeAsync<object>(()=>MobileRooms().List()).Task;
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
