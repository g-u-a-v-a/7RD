using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal sealed class Segment {
  public Guid Room;
  public long First,Last;
  internal bool Covered(IEnumerable<RoomSummary> items) {
   return items.Any(s=>s.First<=Last && First<=s.Last);
  }
  public override string ToString(){return Room.ToString("N").Substring(0,8)+" #"+First+"–"+Last;}
 }

 internal sealed class ScheduleState {
  public int Schema=1,Day,Attempts,Seconds,Failures;
  public bool Enabled,Running,Halted;
  public List<Segment> Pending=new List<Segment>();
  public Guid? Cursor;
  public Segment Completed,Failed;
  public long CompletedUtc,FailedUtc,NextUtc;
  public string Error,Status="關閉";
 }

 internal sealed partial class ChatRoomStore {
  const string ScheduleKey="summary-schedule.bin";
  internal FileStream LeaseSchedule(){
   return new FileStream(PathOf("schedule.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
  }
  internal ScheduleState ReadSchedule(){
   return !File.Exists(PathOf(ScheduleKey)) ? new ScheduleState() :
    Read<ScheduleState>(ScheduleKey,s=>s.Schema==1 && s.Attempts>=0 && s.Seconds>=0 && s.Failures>=0 &&
     s.Pending.Count<=8 && (!s.Running || s.Pending.Count>0) &&
     s.Pending.All(j=>j.First>0 && j.First<=j.Last && (j.First-1)/Capacity==(j.Last-1)/Capacity));
  }
  internal void WriteSchedule(ScheduleState s){Save(ScheduleKey,s,File.Exists(PathOf(ScheduleKey)));}

  // A job never spans S2 blocks. Check provenance even for a recovered queue.
  string SourceFor(Segment j,Block<SummarySource> tail){
   long start=j.First-(j.First-1)%Capacity;
   var block=start==tail.First ? tail : Load<SummarySource>(Frozen(j.Room,start),start,m=>true);
   return SummarySource.Original(j.Room,j.First,j.Last,
    block.Items.Where(m=>m.Sequence>=j.First && m.Sequence<=j.Last).ToArray());
  }
  internal string ScheduledInput(Segment j){
   using(Lock()){
    if(Find(Rooms(),j.Room).Archived || j.Covered(LoadHistory(j.Room,false).Items))return null;
    return SourceFor(j,Load<SummarySource>(Tail(j.Room),0,m=>true));
   }
  }
  internal bool PublishScheduled(Segment j,string text){
   using(Lock()){
    if(Find(Rooms(),j.Room).Archived)return false;
    var h=LoadHistory(j.Room,true);
    if(j.Covered(h.Items))return false;
    SourceFor(j,Load<SummarySource>(Tail(j.Room),0,m=>true));
    Add(h,j.Room,j.First,j.Last,text,SummaryMethod.LocalQwen);
    Save(SummaryKey(j.Room),h,h.Items.Count>1);
    return true;
   }
  }
  internal Segment ScanRoom(Guid id,List<Segment> queued){
   using(Lock()){
    if(Find(Rooms(),id).Archived)return null;
    var tail=Load<SummarySource>(Tail(id),0,m=>true);
    long first=1,end=tail.First-1+tail.Items.Count;
    var used=LoadHistory(id,false).Items.Select(s=>new Segment{First=s.First,Last=s.Last})
     .Concat(queued.Where(j=>j.Room==id)).OrderBy(j=>j.First);
    foreach(var s in used){
     if(s.First>first){end=Math.Min(end,s.First-1);break;}
     first=Math.Max(first,checked(s.Last+1));
    }
    if(first>end)return null;
    var job=new Segment{Room=id,First=first,Last=Math.Min(end,first+Capacity-1-(first-1)%Capacity)};
    SourceFor(job,tail);
    return job;
   }
  }
 }

 internal sealed class SummarySchedule : IDisposable {
  const int Reserve=130;
  readonly ChatRoomStore db;
  readonly FileStream lease;
  readonly IDiaryProbe probe;
  readonly IdleState idle=new IdleState();
  readonly Func<DateTimeOffset> clock;
  readonly Func<string,string> generate;
  readonly int attempts,seconds;
  readonly object gate=new object();
  readonly ScheduleState s;
  Timer timer;
  bool disposed,fault;
  int ticking;
  long scanAt;

  internal SummarySchedule(ChatRoomStore store,IDiaryProbe sensors)
   :this(store,sensors,()=>DateTimeOffset.Now,new RoomQwen().Generate) {}

  internal SummarySchedule(ChatRoomStore store,IDiaryProbe sensors,Func<DateTimeOffset> time,
   Func<string,string> model,int dailyAttempts=12,int dailySeconds=600){
   db=store; probe=sensors; clock=time; generate=model; attempts=dailyAttempts; seconds=dailySeconds;
   lease=db.LeaseSchedule();
   try {
    s=db.ReadSchedule();
    if(s.Running){
     var j=s.Pending[0];
     if(j.Covered(db.Summaries(j.Room))){
      s.Pending.RemoveAt(0); s.Completed=j; s.CompletedUtc=clock().UtcTicks; s.Failures=0;
     }else Failure(j,"上次中斷");
     s.Running=false; Save("重啟復原");
    }
   }catch{lease.Dispose();throw;}
  }
  internal ScheduleState Snapshot(){
   lock(gate){
    var json=new JavaScriptSerializer();
    return json.Deserialize<ScheduleState>(json.Serialize(s));
   }
  }
  internal RoomSummary[] Candidates(){
   lock(gate){
    return db.ListRooms(false).SelectMany(r=>db.Summaries(r.Id)).Where(x=>x.State==SummaryState.Candidate).ToArray();
   }
  }
  void Save(string status){
   s.Status=!s.Enabled?"關閉":s.Halted?"連續失敗停止":status;
   try{db.WriteSchedule(s);}
   catch{StopOnFault();throw;}
  }
  internal void Enable(bool on){
   lock(gate){
    if(disposed || fault)throw new InvalidOperationException("請重新開啟排程");
    if(on && s.Halted){s.Halted=false;s.Failures=0;scanAt=0;}
    s.Enabled=on;
    Save(s.Running?"生成中":"待掃描");
   }
  }
  internal void Start(int intervalMs=30000){
   lock(gate){
    if(disposed || timer!=null)throw new InvalidOperationException();
    timer=new Timer(_=>Tick(),null,0,intervalMs);
   }
  }
  void Scan(){
   var rooms=db.ListRooms(false).Select(r=>r.Id).ToList();
   int index=s.Cursor.HasValue?rooms.IndexOf(s.Cursor.Value)+1:0;
   int misses=0;
   while(s.Pending.Count<8 && misses<rooms.Count){
    var id=rooms[index++%rooms.Count];
    s.Cursor=id;
    try {
     var j=db.ScanRoom(id,s.Pending);
     if(j!=null){s.Pending.Add(j);misses=0;continue;}
    }catch(SummaryError){s.Error="來源不合規，略過該室";s.Failed=null;s.FailedUtc=clock().UtcTicks;}
    misses++;
   }
  }
  void Failure(Segment j,string error){
   s.Failed=j;s.Error=error;s.FailedUtc=clock().UtcTicks;
   if(++s.Failures>=3)s.Halted=true;
   s.NextUtc=clock().AddMinutes(s.Failures==1?5:15).UtcTicks;
  }
  static string Reason(Exception ex){
   if(ex is TimeoutException || ex is OperationCanceledException)return "逾時";
   if(ex is SummaryError){
    if(ex.Message.Contains("未載入"))return "模型未載入";
    if(ex.Message.Contains("逾時"))return "逾時";
    if(ex.Message.Contains("無法連線"))return "本機連線失敗";
   }
   return "生成或寫入失敗";
  }
  // One worker owns a durable reservation. Never hold the store lock during inference.
  internal void Tick(){
   if(Interlocked.Exchange(ref ticking,1)!=0)return;
   try{RunOne();}
   catch(IOException ex){
    lock(gate){
     // S2 uses a nonblocking exclusive lock. A competing reader is transient.
     if((ex.HResult & 65535)==32 && !s.Running && !fault){
      s.Status="檔案使用中，延後重查";
      scanAt=clock().AddMinutes(1).UtcTicks;
     }else StopOnFault();
    }
   }
   catch(Exception){lock(gate)StopOnFault();}
   finally{
    lock(gate){ticking=0;if(disposed)lease.Dispose();}
   }
  }
  void StopOnFault(){
     fault=true;s.Enabled=false;s.Running=false;s.Status="儲存或排程異常，請檢查後重開";
  }
  bool Active {get{return !disposed && !fault && s.Enabled && !s.Halted;}}
  void RunOne(){
   Segment j;
   lock(gate){
    if(!Active)return;
    var now=clock();
    if(now.UtcTicks<scanAt)return;
    scanAt=now.AddMinutes(5).UtcTicks;
    // Keep display and quota counters current even on quiet or empty days.
    int day=now.Year*10000+now.Month*100+now.Day;
    if(day>s.Day){s.Day=day;s.Attempts=s.Seconds=0;}
    s.Pending.RemoveAll(p=>{
     try{return db.ScheduledInput(p)==null;}
     catch(SummaryError){return true;}
    });
    Scan();
    if(s.Pending.Count==0){Save("無待處理區間");return;}
    if(now.Hour>=23 || now.Hour<8){Save("安靜時段");return;}
    if(now.UtcTicks<s.NextUtc){
     Save(s.Status=="忙線延後" || s.Status=="感測失敗延後"?s.Status:s.Failures>0?"退避中":"等待下一段");
     return;
    }
    if(day<s.Day || s.Attempts>=attempts || s.Seconds+Reserve>seconds){Save("每日配額不足");return;}
    j=s.Pending[0];
   }
   var d=new IdleDecision();
   int delay=IdlePolicy.Evaluate(d,idle,clock(),probe,CancellationToken.None,InputPolicy.Proactive);
   string input;
   lock(gate){
    if(!Active)return;
    var now=clock();
    if(!d.Ready){
     s.NextUtc=now.AddMinutes(delay).UtcTicks;
     Save(d.Failed?"感測失敗延後":"忙線延後");return;
    }
    if(now.Hour>=23 || now.Hour<8){Save("安靜時段");return;}
    input=db.ScheduledInput(j);
    if(input==null){s.Pending.RemoveAt(0);Save("區間已變更");return;}
    s.Running=true;s.Attempts++;s.Seconds+=Reserve;
    s.NextUtc=now.AddMinutes(5).UtcTicks;
    Save("生成中");
   }
   var watch=Stopwatch.StartNew();
   string text=null,error=null;
   try{text=generate(input);}
   catch(Exception e){error=Reason(e);}
   watch.Stop();
   lock(gate){
    int cost=Math.Max(1,(int)Math.Ceiling(watch.Elapsed.TotalSeconds));
    s.Seconds+=cost-Reserve;
    if(cost>Reserve)error="逾時";
    if(error==null){
     try{
      if(db.PublishScheduled(j,text)){s.Completed=j;s.CompletedUtc=clock().UtcTicks;}
      s.Pending.RemoveAt(0);s.Failures=0;
      s.NextUtc=clock().AddMinutes(5).UtcTicks;
     }catch(Exception e){error=Reason(e);}
    }
    s.Running=false;
    if(error!=null)Failure(j,error);
    scanAt=clock().AddMinutes(5).UtcTicks;
    bool capped=s.Attempts>=attempts || s.Seconds+Reserve>seconds;
    Save(capped?"每日配額不足":error==null?"等待下一段":"退避中");
   }
  }
  public void Dispose(){
   lock(gate){
    disposed=true;
    if(timer!=null)timer.Dispose();
    if(ticking==0)lease.Dispose();
   }
  }
 }
}
