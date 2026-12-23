using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WhaleDesk {
 // User-approved, immutable batch. No file picker or unrestricted import path.
 internal static class MondaySeeds {
  internal const string Origin="Monday 種子";
  const string Domain="Sunday/Monday/v1";
  const string Digest="2763337ede2979cd1047cd40ad11558ccfabe712b0e0dc7388da5a3dba025111";
  const string LanguageId="d91f00e10d1b430b3a96b1731a4992f52a6d2e6d0c197502c77268a9f8b6fedb";
  static readonly string[] Topics={"稱呼","語言","回答方式","作息","做事節奏","生活背景","行動裝置","技術興趣","音樂","休閒","電腦規格"};
  static string Identity(string text){return SecureFiles.HashText(Domain+"/"+text);}

  // S1 normally rejects translation requests. Only the exact approved preference qualifies.
  internal static bool ApprovedLanguage(Recall r){
   return r.Origin==Origin && r.ImportId==LanguageId && r.Topic=="語言" && r.Room==Guid.Empty &&
    r.Scope==ContextScope.DesktopShared && r.Method==RecallMethod.Manual && r.Kind==RecallKind.Preference &&
    r.DesktopMessage==null && Identity(r.Text)==LanguageId && !MemoryPolicy.Sensitive(r.Text);
  }

  internal static Recall[] Read(){
   ChannelScope.DesktopWrite();
   using(var stream=typeof(MondaySeeds).Assembly.GetManifestResourceStream("MondaySeeds.dpapi"))
   using(var buffer=new MemoryStream()){
    if(stream==null)throw new InvalidDataException();
    stream.CopyTo(buffer);
    var bytes=ProtectedData.Unprotect(buffer.ToArray(),Encoding.UTF8.GetBytes(Domain),DataProtectionScope.CurrentUser);
    try{
     if(SecureFiles.Hash(bytes)!=Digest)throw new InvalidDataException();
     string[] rows=Encoding.UTF8.GetString(bytes).Split('\n');
     if(rows.Length!=Topics.Length || rows.Distinct().Count()!=rows.Length)throw new InvalidDataException();
     return rows.Select((text,i)=>new Recall{
      Room=Guid.Empty,Scope=ContextScope.DesktopShared,Method=RecallMethod.Manual,
      Kind=i==0?RecallKind.Setting:i==3 || i==5 || i==6 || i==10?RecallKind.Fact:RecallKind.Preference,
      Origin=Origin,ImportId=Identity(text),Topic=Topics[i],Text=text
     }).ToArray();
    }finally{Array.Clear(bytes,0,bytes.Length);}
   }
  }
 }

 internal sealed partial class ChatRoomStore {
  internal int ImportMonday(Guid room,out int repeated){
   ChannelScope.DesktopWrite();
   if(room!=Guid.Empty)throw new InvalidOperationException();
   var seeds=MondaySeeds.Read();
   using(Lock()){
    Writable(room);
    var j=JournalRead();
    var seen=new HashSet<string>(j.Items.Select(r=>r.ImportId));
    int before=j.Items.Count;
    foreach(var seed in seeds)
     if(seen.Add(seed.ImportId))Register(j,seed,RecallState.Candidate);
    int added=j.Items.Count-before;
    if(added>0)JournalSave(j);
    repeated=seeds.Length-added;
    return added;
   }
  }
 }
}
