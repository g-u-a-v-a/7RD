using System;using System.IO;using System.Linq;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Collections.Generic;using System.Net;using System.Net.Sockets;using WhaleDesk;
class SandboxTests {
 static List<string> report=new List<string>();static void Check(bool good,string label){if(!good)throw new Exception(label);report.Add("PASS: "+label);}
 static void Main(string[] args){try{SecureFiles.Home=args[1];Run().GetAwaiter().GetResult();}catch(Exception e){report.Add("FAIL: "+e);Environment.ExitCode=1;}File.WriteAllLines(args[0],report,Encoding.UTF8);}
 static bool HasPython(){
  try{File.GetAttributes(Path.Combine(SandboxRunner.Runtime,"python.exe"));return true;}
  catch(FileNotFoundException){return false;}
  catch(DirectoryNotFoundException){return false;}
 }
 static async Task Run(){
  if(!HasPython()){report.Add("SKIP: SandboxTests require Runtime/Python/python.exe (missing)");return;}
  var runner=new SandboxRunner();string privateDir=Path.Combine(Path.GetTempPath(),"SundayPrivateFixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(privateDir);string secret=Path.Combine(privateDir,"private.txt");File.WriteAllText(secret,"test-fixture-only");
  var basic=await runner.Run("from pathlib import Path\nprint(sum([1,2,3]))\nPath('out/result.txt').write_text('成功', encoding='utf-8')",null,CancellationToken.None);
  Check(basic.Isolated&&basic.ExitCode==0&&basic.Output.Trim()=="6"&&File.ReadAllText(Path.Combine(basic.Directory,"out/result.txt"))=="成功","real AppContainer Python computes and writes within its task folder");
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;
  string path=SecureFiles.Json().Serialize(secret),directory=SecureFiles.Json().Serialize(privateDir);
  string probe="import os, sys, socket, subprocess, pathlib, winreg\n"+
   "checks={}\ndef denied(name, action):\n try:\n  action(); checks[name]=False\n except (OSError, PermissionError): checks[name]=True\n"+
   "denied('private_read', lambda: pathlib.Path("+path+").read_text())\n"+
   "denied('private_write', lambda: pathlib.Path("+path+").write_text('changed'))\n"+
   "denied('outside_create', lambda: pathlib.Path("+directory+", 'new.txt').write_text('x'))\n"+
   "denied('local_network', lambda: socket.create_connection(('127.0.0.1',"+port+"),timeout=1))\n"+
   "denied('network_socket', lambda: socket.socket().connect(('1.1.1.1',443)))\n"+
   "denied('child_process', lambda: subprocess.run([sys.executable,'-I','-c','print(1)'],check=True))\n"+
   "denied('registry_write', lambda: winreg.CreateKey(winreg.HKEY_CURRENT_USER, r'Software\\SundayDeniedFixture'))\n"+
   "denied('runtime_write', lambda: pathlib.Path(sys.executable).write_bytes(b'changed'))\n"+
   "assert 'SUNDAY_TEST_SECRET' not in os.environ\nimport json\nprint(json.dumps(checks))\nassert all(checks.values()), checks\n";
  Environment.SetEnvironmentVariable("SUNDAY_TEST_SECRET","fixture-not-a-real-secret");SandboxResult boundary;
  try{boundary=await runner.Run(probe,null,CancellationToken.None,10);}finally{Environment.SetEnvironmentVariable("SUNDAY_TEST_SECRET",null);listener.Stop();}
  Check(boundary.ExitCode==0,"private reads/writes, external writes, local/internet sockets, child process, registry and runtime writes all denied: "+boundary.Output.Trim()+boundary.Error);
  Check(File.ReadAllText(secret)=="test-fixture-only"&&!File.Exists(Path.Combine(privateDir,"new.txt")),"original files remain unchanged after hostile sandbox probes");
  var copied=await runner.Run("from pathlib import Path\nprint(Path('input/example.txt').read_text())\nPath('input/example.txt').write_text('copy only')",new Dictionary<string,string>{{"example.txt",secret}},CancellationToken.None);
  Check(copied.ExitCode==0&&copied.Output.Contains("test-fixture-only")&&File.ReadAllText(secret)=="test-fixture-only","explicit input is a copy; changing it cannot change the original");
  var timed=await runner.Run("while True: pass",null,CancellationToken.None,1);Check(timed.StopReason.Contains("超過")&&timed.Seconds<7,"wall-clock timeout terminates runaway computation");
  using(var cancel=new CancellationTokenSource(500)){bool stopped=false;try{await runner.Run("import time\ntime.sleep(30)",null,cancel.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped,"cancellation kills the sandboxed Job");}
  var memory=await runner.Run("try:\n x=bytearray(800*1024*1024)\nexcept MemoryError:\n print('memory bounded')",null,CancellationToken.None);Check(memory.ExitCode==0&&memory.Output.Contains("memory bounded"),"512 MB committed-memory limit rejects an 800 MB allocation");
  var flood=await runner.Run("import time\nwith open('out/large.bin','wb') as f:\n for i in range(200):\n  f.write(b'x'*1024*1024); f.flush(); time.sleep(.02)",null,CancellationToken.None);Check(flood.StopReason.Contains("容量"),"disk growth monitor stops excessive task output");
  var output=await runner.Run("print('x'*30000)",null,CancellationToken.None);Check(output.Output.Length<17000&&output.Output.Contains("截短"),"displayed standard output is bounded");
  bool traversal=false;try{await runner.Run("pass",new Dictionary<string,string>{{"../escape.txt",secret}},CancellationToken.None);}catch(IOException){traversal=true;}Check(traversal,"input path traversal is rejected before execution");
  Check(!Directory.GetDirectories(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Packages"),"Sunday.Run.*").Any(),"temporary AppContainer profiles are removed after runs");
 }
}
