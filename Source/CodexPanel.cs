using System;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using System.Diagnostics;using System.Collections.Generic;using System.Windows;using System.Windows.Controls;using Microsoft.Win32;
namespace WhaleDesk {
 public class CodexChoice {public string Id;public string Label;public bool IsDefault;public override string ToString(){return Label;}}
 public static class CodexModelPolicy {
  // Sunday has its own CODEX_HOME. Import only the user's top-level model ID.
  public static string GlobalModel(){
   string home=Environment.GetEnvironmentVariable("CODEX_HOME");
   if(String.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
   try{return ReadModel(File.ReadLines(Path.Combine(home,"config.toml")));}
   catch(FileNotFoundException){return null;}
   catch(DirectoryNotFoundException){return null;}
  }
  public static string ReadModel(IEnumerable<string> lines){
   foreach(string line in lines){
    string s=line.Trim();
    if(s.StartsWith("["))break;
    int eq=s.IndexOf('=');
    if(eq<0||s.Substring(0,eq).Trim()!="model")continue;
    var match=System.Text.RegularExpressions.Regex.Match(s.Substring(eq+1),"^\\s*([\"'])([a-zA-Z0-9._:/-]+)\\1\\s*(?:#.*)?$");
    if(!match.Success)throw new IOException("無法辨識全域 Codex 模型設定，請手動選擇。");
    return match.Groups[2].Value;
   }
   return null;
  }
  public static async Task<List<CodexChoice>> ListModels(ICodexConnection connection,CancellationToken token){
   var choices=new List<CodexChoice>();
   string cursor=null;
   for(int i=0;i<10;i++){
    var page=await connection.Call("model/list",new{cursor=cursor,limit=100},token);
    foreach(var row in CodexJson.Array(CodexJson.Get(page,"data"))){
     string id=CodexJson.Text(row,"model");
     if(!String.IsNullOrWhiteSpace(id))choices.Add(new CodexChoice{Id=id,Label=CodexJson.Text(row,"displayName")+" · "+id,IsDefault=true.Equals(CodexJson.Get(row,"isDefault"))});
    }
    cursor=CodexJson.Text(page,"nextCursor");
    if(cursor.Length==0)return choices;
   }
   throw new IOException("Codex 模型清單不完整，請重新連線。");
  }
  public static CodexChoice Select(List<CodexChoice> choices,string selected,string global){
   if(choices.Count==0)throw new IOException("Codex 沒有可用模型，請重新連線。");
   string requested=String.IsNullOrWhiteSpace(selected)?global:selected;
   if(String.IsNullOrWhiteSpace(requested))return choices.FirstOrDefault(x=>x.IsDefault)??choices[0];
   var choice=choices.FirstOrDefault(x=>x.Id==requested);
   if(choice==null)throw new IOException("清單中沒有模型 "+requested+"，請重新選擇。");
   return choice;
  }
  public static async Task<string> LiveModel(ICodexConnection connection,CancellationToken token){
   string global=GlobalModel();
   Console.WriteLine("Requested model: "+(global??"(provider default or first available)"));
   var choice=Select(await ListModels(connection,token),null,global);
   Console.WriteLine("Selected model: "+choice.Id);
   return choice.Id;
  }
 }
 // Remember a missing selection across retries until the user picks a replacement.
 class CodexModelPicker {
  string previous;
  public void Reset(){previous=null;}
  public void BeginRefresh(ComboBox box){
   var choice=box.SelectedItem as CodexChoice;
   if(choice!=null)previous=choice.Id;
   box.ItemsSource=null;
  }
  public async Task Refresh(ComboBox box,ICodexConnection connection,CancellationToken token){
   var choices=await CodexModelPolicy.ListModels(connection,token);
   box.ItemsSource=choices;
   box.SelectedItem=CodexModelPolicy.Select(choices,previous,previous==null?CodexModelPolicy.GlobalModel():null);
  }
 }
 public class CodexPanel:SecurePanel {
  readonly CodexModelPicker picker=new CodexModelPicker();
  readonly SundayTaskEngine engine=new SundayTaskEngine(new LocalSundayRunStore());string lastRuntimeId;
  CodexConnection connection;readonly Settings local;readonly TextBlock account=PageLabel("尚未連接 Codex"),version=PageLabel("");readonly ComboBox model=new ComboBox{MinWidth=240,Margin=new Thickness(0,4,8,8)};
  readonly TextBox question=EditBox(85),draft=EditBox(90),answer=ReadBox("",180),usage=ReadBox("",85),preview=ReadBox("",170);readonly ListBox attachments=new ListBox{Height=65},history=new ListBox{Height=100},collaborations=new ListBox{Height=100},files=new ListBox{Height=75};readonly List<CodexFile> inputs=new List<CodexFile>();
  public CodexPanel(Window owner,Settings settings):base(owner,"Codex ＋ ChatGPT","Qwen 負責本機工作；Codex 提供分析、開發與除錯。每次先預覽送出的問題及附件，開發只在副本中進行。"){
   local=settings;Body.Children.Add(account);Body.Children.Add(version);var connect=Bar();connect.Children.Add(ActionButton("連線／更新狀態",async t=>{await Connect(t);await RefreshAccount(t);Status.Text="連線狀態已更新。";}));connect.Children.Add(ActionButton("使用 ChatGPT 登入",Login));
   Danger("登出帳戶").Children.Add(ActionButton("登出 Sunday 的 Codex",async t=>{await Connect(t);await connection.Call("account/logout",new{},t);picker.Reset();model.ItemsSource=null;account.Text="Sunday 的 Codex 已登出。";usage.Text="";Status.Text="只登出 Sunday 專用的登入區。";}));
   Section("模型與用量");Body.Children.Add(PageLabel("可用模型（登入後取得；使用標準速度）"));Body.Children.Add(model);Body.Children.Add(usage);

   Section("協作內容");Body.Children.Add(PageLabel("問題／開發任務"));question.MaxLength=5000;Body.Children.Add(question);Body.Children.Add(PageLabel("補充或本機 Qwen 草稿（可編輯）"));draft.MaxLength=6000;Body.Children.Add(draft);
   Bar().Children.Add(ActionButton("先請本機 Qwen 分析",async t=>{draft.Text="";var reply=await new LocalClient().ReplyAdvisory(local,question.Text,"",(k,s)=>{if(k=="text")draft.Text+=s;},t);Status.Text=reply.Finish=="stop"?"本機草稿完成，可修改後再送出。":"本機草稿未完整結束，請縮短問題。";}));

   Section("附件與送出");Body.Children.Add(PageLabel("附件副本：最多 8 份文字／原始碼，送出前可查看完整內容"));ToolPage.List(Body,attachments,"尚未選取附件。");var attachmentBar=Bar();attachmentBar.Children.Add(ActionButton("選取附件",t=>{var picker=new OpenFileDialog{Title="選擇交給 Codex 的文字或原始碼副本",Multiselect=true,Filter="文字與原始碼|*.py;*.cs;*.txt;*.md;*.csv;*.json;*.html;*.css;*.js;*.xml;*.sql;*.yml;*.yaml"};if(picker.ShowDialog(owner)==true){var added=picker.FileNames.Select(CodexTasks.ReadInput).ToList();var proposed=inputs.Concat(added).ToList();CodexTasks.ValidateInput("附件檢查","",proposed);inputs.Clear();inputs.AddRange(proposed);RefreshInputs();}return Task.FromResult(0);}));attachmentBar.Children.Add(ActionButton("移除所選附件",t=>{var selected=attachments.SelectedItem as CodexFile;if(selected!=null)inputs.Remove(selected);RefreshInputs();return Task.FromResult(0);}));attachments.SelectionChanged+=(s,e)=>{var f=attachments.SelectedItem as CodexFile;if(f!=null)preview.Text=f.Name+"\n\n"+f.Text;};
   var run=Danger("送出至雲端");run.Children.Add(ActionButton("完整四段協作：Qwen → GPT → Qwen → GPT",async t=>{await EnsureConnected(t);var choice=model.SelectedItem as CodexChoice;if(choice==null)throw new IOException("請先登入並選擇雲端模型。");var flow=new CollaborationFlow(new LocalTaskBrain(local),new CodexAdvisor(choice.Id,Work.Reviewer));var completed=await flow.Run(question.Text,draft.Text,inputs.ToList(),s=>answer.Text=s,t);answer.Text=String.Join("\n\n",completed.Stages);RefreshHistory();Status.Text="四段協作完成，完整紀錄已保存在本機。";}));run.Children.Add(ActionButton("預覽並交給 GPT 分析",t=>Run(false,t)));run.Children.Add(ActionButton("預覽並交給 Codex 開發",t=>Run(true,t)));

   Section("回答與檢查");Body.Children.Add(PageLabel("目前回答"));Body.Children.Add(answer);Bar().Children.Add(ActionButton("請 Qwen 檢查這個回答",async t=>{if(String.IsNullOrWhiteSpace(answer.Text))throw new IOException("目前還沒有回答。");string advice=answer.Text;draft.Text="";await new LocalClient().ReplyAdvisory(local,question.Text,advice,(k,s)=>{if(k=="text")draft.Text+=s;},t);Status.Text="本機檢查已結束；較長回答只檢查前 1,800 字，未執行操作。";}));

   Section("歷史與成果");Body.Children.Add(PageLabel("四段協作紀錄（含未完成結果）"));ToolPage.List(Body,collaborations,"尚無協作紀錄。");collaborations.SelectionChanged+=(s,e)=>{var r=collaborations.SelectedItem as CollaborationRecord;if(r!=null){answer.Text=String.Join("\n\n",r.Stages);Status.Text=r.Status;}};
   Body.Children.Add(PageLabel("任務紀錄與修改結果"));ToolPage.List(Body,history,"尚無紀錄。");history.SelectionChanged+=(s,e)=>{var r=history.SelectedItem as CodexTaskRecord;if(r!=null){lastRuntimeId=r.RuntimeTaskId;try{Status.Text=String.IsNullOrEmpty(lastRuntimeId)?"舊版 Codex 任務："+r.Status:"核心："+RuntimePanel.StateName(LocalSundayRunStore.Read(lastRuntimeId).State);}catch(Exception ex){Status.Text=ex.Message;}answer.Text=r.Answer;files.ItemsSource=r.Files;preview.Text=r.Diff.Length>0?r.Diff:"沒有回傳修改差異。";}};ToolPage.List(Body,files,"尚無修改檔案。");files.SelectionChanged+=(s,e)=>{try{var r=history.SelectedItem as CodexTaskRecord;var f=files.SelectedItem as WorkArtifact;if(r!=null&&f!=null)preview.Text=CodexTasks.ReadResult(r,f);}catch(Exception ex){preview.Text=ex.Message;}};Body.Children.Add(preview);
   Bar().Children.Add(ActionButton("查看核心任務紀錄",t=>{if(String.IsNullOrEmpty(lastRuntimeId))throw new IOException("請選擇新版任務；舊任務沒有核心紀錄。");RuntimePanel.Show(OwnerWindow,lastRuntimeId);return Task.FromResult(0);}));
   var results=Bar();results.Children.Add(ActionButton("重新整理任務紀錄",t=>{RefreshHistory();return Task.FromResult(0);}));
   Danger("匯入修改").Children.Add(ActionButton("預覽並匯入所選檔案",async t=>{var r=history.SelectedItem as CodexTaskRecord;var f=files.SelectedItem as WorkArtifact;if(r==null||f==null)throw new IOException("請先選擇任務與結果檔。");LocalSundayRunStore.RequireVerifiedExecutor(r.RuntimeTaskId,r.Id);string text=CodexTasks.ReadResult(r,f);await Work.WriteProject(f.Name,text,ActionOrigin.UserInterface,t);Status.Text="已匯入程式工作區；原有版本會保留，可於備份頁復原。";}));
   Body.Children.Add(PageLabel("登入憑證由官方 Codex 保存在 Windows 憑證存放區，Sunday 不讀取金鑰。此連接使用 ChatGPT／Codex 帳戶的適用額度；不提供獨立額度，也不會匯入 ChatGPT 歷史對話或記憶。開發模式允許修改及測試本次副本，禁止提權與程式連網；缺少工具或套件時會回報限制。",12));RefreshHistory();owner.Closed+=(s,e)=>{if(connection!=null)connection.Dispose();};
  }
  async Task Connect(CancellationToken t){if(connection!=null&&connection.IsAlive)return;if(connection!=null)connection.Dispose();connection=new CodexConnection();try{await connection.Start(t);version.Text="已找到官方 Codex CLI";}catch{connection.Dispose();connection=null;throw;}}
  async Task EnsureConnected(CancellationToken t){if(connection!=null&&connection.IsAlive)return;await Connect(t);await RefreshAccount(t);}
  async Task RefreshAccount(CancellationToken t){picker.BeginRefresh(model);var r=await connection.Call("account/read",new{refreshToken=true},t);account.Text=CodexTasks.AccountLabel(r);if(CodexJson.Text(CodexJson.Get(r,"account"),"type")!="chatgpt"){picker.Reset();model.ItemsSource=null;usage.Text="請先按「使用 ChatGPT 登入」，在官方瀏覽器頁面完成授權。";return;}await picker.Refresh(model,connection,t);usage.Text=CodexTasks.UsageLabel(await connection.Call("account/rateLimits/read",new{},t));}
  async Task Login(CancellationToken t){await Connect(t);var done=new TaskCompletionSource<bool>();Action<string,object> handle=(method,p)=>{if(method=="account/login/completed"){if(CodexJson.Get(p,"success") is bool&&(bool)CodexJson.Get(p,"success"))done.TrySetResult(true);else done.TrySetException(new IOException("ChatGPT 登入未完成，請再試一次。"));}if(method=="sunday/disconnected")done.TrySetException(new IOException("登入連線已中斷。"));};connection.Notification+=handle;
   try{var r=await connection.Call("account/login/start",new{type="chatgpt"},t);Uri uri;if(!Uri.TryCreate(CodexJson.Text(r,"authUrl"),UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="auth.openai.com"||uri.UserInfo.Length>0)throw new IOException("登入網址不是預期的 OpenAI 官方授權頁。");Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});Status.Text="請在剛開啟的官方瀏覽器頁面完成登入；Sunday 正在等候授權結果。";using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(t)){timeout.CancelAfter(TimeSpan.FromMinutes(10));using(timeout.Token.Register(()=>done.TrySetCanceled()))await done.Task;}await RefreshAccount(t);Status.Text="ChatGPT 登入完成，之後由 Codex 管理憑證更新。";}catch{connection.Dispose();connection=null;throw;}finally{if(connection!=null)connection.Notification-=handle;}
  }
  async Task Run(bool develop,CancellationToken t){
   await EnsureConnected(t);var choice=model.SelectedItem as CodexChoice;if(choice==null)throw new IOException("請先連線、登入並選擇模型。");answer.Text="";
   var done=await engine.Run(new CodexTaskExecutor(Work.Reviewer),CodexTaskExecutor.Request(question.Text,draft.Text,inputs.ToList(),choice.Id,develop),e=>{
    Dispatcher.BeginInvoke(new Action(()=>{lastRuntimeId=e.Run.Id;if(e.Kind=="text")answer.Text=e.Text;else if(e.Kind=="state")Status.Text=e.Text;}));
   },t);
   lastRuntimeId=done.Run.Id;RefreshHistory();
   if(done.Result!=null){history.SelectedItem=((IEnumerable<CodexTaskRecord>)history.ItemsSource).FirstOrDefault(x=>x.Id==done.Result.ProviderTaskId);answer.Text=done.Result.Answer;}
   Status.Text=done.Run.Notice+(done.Run.State=="completed"?" 結果仍在副本，需自行選取匯入。":"");
  }
  void RefreshInputs(){attachments.ItemsSource=null;attachments.ItemsSource=inputs;preview.Text="";}
  void RefreshHistory(){history.ItemsSource=CodexTasks.List();collaborations.ItemsSource=CollaborationFlow.History();}
 }
}
