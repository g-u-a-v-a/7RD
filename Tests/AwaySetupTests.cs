using System;using System.IO;using System.Linq;using System.Collections.Generic;using WhaleDesk;
class AwaySetupTests {
 static readonly List<string> log=new List<string>();
 static void Check(bool condition,string name){if(!condition)throw new Exception(name);log.Add("PASS: "+name);}
 static void Reject(Action action,string name){try{action();}catch(IOException){Check(true,name);return;}throw new Exception("Accepted: "+name);}
 static int Main(string[] args){try{
  Check(AwayEntry.MissingTask(new FileNotFoundException())&&AwayEntry.MissingTask(new System.Runtime.InteropServices.COMException("missing",unchecked((int)0x80070002))),"missing task handles both managed FileNotFoundException and COMException mappings");
  Check(!AwayEntry.MissingTask(new UnauthorizedAccessException())&&!AwayEntry.MissingTask(new System.Runtime.InteropServices.COMException("denied",unchecked((int)0x80070005)))&&!AwayEntry.MissingTask(new IOException("other failure")),"only missing-task HRESULT is ignored; access denial and other failures remain errors");
  if(args.Length>2 && args[2]=="--restricted")log.Add("SKIP: native Task Scheduler probe (restricted environment)");
  else{
   dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));scheduler.Connect();bool nativeMissing=false;
   try{scheduler.GetFolder("\\").GetTask("Sunday-MissingProbe-"+Guid.NewGuid().ToString("N"));}catch(Exception e){nativeMissing=AwayEntry.MissingTask(e);}
   Check(nativeMissing,"actual Windows Task Scheduler missing-object exception is recognized without creating or changing tasks");
  }
  var order=new List<string>();
  Func<string,Action> step=name=>()=>order.Add(name);
  var normal=new AwaySetupRollback(step("disable"),step("exe"),step("config"),step("acl"),step("task"));
  Check(normal.Run()==""&&String.Join(",",order)=="disable,exe,config,acl,task","rollback disables entry before restoring files, ACL and prior task");
  order.Clear();
  var blocked=new AwaySetupRollback(()=>{order.Add("disable");throw new IOException("task still active");},step("exe"),step("config"),step("acl"),step("task"));
  Check(blocked.Run().Contains("task still active")&&String.Join(",",order)=="disable","failure to disable privileged entry prevents file and ACL mutations");
  order.Clear();
  var fileFailure=new AwaySetupRollback(step("disable"),()=>{order.Add("exe");throw new IOException("binary locked");},step("config"),step("acl"),step("task"));
  string failure=fileFailure.Run();
  Check(failure.Contains("binary locked")&&String.Join(",",order)=="disable,exe,config,acl","binary rollback failure still restores independent config and ACL, leaves task disabled");
  order.Clear();
  var aclFailure=new AwaySetupRollback(step("disable"),step("exe"),step("config"),()=>{order.Add("acl");throw new IOException("ACL changed later");},step("task"));
  Check(aclFailure.Run().Contains("ACL changed later")&&!order.Contains("task"),"ACL rollback failure never reactivates the old privileged entry");
  order.Clear();
  var twoFailures=new AwaySetupRollback(step("disable"),()=>{throw new IOException("exe failed");},()=>{throw new IOException("config failed");},step("acl"),step("task"));
  failure=twoFailures.Run();
  Check(failure.Contains("exe failed")&&failure.Contains("config failed")&&order.Contains("acl"),"multiple rollback failures are reported together without skipping ACL recovery");
  order.Clear();
  var taskFailure=new AwaySetupRollback(step("disable"),step("exe"),step("config"),step("acl"),()=>{throw new IOException("task restore failed");});
  Check(taskFailure.Run().Contains("task restore failed"),"failure restoring old task is visible after successful file recovery");
  var backup=new AwayAclBackup{Before="original",After="approved"};
  Check(AwayAcl.NeedsRestore(backup,"approved"),"approved current ACL can be restored");
  Check(!AwayAcl.NeedsRestore(backup,"original"),"already restored ACL can finish archival without overwriting permissions");
  Reject(()=>AwayAcl.NeedsRestore(backup,"changed by administrator"),"later ACL changes are preserved");
  Reject(()=>AwayAcl.NeedsRestore(null,"original"),"missing ACL backup is rejected");
  Reject(()=>AwayAcl.NeedsRestore(new AwayAclBackup{Before="original"},"original"),"incomplete ACL backup is rejected");
 }catch(Exception error){log.Add("FAIL: "+error);Environment.ExitCode=1;}
 File.WriteAllLines(args[1],log);return Environment.ExitCode;}
}
