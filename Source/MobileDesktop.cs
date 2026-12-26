using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Forms=System.Windows.Forms;

namespace WhaleDesk {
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
    if(MessageBox.Show("只在本機開放。配對的瀏覽器可查看聊天室名稱、發問與取得含記憶脈絡的回覆。要啟用至本次結束嗎？",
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
  IEnumerable<Conversation> MobileRooms(){
   ChannelScope.DesktopWrite();
   if(rooms.ReadOnly||questionWindow!=null||questionRunning!=0)throw new MobileError(409,"busy");
   return rooms.Chats.GroupBy(c=>Guid.Parse(c.Id)).Where(g=>g.Count()==1).Select(g=>g.First())
    .Where(c=>c.Id.Length==32&&!rooms.Archived(c));
  }
  Task<object> IMobileChat.Status(){
   return Window.Dispatcher.InvokeAsync<object>(()=>new{online=!host.Quitting,ready=ready&&!connectionFailed,model=host.Settings.Model,busy=MobileBusy()}).Task;
  }
  Task<object> IMobileChat.Rooms(){
   return Window.Dispatcher.InvokeAsync<object>(()=>new{rooms=MobileRooms().Select(c=>new{id=c.Id,name=rooms.MobileName(c),main=c.IsMain}).ToArray()}).Task;
  }
  Task<string> IMobileChat.Send(string room,string text,CancellationToken stop){
   return Window.Dispatcher.InvokeAsync<Task<string>>(()=>SendMobile(room,text,stop)).Task.Unwrap();
  }
  async Task<string> SendMobile(string room,string text,CancellationToken stop){
   stop.ThrowIfCancellationRequested();
   if(MobileBusy())throw new MobileError(409,"busy");
   if(!ready||connectionFailed)throw new MobileError(503,"offline");
   var target=MobileRooms().SingleOrDefault(c=>c.Id==room);
   if(target==null)throw new MobileError(404,"room");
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
