using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WhaleDesk {
 internal static class Recall03a {
  static int passed;
  static ChatRoomStore db;
  static readonly string LongText="我偏好"+String.Concat(Enumerable.Repeat("旅行前先整理沿途的步道和補給站",10))+"再確認回程";
  static RecallWindow Fixture(string scenario,Func<string> import=null){
   SecureFiles.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
   Storage.Root=Path.Combine(SecureFiles.Home,"Data");
   Directory.CreateDirectory(Storage.Root);
   db=DesktopRecall.Open();
   bool main=scenario.Equals("Main",StringComparison.OrdinalIgnoreCase);
   var chat=new Conversation{Id=main?Guid.Empty.ToString("N"):"03a12345"+new string('0',24),
    Title=main?"合成主室":"合成旅行筆記"};
   Guid room=Guid.Parse(chat.Id);
   db.ExtractDesktop(chat);
   if(!scenario.Equals("Empty",StringComparison.OrdinalIgnoreCase)){
    db.WriteNote(room,"飲品",RecallKind.Preference,"我偏好紅茶");
    var removed=db.WriteNote(room,"交通",RecallKind.Preference,"我喜歡搭火車");
    db.RevokeRecall(removed.Version);
    var rejected=db.WriteNote(room,"飲品",RecallKind.Preference,"我偏好白茶");
    db.DecideRecall(rejected.Version,false);
    chat.Messages.Add(new Message{Role="user",Text="我偏好綠茶"});
    db.ExtractDesktop(chat);
    db.WriteNote(room,"行程",RecallKind.Preference,"我喜歡健行");
    db.WriteNote(room,"行程",RecallKind.Preference,LongText);
    db.WriteNote(room,"飲品",RecallKind.Preference,"我偏好烏龍茶");
    if(!main)db.WriteNote(Guid.Empty,"其他房間",RecallKind.Fact,"其他室資料");
   }
   chat.Messages.Add(new Message{Role="user",Text="我的預設單位是公尺"});
   bool readOnly=scenario.Equals("ReadOnly",StringComparison.OrdinalIgnoreCase);
   return new RecallWindow(chat,new[]{chat},db,import??(()=>"合成預覽不載入 Monday 種子。"),
    readOnly?"唯讀預覽，無法變更記憶。":null);
  }
  static void Check(bool ok,string name){
   if(!ok)throw new Exception("FAIL "+name);
   Console.WriteLine("PASS "+name);passed++;
  }
  static void Click(Button b){
   Check(b.IsEnabled && b.IsVisible,"available "+b.Content);
   b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   b.UpdateLayout();
  }
  static void Show(RecallWindow w){
   w.Width=430;w.Height=550;w.Show();w.Activate();w.UpdateLayout();
  }
  static bool Hit(RecallWindow w,FrameworkElement e){
   var point=e.TranslatePoint(new Point(e.ActualWidth/2,e.ActualHeight/2),w);
   var hit=w.InputHitTest(point) as DependencyObject;
   return hit!=null && (hit==e || e.IsAncestorOf(hit));
  }
  static void Capture(RecallWindow w,string file){
   var root=(FrameworkElement)VisualTreeHelper.GetChild(w,0);
   var image=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
   image.Render(root);
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
   using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,file)))encoder.Save(stream);
  }
  static void Smoke(){
   var w=Fixture("Side");Show(w);
   Check(w.Title.Contains("副室  03a12345") && !w.Import.IsVisible,"side identity");
   Check(w.Rows.Items.Cast<NightCard>().Count(i=>i.SectionHeading!=null)==2,"pending and active groups");
   Check(w.Rows.Items.Count==5 && w.Rows.Items.Cast<ListBoxItem>().All(i=>((Recall)i.Tag).Room!=Guid.Empty),"room boundary");
   Check(w.Conflict.Text=="我偏好紅茶" && w.Edit.Text=="我偏好烏龍茶" && w.Confirm.Content.ToString()=="確認取代 v1","compare conflict");
   Capture(w,"side.png");
   foreach(var e in new FrameworkElement[]{w.History,w.Extract,w.Status,w.Confirm,w.Reject,w.Rows})
    Check(Hit(w,e),"430 hit "+e.GetType().Name);
   var first=(ListBoxItem)w.Rows.SelectedItem;
   Check(first.Template.FindName("Heading",first) is TextBlock && ((TextBlock)first.Template.FindName("Heading",first)).Text.Contains("待確認"),"rendered group heading");
   Check(first.Focus() && first.IsKeyboardFocused && first.FocusVisualStyle!=null && w.Confirm.Focus(),"card and button focus");
   w.Rows.SelectedIndex=1;w.UpdateLayout();
   Check(w.Edit.Text==LongText && w.Edit.ActualHeight>80 && ((ListBoxItem)w.Rows.SelectedItem).ActualHeight>150,"long content wraps");
   w.Rows.SelectedIndex=0;
   using(File.Open(Path.Combine(DesktopRecall.DirectoryPath,ChatRoomStore.RecallKey),FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    Click(w.Confirm);
    Check(w.Status.Text.Contains("失敗") && w.Rows.SelectedItem==first && w.Edit.Text=="我偏好烏龍茶" && w.Confirm.IsEnabled,"failure keeps selection for retry");
   }
   Click(w.Confirm);
   Check(w.Status.Text.Contains("已確認") && db.DesktopHistory()[0].State==RecallState.Superseded,"explicit replacement");
   Click(w.Reject);
   Check(w.Status.Text.Contains("已拒絕") && w.Rows.IsKeyboardFocusWithin,"reject and restore focus");
   Click(w.History);
   Check(w.Rows.Items.Count==4 && w.Edit.IsReadOnly && !w.Confirm.IsVisible,"history read only");
   Click(w.History);
   w.Rows.SelectedIndex=w.Rows.Items.Count-1;w.UpdateLayout();
   Check(Hit(w,w.Promote) && Hit(w,w.Revoke),"promotion and revoke hit");
   Click(w.Promote);
   Check(w.Status.Text.Contains("再次") && w.Confirm.Content.ToString()=="確認桌面共用" &&
    db.DesktopHistory().Last().State==RecallState.Candidate,"promotion requires separate approval");
   Check(((NightCard)w.Rows.SelectedItem).SectionHeading.Contains("桌面共用"),"shared section");
   Click(w.Confirm);
   Check(db.DesktopHistory().Last().State==RecallState.Confirmed,"approved shared");
   w.Rows.SelectedIndex=w.Rows.Items.Count-1;w.UpdateLayout();
   Click(w.Revoke);
   Check(w.Status.Text.Contains("已撤銷"),"revoke result");
   w.Close();
   w=Fixture("Main");Show(w);
   Check(w.Title.Contains("主室") && Hit(w,w.Import) && Hit(w,w.ImportMonday) && Hit(w,w.Status),"main minimum layout");
   Click(w.ImportMonday);
   Check(w.Status.Text.Contains("不載入"),"fake seed import");
   w.Width=940;w.Height=740;w.UpdateLayout();
   Check(w.Edit.TranslatePoint(new Point(),w).X>w.Rows.ActualWidth,"wide comparison");
   Check(w.Conflict.TranslatePoint(new Point(),w).X<w.Edit.TranslatePoint(new Point(),w).X,"wide conflict side by side");
   Capture(w,"main.png");w.Close();
   FileStream held=null;
   try{
    w=Fixture("Main",()=>{
     Check(!w.Confirm.IsEnabled && !w.ImportMonday.IsEnabled && !w.History.IsEnabled,"busy guard");
     db.WriteNote(Guid.Empty,"合成測試",RecallKind.Fact,"合成內容");
     held=File.Open(Path.Combine(DesktopRecall.DirectoryPath,ChatRoomStore.RecallKey),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
     return "已寫入合成資料。";
    });
    Show(w);Click(w.ImportMonday);
    Check(w.Status.Text.Contains("已寫入") && w.Status.Text.Contains("清單更新失敗") &&
     !w.Confirm.IsEnabled && !w.ImportMonday.IsEnabled && w.Edit.IsReadOnly,"successful write and failed refresh");
    w.Close();
   }finally{if(held!=null)held.Dispose();}
   w=Fixture("Empty");Show(w);
   Check(w.Empty.IsVisible && w.Empty.Text.Contains("擷取") && !w.Confirm.IsVisible,"empty next step");
   Click(w.Extract);
   Check(w.Rows.Items.Count==1 && w.Status.Text.Contains("待確認"),"synthetic extraction");
   w.Close();
   w=Fixture("ReadOnly");Show(w);
   Check(!w.Confirm.IsEnabled && !w.Extract.IsEnabled && w.Edit.IsReadOnly && w.Status.Text.Contains("唯讀"),"read only");
   w.Close();
  }
  [STAThread] static int Main(string[] args){
   try{
    if(args.Length==2 && args[0]=="--preview")Fixture(args[1]).ShowDialog();
    else{Smoke();Console.WriteLine("{0} passed",passed);}
    return 0;
   }catch(Exception e){Console.WriteLine(e);return 1;}
  }
 }
}
