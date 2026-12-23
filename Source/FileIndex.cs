using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace WhaleDesk {
 public static class MemoryNotes {
  class Note {public string Text{get;set;}}
  public static string Read(){ChannelScope.DesktopRead();try{return ReadChecked();}catch{return "";}}
  internal static string ReadChecked(){ChannelScope.DesktopRead();string p=Path.Combine(Storage.Root,"memory.json");if(!File.Exists(p))return "";var n=Storage.Json().Deserialize<Note>(File.ReadAllText(p));if(n==null||n.Text==null)throw new InvalidDataException();return n.Text.Substring(0,Math.Min(600,n.Text.Length));}
  public static void Save(string text){if(MemoryPolicy.Sensitive(text))throw new IOException("手動筆記不能包含敏感資料。");if(text.Length>600)throw new IOException("背景筆記最多 600 字。");Storage.Write(Path.Combine(Storage.Root,"memory.json"),new Note{Text=text});}
 }
 public class FileIndex:IDisposable {
  readonly Func<string[]> roots;readonly object gate=new object();readonly object writeGate=new object();readonly string storePath;
  Dictionary<string,FileHit> entries=new Dictionary<string,FileHit>(StringComparer.OrdinalIgnoreCase);HashSet<string> dirty=new HashSet<string>(StringComparer.OrdinalIgnoreCase);List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
  Timer timer;int running;bool full=true,stopped,baseline;DateTime rebuilt=DateTime.MinValue;CancellationTokenSource stop=new CancellationTokenSource();
  public bool Ready {get;private set;} public string Status {get;private set;} public DateTime Updated {get;private set;}
  public int Count {get{lock(gate)return entries.Count;}}public int NewCount {get{lock(gate)return entries.Values.Count(f=>f.IsNew);}}
  public FileIndex(Func<string[]> folders){roots=folders;storePath=Path.Combine(Storage.Root,"file-index.json");Status="正在建立檔名索引…";baseline=!File.Exists(storePath);
   try{if(!baseline){var list=Storage.Json().Deserialize<List<FileHit>>(File.ReadAllText(storePath));if(list!=null)foreach(var f in list)if(f!=null&&!String.IsNullOrEmpty(f.Path))entries[f.Path]=f;}}catch{entries.Clear();Status="索引無法讀取，正在重建；原檔仍保留。";baseline=true;}
   timer=new Timer(s=>Tick(),null,100,2000);
  }
  public void Refresh(){lock(gate)full=true;Tick();}
  void Tick(){if(stopped||Interlocked.Exchange(ref running,1)!=0)return;Task.Run(()=>{try{bool rebuild;lock(gate){rebuild=full||DateTime.UtcNow-rebuilt>TimeSpan.FromMinutes(5);full=false;}if(rebuild)Rebuild();else ApplyChanges();}catch(OperationCanceledException){}catch(Exception e){Status="索引更新失敗："+e.Message;}finally{Interlocked.Exchange(ref running,0);}});}
  static bool Within(string path,string[] roots){return roots.Any(r=>path.StartsWith(Path.GetFullPath(r).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase));}
  bool Excluded(string p){string own=Path.GetFullPath(Storage.Root).TrimEnd('\\')+"\\";if(p.StartsWith(own,StringComparison.OrdinalIgnoreCase)||String.Equals(p.TrimEnd('\\'),own.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return true;return Regex.IsMatch(p,@"[\\/](?:\.git|node_modules|\.venv|\$RECYCLE\.BIN|System Volume Information)(?:[\\/]|$)",RegexOptions.IgnoreCase);}
  public static bool HasLink(string path){try{for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return true;if(p==Path.GetPathRoot(p))break;}return false;}catch{return true;}}
  FileHit ReadHit(string path,FileHit prior,bool markNew){var f=new FileInfo(path);if(!f.Exists||(f.Attributes&FileAttributes.ReparsePoint)!=0)return null;return new FileHit{Path=f.FullName,Name=f.Name,Bytes=f.Length,Modified=f.LastWriteTime,FirstSeen=prior==null?DateTime.UtcNow:prior.FirstSeen,IsNew=prior==null?markNew:prior.IsNew};}
  void Rebuild(){Status="正在更新檔名索引…";string[] scope=roots();Attach(scope);Dictionary<string,FileHit> old;lock(gate)old=new Dictionary<string,FileHit>(entries,StringComparer.OrdinalIgnoreCase);
   var next=new Dictionary<string,FileHit>(StringComparer.OrdinalIgnoreCase);var queue=new Queue<string>(scope.Where(Directory.Exists));var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int skipped=0,dirs=0;bool limited=false;var clock=Stopwatch.StartNew();
   while(queue.Count>0){stop.Token.ThrowIfCancellationRequested();if(next.Count>=40000||dirs>=15000||clock.Elapsed.TotalSeconds>=60){limited=true;break;}string dir=queue.Dequeue();try{if(!seen.Add(dir)||Excluded(dir))continue;if(HasLink(dir)){skipped++;continue;}dirs++;
    foreach(string path in Directory.EnumerateFiles(dir)){stop.Token.ThrowIfCancellationRequested();if(Excluded(path))continue;FileHit prior;old.TryGetValue(path,out prior);try{var hit=ReadHit(path,prior,!baseline);if(hit!=null)next[path]=hit;}catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}if(next.Count>=40000||clock.Elapsed.TotalSeconds>=60){limited=true;break;}}
    if(limited)break;foreach(string sub in Directory.EnumerateDirectories(dir)){stop.Token.ThrowIfCancellationRequested();if(queue.Count>=15000){limited=true;break;}queue.Enqueue(sub);}
   }catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}}
   stop.Token.ThrowIfCancellationRequested();lock(gate)entries=next;baseline=false;Updated=DateTime.UtcNow;rebuilt=Updated;
   Status="已索引 "+next.Count+" 個檔案"+(limited?" · 已達掃描上限，請縮小範圍":"")+(skipped>0?" · 已略過 "+skipped+" 個連結或無法讀取的項目":"");Persist();Ready=true;
  }
  void Attach(string[] scope){foreach(var w in watchers)w.Dispose();watchers.Clear();foreach(string root in scope.Distinct(StringComparer.OrdinalIgnoreCase)){if(!Directory.Exists(root)||HasLink(root))continue;try{var w=new FileSystemWatcher(root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size,InternalBufferSize=32768};
    FileSystemEventHandler change=(s,e)=>Queue(e.FullPath);w.Created+=change;w.Changed+=change;w.Deleted+=change;w.Renamed+=(s,e)=>{Queue(e.OldFullPath);Queue(e.FullPath);};w.Error+=(s,e)=>{lock(gate)full=true;};w.EnableRaisingEvents=true;watchers.Add(w);
   }catch(IOException){}catch(UnauthorizedAccessException){}}}
  void Queue(string p){if(Excluded(p)||stopped)return;lock(gate){if(dirty.Count>=4000){full=true;return;}dirty.Add(p);}}
  void ApplyChanges(){string[] changed;lock(gate){changed=dirty.ToArray();dirty.Clear();}if(changed.Length==0)return;string[] scope=roots();
   foreach(string path in changed){stop.Token.ThrowIfCancellationRequested();if(Excluded(path)||!Within(path,scope))continue;if(Directory.Exists(path)){lock(gate)full=true;continue;}
    try{lock(gate){if(!File.Exists(path)){entries.Remove(path);foreach(string child in entries.Keys.Where(p=>p.StartsWith(path.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)).ToArray())entries.Remove(child);continue;}if(entries.Count>=40000&&!entries.ContainsKey(path)){Status="索引已達 40,000 筆上限，請縮小範圍。";continue;}if(HasLink(path))continue;FileHit prior;entries.TryGetValue(path,out prior);var hit=ReadHit(path,prior,true);if(hit!=null)entries[path]=hit;}}
    catch(IOException){}catch(UnauthorizedAccessException){}
   }Updated=DateTime.UtcNow;Persist();
  }
  void Persist(){lock(writeGate){FileHit[] snapshot;lock(gate)snapshot=entries.Values.ToArray();if(!stopped)Storage.Write(storePath,snapshot);}}
  public ToolOutcome Find(string query,string[] scope,CancellationToken token){if(String.IsNullOrWhiteSpace(query)||query.Length>150)return new ToolOutcome{Text="請輸入 150 字以內的檔名關鍵字。"};var terms=query.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).Select(t=>new Regex(t.Contains("*")||t.Contains("?")?"^"+Regex.Escape(t).Replace("\\*",".*").Replace("\\?",".")+"$":Regex.Escape(t),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100))).ToArray();
   FileHit[] snapshot;lock(gate)snapshot=entries.Values.ToArray();var matches=new List<FileHit>();foreach(var hit in snapshot){token.ThrowIfCancellationRequested();if(Within(hit.Path,scope)&&terms.All(t=>t.IsMatch(hit.Name)||t.IsMatch(hit.Category))&&File.Exists(hit.Path))matches.Add(hit);}
   var result=matches.OrderByDescending(f=>f.Modified).Take(40).ToList();return new ToolOutcome{Success=true,Files=result,Text="索引找到 "+matches.Count+" 個符合「"+query+"」的檔案。"+(matches.Count>40?"顯示最近修改的 40 筆。":"")+"\n"+Status+"\n依檔名與類型比對；圖片可直接預覽。"};
  }
  public ToolOutcome Recent(string category){FileHit[] snapshot;lock(gate)snapshot=entries.Values.ToArray();var files=snapshot.Where(f=>f.IsNew&&(category=="all"||String.IsNullOrEmpty(category)||f.Category==category)&&Within(f.Path,roots())&&File.Exists(f.Path)).OrderByDescending(f=>f.FirstSeen).Take(40).ToList();return new ToolOutcome{Success=true,Files=files,Text=!Ready?"索引正在建立，請稍後再查。":"有 "+NewCount+" 個尚未標為已看過的新檔案，這裡顯示 "+files.Count+" 筆。\n首次建立索引時，既有檔案不標為新檔。"};}
  public void MarkSeen(IEnumerable<FileHit> hits){lock(gate){foreach(var hit in hits){FileHit current;if(entries.TryGetValue(hit.Path,out current))entries[hit.Path]=new FileHit{Path=current.Path,Name=current.Name,Bytes=current.Bytes,Modified=current.Modified,FirstSeen=current.FirstSeen,IsNew=false};}}Persist();}
  public void Dispose(){stopped=true;stop.Cancel();if(timer!=null)timer.Dispose();foreach(var w in watchers)w.Dispose();}
 }
}
