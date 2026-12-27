using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace WhaleDesk {
 internal static partial class DiaryStore {
  // Only the desktop page owns a session. Private/ is part of the DPAPI purpose.
  internal sealed class PrivateDiary {
   internal sealed class Record {
    public int Version;
    public string Source,Text,State;
   }
   internal sealed class Entry {
    internal DateTime Date;
    internal string Revision,Text,State;
    internal bool Valid;
   }
   readonly Func<DateTimeOffset> now;
   readonly MoodSession mood;
   string permission,source,preview;
   DateTime yesterday;
   bool sampled;
   internal bool Active {get{return permission!=null;}}
   internal PrivateDiary(MoodSession mood,Func<DateTimeOffset> now){
    this.mood=mood;this.now=now;
   }
   internal void Close(){
    permission=source=preview=null;sampled=false;
   }
   internal void Open(){
    lock(SecureFiles.Gate){
     Close();
     ChannelScope.DesktopWrite();
     if(!Enabled)throw new InvalidOperationException("請先在「本機日記」啟用本機日記。");
     permission=Revision("enabled");
    }
   }
   void Check(){
    ChannelScope.DesktopWrite();
    if(!Active||permission!=Revision("enabled")||!Enabled){
     Close();
     throw new InvalidOperationException("請重新授權私人日記。");
    }
   }
   static string Name(DateTime date){return "Private/"+Day(date);}
   internal bool Affects(string name){
    return name==Day(yesterday)||name==SummaryName(Day(yesterday));
   }
   static string Confirmed(DateTime date){
    var view=View(date);
    return view.Status=="Confirmed"?view.Revision:null;
   }
   // Return positions only. Task provenance may include a remote destination.
   static string[] Notes(DiaryView view,int index){
    var ids=view.Summary.Items[index].SourceEventIds.Distinct().ToArray();
    return ids.All(id=>view.Events.Any(e=>e.Id==id&&e.TaskId==null))?ids:null;
   }
   internal int[] Choices(){
    lock(SecureFiles.Gate){
     Check();
     preview=source=null;
     yesterday=now().Date.AddDays(-1);
     if(Revision(Name(yesterday))!=null)return new int[0];
     var view=View(yesterday);
     if(view.Status!="Confirmed")return new int[0];
     source=view.Revision;
     return Enumerable.Range(0,view.Summary.Items.Length).Where(i=>Notes(view,i)!=null).ToArray();
    }
   }
   internal string Preview(int[] positions,bool tone){
    lock(SecureFiles.Gate){
     Check();preview=null;
     var time=now();
     if(source==null||time.Date.AddDays(-1)!=yesterday)
      throw new InvalidOperationException("請重新選擇昨日素材。");
     var view=View(yesterday);
     if(view.Status!="Confirmed"||source!=view.Revision)
      throw new InvalidOperationException("來源已變更，請重新整理。");
     var ids=new HashSet<string>();
     foreach(int i in positions){
      var notes=Notes(view,i);
      if(notes==null)throw new InvalidOperationException("這項素材無法使用。");
      ids.UnionWith(notes);
     }
     if(ids.Count==0)throw new InvalidOperationException("請先選擇素材。");
     string text="回頭看看，昨天留下了 "+ids.Count+" 則手寫紀錄。";
     sampled=tone;
     if(tone){
      var value=mood==null?null:mood.Read();
      if(value==null)throw new InvalidOperationException("模擬語氣未開啟或無法使用，請取消勾選。");
      text+="\n模擬語氣（"+time.ToString("yyyy-MM-dd HH:mm zzz",CultureInfo.InvariantCulture)+"）"+value.Label;
     }
     return preview=text;
    }
   }
   internal void Save(){
    lock(SecureFiles.Gate){
     Check();
     using(BeginWrite()){
      Check();
      string text=preview;preview=null;
      if(text==null||yesterday!=now().Date.AddDays(-1)||Confirmed(yesterday)!=source||
         Revision(Name(yesterday))!=null||(sampled&&mood.Read()==null))
       throw new InvalidOperationException("預覽已失效或當日已處理，請重新整理。");
      WriteEncrypted(Name(yesterday),new Record{Version=1,Source=source,Text=text,State="Pending"});
     }
    }
   }
   internal DateTime[] Dates(){
    lock(SecureFiles.Gate){
     Check();
     var dir=SecureFiles.Inside(Root,"Private");
     if(!Directory.Exists(dir))return new DateTime[0];
     var dates=new List<DateTime>();
     foreach(string path in Directory.GetFiles(dir,"????-??-??.dpapi")){
      var date=DateTime.ParseExact(Path.GetFileNameWithoutExtension(path),"yyyy-MM-dd",CultureInfo.InvariantCulture);
      string name=Name(date);
      if(LoadRecord(name).State!="Deleted")dates.Add(date);
      else if(date<now().Date.AddDays(-1)){
       // No background cleanup. Recheck under the shared writer lock before expiring a marker.
       using(BeginWrite()){
        Check();
        if(Revision(name)!=null&&LoadRecord(name).State=="Deleted")File.Delete(PathFor(name));
       }
      }
     }
     return dates.OrderByDescending(d=>d).ToArray();
    }
   }
   static Record LoadRecord(string name){
    var r=Read<Record>(name);
    if(r==null||r.Version!=1||!(r.State=="Deleted"&&r.Text==null&&r.Source==null||
       (r.State=="Confirmed"||r.State=="Pending")&&!String.IsNullOrEmpty(r.Source)&&
       !String.IsNullOrWhiteSpace(r.Text)&&r.Text.Length<=600))throw new InvalidDataException();
    return r;
   }
   internal Entry Get(DateTime date){
    lock(SecureFiles.Gate){
     Check();
     string name=Name(date),revision=Revision(name);
     if(revision==null)return null;
     var r=LoadRecord(name);
     if(r.State=="Deleted")return null;
     bool valid=r.Source==Confirmed(date);
     return new Entry{Date=date,Revision=revision,State=r.State,Valid=valid,
      Text=valid||r.State=="Confirmed"?r.Text:null};
    }
   }
   internal void Review(Entry entry,string edit){
    lock(SecureFiles.Gate){
     Check();
     using(BeginWrite()){
      Check();
      string name=Name(entry.Date);
      var r=LoadRecord(name);
      if(entry.Revision!=Revision(name)||r.State=="Deleted"||r.Source!=Confirmed(entry.Date))
       throw new InvalidOperationException("條目或來源已失效，請重新整理。");
      if(edit!=null){
       if(String.IsNullOrWhiteSpace(edit)||edit.Length>600||MemoryPolicy.Sensitive(edit))
        throw new InvalidOperationException("請輸入 1 至 600 字，避免敏感資訊。");
       r.Text=edit.Trim();r.State="Pending";
      }else r.State="Confirmed";
      WriteEncrypted(name,r);
     }
    }
   }
   internal void Clear(Entry entry){
    lock(SecureFiles.Gate){
     Check();
     using(BeginWrite()){
      Check();
      string name=Name(entry.Date);
      if(Revision(name)!=entry.Revision||LoadRecord(name).State=="Deleted")
       throw new InvalidOperationException("條目已變更，請重新確認。");
      preview=null;
      if(entry.Date.Date==now().Date.AddDays(-1))WriteEncrypted(name,new Record{Version=1,State="Deleted"});
      else File.Delete(PathFor(name));
     }
    }
   }
  }
 }
}
