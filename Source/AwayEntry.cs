using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
namespace WhaleDesk {
 public static class AwayEntry {
  public static bool MissingTask(Exception e){return unchecked((uint)e.HResult)==0x80070002;}
  static DirectorySecurity ProtectedAcl(){
   var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
   var admin=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);acl.SetOwner(admin);
   foreach(var sid in new[]{admin,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null)})
    acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
   acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid,null),FileSystemRights.ReadAndExecute,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
   return acl;
  }
  static void GuardTask(dynamic folder){
   try{
    dynamic d=folder.GetTask(AwayPolicy.TaskName).Definition;
    if(!AwayPolicy.IsCurrentUser((string)d.Principal.UserId)||(int)d.Actions.Count!=1||(int)d.Actions.Item(1).Type!=0||
       !String.Equals((string)d.Actions.Item(1).Path,AwayPolicy.Executable,StringComparison.OrdinalIgnoreCase)||
       (string)d.Actions.Item(1).Arguments!="--serve"||
       !String.Equals((string)d.Actions.Item(1).WorkingDirectory,AwayPolicy.InstallRoot,StringComparison.OrdinalIgnoreCase))
     throw new IOException("同名排程不是此帳戶的 Sunday 固定執行器，未覆寫或移除。");
   }catch(Exception e){if(!MissingTask(e))throw;}
  }
  static void StopTask(dynamic folder){
   GuardTask(folder);
   try{
    dynamic task=folder.GetTask(AwayPolicy.TaskName);task.Enabled=false;task.Stop(0);
    DateTime deadline=DateTime.UtcNow.AddSeconds(5);
    while((int)task.GetInstances(0).Count>0){if(DateTime.UtcNow>=deadline)throw new IOException("執行器尚未停止，未更換檔案或權限。");Thread.Sleep(100);}
   }catch(Exception e){if(!MissingTask(e))throw;}
  }
  static void DeleteTask(dynamic folder){
   StopTask(folder);
   try{folder.DeleteTask(AwayPolicy.TaskName,0);}catch(Exception e){if(!MissingTask(e))throw;}
   try{folder.GetTask(AwayPolicy.TaskName);throw new IOException("排程仍存在，尚不能還原權限。");}
   catch(Exception e){if(!MissingTask(e))throw;}
  }
  static byte[] ExistingFile(string path){if(!File.Exists(path))return null;AwayPolicy.CheckProtectedPath(path);return File.ReadAllBytes(path);}
  static void RestoreFile(string path,byte[] old){
   if(File.Exists(path))AwayPolicy.CheckProtectedPath(path);
   if(old!=null)File.WriteAllBytes(path,old);else if(File.Exists(path))File.Delete(path);
  }
  static string TaskAcl(string sid){return "D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;"+sid+")";}
  static void Install(bool repair=false){
   var config=AwayPolicy.DefaultConfig();AwayAclBackup plan=null;
   if(repair)plan=AwayAcl.Plan();else AwayPolicy.Validate(config,false);
   string message=(repair?"這次也會移除 C:\\Program Files\\HoYoPlay 根目錄中 Everyone 的明確寫入規則（會繼承到子項），其餘權限保持。先保存原始權限，日後可撤銷並還原。這可能影響未提高權限的遊戲更新或資料寫入；遊戲檔案內容不會修改。\n\n":"")+
    "只授權本機帳戶的下列流程：\n\n啟動 HoYoPlay（原神／崩壞：星穹鐵道／絕區零）→ 讀取該視窗 → 經 Sunday 本機模型判斷後，點一次右下方開始遊戲 → 核對遊戲視窗。\n\n"+
    String.Join("\n",AwayGames.All().Select(p=>p.Name+"\n"+p.Path+"\n"+p.Arguments))+"\n\n"+
    "同時核對目前已安裝版本的 HoYoPlay 視窗程序（launcher.exe／HYP.exe）。\n不接受任意程式、命令或路徑；不操作 UAC／鎖定畫面、不儲存密碼、不啟用通訊軟體。\n"+
    "建立一項僅登入時可執行的高權限排程；執行器閒置90秒後退出。更新程式需重新核對版本。\n\n要安裝這個固定授權嗎？";
   if(MessageBox.Show(message,"Sunday · 預先授權三款遊戲",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   string root=AwayPolicy.InstallRoot;
   if(!Directory.Exists(root)){SecureFiles.NoLinks(root);Directory.CreateDirectory(root,ProtectedAcl());}
   AwayPolicy.CheckProtectedPath(root);
   dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));service.Connect();dynamic folder=service.GetFolder("\\");
   GuardTask(folder);string oldXml=null;
   try{oldXml=(string)folder.GetTask(AwayPolicy.TaskName).Xml;}catch(Exception e){if(!MissingTask(e))throw;}
   byte[] oldExe=ExistingFile(AwayPolicy.Executable),oldConfig=ExistingFile(AwayPolicy.ConfigFile);
   bool repaired=false,exeChanged=false,configChanged=false;
   var rollback=new AwaySetupRollback(
    ()=>DeleteTask(folder),
    ()=>{if(exeChanged)RestoreFile(AwayPolicy.Executable,oldExe);},
    ()=>{if(configChanged)RestoreFile(AwayPolicy.ConfigFile,oldConfig);},
    ()=>{if(repaired)AwayAcl.Restore();},
    ()=>{if(oldXml!=null)folder.RegisterTask(AwayPolicy.TaskName,oldXml,6,config.Sid,null,3,TaskAcl(config.Sid));});
   try{
    StopTask(folder);
    if(repair){AwayAcl.Apply(plan);repaired=true;AwayPolicy.Validate(config,false);}
    config.LauncherHash=SecureFiles.HashFile(config.Launcher);config.GameHash=SecureFiles.HashFile(config.Game);foreach(var p in AwayGames.All())config.Games[p.Id].Hash=SecureFiles.HashFile(p.Path);AwayGames.ValidateGrants(config);
    foreach(string path in config.UiPrograms.Keys.ToArray())config.UiPrograms[path]=SecureFiles.HashFile(path);
    string source=Application.ExecutablePath;
    if(!source.Equals(AwayPolicy.Executable,StringComparison.OrdinalIgnoreCase)){exeChanged=true;File.Copy(source,AwayPolicy.Executable,true);}
    configChanged=true;SecureFiles.Save(AwayPolicy.ConfigFile,config);
    AwayPolicy.CheckProtectedPath(AwayPolicy.Executable);AwayPolicy.CheckProtectedPath(AwayPolicy.ConfigFile);
    dynamic task=service.NewTask(0);
    task.RegistrationInfo.Description="Sunday：僅此使用者的預先授權三款遊戲流程，沒有任意命令入口。";
    task.Principal.UserId=config.Sid;task.Principal.LogonType=3;task.Principal.RunLevel=1;
    task.Settings.Enabled=true;task.Settings.AllowDemandStart=true;
    task.Settings.DisallowStartIfOnBatteries=false;task.Settings.StopIfGoingOnBatteries=false;
    task.Settings.ExecutionTimeLimit="PT15M";task.Settings.MultipleInstances=2;
    dynamic action=task.Actions.Create(0);action.Path=AwayPolicy.Executable;action.Arguments="--serve";action.WorkingDirectory=root;
    folder.RegisterTaskDefinition(AwayPolicy.TaskName,task,6,config.Sid,null,3,TaskAcl(config.Sid));
   }catch(Exception error){
    string extra=rollback.Run();
    throw new IOException("安裝未完成："+error.Message+(extra.Length>0?"\n"+extra:"\n執行器及排程的復原步驟已完成；權限狀態以上方結果為準。"),error);
   }
   MessageBox.Show("固定授權已安裝。返回 Sunday 的『無人值守』頁，檢查狀態後開啟流程。","Sunday");
  }
  static bool Remove(){
   if(MessageBox.Show("移除 Sunday 的預先授權排程？\n不改動 HoYoPlay 權限，也不刪除聊天。","Sunday · 撤銷授權",MessageBoxButtons.YesNo)!=DialogResult.Yes)return false;
   dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));service.Connect();DeleteTask(service.GetFolder("\\"));
   if(File.Exists(AwayPolicy.ConfigFile)){AwayPolicy.CheckProtectedPath(AwayPolicy.ConfigFile);File.Delete(AwayPolicy.ConfigFile);}
   MessageBox.Show("已撤銷啟動入口。執行器與稽核檔案保留在 Program Files，沒有遊戲自動啟動授權。","Sunday");return true;
  }
  static void Setup(string command){
   using(var mutex=new Mutex(false,"Local\\SundayApprovedSetup-"+SecureFiles.HashText(AwayPolicy.CurrentSid).Substring(0,20))){
    bool held=false;
    try{
     try{held=mutex.WaitOne(0);}catch(AbandonedMutexException){held=true;}
     if(!held)throw new IOException("另一個 Sunday 授權設定正在執行，請先完成或關閉它。");
     if(command=="--install")Install();
     else if(command=="--repair-install")Install(true);
     else if(command=="--remove")Remove();
     else if(command=="--restore-permissions"){
      if(!Remove())return;
      if(MessageBox.Show("要還原備份中的 HoYoPlay 目錄權限嗎？固定授權已撤銷。","Sunday · 還原原始權限",MessageBoxButtons.YesNo)==DialogResult.Yes){AwayAcl.Restore();MessageBox.Show("已還原備份的原始權限。","Sunday");}
     }else throw new IOException("只提供安裝、撤銷及固定流程服務。");
    }finally{if(held)mutex.ReleaseMutex();}
   }
  }
  [STAThread]public static int Main(string[] args){
   try{
    if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))throw new UnauthorizedAccessException("首次安裝或撤銷需由你完成一次 Windows 管理員確認。");
    if(args.SequenceEqual(new[]{"--serve"})){
     if(!Application.ExecutablePath.Equals(AwayPolicy.Executable,StringComparison.OrdinalIgnoreCase))throw new IOException("執行器必須位於受保護安裝位置。");AwayBroker.Serve();
    }else if(args.Length==1)Setup(args[0]);else throw new IOException("只提供安裝、撤銷及固定流程服務。");
    return 0;
   }catch(Exception e){if(!args.Contains("--serve"))MessageBox.Show(e.Message,"Sunday · 尚未啟用",MessageBoxButtons.OK,MessageBoxIcon.Warning);return 1;}
  }
 }
}
