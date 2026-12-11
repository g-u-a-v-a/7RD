using System;
using System.IO;
using System.Windows.Forms;
class SundayCoreProbe {
 [STAThread]static void Main(){
  File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"probe-started.txt"),DateTime.UtcNow.ToString("o"));
  System.Threading.Thread.Sleep(400);
  var form=new Form{Text="Sunday 核心啟動驗證",Width=350,Height=140,StartPosition=FormStartPosition.CenterScreen};
  form.Controls.Add(new Label{Text="Sunday 測試視窗：已由核心開啟。\n此視窗會自動關閉。",Dock=DockStyle.Fill,TextAlign=System.Drawing.ContentAlignment.MiddleCenter});
  var timer=new Timer{Interval=4500};timer.Tick+=(s,e)=>form.Close();timer.Start();Application.Run(form);timer.Dispose();
 }
}
