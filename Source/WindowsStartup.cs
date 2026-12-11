using System;
using System.IO;
using Microsoft.Win32;
namespace WhaleDesk {
 public static class WindowsStartup {
  public const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
  public const string ValueName="Sunday.DesktopAssistant";
  public static string Command(string executable){string full=Path.GetFullPath(executable);if(!File.Exists(full)||!String.Equals(Path.GetExtension(full),".exe",StringComparison.OrdinalIgnoreCase))throw new IOException("找不到 Sunday 執行檔。");string command="\""+full+"\" --startup";if(command.Length>260)throw new IOException("Sunday 資料夾路徑過長，請移到較短路徑後再設定開機啟動。");return command;}
  public static string Executable{get{return System.Reflection.Assembly.GetExecutingAssembly().Location;}}
  public static bool IsConfigured(RegistryKey key,string executable){return key!=null&&String.Equals(Convert.ToString(key.GetValue(ValueName)),Command(executable),StringComparison.OrdinalIgnoreCase);}
  public static void Apply(RegistryKey key,string executable,bool enabled){if(enabled)key.SetValue(ValueName,Command(executable),RegistryValueKind.String);else key.DeleteValue(ValueName,false);}
  public static bool IsEnabled(){using(var key=Registry.CurrentUser.OpenSubKey(RunPath))return IsConfigured(key,Executable);}
  public static void SetEnabled(bool enabled){using(var key=Registry.CurrentUser.CreateSubKey(RunPath))Apply(key,Executable,enabled);}
 }
}
