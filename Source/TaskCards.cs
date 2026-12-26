using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Windows.Media.Imaging;using System.Windows.Threading;using Forms=System.Windows.Forms;
namespace WhaleDesk {
 public static class TaskDisplay {
  public static string Step(AgentStep s,DateTime anchor){if(s.Kind=="select_files")return "篩選檔案 · "+TaskFileFilter.Parse(s.Argument).Describe(anchor);var names=new Dictionary<string,string>{{"research","網路研究"},{"read_page","讀取網頁"},{"knowledge","搜尋知識庫"},{"analyze","分析整理"},{"python","執行程式測試"},{"write_report","建立報告"},{"organize","整理資料夾"},{"open_app","開啟程式"},{"search_files","尋找檔案"},{"codex_analyze","委派 Codex 分析"},{"codex_develop","委派 Codex 開發"},{"read_selected","讀取選定文字檔"},{"organize_selected","整理選定檔案"}};string label;return (names.TryGetValue(s.Kind,out label)?label:s.Kind)+" · "+s.Argument+(String.IsNullOrEmpty(s.Path)?"":" → "+s.Path);}
 }
 public class TaskResultItem {public string Name;public string Kind;public Func<string> Path;public Func<string> Text;}
 public static class TaskResults {
  public static List<TaskResultItem> Files(AgentTask task,LocalTools tools){var files=new List<TaskResultItem>();foreach(var step in task.Steps.Where(s=>s.Verified)){
   if(step.EvidenceKind=="selected_files"&&step.SelectedFiles!=null&&!TaskFileSelection.ConsumedByVerifiedMove(task,step))foreach(var f in step.SelectedFiles){var file=f;files.Add(new TaskResultItem{Name=f.Name,Kind="選定檔案",Path=()=>{TaskFileSelection.Verify(new List<SelectedTaskFile>{file},task.Folder);return file.Path;}});}
   if(step.LocalResult!=null&&step.LocalResult.Files!=null)foreach(var f in step.LocalResult.Files){var file=f;files.Add(new TaskResultItem{Name=f.Name,Kind="搜尋結果",Path=()=>{if(!tools.CanAccess(file.Path))throw new IOException("檔案已不存在或不在允許範圍。");return file.Path;}});}
   if(step.EvidenceKind=="project_file"){var s=step;files.Add(new TaskResultItem{Name=System.IO.Path.GetFileName(s.Path),Kind="報告",Path=()=>{string content=new WorkService().ReadProject(s.Path);if(SecureFiles.HashText(content)!=s.EvidenceHash)throw new IOException("報告內容已改變。");return SecureFiles.Inside(new WorkService().Projects,s.Path);}});}
   if(step.EvidenceKind=="organized_files"){var journal=FileOrganizer.History().SingleOrDefault(p=>p.Id==step.EvidenceId);if(journal!=null)foreach(var f in journal.Items){var item=f;files.Add(new TaskResultItem{Name=System.IO.Path.GetFileName(f.Destination),Kind="整理結果",Path=()=>{string path=SecureFiles.Inside(journal.Root,item.Destination);SecureFiles.SingleLink(path);if(SecureFiles.HashFile(path)!=item.Hash)throw new IOException("整理結果已變更或撤銷。");return path;}});}}
   if(step.EvidenceKind=="python_run"){var work=new WorkService();var run=work.List().SingleOrDefault(t=>t.Id==step.EvidenceId);if(run!=null)foreach(var f in run.Artifacts){var artifact=f;files.Add(new TaskResultItem{Name=f.Name,Kind="Python 輸出",Path=()=>work.Artifact(run,artifact)});}}
   if(step.EvidenceKind=="codex_result_verified"){var child=LocalSundayRunStore.Read(step.EvidenceId);LocalSundayRunStore.RequireVerifiedExecutor(child.Id,child.ExecutorTaskId);var run=CodexTasks.List().SingleOrDefault(t=>t.Id==child.ExecutorTaskId);if(run!=null)foreach(var f in run.Files){var artifact=f;files.Add(new TaskResultItem{Name=f.Name,Kind="Codex 結果（尚未匯入）",Text=()=>CodexTasks.ReadResult(run,artifact)});}}
  }return files;}
  public static FrameworkElement Tile(TaskResultItem item,Window owner){
   var row=new StackPanel{Margin=new Thickness(0,6,0,8)};
   TaskViews.Summary(row,item.Kind+" · "+item.Name,"Accent");
   try{
    if(item.Path!=null&&FileHit.Kind(item.Name)=="圖片"){
     string path=item.Path();var bitmap=LoadImage(path,200);
     if(bitmap!=null)row.Children.Add(new Image{Source=bitmap,MaxHeight=140,MaxWidth=220,HorizontalAlignment=HorizontalAlignment.Left,Stretch=Stretch.Uniform});
    }
   }catch{NightPage.Label(row,"檔案已變更或無法預覽","Warning");}
   var button=NightPage.Button(row,"預覽結果");button.HorizontalAlignment=HorizontalAlignment.Left;
   var feedback=NightPage.Label(row,"","Warning");feedback.Visibility=Visibility.Collapsed;
   button.Click+=(s,e)=>{try{Preview(item,owner);feedback.Visibility=Visibility.Collapsed;}catch(Exception ex){feedback.Text=ex.Message;feedback.Visibility=Visibility.Visible;MessageBox.Show(owner,ex.Message,"結果預覽");}};
   return row;
  }
  internal static void Results(Panel body,List<TaskResultItem> files,Window owner){
   if(files.Count==0)return;
   NightPage.Label(body,"檔案結果 · "+files.Count,"Accent","Section");
   foreach(var file in files.Take(8))body.Children.Add(Tile(file,owner));
   if(files.Count<=8)return;
   var all=NightPage.Button(body,"預覽全部 "+files.Count+" 個結果");
   all.Click+=delegate{
    var list=new StackPanel();
    foreach(var f in files)list.Children.Add(Tile(f,owner));
    TaskViews.Preview(owner,"7RD // SUNDAY · 全部任務結果","全部任務結果",files.Count+" 個結果",JournalLayout.Scroll(list),650,700).Show();
   };
  }
  static BitmapSource LoadImage(string path,int width){SecureFiles.SingleLink(path);if(new FileInfo(path).Length>32*1024*1024)throw new IOException("圖片超過32MB，請在原程式查看。");using(var stream=File.OpenRead(path)){var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=width;image.StreamSource=stream;image.EndInit();image.Freeze();return image;}}
  public static void Preview(TaskResultItem item,Window owner){FrameworkElement content;if(item.Text!=null)content=SecurePanel.ReadBox(item.Text(),480);else{string path=item.Path();if(FileHit.Kind(path)=="圖片")content=new Image{Source=LoadImage(path,1400),Stretch=Stretch.Uniform};else if(new[]{".txt",".md",".json",".csv",".log",".py",".cs",".html",".css",".js",".xml",".sql",".yml",".yaml"}.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant())&&new FileInfo(path).Length<=128*1024)content=SecurePanel.ReadBox(File.ReadAllText(path),480);else content=SecurePanel.ReadBox("檔案位置：\n"+path+"\n\n此格式僅提供位置與完整性核對。",260);}
   TaskViews.Preview(owner,item.Name+" · 任務結果","任務結果",item.Kind+" · "+item.Name,content,760,560).Show();
  }
 }
 public partial class ChatWindow {
  readonly ResourceDictionary resultPalette;
  StackPanel ResultCard(string title){
   var body=ToolPage.Card(messages);
   body.Resources.MergedDictionaries.Add(resultPalette);
   NightPage.Label(body,title,"Accent","Section").FontSize=16;
   return body;
  }
  readonly Dictionary<string,DiscordCompletion> taskNotifications=new Dictionary<string,DiscordCompletion>();
  void InitializeTasks(){Find<Button>("TasksButton").Click+=(s,e)=>ShowTaskCenter();host.Tasks.Changed+=(task,terminal)=>Window.Dispatcher.BeginInvoke(new Action(()=>{
   if(host.Quitting)return;
   if(terminal){var conversation=chats.FirstOrDefault(c=>c.Id==task.ConversationId);if(conversation!=null){var outcome=ChatTaskService.Outcome(task,"任務更新："+task.Status,"completed");conversation.Messages.Add(SundayRuntime.OutcomeMessage(outcome,task.RuntimeTaskId));try{Storage.Save(conversation);}catch(Exception ex){Notice("任務結果已保存，但聊天通知儲存失敗："+ex.Message);}}}
   if(!busy){if(current.Messages.Any(m=>m.AutonomousTaskId==task.Id))Render();Notice("背景任務："+task.Status+" · "+SecureFiles.Clip(task.Goal,40));if(host.Tasks.Count>0)host.Pet.BeginWorking();else host.Pet.Finish(task.Status=="完成",task.Status=="已停止");}
  }));}
  void AddTaskCard(Message message){if(current.Messages.Skip(current.Messages.IndexOf(message)+1).Any(m=>m.AutonomousTaskId==message.AutonomousTaskId))return;try{var task=AutonomousTasks.Read(message.AutonomousTaskId);if(task.ConversationId!=current.Id)throw new IOException("任務不屬於此對話。");var body=ResultCard("任務");
   TaskViews.Header(body,task,host.Tasks.IsRunning(task.Id));
   foreach(var step in task.Steps){if(step.LocalResult!=null&&step.LocalResult.LaunchEvidence!=null)FillLaunchActions(body,step.LocalResult.LaunchEvidence,()=>{current.PendingTaskId=task.Id;Save();SendSelection("繼續任務");});TaskViews.Step(body,task,step);}
   if(!String.IsNullOrWhiteSpace(task.Question))TaskViews.Summary(body,task.Question,"Warning");
   Button execute=null;
   var buttons=new WrapPanel();Action<string> command=text=>{current.PendingTaskId=task.Id;Save();SendSelection(text);};
   if(!host.Tasks.IsRunning(task.Id)&&task.Status!="完成"){var notify=new CheckBox{Content="完成後用Discord通知我",IsChecked=false,Margin=new Thickness(0,6,8,6),ToolTip="只適用本次執行。需連線並授權 Discord 背景任務，離線不補送。"};
    notify.Checked+=(s,e)=>taskNotifications[task.Id]=DiscordBot.CaptureCompletion(task.Id);
    notify.Unchecked+=(s,e)=>taskNotifications.Remove(task.Id);
    notify.SetResourceReference(FrameworkElement.StyleProperty,"ToolCheck");
    buttons.Children.Add(notify);
    string start=task.Status=="待核准"?"執行計畫":"繼續任務";
    execute=ResultButton(start,()=>command(start));
    buttons.Children.Add(ResultButton("補充位置",()=>{var picker=new Microsoft.Win32.OpenFileDialog{Title="選擇任務需要的檔案或程式",CheckFileExists=true};if(picker.ShowDialog(Window)==true)command(picker.FileName);}));buttons.Children.Add(ResultButton("選擇資料夾",()=>{using(var picker=new Forms.FolderBrowserDialog())if(picker.ShowDialog()==Forms.DialogResult.OK)command(picker.SelectedPath);}));}
   if(!String.IsNullOrEmpty(task.RuntimeTaskId))buttons.Children.Add(ResultButton("執行紀錄",()=>RuntimePanel.Show(Window,task.RuntimeTaskId)));
   if(buttons.Children.Count>0){NightPage.Label(body,"任務操作","Accent","Section");body.Children.Add(buttons);}
   if(execute!=null)TaskViews.Risk(body,execute,"執行仍須逐次審核");
   if(task.Status!="完成")TaskViews.Risk(body,ResultButton("停止任務",()=>command("停止任務")),"不撤銷已完成步驟");
   if(!host.Tasks.IsRunning(task.Id))try{TaskResults.Results(body,TaskResults.Files(task,host.Tools),Window);}
   catch(Exception ex){NightPage.Label(body,"結果預覽："+ex.Message,"Warning");}
  }catch(Exception ex){NightPage.Label(messages,"任務紀錄無法載入："+ex.Message,"Danger");}}
  void ShowTaskCenter(){
   var window=TaskViews.WindowFor(Window,"7RD // SUNDAY · 背景任務",720,650);
   var view=new TaskCenterView(window);
   var list=view.List;
   Action refresh=()=>{string id=(list.SelectedItem as AgentTask)==null?null:((AgentTask)list.SelectedItem).Id;var valid=new List<AgentTask>();int invalid=0;foreach(var old in AutonomousTasks.History())try{valid.Add(AutonomousTasks.Read(old.Id));}catch{invalid++;}view.Update(valid,invalid,id);};
   Action<Panel,string,Action> button=(bar,label,action)=>{
    var b=NightPage.Button(bar,label);
    b.Click+=delegate{try{view.Feedback.Text="";action();}catch(Exception ex){view.Feedback.Text=ex.Message;}};
   };
   button(view.Actions,"回到任務對話",()=>{if(busy)throw new IOException("請等目前聊天回覆完成。");var t=list.SelectedItem as AgentTask;if(t==null)throw new IOException("請選擇任務。");var c=chats.FirstOrDefault(x=>x.Id==t.ConversationId);if(c==null)throw new IOException("此任務從工具面板建立，請在工具 → 任務與技能接續。");if(rooms.Archived(c))throw new IOException("請先在聊天室取消封存此副室。");SwitchConversation(c);current.PendingTaskId=t.Id;Save();RefreshSessions();Render();window.Close();host.ShowChat();});
   button(view.Stop,"停止所選任務",()=>{var t=list.SelectedItem as AgentTask;if(t==null)throw new IOException("請選擇任務。");host.Tasks.Stop(t.Id);refresh();view.Feedback.Text="已要求停止，請核對任務狀態。";});
   button(view.Actions,"新任務設定",()=>TaskOptionsDialog(window));
   button(view.Actions,"重新整理",()=>{refresh();view.Feedback.Text="已重新整理任務清單。";});
   var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};timer.Tick+=(s,e)=>{try{refresh();}catch(Exception ex){view.Feedback.Text="無法更新任務清單："+ex.Message;}};window.Closed+=(s,e)=>timer.Stop();refresh();timer.Start();window.Show();}
  void TaskOptionsDialog(Window owner){var conversation=current;var opt=SecureFiles.Json().Deserialize<ChatTaskOptions>(SecureFiles.Json().Serialize(conversation.TaskOptions??new ChatTaskOptions()));var w=TaskViews.WindowFor(owner,"7RD // SUNDAY · 聊天任務設定",580,570);
   var feedback=new TextBlock{Text="僅套用於此對話的新任務。"};
   var page=new ToolPage(NightPage.Create(w),"聊天任務設定",feedback);
   var panel=page.Section("檔案範圍");
   NightPage.Label(panel,"僅適用此對話新建立的任務。每次送出、寫檔與搬移仍會顯示具體內容。");
   var folder=NightPage.Label(panel,opt.Folder??"尚未選擇檔案資料夾","Ink","Feedback");
   Action update=()=>{feedback.Text="請確認選擇範圍後儲存。";folder.Text=(opt.Folder??"尚未選擇資料夾")+"\n"+(opt.SelectedNames==null?"依模型計畫篩選第一層檔案":"只限選定 "+opt.SelectedNames.Count+" 檔");};
   var choose=new Button{Content="選擇資料夾",Margin=new Thickness(0,5,0,5)};choose.Click+=(s,e)=>{using(var picker=new Forms.FolderBrowserDialog())if(picker.ShowDialog()==Forms.DialogResult.OK)try{opt.Folder=FileOrganizer.CheckedRoot(picker.SelectedPath);opt.SelectedNames=null;update();}catch(Exception ex){feedback.Text=ex.Message;}};panel.Children.Add(choose);var files=new Button{Content="只使用指定檔案",Margin=new Thickness(0,5,0,10)};files.Click+=(s,e)=>{var picker=new Microsoft.Win32.OpenFileDialog{Multiselect=true,CheckFileExists=true};if(picker.ShowDialog(w)==true)try{var parents=picker.FileNames.Select(System.IO.Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();if(parents.Length!=1||picker.FileNames.Length>200)throw new IOException("請選同一資料夾內最多200個檔案。");opt.Folder=FileOrganizer.CheckedRoot(parents[0]);opt.SelectedNames=picker.FileNames.Select(System.IO.Path.GetFileName).ToList();update();}catch(Exception ex){feedback.Text=ex.Message;}};panel.Children.Add(files);
   panel=page.Section("允許提出的操作");
   var web=new CheckBox{Content="允許提出公開網路研究",IsChecked=opt.Web,Margin=new Thickness(0,5,0,5)};var scripts=new CheckBox{Content="允許提出隔離程式測試",IsChecked=opt.Scripts,Margin=new Thickness(0,5,0,5)};var cloud=new CheckBox{Content="允許提出 Codex 委派",IsChecked=opt.Codex,Margin=new Thickness(0,5,0,5)};panel.Children.Add(web);panel.Children.Add(scripts);panel.Children.Add(cloud);var models=new ComboBox{Margin=new Thickness(0,5,0,5)};if(!String.IsNullOrEmpty(opt.CodexModel)){models.Items.Add(opt.CodexModel);models.SelectedIndex=0;}panel.Children.Add(models);var get=new Button{Content="取得 Codex 可用模型",Margin=new Thickness(0,5,0,5)};panel.Children.Add(get);get.Click+=async(s,e)=>{get.IsEnabled=false;feedback.Text="正在取得模型清單…";try{using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30)))using(var connection=new CodexConnection()){await connection.Start(timeout.Token);var account=await connection.Call("account/read",new{refreshToken=true},timeout.Token);if(CodexJson.Text(CodexJson.Get(account,"account"),"type")!="chatgpt")throw new IOException("請先到 Codex 協作頁登入。");models.Items.Clear();var response=await connection.Call("model/list",new{limit=100},timeout.Token);foreach(var model in CodexJson.Array(CodexJson.Get(response,"data")))models.Items.Add(CodexJson.Text(model,"model"));models.SelectedIndex=models.Items.Count>0?0:-1;feedback.Text="可用模型 "+models.Items.Count+" 個。";}}catch(Exception ex){feedback.Text=ex.Message;}finally{get.IsEnabled=true;}};
   panel=page.Section("套用至新任務");
   var save=new Button{Content="儲存任務設定",Margin=new Thickness(0,14,0,0)};panel.Children.Add(save);save.Click+=(s,e)=>{try{if(cloud.IsChecked==true&&models.SelectedItem==null)throw new IOException("請先選擇 Codex 模型。");opt.Web=web.IsChecked==true;opt.Scripts=scripts.IsChecked==true;opt.Codex=cloud.IsChecked==true;opt.CodexModel=models.SelectedItem as string;conversation.TaskOptions=opt;Storage.Save(conversation);w.Close();}catch(Exception ex){feedback.Text=ex.Message;}};update();w.ShowDialog();}
 }
}
