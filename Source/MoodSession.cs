using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace WhaleDesk {
 internal enum MoodChange { Task, Softer, Brighter, Slower }

 internal sealed class MoodView {
  internal double V,A,Score;
  internal bool Recent,Quiet,Throttled;
  internal string Last;
  internal string Label {
   get {
    return (V>=.2?"輕快":V<=-.2?"柔和":"中性")+" · "+(A>=.5?"活躍":A<.2?"緩慢":"平穩");
   }
  }
 }

 // One desktop session. Local hour only gates input; all durations use monotonic seconds.
 internal sealed class MoodSession {
  readonly Func<double> seconds;
  readonly Func<int> hour;
  readonly HashSet<string> seen=new HashSet<string>(StringComparer.Ordinal);
  readonly Dictionary<MoodChange,double> applied=new Dictionary<MoodChange,double>();
  double v,a=.3,previous;
  string last="無";
  bool failed;
  internal bool Enabled {get;private set;}

  internal MoodSession():this(()=>Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency,()=>DateTime.Now.Hour){}
  internal MoodSession(Func<double> seconds,Func<int> hour){
   this.seconds=seconds;this.hour=hour;
  }
  internal void SetEnabled(bool value){
   if(Enabled==value)return;
   Enabled=value;Reset();
  }
  internal void Reset(){
   v=previous=0;a=.3;last="無";failed=false;
   seen.Clear();applied.Clear();
  }
  internal MoodView Read(){return Update(null,null);}
  internal MoodView Complete(string key){
   return String.IsNullOrWhiteSpace(key)?Read():Update(MoodChange.Task,key);
  }
  // Each manual click is a distinct synthetic event, sharing the corresponding rate limit.
  internal MoodView Simulate(MoodChange change){return Update(change,null);}

  MoodView Update(MoodChange? change,string key){
   if(!Enabled||failed)return null;
   try{
    double now=seconds();
    int h=hour();
    if(Double.IsNaN(now)||Double.IsInfinity(now)||now<previous||h<0||h>23){
     failed=true;return null;
    }
    bool quiet=h<8||h>=23;
    double factor=Math.Pow(2,-(now-previous)/7200);
    previous=now;
    v*=factor;a=.3+(a-.3)*factor;

    // A throttled task cannot be replayed later. Quiet hours retain no new keys.
    double when;
    bool changed=false;
    if(change.HasValue&&!quiet&&(key==null||seen.Add(key))&&
       (!applied.TryGetValue(change.Value,out when)||now-when>=1800)){
     switch(change.Value){
      case MoodChange.Task:v+=.3;a+=.3;last=key==null?"模擬任務完成":"桌面任務完成";break;
      case MoodChange.Softer:v-=.4;last="柔和些";break;
      case MoodChange.Brighter:v+=.4;last="輕快些";break;
      case MoodChange.Slower:a-=.3;last="放慢";break;
      default:failed=true;return null;
     }
     applied[change.Value]=now;
     changed=true;
     v=Math.Max(-1,Math.Min(1,v));a=Math.Max(0,Math.Min(1,a));
    }
    bool recent=applied.TryGetValue(MoodChange.Task,out when)&&now-when<600;
    return new MoodView{V=v,A=a,Recent=recent,Quiet=quiet,Last=last,
     Throttled=change.HasValue&&!quiet&&!changed,
     Score=Math.Min(1,.5*a+.2*Math.Max(v,0)+(recent ? .4 : 0))};
   }catch(Exception){failed=true;return null;}
  }
 }
}
