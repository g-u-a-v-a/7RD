using System;
using System.Collections.Generic;
namespace WhaleDesk {
 public sealed class AwaySetupRollback {
  readonly Action disableTask,restoreExe,restoreConfig,restoreAcl,restoreTask;
  public AwaySetupRollback(Action disableTask,Action restoreExe,Action restoreConfig,Action restoreAcl,Action restoreTask){
   this.disableTask=disableTask;this.restoreExe=restoreExe;this.restoreConfig=restoreConfig;this.restoreAcl=restoreAcl;this.restoreTask=restoreTask;
  }
  static bool Attempt(Action action,string label,List<string> failures){try{action();return true;}catch(Exception error){failures.Add(label+"："+error.Message);return false;}}
  public string Run(){
   var failures=new List<string>();
   // Never replace files or loosen game permissions while a privileged entry may remain active.
   if(!Attempt(disableTask,"停用排程",failures))return "復原未完成；未改寫執行器、設定或遊戲權限。\n"+String.Join("\n",failures);
   bool exeOk=Attempt(restoreExe,"還原執行器",failures);
   bool configOk=Attempt(restoreConfig,"還原設定",failures);
   bool aclOk=Attempt(restoreAcl,"還原本次權限變更",failures);
   if(exeOk&&configOk&&aclOk)Attempt(restoreTask,"還原原排程",failures);
   else failures.Add("原排程未重新啟用；請先核對上述復原問題。");
   return failures.Count==0?"":"復原需要管理員核對：\n"+String.Join("\n",failures);
  }
 }
}
