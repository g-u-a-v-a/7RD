using System;using System.Windows.Forms;
class Stage5Probe {[STAThread]static void Main(){var f=new Form{Text="Sunday 第五階段驗收視窗",Width=340,Height=140};f.Controls.Add(new Label{Text="這是獨立的測試視窗，不是實際遊戲。",Dock=DockStyle.Fill});var timer=new Timer{Interval=120000};timer.Tick+=(s,e)=>{timer.Stop();f.Close();};timer.Start();Application.Run(f);}}
