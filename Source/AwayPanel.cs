using System;using System.IO;using System.Linq;using System.Diagnostics;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Media;
namespace WhaleDesk {
 public class AwayPanel:DockPanel {
  TextBlock status;Button enable;bool busy;public AwayPanel(){
   status=new Toolbox.StatusText{Text="請先檢查環境。",TextWrapping=TextWrapping.Wrap};
   var page=new ToolPage(this,"無人值守遊戲流程",status);
   var main=page.Section("環境與啟用");
   main.Children.Add(new TextBlock{Text="支援流程：原神、崩壞：星穹鐵道、絕區零。預先授權啟動器 → 本機模型查看最新畫面 → 點一次開始遊戲 → 核對遊戲視窗。\n首次需要你完成Windows管理員授權；後續固定流程不必每次按UAC。\n需要登入且未鎖定的桌面。不能解鎖、操作安全桌面、登入帳號或執行任意命令。要從 Discord 啟動，還需在 Discord 分頁授權。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,15)});
   var buttons=new WrapPanel();main.Children.Add(buttons);
   var install=page.Danger("安裝與目錄權限");
   var revoke=page.Danger("撤銷授權與還原權限");
   var records=page.Section("執行紀錄");
   Add(buttons,"檢查環境",Check);
   Add(install,"安裝固定授權",async()=>{await Task.Run(()=>AwayPolicy.Validate(AwayPolicy.DefaultConfig(),false));await Setup("--install");});
   Add(install,"修正目錄權限並安裝",()=>Setup("--repair-install"));
   Add(revoke,"撤銷並還原目錄權限",()=>Setup("--restore-permissions"));enable=Add(buttons,"啟用流程",async()=>{var setting=AwayFlow.Settings();if(!setting.Enabled)await Task.Run(()=>AwayTransport.CheckTask());SafetyPolicy.Demand("write",ActionOrigin.UserInterface);setting.Enabled=!setting.Enabled;SecureFiles.Save(AwayFlow.SettingsPath,setting);await Check();});
   Add(revoke,"撤銷授權",async()=>{SafetyPolicy.Demand("write",ActionOrigin.UserInterface);SecureFiles.Save(AwayFlow.SettingsPath,new AwaySettings());await Setup("--remove");});
   Add(records,"重新整理紀錄",()=>{History();return Task.FromResult(0);});history=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=220,Margin=new Thickness(0,8,0,0)};records.Children.Add(history);Loaded+=async(s,e)=>await Check();}
  TextBox history;Button Add(Panel p,string title,Func<Task> action){var b=new Button{Content=title,Margin=new Thickness(0,0,8,8),Padding=new Thickness(10,7,10,7)};b.Click+=async(s,e)=>{if(busy)return;busy=true;b.IsEnabled=false;try{await action();}catch(Exception ex){status.Text="未完成："+ex.Message+"\n請檢查目前環境；若安裝器回報復原警示，請保留備份並核對實際權限。";}finally{busy=false;b.IsEnabled=true;}};p.Children.Add(b);return b;}
  async Task Check(){enable.Content=AwayFlow.Settings().Enabled?"停用流程":"啟用流程";var reports=await Task.Run(()=>AwayGames.All().Select(p=>{try{AwayTransport.CheckTask(p.Id);return p.Name+"：固定授權已核對";}catch(Exception e){return p.Name+"：尚未就緒 — "+e.Message;}}).ToArray());status.Text=String.Join("\n",reports)+"\n"+(AwayFlow.Settings().Enabled?"聊天流程已啟用；只會執行已核對的遊戲。":"聊天流程尚未啟用。");History();}
  async Task Setup(string mode){SafetyPolicy.Demand("write",ActionOrigin.UserInterface);string exe=(mode=="--remove"||mode=="--restore-permissions")&&File.Exists(AwayPolicy.Executable)?AwayPolicy.Executable:SecureFiles.Area("SundayApprovedRunner.exe");if(!File.Exists(exe))throw new IOException("缺少授權執行器。");status.Text="等待你核對Windows確認及固定授權內容。";await Task.Run(()=>{using(var p=Process.Start(new ProcessStartInfo(exe,mode){UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(exe)})){if(p!=null)p.WaitForExit();}});await Check();}
  void History(){try{string root=SecureFiles.Area("Data/AwayRuns");history.Text=!Directory.Exists(root)?"目前沒有無人值守執行紀錄。":String.Join("\n\n",Directory.GetFiles(root,"*.json").OrderByDescending(File.GetLastWriteTimeUtc).Take(8).Select(p=>{var t=SecureFiles.Load<AwayTrace>(p,128*1024);return AwayGames.Get(t.GameId).Name+" · "+t.UpdatedUtc.ToLocalTime().ToString("MM-dd HH:mm:ss")+" · "+t.State+"\n"+t.Detail+"\n"+String.Join("\n",t.Events);}));}catch(Exception e){history.Text="紀錄無法讀取："+e.Message;}}
 }
}
