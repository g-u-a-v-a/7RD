using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleDesk {
 // One desktop-owned worker. Closing the toolbox only detaches its status view.
 internal sealed class ScreenshotAuto:IDisposable {
  sealed class Options {
   public string Folder {get;set;}
   public bool Enabled {get;set;}
  }
  sealed class Entry {
   public string Category,Confidence,Model;
   public long UtcTicks;
   internal bool Valid(){
    return Model==LlamaServer.Alias&&ScreenshotClassifier.IsCategory(Category)&&
     (Confidence=="高"||Confidence=="中"||Confidence=="低")&&UtcTicks>0&&UtcTicks<=DateTime.MaxValue.Ticks;
   }
  }
  readonly string config=Path.Combine(Storage.Root,"ScreenshotAuto.json");
  readonly string cache=Path.Combine(Storage.Root,"ScreenshotClassifyCache.json");
  readonly object gate=new object();
  readonly ScreenshotClassifier classifier;
  readonly IDiaryProbe probe;
  readonly IdleState idle=new IdleState();
  readonly Func<DateTimeOffset> clock;
  readonly Timer timer;
  Options options=new Options();
  Dictionary<string,Entry> entries;
  ScreenshotPlan plan;
  Queue<ScreenshotItem> pending;
  CancellationTokenSource active;
  DateTimeOffset due;
  bool disposed,manual,paused,processing;
  internal bool KeepWindow {
   get{
    if(!Monitor.TryEnter(gate))return true;
    try{return processing||(options.Enabled&&!paused);}
    finally{Monitor.Exit(gate);}
   }
  }
  string state="等待空閒",warning="",failure="";

  internal ScreenshotAuto(ScreenshotClassifier worker,IDiaryProbe pressure,Func<DateTimeOffset> now=null,bool schedule=true){
   classifier=worker;probe=SustainedProbe.For(pressure,allowMissingForeground:true);clock=now??(()=>DateTimeOffset.UtcNow);
   try{
    if(File.Exists(config))options=SecureFiles.Load<Options>(config,32768)??new Options();
   }catch(Exception){warning="設定無法讀取，已關閉。";}
   if(schedule){
    timer=new Timer(_=>Tick(),null,Timeout.Infinite,Timeout.Infinite);
    if(options.Enabled)timer.Change(1000,Timeout.Infinite);
   }
  }
  internal string Folder {get{lock(gate)return options.Folder;}}
  internal bool Enabled {get{lock(gate)return options.Enabled;}}
  internal void Configure(string folder,bool enabled){
   ChannelScope.DesktopWrite();
   lock(gate){
    if(enabled||folder!=options.Folder)folder=ScreenshotPlan.LocalRoot(folder).FullName.TrimEnd('\\');
    var next=new Options{Folder=folder,Enabled=enabled};
    SecureFiles.NoLinks(config);
    SecureFiles.Save(config,next);
    if(folder!=options.Folder)plan=null;
    options=next;
    Reset();
   }
  }
  void Reset(){
   if(active!=null)active.Cancel();
   paused=false;pending=null;due=DateTimeOffset.MinValue;state="等待空閒";failure="";
   if(timer!=null&&!disposed)timer.Change(options.Enabled?1000:Timeout.Infinite,Timeout.Infinite);
  }
  internal void Manual(bool running){
   lock(gate){
    manual=running;
    if(running&&active!=null)active.Cancel();
   }
  }
  internal void CancelAutomatic(){
   lock(gate){
    if(!options.Enabled)return;
    paused=true;
    if(active!=null)active.Cancel();
    state="已取消，重新開啟自動分類或重啟程式後恢復";
   }
  }
  void Load(){
   ChannelScope.DesktopRead();
   if(entries!=null)return;
   try{
    entries=File.Exists(cache)?SecureFiles.Load<Dictionary<string,Entry>>(cache):new Dictionary<string,Entry>();
    if(entries==null)throw new InvalidDataException();
    foreach(string key in entries.Keys.ToArray()){
     if(key.Length==64&&key.All(c=>"0123456789abcdef".Contains(c))&&entries[key]!=null&&entries[key].Valid())continue;
     entries.Remove(key);warning="已略過無效快取項目。";
    }
   }catch(Exception){entries=new Dictionary<string,Entry>();warning="快取無法讀取，改用空快取。";}
  }
  internal bool Apply(ScreenshotItem item){
   lock(gate){
    Load();
    Entry hit;
    if(item.Digest==null||!entries.TryGetValue(item.Digest,out hit))return false;
    item.Suggest(hit.Category,hit.Confidence,cached:true);
    return true;
   }
  }
  internal void Remember(ScreenshotItem item,ScreenshotClassifier.Prediction result){
   lock(gate){
    if(disposed||!options.Enabled||item.Digest==null||result.Category==null)return;
    Load();
    if(entries.ContainsKey(item.Digest))return;
    var entry=new Entry{Category=result.Category,Confidence=result.Confidence,Model=LlamaServer.Alias,UtcTicks=clock().UtcTicks};
    if(!entry.Valid())return;
    entries.Add(item.Digest,entry);
    try{
     ChannelScope.DesktopWrite();
     SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
     SecureFiles.NoLinks(cache);
     SecureFiles.Save(cache,entries);
    }catch(Exception){entries.Remove(item.Digest);warning="快取寫入失敗。";}
   }
  }
  internal void Clear(){
   ChannelScope.DesktopWrite();
   lock(gate){
    var empty=new Dictionary<string,Entry>();
    SecureFiles.NoLinks(cache);
    if(File.Exists(cache))SecureFiles.Save(cache,empty);
    entries=empty;warning="";
    if(paused)pending=null;else Reset();
   }
  }
  // Do not queue the desktop dispatcher behind a cache write.
  internal bool TryProgress(out string text,out bool canCancel){
   text=null;canCancel=false;
   if(!Monitor.TryEnter(gate))return false;
   try{
    if(!options.Enabled)return true;
    canCancel=!paused;
    int total=0,done=0;
    if(plan!=null)foreach(var item in plan.Items)if(Readable(item)){
     total++;
     if(entries.ContainsKey(item.Digest))done++;
    }
    text="自動分類 "+(plan==null?"":done+"/"+total+" · ")+(state.StartsWith("正在分類 ")?"本機 4B 判讀中":state);
    return true;
   }finally{Monitor.Exit(gate);}
  }
  internal bool TryView(out string detail,out bool enabled,out bool canEnable,out bool canCancel,out bool working){
   detail=null;enabled=canEnable=canCancel=working=false;
   if(!Monitor.TryEnter(gate))return false;
   try{
    enabled=options.Enabled;
    canEnable=options.Folder!=null||enabled;
    canCancel=enabled&&!paused;
    working=processing;
    detail=Status;
    return true;
   }finally{Monitor.Exit(gate);}
  }
  internal string Status {
   get{lock(gate){
    int done=0,total=0;
    long last=0;
    if(plan!=null){
     foreach(var item in plan.Items){
      if(!Readable(item))continue;
      total++;
      Entry hit;
      if(entries.TryGetValue(item.Digest,out hit)){done++;last=Math.Max(last,hit.UtcTicks);}
     }
    }
    return (options.Enabled?"已開啟 · "+state:"已關閉")+"\n盯的資料夾　"+(options.Folder??"尚未指定")+
     "\n"+(plan==null?"尚未盤點":("最近盤點 "+done+"/"+total+" · 已分類 "+done+" · 待分類 "+(total-done)+
      " · 略過 "+(plan.Items.Count-total+plan.Skipped)+(plan.Truncated?" · 僅前 2,000 張":"")))+
     "\n最近分類　"+(last==0?"無":new DateTime(last,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"))+
     (failure==""?"":"\n最近失敗　"+failure)+(warning==""?"":"\n"+warning);
   }}
  }
  static bool Readable(ScreenshotItem item){return item.Digest!=null&&item.Dimensions!="尺寸讀不到";}

  // One-shot scheduling prevents overlap even if a request outlives a settings change.
  async void Tick(){
   await Step();
   lock(gate){
    if(!disposed&&!paused&&options.Enabled&&active==null)
     timer.Change((int)Math.Max(1000,Math.Min(300000,(due-clock()).TotalMilliseconds)),Timeout.Infinite);
   }
  }
  internal async Task Step(){
   string root;
   CancellationTokenSource stop;
   lock(gate){
    if(disposed||paused||!options.Enabled||active!=null||clock()<due)return;
    if(manual){state="等待截圖頁操作完成";due=clock().AddSeconds(30);return;}
    root=options.Folder;
    active=stop=CancellationTokenSource.CreateLinkedTokenSource(SafetyPolicy.StopToken);
    due=clock().AddSeconds(30);
    state="檢查空閒狀態";
   }
   var ct=stop.Token;
   bool acquired=false;
   try{
    var decision=new IdleDecision();
    IdlePolicy.Evaluate(decision,idle,clock(),probe,ct);
    bool rescan;
    lock(gate){
     ct.ThrowIfCancellationRequested();
     if(!decision.Ready){
      state=decision.SensorDetail??decision.Reason;
      if(decision.Failed){
       int seconds=Math.Min(300,30<<Math.Min(4,idle.Failures-1));
       due=clock().AddSeconds(seconds);
       state+="，暫停分類，"+seconds+" 秒後自動重測（最長 300 秒）";
      }
      return;
     }
     if(LocalClient.ModelBusy||!(acquired=BackgroundInference.TryScreenshot(stop))){
      state="等待其他工作完成";return;
     }
     processing=true;
     rescan=pending==null;
     state=rescan?"正在盤點":"等待分類";
    }
    SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
    if(rescan){
     var scan=ScreenshotPlan.Scan(root,false,ct);
     lock(gate){
      ct.ThrowIfCancellationRequested();
      Load();
      plan=scan;
      pending=new Queue<ScreenshotItem>(scan.Items.Where(i=>Readable(i)&&!entries.ContainsKey(i.Digest))
       .GroupBy(i=>i.Digest).Select(g=>g.First()));
     }
    }
    ScreenshotItem item;
    bool interrupted=probe.Activity().Busy()!=null;
    lock(gate){
     ct.ThrowIfCancellationRequested();
     while(pending.Count>0&&entries.ContainsKey(pending.Peek().Digest))pending.Dequeue();
     if(pending.Count==0){
      pending=null;state="等待下次盤點";due=clock().AddMinutes(5);return;
     }
     if(interrupted||LocalClient.ModelBusy){
      state="等待空閒";return;
     }
     item=pending.Peek();state="正在分類 "+item.Name;
    }
    // A confirmed batch move can invalidate hundreds of queued paths at once.
    // Discard the snapshot instead of backing off for each missing file.
    if(!File.Exists(SecureFiles.Inside(ScreenshotPlan.LocalRoot(root).FullName,item.Relative))){
     lock(gate){
      ct.ThrowIfCancellationRequested();
      pending=null;state="檔案已變動，等待重新盤點";due=clock().AddSeconds(30);
     }
     return;
    }
    var result=await classifier.Predict(root,item,ct,null,()=>{
     if(LocalClient.ModelBusy||DiaryStore.ManualBusy||probe.Activity().Busy()!=null)stop.Cancel();
    });
    lock(gate){
     ct.ThrowIfCancellationRequested();
     Remember(item,result);
     pending.Dequeue();
     if(pending.Count==0)pending=null;
     if(result.Failure!=null||!entries.ContainsKey(item.Digest)){
      failure=result.Failure??"快取寫入失敗";
      state="稍後重試";due=clock().AddMinutes(2);
     }else if(pending==null){
      state="等待下次盤點";due=clock().AddMinutes(5);
     }else{
      state="等待下一張";due=clock().AddSeconds(3);
     }
    }
   }catch(OperationCanceledException){
    lock(gate){if(!paused&&due!=DateTimeOffset.MinValue)state="已暫停，等待空閒";}
   }catch(Exception){
    lock(gate){if(!ct.IsCancellationRequested){state="無法盤點或寫入，稍後重試";due=clock().AddMinutes(5);}}
   }finally{
    if(acquired)BackgroundInference.EndScreenshot();
    lock(gate){processing=false;active=null;stop.Dispose();}
   }
  }
  public void Dispose(){
   lock(gate){
    disposed=true;
    if(timer!=null)timer.Dispose();
    if(active!=null)active.Cancel();
   }
  }
 }
}
