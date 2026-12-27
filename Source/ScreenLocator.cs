using System;
using System.Drawing;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal sealed class ScreenLocator {
  internal const string Endpoint="http://127.0.0.1:17872", Alias="qwen3.5-4b-q4";
  internal const int TimeoutMs=60000;
  readonly Func<string,CancellationToken,Task<string>> send;
  readonly int timeout;

  internal ScreenLocator(string endpoint=Endpoint,string model=Alias,
   Func<string,CancellationToken,Task<string>> transport=null,int timeoutMs=TimeoutMs){
   if(endpoint!=Endpoint||model!=Alias)throw new ArgumentException("僅允許 "+Endpoint+" "+Alias);
   send=transport??Send;
   timeout=timeoutMs;
  }

  internal static HttpClientHandler Handler(){
   return new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=false};
  }
  static async Task<string> Send(string body,CancellationToken ct){
   using(var http=new HttpClient(Handler()))
   using(var content=new StringContent(body,Encoding.UTF8,"application/json")){
    http.MaxResponseContentBufferSize=65536;
    using(var response=await http.PostAsync(Endpoint+"/v1/chat/completions",content,ct).ConfigureAwait(false)){
     response.EnsureSuccessStatusCode();
     return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }
   }
  }
  internal sealed class Reply {
   public Choice[] choices {get;set;}
   internal sealed class Choice {public Message message {get;set;}}
   internal sealed class Message {public object content {get;set;}}
  }

  internal sealed class Result {
   internal Point? Point;
   internal string Failure;
   internal Result(string failure){Failure=failure;}
  }
  // Accept exactly two distinct integer fields, in either order. Never search prose for numbers.
  static readonly Regex pair=new Regex(@"\A\{\s*""([xy])""\s*:\s*(-?(?:0|[1-9][0-9]*))\s*,\s*""([xy])""\s*:\s*(-?(?:0|[1-9][0-9]*))\s*\}\z");
  internal static Result Parse(string reply){
   string s=(reply??"").Trim();
   if(s.Length>=6&&s.StartsWith("```")&&s.EndsWith("```")){
    s=s.Substring(3,s.Length-6).Trim();
    if(s.StartsWith("json",StringComparison.OrdinalIgnoreCase))s=s.Substring(4).Trim();
   }
   var m=pair.Match(s).Groups;
   if(m[1].Value==m[3].Value)return new Result("unparseable");
   int a,b;
   if(!Int32.TryParse(m[2].Value,out a)||!Int32.TryParse(m[4].Value,out b)||
    a<0||b<0||a>1000||b>1000)return new Result("out-of-range");
   return new Result(null){Point=m[1].Value=="x"?new Point(a,b):new Point(b,a)};
  }
  internal async Task<Result> Locate(byte[] png,string target){
   var json=new JavaScriptSerializer();
   var content=new object[]{new{type="text",text=target},
    new{type="image_url",image_url=new{url="data:image/png;base64,"+Convert.ToBase64String(png)}}};
   const string prompt="找出指定 UI 元素的中心。左上角 (0,0)，右下角 (1000,1000)，x 向右，y 向下，兩軸各自正規化。只輸出 JSON {\"x\":整數,\"y\":整數}，不加解釋。";
   string body=json.Serialize(new{model=Alias,messages=new object[]{
    new{role="system",content=prompt},new{role="user",content=content}},
    reasoning_effort="none",chat_template_kwargs=new{enable_thinking=false},temperature=0,max_tokens=48,stream=false});
   using(var limit=new CancellationTokenSource(timeout)){
    string raw;
    try{
     var work=send(body,limit.Token);
     if(await Task.WhenAny(work,Task.Delay(Timeout.Infinite,limit.Token)).ConfigureAwait(false)!=work){
      Observe(work);
      return new Result("timeout");
     }
     raw=await work.ConfigureAwait(false);
     if(limit.IsCancellationRequested)return new Result("timeout");
    }catch(OperationCanceledException){return new Result("timeout");}
     catch(TimeoutException){return new Result("timeout");}
     catch(Exception){return new Result(limit.IsCancellationRequested?"timeout":"transport");}
    Reply result;
    // Framework conversion of malformed fields can also throw reflection exceptions.
    try{result=json.Deserialize<Reply>(raw);}
    catch(Exception){return new Result("unparseable");}
    if(result!=null&&result.choices!=null&&result.choices.Length>0&&result.choices[0]!=null&&result.choices[0].message!=null)
     return Parse(result.choices[0].message.content as string);
    return new Result("unparseable");
   }
  }
  static void Observe(Task task){
   task.ContinueWith(t=>t.Exception.Handle(e=>true),TaskContinuationOptions.OnlyOnFaulted);
  }
  internal static Point Pixel(Point p,Size size){
   return new Point((int)Math.Round(p.X*(size.Width-1)/1000.0),(int)Math.Round(p.Y*(size.Height-1)/1000.0));
  }
  internal static Bitmap Mark(Bitmap source,Rectangle box,Point? point){
   var copy=(Bitmap)source.Clone();
   using(var g=Graphics.FromImage(copy)){
    g.DrawRectangle(Pens.Lime,box.Left,box.Top,box.Width-1,box.Height-1);
    if(point.HasValue){
     var p=Pixel(point.Value,source.Size);
     using(var pen=new Pen(Color.Magenta,2)){
      g.DrawEllipse(pen,p.X-8,p.Y-8,16,16);
      g.DrawLine(pen,p.X-13,p.Y,p.X+13,p.Y);
      g.DrawLine(pen,p.X,p.Y-13,p.X,p.Y+13);
     }
    }
   }
   return copy;
  }
 }
}
