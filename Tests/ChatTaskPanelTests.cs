using System;using System.IO;using System.Linq;using System.Reflection;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Windows.Media.Imaging;using WhaleDesk;
class ChatTaskPanelTests {
 static BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;static List<string> report=new List<string>();static Func<ActionReview,CancellationToken,Task<bool>> yes=(r,t)=>Task.FromResult(true);static void Check(bool ok,string text){if(!ok)throw new Exception(text);report.Add("PASS: "+text);}static void Set(object o,string name,object v){o.GetType().GetField(name,hidden).SetValue(o,v);}static void Invoke(object o,string name){o.GetType().GetMethod(name,hidden).Invoke(o,null);}static Conversation Current(Host h){return (Conversation)typeof(ChatWindow).GetField("current",hidden).GetValue(h.Chat);}
 class Brain:ITaskBrain {public Task<string> Text(string i,string d,CancellationToken t){return Task.FromResult(i.StartsWith("只輸出 JSON")?"{\"steps\":[{\"kind\":\"select_files\",\"argument\":\"{\\\"category\\\":\\\"圖片\\\"}\",\"path\":\"\"},{\"kind\":\"analyze\",\"argument\":\"列出圖片檔名\",\"path\":\"\"}]}":i.StartsWith("逐步核對")?"{\"decision\":\"execute\",\"question\":\"\"}":"圖片清單已整理。");}}
 class Actions:IAgentActions,IAgentVerifier {AgentActions inner;public TaskCompletionSource<bool> Enter=new TaskCompletionSource<bool>(),Hold=new TaskCompletionSource<bool>();public Actions(Settings s){inner=new AgentActions(new Brain(),yes,s);}public async Task<string> Execute(AgentTask t,AgentStep s,string context,CancellationToken token){if(s.Kind=="analyze"){Enter.TrySetResult(true);using(token.Register(()=>Hold.TrySetCanceled()))await Hold.Task;}return await inner.Execute(t,s,context,token);}public Task Verify(AgentTask t,AgentStep s,CancellationToken ct){return inner.Verify(t,s,ct);}}
 class Model:ISundayModel {public Task<ModelReply> Plan(Settings s,Conversation c,object[] tools,Action<string,string> d,CancellationToken t){return Task.FromResult(new ModelReply{Finish="tool_calls",Calls=new List<ToolCall>{new ToolCall{Name=c.Messages.Last(m=>m.Role=="user").Text.StartsWith("建立")?"create_task":"continue_task",Arguments="{}"}}});}public Task<ModelReply> Continue(Settings s,Conversation c,ToolCall a,ToolOutcome b,object[] ts,Action<string,string>d,CancellationToken t){return Plan(s,c,ts,d,t);}public Task<ModelReply> Ground(Settings s,ToolOutcome o,Action<string,string>d,CancellationToken t){throw new Exception();}public Task<string> Ask(Settings s,ToolOutcome o,CancellationToken t){return Task.FromResult("fixture");}}
 static IEnumerable<T> Desc<T>(DependencyObject root)where T:DependencyObject{for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var c=VisualTreeHelper.GetChild(root,i);if(c is T)yield return (T)c;foreach(var x in Desc<T>(c))yield return x;}}
 static void Click(DependencyObject root,string title){Desc<Button>(root).Single(b=>Convert.ToString(b.Content)==title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
 static async Task Send(Host h,string text){((TextBox)h.Chat.Window.FindName("Input")).Text=text;await (Task)typeof(ChatWindow).GetMethod("Send",hidden).Invoke(h.Chat,null);}
 static void Capture(Visual v,int width,int height,string file){var b=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);b.Render(v);var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(b));using(var s=File.Create(file))e.Save(s);}
 [STAThread]static int Main(string[] args){string root=Path.GetFullPath(args[0]);SecureFiles.Home=Path.Combine(root,"App");Storage.Root=Path.Combine(SecureFiles.Home,"Data");Directory.CreateDirectory(Storage.Root);Directory.CreateDirectory(Path.Combine(SecureFiles.Home,"Source"));File.Copy(args[1],Path.Combine(SecureFiles.Home,"Source","Chat.xaml"),true);string input=Path.Combine(root,"Input");Directory.CreateDirectory(input);string pic=Path.Combine(input,"sunrise.png");var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){dc.DrawRectangle(Brushes.MidnightBlue,null,new Rect(0,0,300,180));dc.DrawEllipse(Brushes.Gold,null,new Point(150,90),48,48);}Capture(drawing,300,180,pic);
 var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Host host=null;app.Dispatcher.BeginInvoke(new Action(async()=>{try{
  var s=new Settings{AutoStartModel=false,SearchFolders=new List<string>(),ExtraApps=new List<string>()};Storage.SaveSettings(s);host=new Host();Set(host.Chat,"initialized",true);Set(host.Chat,"ready",true);var actions=new Actions(s);Set(host.Tasks,"brains",(Func<ITaskBrain>)(()=>new Brain()));Set(host.Tasks,"actions",(Func<ITaskBrain,IAgentActions>)(b=>actions));Set(host.Tasks,"reviewer",yes);Set(host.Chat,"runtime",new SundayRuntime(new Model(),new LocalSundayTools(host.Tools,host.Tasks),new LocalSundayRunStore()));host.Chat.Window.Show();var c=Current(host);c.TaskOptions=new ChatTaskOptions{Folder=input,SelectedNames=new List<string>{"sunrise.png"}};
  await Send(host,"建立任務：找出選定圖片並列出檔名。");host.Chat.Window.UpdateLayout();Check(Desc<Button>(host.Chat.Window).Any(b=>Convert.ToString(b.Content)=="執行計畫"),"chat renders a plan card with a model-mediated execution button");Check(Desc<TextBlock>(host.Chat.Window).Any(t=>t.Text.Contains("篩選檔案"))&&!Desc<TextBlock>(host.Chat.Window).Any(t=>t.Text.Contains("select_files")),"task card explains file filtering in user-facing Traditional Chinese");
  await Send(host,"執行計畫");await actions.Enter.Task;host.Chat.Window.Hide();Invoke(host.Chat,"New");var other=Current(host);
  var picker=(ComboBox)host.Chat.Window.FindName("Sessions");
  var rename=(MenuItem)host.Chat.Window.FindName("RenameRoom");
  var archive=(MenuItem)host.Chat.Window.FindName("ArchiveRoom");
  Check(picker.SelectedIndex==1 && rename.IsEnabled && archive.IsEnabled,"new side stays below pinned main");
  picker.SelectedIndex=0;
  Check(Current(host)==c && c.Title=="主聊天室" && !rename.IsEnabled && !archive.IsEnabled,"switch back to protected main after first send");
  picker.SelectedIndex=1;
  Check(Current(host)==other && rename.IsEnabled && archive.IsEnabled,"switch back to editable side");
  actions.Hold.SetResult(true);await host.Tasks.Wait(c.PendingTaskId);
  // The task queues its desktop completion before signalling Done.
  await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
  Check(AutonomousTasks.Read(c.PendingTaskId).Status=="完成"&&!host.Chat.Window.IsVisible,"background execution completes while the chat window is hidden");Check(!other.Messages.Any(m=>m.AutonomousTaskId==c.PendingTaskId)&&c.Messages.Last().AutonomousTaskId==c.PendingTaskId,"completion is delivered only to the originating conversation after switching chats");Check(Storage.LoadChats().Any(x=>x.Id==c.Id&&x.Messages.Count(m=>m.AutonomousTaskId==c.PendingTaskId)>=3),"task notifications persist with the original conversation");
  host.Chat.Window.Show();((Button)host.Chat.Window.FindName("TasksButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));var center=app.Windows.Cast<Window>().Single(w=>w.Title=="7RD // SUNDAY · 背景任務");center.UpdateLayout();var list=Desc<ListBox>(center).Single();list.SelectedIndex=0;Capture(center,(int)center.ActualWidth,(int)center.ActualHeight,Path.Combine(root,"task-center.png"));Check(((AgentTask)list.SelectedItem).Status=="完成","task center reflects the persisted background result");Click(center,"回到任務對話");host.Chat.Window.UpdateLayout();Check(Current(host).Id==c.Id,"task center returns to the correct originating chat");Check(Desc<Image>(host.Chat.Window).Any(i=>i.Source is BitmapSource&&((BitmapSource)i.Source).PixelWidth==200),"verified image appears as a thumbnail directly on the task result card");Capture(host.Chat.Window,(int)host.Chat.Window.ActualWidth,(int)host.Chat.Window.ActualHeight,Path.Combine(root,"task-card.png"));Click(host.Chat.Window,"預覽結果");var preview=app.Windows.Cast<Window>().Single(w=>w.Title.Contains("sunrise.png"));preview.UpdateLayout();Check(Desc<Image>(preview).Any(i=>i.Source is BitmapSource),"image preview opens inside the assistant without launching a program");preview.Close();
  ((Button)host.Chat.Window.FindName("TasksButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  center=app.Windows.Cast<Window>().Single(w=>w.Title=="7RD // SUNDAY · 背景任務");
  // Queue the inspection before ShowDialog enters its nested dispatcher loop.
  var inspect=app.Dispatcher.InvokeAsync(()=>{
   var w=app.Windows.Cast<Window>().Single(x=>x.Title=="7RD // SUNDAY · 聊天任務設定");
   try{
    w.UpdateLayout();
    return Desc<Button>(w).Any(b=>Convert.ToString(b.Content)=="只使用指定檔案")&&Desc<CheckBox>(w).Count()==3;
   }finally{w.Close();}
  });
  Click(center,"新任務設定");
  Check(await inspect.Task,"task settings expose file scope and separate web, script, Codex choices");
  center.Close();
  DiscordBot.Attach(host);
  Invoke(host.Chat,"New");
  var shared=Current(host);
  try{DiscordBot.BindChat();throw new Exception("binding accepted");}catch(InvalidOperationException){}
  var context=new List<object>();
  try{await host.Chat.DiscordContext(shared.Id,"fixture",context,CancellationToken.None);throw new Exception("read accepted");}catch(InvalidOperationException){}
  try{await host.Chat.DiscordAppend(shared.Id,"","fixture","answer",CancellationToken.None);throw new Exception("write accepted");}catch(InvalidOperationException){}
  Check(context.Count==0&&shared.Messages.Count==0,"legacy binding cannot read or append");
  Invoke(host.Chat,"New");
  Check(Current(host).Messages.Count==0,"new chat has no DM history");
  int count=picker.Items.Count;
  archive.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
  Check(picker.Items.Count==count-1 && Current(host)==c && !archive.IsEnabled && !rename.IsEnabled,"archiving side returns to protected main");
 }catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}finally{if(host!=null){host.Quitting=true;host.Chat.Cancel();host.Pet.Stop();host.Dispose();foreach(var w in app.Windows.Cast<Window>().ToArray())w.Close();}File.WriteAllLines(Path.Combine(root,"ChatTaskPanelTests.txt"),report);app.Shutdown();}}));app.Run();return Environment.ExitCode;}
}
