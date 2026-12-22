using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using WhaleDesk;

class SummaryTests {
 static int count;
 static void Check(bool ok,string name) {
  if(!ok) throw new Exception(name);
  Console.WriteLine("PASS "+name);
  count++;
 }
 static void Deny<T>(Action run,string name,params string[] reasons) where T:Exception {
  try { run(); }
  catch(T e) {
   Check(reasons.All(e.Message.Contains) && !e.Message.Contains("SENSITIVE"),name);
   return;
  }
  throw new Exception("Allowed "+name);
 }
 static void MarkedFixture(string path) {
  // Only synthetic DPAPI blocks. Exercise the same range reader as the preview.
  var db=new ChatRoomStore(path);
  var a=Guid.Empty;
  string key=a.ToString("N")+".tail.bin";
  var rows=Enumerable.Range(1,5).Select(i=>new SummarySource { Id=Guid.NewGuid(),Sequence=i,
   Source=i==2?RoomSource.Discord:i==5?RoomSource.Unknown:RoomSource.DesktopUser,PrivateModeA=i==3||i==4,
   RoomId=i==1?Guid.NewGuid():a,Text="SENSITIVE",UtcTicks=DateTime.UtcNow.Ticks }).ToArray();
  var body=new JavaScriptSerializer().Serialize(new { Version=1,First=1,Items=rows });
  File.WriteAllBytes(Path.Combine(path,key),ProtectedData.Protect(Encoding.UTF8.GetBytes(body),
   Encoding.UTF8.GetBytes("Sunday.Rooms/"+key),DataProtectionScope.CurrentUser));
  int calls=0;
  Func<string,string> fake=x=>{calls++;return "bad";};
  Deny<SummaryError>(()=>db.GenerateSummary(a,1,1,fake),"foreign","跨室 1");
  Deny<SummaryError>(()=>db.GenerateSummary(a,2,2,fake),"Discord","Discord 1");
  Deny<SummaryError>(()=>db.GenerateSummary(a,3,4,fake),"private","私人 A 2");
  Deny<SummaryError>(()=>db.GenerateSummary(a,1,5,fake),"mixed counts","跨室 1","Discord 1","私人 A 2","未知 1");
  Check(calls==0 && db.Summaries(a).Length==0 && !Directory.GetFiles(path,"*.summaries*").Any(),"no model or artifacts");
  Deny<InvalidDataException>(()=>db.Range(a,1,5),"S2 still rejects Discord");
 }
 sealed class Mock : HttpMessageHandler {
  public string Mode;
  public int Posts;
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) {
   if(req.RequestUri.Host!="127.0.0.1") throw new Exception();
   if(Mode=="timeout") throw new TaskCanceledException();
   string data;
   if(req.Method==HttpMethod.Get)
    data=Mode=="unloaded"?"{\"models\":[]}":"{\"models\":[{\"loaded_instances\":[{\"id\":\"qwen3.5-9b-q4\",\"config\":{\"context_length\":8192}}]}]}";
   else {
    Posts++;
    if(!req.Content.ReadAsStringAsync().Result.Contains("\"store\":false")) throw new Exception();
    data=new JavaScriptSerializer().Serialize(new { model_instance_id=Mode=="wrong"?"wrong":"qwen3.5-9b-q4",
     output=new[]{new {type="message",content="ok"}},stats=new {total_output_tokens=Mode=="cut"?768:5} });
   }
   return Task.FromResult(new HttpResponseMessage(Mode=="error"?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK) { Content=new StringContent(data) });
  }
 }
 static void Failures(string path) {
  var db=new ChatRoomStore(path);
  var id=Guid.Empty;
  db.Append(id,RoomSource.DesktopUser,"SENSITIVE",false);
  var handler=new Mock();
  var q=new RoomQwen(()=>new HttpClient(handler,false));
  Action run=()=>db.GenerateSummary(id,1,1,q.Generate);
  handler.Mode="unloaded";
  Deny<SummaryError>(run,"unloaded","未載入");
  handler.Mode="timeout";
  Deny<SummaryError>(run,"timeout","逾時");
  handler.Mode="error";
  Deny<SummaryError>(run,"HTTP","503");
  handler.Mode="ok";
  Deny<SummaryError>(()=>q.Generate(new string('a',8192)),"too long","縮小");
  Check(handler.Posts==0,"no POST on preflight failure");
  handler.Mode="wrong";
  Deny<SummaryError>(run,"wrong model","身分");
  handler.Mode="cut";
  Deny<SummaryError>(run,"incomplete","不完整");
  Deny<SummaryError>(()=>db.GenerateSummary(id,1,1,x=>" "),"empty");
  Deny<SummaryError>(()=>db.GenerateSummary(id,1,1,x=>{throw new Exception(x);}),"sanitized");
  Check(!Directory.GetFiles(path,"*.summaries*").Any() && db.Summaries(id).Length==0,"no partial candidate");
  handler.Mode="ok";
  run();
  Check(db.Summaries(id).Single().Text=="ok","retry candidate");
 }
 public static void Run(string path) {
  MarkedFixture(Path.Combine(path,"marked"));
  Failures(Path.Combine(path,"failure"));
  var db=new ChatRoomStore(path);
  Guid a=Guid.Empty,b=db.Create("B");
  ChatRoomsS6.Seed(db,a,false);
  ChatRoomsS6.Seed(db,b,true);
  var reader=new SummaryReader(db);
  var builder=new RoomContextBuilder(db,new string('s',1008),null,reader);
  string original=null;
  long first,last;
  Check(db.NextSummaryRange(a,out first,out last) && first==1 && last==64,"first S2 segment");
  var v1=db.GenerateSummary(a,65,96,x=>{original=x;return "LATE";});
  Check(v1.State==SummaryState.Candidate && v1.Version==1 && v1.Room==a && v1.First==65 && v1.Last==96 &&
   v1.Method==SummaryMethod.LocalQwen && v1.CreatedUtcTicks>0,"metadata");
  Check(original.Contains("#65 ") && original.Contains("#96 ") && !original.Contains("#64 ") && !original.Contains("藍湖"),"bounded original");
  Check(builder.Build(a,8192).SummaryTokens==0,"pending excluded");
  db.Review(a,1,true);
  Check(builder.Build(a,8192).SummaryTokens==v1.Estimate,"confirmed framing");
  Check(builder.Build(b,8192).Summary==null && !reader.Memories(a).Any(),"room isolation and no memory");
  Deny<SummaryError>(()=>db.Review(a,1,false),"terminal transition");
  string again=null;
  db.GenerateSummary(a,65,96,x=>{again=x;return "REGEN";});
  Check(again==original && !again.Contains("LATE") && reader.Summary(a).Text==v1.Framed,"regenerate from original only");
  db.Review(a,2,false);
  Check(db.Summaries(a)[1].State==SummaryState.Rejected && reader.Summary(a).Text==v1.Framed,"reject preserves confirmation");
  Deny<SummaryError>(()=>db.Review(a,2,true),"rejected terminal");
  db.GenerateSummary(a,1,64,x=>"EARLY");
  var manual=db.Review(a,3,true,"EDIT");
  Check(manual.Method==SummaryMethod.Manual && manual.Version==4 && db.Summaries(a)[2].State==SummaryState.Superseded,"manual revision");
  Check(builder.Build(a,8192).Summary.Text==manual.Framed+"\n"+v1.Framed,"sequence not creation order");
  db.GenerateSummary(a,1,64,x=>"MODEL");
  Deny<SummaryError>(()=>db.Review(a,5,true),"manual priority","人工版");
  Check(reader.Summary(a).Text.StartsWith(manual.Framed),"manual preserved");
  string merged=null;
  db.GenerateSummary(a,1,96,x=>{merged=x;return "merged";});
  Check(merged.Contains("#1 ") && merged.Contains("#64 ") && merged.Contains("#65 ") && merged.Contains("#96 "),"merged segments");
  Deny<SummaryError>(()=>db.Review(a,6,true),"partial overlap");
  Deny<SummaryError>(()=>db.GenerateSummary(a,1,97,x=>"bad"),"missing range","96/97");
  var replacement=db.GenerateSummary(a,65,96,x=>"NEXT");
  db.Review(a,replacement.Version,true);
  Check(db.Summaries(a)[0].State==SummaryState.Superseded && reader.Summary(a).Text.EndsWith("NEXT"),"explicit replacement");
  Check(!db.NextSummaryRange(a,out first,out last),"no uncovered segment");
  var large=db.Review(a,4,true,String.Concat(Enumerable.Repeat("🌱",320)));
  var full=builder.Build(a,8192);
  Check(large.Estimate>1100 && full.SummaryTruncated && full.Summary.Text.EndsWith("[截斷]") &&
   full.SummaryTokens<=1100 && full.Total<=8192 && !full.Summary.Text.Contains("NEXT"),"combined cap and Unicode marker");
  var small=builder.Build(a,4096);
  Check(small.SummaryTruncated && small.SummaryTokens<=693 && small.Total<=4096,"scaled cap");
  var tiny=builder.Build(a,2050);
  Check(tiny.SummaryTruncated && tiny.Summary==null && tiny.SummaryTokens==0,"no space for marker");
  Check(db.Summaries(a).Last().Text==large.Text && db.Range(a,1,96).Length==96,"full history and source intact");
  db.GenerateSummary(b,1,64,x=>new string('a',650));
  db.GenerateSummary(b,65,96,x=>new string('b',650));
  db.Review(b,1,true);
  Check(db.NextSummaryRange(b,out first,out last) && first==65 && last==96,"incremental tail");
  db.Review(b,2,true);
  var combined=builder.Build(b,8192);
  Check(combined.SummaryTokens==1100 && combined.SummaryTruncated && combined.Summary.Text.Contains("[#65–96]"),"two individually fitting summaries");
  db.Archive(b,true);
  Deny<SummaryError>(()=>db.GenerateSummary(b,1,1,x=>"bad"),"archive");
  string file=Path.Combine(path,a.ToString("N")+".summaries.bin");
  var bytes=File.ReadAllBytes(file);
  Check(!Encoding.UTF8.GetString(bytes).Contains("EARLY") && new ChatRoomStore(path).Summaries(a).Length==large.Version,"DPAPI reopen");
  db.BeforePublish=k=>{throw new IOException();};
  Deny<IOException>(()=>db.Review(a,large.Version,true,"fault"),"publish failure");
  Check(bytes.SequenceEqual(File.ReadAllBytes(file)) && db.Summaries(a).Last().State==SummaryState.Confirmed,"atomic rollback");
  db.BeforePublish=null;
  bytes[bytes.Length/2]^=1;
  File.WriteAllBytes(file,bytes);
  Deny<InvalidDataException>(()=>db.GenerateSummary(a,1,1,x=>"bad"),"damage blocks generation");
  Deny<InvalidDataException>(()=>builder.Build(a,8192),"damage blocks assembly");
  Check(bytes.SequenceEqual(File.ReadAllBytes(file)) && db.Summaries(b).Length==2,"corrupt bytes preserved and isolated");
  var c=db.Create("C");
  Check(!db.NextSummaryRange(c,out first,out last),"empty room");
  ChatRoomsS6.Seed(db,c,true);
  db.GenerateSummary(c,11,34,x=>"middle");
  db.Review(c,1,true);
  Check(db.NextSummaryRange(c,out first,out last) && first==1 && last==10,"gap before custom range");
  db.GenerateSummary(c,1,10,x=>"start");
  db.Review(c,2,true);
  Check(db.NextSummaryRange(c,out first,out last) && first==35 && last==64,"respect segment boundary");
  Deny<SummaryError>(()=>db.Review(c,2,true,"   "),"blank edit");
  Check(db.Summaries(c).Count(s=>s.State==SummaryState.Confirmed)==2,"failed edit keeps confirmed");
  Console.WriteLine("PASS_COUNT="+count);
 }
}
