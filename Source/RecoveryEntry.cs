using System;using System.IO;using System.Diagnostics;using System.Threading;using System.Windows;
namespace WhaleDesk {
 public static class RecoveryEntry {
  [STAThread] public static void Main(string[] args){string root=null;bool locked=false,coherent=false;Mutex mutex=null;try{
   string runner=System.Reflection.Assembly.GetExecutingAssembly().Location;root=Path.GetDirectoryName(Path.GetDirectoryName(runner));SecureFiles.Home=root;var request=SecureFiles.Load<RecoveryRequest>(Path.Combine(root,"Recovery","pending.json"),8192);if(request.Version!=1||Path.GetFullPath(request.Home)!=Path.GetFullPath(root))throw new IOException("復原請求的程式位置不符。");
   try{using(var parent=Process.GetProcessById(request.Parent)){if(String.Equals(parent.MainModule.FileName,Path.Combine(root,"WhaleDesk.exe"),StringComparison.OrdinalIgnoreCase)&&!parent.WaitForExit(30000))throw new IOException("Sunday 尚未關閉，未執行復原。");}}catch(ArgumentException){}
   mutex=new Mutex(false,"Local\\WhaleDesk.Desktop.v1");try{locked=mutex.WaitOne(0);}catch(AbandonedMutexException){locked=true;}if(!locked)throw new IOException("Sunday 仍在執行，未覆寫程式。");
   var backups=new BackupService(root);backups.RecoverInterrupted();string archive=SecureFiles.Inside(backups.Snapshots,request.Snapshot+".zip");if(SecureFiles.HashFile(archive)!=request.ArchiveHash)throw new IOException("備份在確認後已變更，未執行復原。");backups.Restore(request.Snapshot,CancellationToken.None);coherent=true;File.Move(Path.Combine(root,"Recovery","pending.json"),Path.Combine(root,"Recovery","completed-"+Guid.NewGuid().ToString("N")+".json"));
  }catch(Exception e){if(root!=null&&locked)try{new BackupService(root).RecoverInterrupted();coherent=true;string pending=Path.Combine(root,"Recovery","pending.json");if(File.Exists(pending))File.Move(pending,Path.Combine(root,"Recovery","failed-request-"+Guid.NewGuid().ToString("N")+".json"));}catch{}MessageBox.Show("復原未完成："+e.Message+"\n原始備份仍保留；可重新開啟 Sunday 檢查。","Sunday 復原");Environment.ExitCode=1;}
  finally{if(locked)mutex.ReleaseMutex();if(mutex!=null)mutex.Dispose();}
  if(coherent&&root!=null&&File.Exists(Path.Combine(root,"WhaleDesk.exe")))Process.Start(new ProcessStartInfo(Path.Combine(root,"WhaleDesk.exe")){UseShellExecute=true,WorkingDirectory=root,WindowStyle=ProcessWindowStyle.Normal});
  }
 }
}
