using System;
using System.Globalization;
using System.Threading;

namespace WhaleDesk {
 internal enum FootprintTrial { None, Low, Hit, Busy, Asleep, Paused }

 // A replay of one fictional day. No live activity, clock offers or delivery handles.
 internal sealed class FootprintSession {
  readonly Func<DateTimeOffset> clock;
  readonly Func<int,int> draw;
  readonly int[] minutes=new int[3];
  readonly bool[] hits=new bool[3];
  DateTimeOffset? last;
  bool sampled;
  string result;
  internal bool Enabled {get;private set;}
  internal bool Randomized {get;private set;}
  internal bool Quiet {get;private set;}
  internal FootprintSession():this(()=>DateTimeOffset.Now,new Random().Next){}
  internal FootprintSession(Func<DateTimeOffset> clock,Func<int,int> draw){
   this.clock=clock;this.draw=draw;
  }
  internal void SetEnabled(bool value){
   if(value==Enabled)return;
   Enabled=value;Reset();
  }
  internal void Reset(){
   last=null;Randomized=Quiet=false;
   ClearDay();
  }
  void ClearDay(){
   sampled=false;result=null;
   Array.Clear(minutes,0,3);Array.Clear(hits,0,3);
  }
  internal string Read(FootprintTrial request=FootprintTrial.None,bool? random=null){
   if(!Enabled)return "";
   try{
    var now=clock();
    if(last.HasValue&&(now<last.Value||now.Offset!=last.Value.Offset))
     throw new InvalidOperationException();
    if(!last.HasValue||now.Date!=last.Value.Date)ClearDay();
    last=now;
    Quiet=new ProactiveClockPolicy(now).Quiet;
    if(Quiet){
     result=null;
     return "安靜時段（23:00–08:00）· 暫停試算，結束後不補算。";
    }
    if(request==FootprintTrial.None&&!random.HasValue&&result!=null)return result;
    if(random.HasValue)Randomized=random.Value;
    if(Randomized&&minutes[0]==0){
     minutes[0]=600+draw(120);minutes[1]=840+draw(180);minutes[2]=1140+draw(120);
    }
    if(request==FootprintTrial.Low&&!sampled){
     for(int i=0;i<3;i++)hits[i]=draw(100)<10;
     sampled=true;
    }
    bool used=false;
    string[] rows=new string[3];
    for(int i=0;i<3;i++){
     int minute=Randomized?minutes[i]:i==0?660:i==1?900:1200;
     var at=new DateTimeOffset(now.Date.AddMinutes(minute),now.Offset);
     string reason;
     switch(request){
      case FootprintTrial.Low:case FootprintTrial.Hit:
       bool hit=request==FootprintTrial.Hit||hits[i];
       reason=used?"今日已有足跡":hit?"留下足跡":"未抽中";
       used|=hit;break;
      case FootprintTrial.Busy:reason=Busy(at,i==0?12:i==1?17:21);break;
      case FootprintTrial.Asleep:reason="休眠錯過，不補算";break;
      case FootprintTrial.Paused:reason="連續拒絕，已暫停";break;
      default:reason="尚未試算";break;
     }
     rows[i]=(i==0?"上午":i==1?"下午":"晚上")+"  "+at.ToString("HH:mm",CultureInfo.InvariantCulture)+"  ·  "+reason;
    }
    string title=request==FootprintTrial.Low?"低頻試算 · 每窗 10%":
     request==FootprintTrial.Hit?"模擬命中 · 每日上限一筆":
     request==FootprintTrial.Busy?"持續忙線 · GPU 90%":
     request==FootprintTrial.Asleep?"模擬休眠":
     request==FootprintTrial.Paused?"模擬連續拒絕":"三個時窗";
    return result=title+"\n"+String.Join("\n",rows);
   }catch(Exception){
    SetEnabled(false);return "時間或試算異常，已關閉並清除足跡。";
   }
  }
  static string Busy(DateTimeOffset at,int endHour){
   var activity=new DiaryActivity{IdleMinutes=0,FullScreen=false};
   var signals=new ClockSignals{Before=activity,After=activity,Gpu=90,
    Resources=new DiaryResources{Cpu=10,AvailablePercent=60,AvailableGiB=8}};
   var state=new IdleState();
   var expiry=at.AddMinutes(ProactiveClockPolicy.LifetimeMinutes);
   var time=at;
   string reason="忙線，";
   while(time<expiry&&time.Hour<endHour){
    var decision=new IdleDecision();
    int delay=IdlePolicy.Evaluate(decision,state,time,new ClockSignals.Sample(signals),CancellationToken.None,InputPolicy.Proactive);
    if(decision.Ready||delay<=0)throw new InvalidOperationException();
    if(time!=at)reason+=time.ToString("HH:mm",CultureInfo.InvariantCulture)+" 仍忙，";
    time=time.AddMinutes(delay);
   }
   return reason+(expiry.Hour>=endHour?"時窗結束":"30 分鐘到期");
  }
 }
}
