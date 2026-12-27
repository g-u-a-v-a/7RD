using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 // Scope flows through awaits and child tasks. Independent desktop work remains unaffected.
 internal sealed class ChannelScope:IDisposable {
  static readonly System.Threading.AsyncLocal<ChannelScope> current=new System.Threading.AsyncLocal<ChannelScope>();
  readonly bool dm;
  ChannelScope(bool discord){
   if(current.Value!=null)throw new InvalidOperationException("不允許跨通道呼叫。");
   dm=discord;current.Value=this;
  }
  internal static ChannelScope PrivateQuestion(){return new ChannelScope(false);}
  internal static ChannelScope DirectMessage(){return new ChannelScope(true);}
  internal static bool IsPrivateQuestion { get { return current.Value!=null && !current.Value.dm; } }
  internal static void DesktopRead(){
   if(current.Value!=null&&current.Value.dm)throw new InvalidOperationException("私訊無法讀取桌面資料。");
  }
  internal static void DesktopWrite(){
   if(current.Value!=null)throw new InvalidOperationException("此通道禁止寫入桌面資料。");
  }
  internal static void Persistent(){
   if(current.Value!=null&&!current.Value.dm)throw new InvalidOperationException("單次提問禁止保存。");
  }
  public void Dispose(){if(current.Value==this)current.Value=null;}
 }
 public static class SecureFiles {
  public static readonly object Gate=new object();
  public static string Home=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
  public static string Area(string name){return Path.Combine(Home,name);}
  public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=32*1024*1024,RecursionLimit=60};}
  public static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
  public static string HashText(string text){return Hash(Encoding.UTF8.GetBytes(text??""));}
  public static string HashFile(string path){using(var stream=File.OpenRead(path))return HashStream(stream);}
  internal static string HashStream(Stream stream){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
  public static string Inside(string root,string relative){
   if(String.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.Contains(":")||relative.IndexOf('\0')>=0)throw new IOException("檔案路徑不符合操作範圍。");
   var parts=relative.Replace('/', '\\').Split('\\');if(parts.Any(p=>p.Length==0||p=="."||p==".."||p.EndsWith(".")||p.EndsWith(" ")||p.IndexOfAny(Path.GetInvalidFileNameChars())>=0||System.Text.RegularExpressions.Regex.IsMatch(p,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))throw new IOException("檔案路徑不符合操作範圍。");
   string full=Path.GetFullPath(Path.Combine(root,relative));string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("檔案超出允許的資料夾。");NoLinks(full);return full;
  }
  public static void NoLinks(string path){for(string p=Path.GetFullPath(path);!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("不允許透過連結或重新導向存取檔案。");}}
  public static void SingleLink(string path){NoLinks(path);using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){FileInformation info;if(!GetFileInformationByHandle(file.SafeFileHandle,out info)||info.Links!=1)throw new IOException("不接受有多個硬連結的輸入或輸出檔案。");}}
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]struct FileInformation{public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;}
  [System.Runtime.InteropServices.DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,out FileInformation information);
  internal static string FileIdentity(FileStream file){
   FileInformation info;
   if(!GetFileInformationByHandle(file.SafeFileHandle,out info))throw new IOException("無法取得檔案識別碼。");
   return info.Volume.ToString("X8")+info.IndexHigh.ToString("X8")+info.IndexLow.ToString("X8");
  }
  public static IEnumerable<string> Files(string root,int maxFiles=12000){NoLinks(root);var stack=new Stack<string>();stack.Push(root);int count=0;while(stack.Count>0){string dir=stack.Pop();foreach(string item in Directory.GetFileSystemEntries(dir)){NoLinks(item);if(Directory.Exists(item))stack.Push(item);else{if(++count>maxFiles)throw new IOException("檔案數超出本次上限。");yield return item;}}}}
  public static void Save(string path,object value){ChannelScope.Persistent();lock(Gate){Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".tmp-"+Guid.NewGuid().ToString("N");try{File.WriteAllText(temp,Json().Serialize(value),new UTF8Encoding(false));if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}}}
  public static T Load<T>(string path,int maxBytes=32*1024*1024){NoLinks(path);if(new FileInfo(path).Length>maxBytes)throw new IOException("資料檔案過大。");return Json().Deserialize<T>(File.ReadAllText(path));}
  public static void DeleteTree(string root,string child){string target=Inside(root,child);if(Directory.Exists(target)){foreach(string f in Files(target))File.SetAttributes(f,FileAttributes.Normal);Directory.Delete(target,true);}}
  public static string Clip(string value,int length){return (value??"").Substring(0,Math.Min(length,(value??"").Length));}
  public static string Quote(string value){if(value==null||value.IndexOf('\0')>=0)throw new ArgumentException("Invalid argument");var b=new StringBuilder("\"");int slash=0;foreach(char c in value){if(c=='\\'){slash++;continue;}b.Append('\\',c=='\"'?slash*2+1:slash);b.Append(c);slash=0;}b.Append('\\',slash*2);return b.Append('"').ToString();}
 }
}
