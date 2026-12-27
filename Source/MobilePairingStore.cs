using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WhaleDesk {
 internal sealed class MobilePairingStore {
  static readonly byte[] scope=Encoding.UTF8.GetBytes("Sunday.Mobile.Pairing.v1");
  readonly string home=SecureFiles.Home;
  string PathName {get{return SecureFiles.Inside(home,"Data/Mobile/pairing.dpapi");}}
  string Revoked {get{return SecureFiles.Inside(home,"Data/Mobile/revoked");}}
  internal volatile bool CleanupFailed;

  internal byte[] Load(out DateTime paired){
   paired=default(DateTime);
   lock(SecureFiles.Gate){
    try{
     ChannelScope.DesktopRead();
     if(File.Exists(Revoked)){Clear();return null;}
     string path=PathName;
     if(!File.Exists(path))return null;
     SecureFiles.SingleLink(path);
     if(new FileInfo(path).Length>8192)return null;
     string raw=File.ReadAllText(path);
     var json=SecureFiles.Json();
     string cipher=json.Deserialize<string>(raw);
     byte[] encrypted=Convert.FromBase64String(cipher);
     if(json.Serialize(Convert.ToBase64String(encrypted))!=raw)return null;
     byte[] data=ProtectedData.Unprotect(encrypted,scope,DataProtectionScope.CurrentUser);
     try{
      if(data.Length!=40)return null;
      paired=new DateTime(BitConverter.ToInt64(data,0),DateTimeKind.Utc);
      if(paired>DateTime.MaxValue.AddDays(-30))return null;
      var hash=new byte[32];
      Buffer.BlockCopy(data,8,hash,0,32);
      return hash;
     }finally{Array.Clear(data,0,data.Length);}
    }catch(Exception){return null;}
   }
  }

  internal void Save(byte[] hash,DateTime paired){
   ChannelScope.DesktopWrite();
   SafetyPolicy.Demand("write",ActionOrigin.UserInterface);
   lock(SecureFiles.Gate){
    if(File.Exists(Revoked)&&!Clear())throw new IOException();
    // Fixed v1 payload: UTC pairing ticks followed by the SHA-256 digest.
    var data=new byte[40];
    try{
     BitConverter.GetBytes(paired.Ticks).CopyTo(data,0);
     hash.CopyTo(data,8);
     var cipher=ProtectedData.Protect(data,scope,DataProtectionScope.CurrentUser);
     SecureFiles.Save(PathName,Convert.ToBase64String(cipher));
     CleanupFailed=false;
    }finally{Array.Clear(data,0,data.Length);}
   }
  }

  internal bool Clear(){
   lock(SecureFiles.Gate){
    try{
     ChannelScope.DesktopWrite();
     try{File.Delete(PathName);File.Delete(Revoked);}
     catch(DirectoryNotFoundException){ /* Never paired. */ }
     CleanupFailed=false;
     return true;
    }catch(Exception){
     // If the credential is locked, block restoration until cleanup succeeds.
     CleanupFailed=true;
     try{ChannelScope.DesktopWrite();SecureFiles.Save(Revoked,true);}catch(Exception){}
     return false;
    }
   }
  }
 }
}
