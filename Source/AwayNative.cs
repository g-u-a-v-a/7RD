using System;using System.IO;using System.Linq;using System.Diagnostics;using System.Drawing;using System.Drawing.Imaging;using System.Runtime.InteropServices;using System.Text;using System.Windows.Automation;
namespace WhaleDesk {
 public sealed class AwayWindowPendingException:IOException {public AwayWindowPendingException():base("尚未觀察到啟動器視窗。") {}}
 public sealed class AwayObservation:IDisposable {public string Token,SourcePath;public DateTime Created;public int Pid;public DateTime Started;public IntPtr Window;public Rectangle Bounds;public Bitmap Picture;public void Dispose(){if(Picture!=null)Picture.Dispose();}}
 public static class AwayNative {
  [StructLayout(LayoutKind.Sequential)]struct Rect {public int Left,Top,Right,Bottom;}
  [StructLayout(LayoutKind.Sequential)]struct Point {public int X,Y;}
  [StructLayout(LayoutKind.Sequential)]struct Mouse {public int X,Y;public uint Data,Flags,Time;public IntPtr Extra;}
  [StructLayout(LayoutKind.Sequential)]struct Input {public uint Type;public Mouse Mouse;}
  [DllImport("user32.dll",SetLastError=true)]static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
  [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr desktop);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(IntPtr h,int index,StringBuilder text,int length,out int needed);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
  [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
  [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
  [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
  [DllImport("user32.dll")]static extern uint SendInput(uint count,Input[] input,int size);
  [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
  [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
  public static void Dpi(){SetProcessDPIAware();}
  public static void RequireDesktop(){if(Process.GetCurrentProcess().SessionId==0)throw new IOException("沒有互動式登入工作階段。");IntPtr desk=OpenInputDesktop(0,false,1);if(desk==IntPtr.Zero)throw new IOException("桌面已鎖定、UAC安全桌面或不可存取；沒有操作。");try{var name=new StringBuilder(256);int n;if(!GetUserObjectInformation(desk,2,name,512,out n)||!name.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase))throw new IOException("目前不是一般互動桌面；沒有操作安全桌面或解鎖。");}finally{CloseDesktop(desk);}}
  public static Process Find(string path,bool window){foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))){bool match=false;try{match=!p.HasExited&&p.SessionId==Process.GetCurrentProcess().SessionId&&p.MainModule.FileName.Equals(path,StringComparison.OrdinalIgnoreCase)&&(!window||p.MainWindowHandle!=IntPtr.Zero&&IsWindowVisible(p.MainWindowHandle));}catch{}if(match)return p;p.Dispose();}return null;}
  public static AwayObservation Capture(string path){RequireDesktop();using(var p=Find(path,true)){if(p==null)throw new AwayWindowPendingException();if(IsIconic(p.MainWindowHandle))throw new IOException("啟動器已最小化；需先恢復視窗，未使用舊畫面點擊。");Rect r;if(!GetWindowRect(p.MainWindowHandle,out r))throw new IOException("無法核對視窗尺寸。");int w=r.Right-r.Left,h=r.Bottom-r.Top;if(w<600||h<400||w>3840||h>2160)throw new IOException("啟動器視窗尺寸超過這次操作範圍。");var bitmap=new Bitmap(w,h,PixelFormat.Format32bppArgb);try{using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{if(!PrintWindow(p.MainWindowHandle,dc,2))throw new IOException("無法取得啟動器最新畫面。");}finally{g.ReleaseHdc(dc);}}return new AwayObservation{Token=Guid.NewGuid().ToString("N"),Created=DateTime.UtcNow,Pid=p.Id,Started=p.StartTime.ToUniversalTime(),Window=p.MainWindowHandle,Bounds=new Rectangle(r.Left,r.Top,w,h),Picture=bitmap};}catch{bitmap.Dispose();throw;}}}
  public static string Png(AwayObservation o){using(var stream=new MemoryStream()){o.Picture.Save(stream,ImageFormat.Png);if(stream.Length>8*1024*1024)throw new IOException("畫面太大，沒有傳送。");return Convert.ToBase64String(stream.ToArray());}}
  public static string Patch(Bitmap image,int x,int y){var rect=new Rectangle(x-24,y-12,48,24);if(rect.Left<0||rect.Top<0||rect.Right>image.Width||rect.Bottom>image.Height)throw new IOException("點擊區域不在視窗內。");using(var copy=image.Clone(rect,PixelFormat.Format32bppArgb))using(var stream=new MemoryStream()){copy.Save(stream,ImageFormat.Png);return SecureFiles.Hash(stream.ToArray());}}
  public static void Click(string launcher,AwayObservation old,int xNorm,int yNorm){RequireDesktop();if((DateTime.UtcNow-old.Created).TotalSeconds>120)throw new IOException("畫面已逾時，未點擊。");if(!SetForegroundWindow(old.Window)&&GetForegroundWindow()!=old.Window)throw new IOException("無法將指定啟動器置前，未點擊。");System.Threading.Thread.Sleep(150);using(var now=Capture(launcher)){
   if(old.Pid!=now.Pid||old.Started!=now.Started||old.Window!=now.Window||old.Bounds!=now.Bounds||GetForegroundWindow()!=now.Window)throw new IOException("視窗身分、位置或焦點已改變，未點擊。");int x=old.Picture.Width*xNorm/1000,y=old.Picture.Height*yNorm/1000;if(Patch(old.Picture,x,y)!=Patch(now.Picture,x,y))throw new IOException("按鈕區域已改變，請重新觀察；未點擊。");var point=new Point{X=now.Bounds.Left+x,Y=now.Bounds.Top+y};if(GetAncestor(WindowFromPoint(point),2)!=now.Window)throw new IOException("目標被其他視窗遮住，未點擊。");
   // Prefer a semantic Start Game control if the launcher exposes one.
   var root=AutomationElement.FromHandle(now.Window);var controls=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));foreach(AutomationElement e in controls){string name=e.Current.Name??"";if(!new[]{"開始遊戲","开始游戏","Start Game","Launch Game"}.Contains(name)||!e.Current.IsEnabled||e.Current.IsOffscreen)continue;var box=e.Current.BoundingRectangle;object pattern;if(box.Contains(point.X,point.Y)&&e.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)){((InvokePattern)pattern).Invoke();return;}}
   int left=GetSystemMetrics(76),top=GetSystemMetrics(77),width=GetSystemMetrics(78),height=GetSystemMetrics(79);if(width<2||height<2)throw new IOException("桌面座標無效。");int ax=(int)((long)(point.X-left)*65535/(width-1)),ay=(int)((long)(point.Y-top)*65535/(height-1));var inputs=new[]{new Input{Type=0,Mouse=new Mouse{X=ax,Y=ay,Flags=0xC001}},new Input{Type=0,Mouse=new Mouse{Flags=2}},new Input{Type=0,Mouse=new Mouse{Flags=4}}};if(SendInput(3,inputs,Marshal.SizeOf(typeof(Input)))!=3)throw new IOException("Windows未確認完整輸入；結果不明，不自動重點。");
  }}
 }
}
