using System;using System.Windows.Forms;
class AutonomyProbe {
 [STAThread]static void Main(){if(Application.ExecutablePath.Contains("ExitProbe"))return;var form=new Form{Text="Sunday 第三階段驗收視窗",Width=340,Height=140};form.Controls.Add(new Label{Text="這是 Sunday 自主任務測試。\n視窗會自行關閉。",Dock=DockStyle.Fill,TextAlign=System.Drawing.ContentAlignment.MiddleCenter});var timer=new Timer{Interval=12000};timer.Tick+=(s,e)=>{timer.Stop();form.Close();};timer.Start();Application.Run(form);}
}
