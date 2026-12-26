using System;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Diagnostics;using System.Collections.Generic;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using Microsoft.Win32;
namespace WhaleDesk {
 public static class SecureUi {
  public static Action Quit;
  public static bool ResumeRecovery(){
   string pending=SecureFiles.Area("Recovery/pending.json");
   try{
    if(!File.Exists(pending)){string journal=SecureFiles.Area("Recovery/restore-journal.json");if(File.Exists(journal)&&SecureFiles.Load<RestoreJournal>(journal).State=="applying")throw new IOException("偵測到未完成的復原，缺少原始復原請求。請保留 Recovery 資料夾並修復後再啟動。");return false;}
    var request=SecureFiles.Load<RecoveryRequest>(pending,8192);
    if(request.Version!=1||!String.Equals(Path.GetFullPath(request.Home),Path.GetFullPath(SecureFiles.Home),StringComparison.OrdinalIgnoreCase)||!System.Text.RegularExpressions.Regex.IsMatch(request.Runner??"",@"^RestoreRunner-[a-f0-9]{32}\.exe$"))throw new IOException("待處理的復原請求無效。");
    string helper=SecureFiles.Inside(SecureFiles.Area("Recovery"),request.Runner);if(!File.Exists(helper)||SecureFiles.HashFile(helper)!=request.RunnerHash)throw new IOException("復原工具已變更或遺失；未啟動 Sunday，以免讀取未完成的資料。");
    bool running=false;foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(helper)))using(process){try{if(String.Equals(process.MainModule.FileName,helper,StringComparison.OrdinalIgnoreCase))running=true;}catch{}}
    if(!running){request.Parent=Process.GetCurrentProcess().Id;SecureFiles.Save(pending,request);Process.Start(new ProcessStartInfo(helper){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Path.GetDirectoryName(helper)});}
    return true;
   }catch(Exception e){MessageBox.Show("Sunday 尚未啟動："+e.Message,"7RD 復原檢查");return true;}
  }
  public static Task<bool> Review(Window owner,ActionReview request,CancellationToken token){token.ThrowIfCancellationRequested();var window=new Window{Title="7RD // SUNDAY · 確認本次操作",Owner=owner,Width=780,Height=680,MinWidth=620,MinHeight=500,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=new SolidColorBrush(Color.FromRgb(25,28,46)),Foreground=Brushes.White};var root=new DockPanel{Margin=new Thickness(22)};window.Content=root;
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);var deny=new Button{Content="取消",Padding=new Thickness(18,8,18,8),IsCancel=true,Margin=new Thickness(0,0,12,0)};var approve=new Button{Content="核准這次操作",Padding=new Thickness(18,8,18,8)};buttons.Children.Add(deny);buttons.Children.Add(approve);approve.Click+=(s,e)=>window.DialogResult=true;
   var panel=new StackPanel();root.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});panel.Children.Add(SecurePanel.Label(request.Title,21));panel.Children.Add(SecurePanel.Label("來源："+(request.Origin==ActionOrigin.LocalModel?"本機模型提案":"你的介面操作")+"。此核准只適用於畫面上的內容與檔案。",13));panel.Children.Add(SecurePanel.ReadBox(request.Detail,150));if(request.Code.Length>0){panel.Children.Add(SecurePanel.Label("本次完整內容",14));panel.Children.Add(SecurePanel.ReadBox(request.Code,285));}panel.Children.Add(SecurePanel.Label("取消不會執行。原始資料不會因為文件文字或模型自稱已獲授權而開放。",12));
   bool approved;using(token.Register(()=>window.Dispatcher.BeginInvoke(new Action(()=>{if(window.IsVisible)window.Close();}))))approved=window.ShowDialog()==true;return Task.FromResult(approved&&!token.IsCancellationRequested);
  }
  public static void BeginRestore(string id,string archiveHash){string home=SecureFiles.Home,dir=SecureFiles.Area("Recovery");Directory.CreateDirectory(dir);string helper=Path.Combine(dir,"RestoreRunner-"+Guid.NewGuid().ToString("N")+".exe");File.Copy(SecureFiles.Area("SundayRecovery.exe"),helper);SecureFiles.Save(Path.Combine(dir,"pending.json"),new RecoveryRequest{Version=1,Home=home,Snapshot=id,ArchiveHash=archiveHash,Parent=Process.GetCurrentProcess().Id,Runner=Path.GetFileName(helper),RunnerHash=SecureFiles.HashFile(helper)});Process.Start(new ProcessStartInfo(helper){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=dir});if(Quit!=null)Quit();}
 }
 public class SecurePanel:DockPanel {
  protected readonly Window OwnerWindow;readonly ToolPage page;
  protected StackPanel Body {get;private set;}
  protected void Section(string title){Body=page.Section(title);}
  protected WrapPanel Danger(string effect){return page.Danger(effect);}
  protected readonly TextBlock Status;protected CancellationTokenSource Active;protected WorkService Work;readonly List<Button> actions=new List<Button>();
  public SecurePanel(Window owner,string title,string description){
   OwnerWindow=owner;Work=new WorkService((r,t)=>SecureUi.Review(owner,r,t));
   Status=new Toolbox.StatusText{Text="尚無操作訊息。",FontSize=13};
   var stop=new Button{Content="停止本頁任務",Padding=new Thickness(10,5,10,5),Margin=new Thickness(4),VerticalAlignment=VerticalAlignment.Center};
   stop.Click+=(s,e)=>{if(Active!=null)Active.Cancel();};
   page=new ToolPage(this,title,Status,stop);
   Section("主要操作");
   Body.Children.Add(PageLabel(description,13));
   owner.Closed+=(s,e)=>{if(Active!=null)Active.Cancel();};
  }
  public static TextBlock Label(string value,double size=13){
   var text=PageLabel(value,size);text.Foreground=Brushes.White;return text;
  }
  protected static TextBlock PageLabel(string value,double size=13){return new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,FontSize=size,Margin=new Thickness(0,4,0,8)};}
  public static TextBox ReadBox(string value,double height){var box=EditBox(height);box.Text=value;box.IsReadOnly=true;return box;}
  public static TextBox EditBox(double height=80){return new TextBox{Height=height,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8),Margin=new Thickness(0,4,8,8),FontFamily=new FontFamily("Consolas"),FontSize=13};}
  protected Button ActionButton(string title,Func<CancellationToken,Task> action){var b=new Button{Content=title,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,4,8,8)};actions.Add(b);b.Click+=async(s,e)=>{if(Active!=null)return;Active=CancellationTokenSource.CreateLinkedTokenSource(SafetyPolicy.StopToken);foreach(var item in actions)item.IsEnabled=false;Status.Text="處理中…";try{await action(Active.Token);}catch(OperationCanceledException){Status.Text="已取消或停止；完成的項目仍保留。";}catch(Exception ex){Status.Text=ex.Message;}finally{Active.Dispose();Active=null;foreach(var item in actions)item.IsEnabled=true;}};return b;}
  protected WrapPanel Bar(){var bar=new WrapPanel();Body.Children.Add(bar);return bar;}
 }
 public class SafetyPanel:SecurePanel {
  public SafetyPanel(Window owner):base(owner,"權限與隔離執行","本機模型提出操作，本機程式檢查權限並執行；外部建議不授予本機權限。「Codex 協作」經你核准後，只能在選定副本工作區開發及測試。"){
   SafetySettings settings;try{settings=SafetyPolicy.Read();}catch(Exception e){settings=new SafetySettings{ReadOnly=true,ScriptsEnabled=false,KnowledgeEnabled=false,AutoBackup=false};Body.Children.Add(PageLabel(e.Message+" 選好權限後按儲存可修復；損壞原檔會另外保存。",13));}Section("權限與備份設定");var read=new CheckBox{Content="唯讀模式：不開程式、不寫入工作檔、不執行程式",IsChecked=settings.ReadOnly,Margin=new Thickness(0,8,0,12)};var scripts=new CheckBox{Content="允許提出隔離 Python 任務（每次仍需核准）",IsChecked=settings.ScriptsEnabled,Margin=new Thickness(0,0,0,12)};var knowledge=new CheckBox{Content="允許搜尋已匯入的文件內容",IsChecked=settings.KnowledgeEnabled,Margin=new Thickness(0,0,0,12)};var backups=new CheckBox{Content="啟動時建立每日備份（距上次至少 24 小時）",IsChecked=settings.AutoBackup,Margin=new Thickness(0,0,0,12)};Body.Children.Add(read);Body.Children.Add(scripts);Body.Children.Add(knowledge);Body.Children.Add(backups);
   var bar=Danger("變更權限");bar.Children.Add(ActionButton("儲存權限",t=>{SafetyPolicy.Save(new SafetySettings{ReadOnly=read.IsChecked==true,ScriptsEnabled=scripts.IsChecked==true,KnowledgeEnabled=knowledge.IsChecked==true,AutoBackup=backups.IsChecked==true});Status.Text="權限設定已儲存。";return Task.FromResult(0);}));
   var stop=new Button{Content="停止所有 Sunday 任務",Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,4,8,8)};stop.Click+=(s,e)=>{SafetyPolicy.StopAll();Status.Text="已發出停止訊號；恢復前不接受新的執行操作。";};var emergency=Danger("全域任務控制");emergency.Children.Add(stop);var resume=new Button{Content="恢復接受任務",Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,4,8,8)};resume.Click+=(s,e)=>{SafetyPolicy.Resume();Status.Text="已恢復；仍遵守目前權限與逐次核准。";};emergency.Children.Add(resume);
   Body.Children.Add(PageLabel("隔離規則：不連網、不啟動子程式、使用輸入副本；每次最多 30 秒、512 MB 記憶體。檔案容量以監看方式限制為 32 MB，超過便停止。這是 Windows 程序隔離，不是虛擬機。\n緊急停止快捷鍵：Ctrl + Alt + Esc。已經開啟的外部應用程式不會被強制關閉。",13));
   Section("操作紀錄");var audit=ReadBox("按重新整理查看操作紀錄。",190);Body.Children.Add(audit);Bar().Children.Add(ActionButton("重新整理操作紀錄",t=>{string folder=SecureFiles.Area("Data/Audit");audit.Text=Directory.Exists(folder)?String.Join("\n",Directory.GetFiles(folder,"*.jsonl").OrderByDescending(x=>x).Take(2).SelectMany(f=>File.ReadAllLines(f)).Reverse().Take(25)):"尚無紀錄。";Status.Text="紀錄包含時間、操作類型、來源、狀態與內容雜湊；不記錄完整程式或文件內容。";return Task.FromResult(0);}));
  }
 }
 public class KnowledgePanel:SecurePanel {
  readonly KnowledgeStore store=new KnowledgeStore();readonly ListBox documents=new ListBox{Height=130,Margin=new Thickness(0,4,8,8)};readonly TextBox query=EditBox(55),result=ReadBox("",220);readonly Settings settings;
  public KnowledgePanel(Window owner,Settings config):base(owner,"文件知識庫","只匯入你選擇的文件副本。支援文字、Markdown、Word 與文字型 PDF；回答附來源。使用本機文字檢索，尚未使用向量嵌入或 OCR。"){
   settings=config;ToolPage.List(Body,documents,"尚未匯入文件。");var bar=Bar();bar.Children.Add(ActionButton("匯入文件",async token=>{SafetyPolicy.Demand("write",ActionOrigin.UserInterface);var picker=new OpenFileDialog{Title="選擇要讓 Sunday 閱讀的文件",Multiselect=true,Filter="支援文件|*.txt;*.md;*.pdf;*.docx;*.csv;*.json;*.py;*.cs;*.html;*.xml;*.log"};if(picker.ShowDialog(owner)!=true)return;int count=0;foreach(string path in picker.FileNames){token.ThrowIfCancellationRequested();var doc=await store.Import(path,token);count++;Status.Text="已匯入 "+count+" 份："+doc.Name+(String.IsNullOrEmpty(doc.Warning)?"":" · "+doc.Warning);}Refresh();}));bar.Children.Add(ActionButton("重新整理",t=>{Refresh();Status.Text="已更新文件清單。";return Task.FromResult(0);}));
   Danger("移除知識庫副本").Children.Add(ActionButton("移除所選文件",async t=>{var doc=documents.SelectedItem as KnowledgeDocument;if(doc==null)throw new IOException("請選擇文件。");var review=new ActionReview("write","移除知識庫文件",doc.Name+"\n只移除知識庫副本與索引；會先建立完整備份，原始文件保留。","",ActionOrigin.UserInterface);var permit=await SafetyPolicy.Review(review,Work.Reviewer,t);permit.Consume(review);await Task.Run(()=>store.Remove(doc.Id),t);Refresh();Status.Text="已移除知識庫副本，原始文件未變更。";}));
   documents.SelectionChanged+=(s,e)=>{var doc=documents.SelectedItem as KnowledgeDocument;if(doc!=null)result.Text=doc.Name+"\n匯入版本："+doc.Imported.ToLocalTime()+"\n"+doc.Warning+"\n\n"+String.Join("\n",doc.Chunks.Take(8).Select(c=>c.Location+"\n"+c.Text));};
   Section("查詢與回答");Body.Children.Add(PageLabel("問題或文件內容關鍵字（最多 500 字）"));query.MaxLength=500;Body.Children.Add(query);var search=Bar();search.Children.Add(ActionButton("搜尋段落",t=>{var hits=store.Search(query.Text);result.Text=hits.Count==0?"沒有找到相關段落。":String.Join("\n\n",hits);Status.Text="搜尋完成。";return Task.FromResult(0);}));search.Children.Add(ActionButton("搜尋並由 Sunday 回答",async t=>{var hits=store.Search(query.Text);if(hits.Count==0){result.Text="沒有找到相關段落，請調整問題或匯入文件。";Status.Text="沒有來源，未請模型猜測。";return;}result.Text="";var reply=await new LocalClient().ReplyGrounded(settings,query.Text,hits,(kind,chunk)=>{if(kind=="text")result.Text+=chunk;},t);result.Text+="\n\n使用的來源：\n"+String.Join("\n",hits.Select(h=>h.Citation+" "+h.Name+" · "+h.Location));Status.Text=reply.Finish=="stop"?"回答完成；可對照來源段落核實。":"回答未完整結束，請縮短問題再試。";}));Body.Children.Add(result);Refresh();
  }
  void Refresh(){documents.ItemsSource=store.Read().Documents.OrderByDescending(d=>d.Imported).ToList();}
 }
 public class WorkPanel:SecurePanel {
  readonly TextBox purpose=EditBox(40),code=EditBox(220),relative=EditBox(35),output=ReadBox("",150);readonly ListBox inputs=new ListBox{Height=75,SelectionMode=SelectionMode.Multiple},tasks=new ListBox{Height=100},artifacts=new ListBox{Height=80};
  public WorkPanel(Window owner):base(owner,"程式工作區","可請 Sunday 在聊天中撰寫並提出執行，或在這裡編輯 Python。程式只在隔離環境執行；結果經你選擇後才能匯出。"){
   Body.Children.Add(PageLabel("工作目的"));purpose.MaxLength=200;purpose.Text="計算與產生結果檔";Body.Children.Add(purpose);Body.Children.Add(PageLabel("Python 程式（標準函式庫；輸出檔請放在 out/）"));code.MaxLength=60000;code.Text="from pathlib import Path\nvalues = [10, 20, 30]\nanswer = sum(values)\nprint('合計：', answer)\nPath('out/result.txt').write_text(str(answer), encoding='utf-8')\n";Body.Children.Add(code);Body.Children.Add(PageLabel("輸入文件副本（可多選；不會自動取得你的其他檔案）"));ToolPage.List(Body,inputs,"尚無可選的文件副本。");
   var bar=Bar();
   Danger("執行程式").Children.Add(ActionButton("預覽並執行 Python",async t=>{var ids=inputs.SelectedItems.Cast<KnowledgeDocument>().Select(d=>d.Id).ToArray();var task=await Work.RunPython(purpose.Text,code.Text,ids,ActionOrigin.UserInterface,t);Refresh();tasks.SelectedItem=((IEnumerable<WorkTask>)tasks.ItemsSource).FirstOrDefault(x=>x.Id==task.Id);Status.Text=task.ExitCode==0&&String.IsNullOrEmpty(task.StopReason)?"執行完成。輸出仍在 Sunday 工作區。":"執行未完成，請查看錯誤。";}));bar.Children.Add(ActionButton("重新整理",t=>{Refresh();Status.Text="工作紀錄與輸入文件清單已更新。";return Task.FromResult(0);}));

   Section("專案檔案");Body.Children.Add(PageLabel("工作檔案相對路徑（例如 analysis.py）"));relative.MaxLength=160;relative.Text="analysis.py";Body.Children.Add(relative);var files=Bar();files.Children.Add(ActionButton("載入工作檔",t=>{code.Text=Work.ReadProject(relative.Text);Status.Text="已載入工作檔，尚未執行。";return Task.FromResult(0);}));
   Danger("寫入工作檔").Children.Add(ActionButton("預覽並儲存工作檔",async t=>{await Work.WriteProject(relative.Text,code.Text,ActionOrigin.UserInterface,t);Status.Text="工作檔已保存；可在備份頁還原覆寫前版本。";}));

   Section("結果與匯出");Body.Children.Add(PageLabel("執行紀錄"));ToolPage.List(Body,tasks,"尚無執行紀錄。");tasks.SelectionChanged+=(s,e)=>{var task=tasks.SelectedItem as WorkTask;if(task==null)return;output.Text=task.Output+"\n"+task.Error+"\n"+task.StopReason;artifacts.ItemsSource=task.Artifacts;};Body.Children.Add(output);ToolPage.List(Body,artifacts,"尚無輸出檔。");
   Danger("匯出可能覆寫檔案").Children.Add(ActionButton("匯出所選輸出檔",async t=>{var task=tasks.SelectedItem as WorkTask;var file=artifacts.SelectedItem as WorkArtifact;if(task==null||file==null)throw new IOException("請選擇一個任務及輸出檔案。");var save=new SaveFileDialog{Title="選擇輸出檔案目的地",FileName=Path.GetFileName(file.Name),OverwritePrompt=false};if(save.ShowDialog(owner)==true){await Work.Export(task,file,save.FileName,t);Status.Text="已匯出；若覆寫舊檔，原版本已保存。";}}));Refresh();
  }
  void Refresh(){tasks.ItemsSource=Work.List();inputs.ItemsSource=new KnowledgeStore().Read().Documents;}
 }
 public class BackupPanel:SecurePanel {
  readonly BackupService backups=new BackupService(SecureFiles.Home);readonly ListBox snapshots=new ListBox{Height=170},versions=new ListBox{Height=120};readonly TextBox detail=ReadBox("",110);
  public BackupPanel(Window owner):base(owner,"備份與復原","完整快照涵蓋 Sunday 程式、設定、聊天、記憶、知識庫與工作檔；不包含整台 Windows、LM Studio 模型或隔離暫存。備份保存在本機 Recovery 資料夾。"){
   ToolPage.List(Body,snapshots,"尚無完整備份。");var bar=Bar();bar.Children.Add(ActionButton("建立完整備份",async t=>{var entry=await Task.Run(()=>backups.Create("手動完整備份",t),t);Refresh();Status.Text="備份完成且雜湊驗證通過："+entry.Created.ToLocalTime();}));bar.Children.Add(ActionButton("重新整理",t=>{Refresh();Status.Text="備份清單已更新。";return Task.FromResult(0);}));bar.Children.Add(ActionButton("驗證所選備份",async t=>{var selected=snapshots.SelectedItem as BackupEntry;if(selected==null)throw new IOException("請選擇備份。");var manifest=await Task.Run(()=>backups.Verify(selected.Id,t),t);detail.Text="完整性驗證通過。\n"+manifest.Files.Count+" 個檔案，原始合計 "+(manifest.Files.Sum(f=>f.Bytes)/1048576.0).ToString("0.0")+" MB。\n"+String.Join("\n",manifest.Files.Take(8).Select(f=>f.Path));Status.Text="每個檔案已核對 SHA-256。";}));
   Danger("整體復原與重新啟動").Children.Add(ActionButton("復原 Sunday 至所選備份",async t=>{var selected=snapshots.SelectedItem as BackupEntry;if(selected==null)throw new IOException("請選擇備份。");var manifest=await Task.Run(()=>backups.Verify(selected.Id,t),t);string hash=SecureFiles.HashFile(SecureFiles.Inside(backups.Snapshots,selected.Id+".zip"));var review=new ActionReview("restore","復原 Sunday 並重新啟動","備份時間："+selected.Created.ToLocalTime()+"\n內容："+manifest.Files.Count+" 個檔案\n會先保存目前完整版本，再關閉 Sunday 進行復原。聊天、記憶、知識庫、工作檔與程式會回到選定時間。\n不更動 Windows、LM Studio 模型與工作區外的原始文件。\n備份 SHA-256："+hash,"",ActionOrigin.UserInterface);var permit=await SafetyPolicy.Review(review,Work.Reviewer,t);t.ThrowIfCancellationRequested();permit.Consume(review);SafetyPolicy.Demand("restore",ActionOrigin.UserInterface);SafetyPolicy.Audit("restore","UserInterface","approved",review.Fingerprint);SecureUi.BeginRestore(selected.Id,hash);}));
   Section("驗證明細");Body.Children.Add(detail);

   Section("單檔版本");Body.Children.Add(PageLabel("覆寫前的單一檔案版本"));ToolPage.List(Body,versions,"尚無檔案版本。");
   Danger("取代目前檔案").Children.Add(ActionButton("還原所選檔案版本",async t=>{var version=versions.SelectedItem as FileVersion;if(version==null)throw new IOException("請選擇檔案版本。");await Work.RestoreFile(version,t);Refresh();Status.Text="檔案已還原，原本目前版本也另行保留。";}));Body.Children.Add(PageLabel("備份不會自動上傳，也不會自動刪除舊版本。與原檔同一顆磁碟的備份不能防範整顆磁碟故障；可另複製 Recovery 到其他磁碟保存。",12));Refresh();
  }
  void Refresh(){snapshots.ItemsSource=backups.List();versions.ItemsSource=WorkService.Versions();}
 }
}
