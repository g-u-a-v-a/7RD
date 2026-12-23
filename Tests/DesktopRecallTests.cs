using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WhaleDesk {
 internal static class DesktopRecallTests {
  static int passed;
  static void Check(bool ok,string name){
   if(!ok)throw new Exception("FAIL "+name);
   Console.WriteLine("PASS "+name);passed++;
  }
  static bool Denied(Action action){
   try{action();return false;}catch(InvalidOperationException){return true;}
  }
  static string Prompt(Conversation chat){
   return Storage.Json().Serialize(ContextBuilder.Build(chat,new Settings()).First());
  }
  static void Click(Button button){
   if(!button.IsEnabled)throw new Exception("FAIL inactive button "+button.Content);
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  }
  static void Pick(RecallWindow w,string text,RecallState state){
   w.Rows.SelectedItem=w.Rows.Items.Cast<ListBoxItem>().Single(i=>{
    var r=(Recall)i.Tag;return r.Text==text && r.State==state;
   });
  }
  static void Show(RecallWindow w){
   w.ShowActivated=false;w.ShowInTaskbar=false;w.Opacity=0;w.Show();w.UpdateLayout();
   Check(w.Rows.ActualWidth>150 && w.Edit.ActualHeight>50 && w.Confirm.ActualWidth>40,"WPF layout");
  }
  static void Feedback(){
   Storage.Root=Path.Combine(SecureFiles.Home,"feedback-"+Guid.NewGuid().ToString("N"));
   var chat=new Conversation{Id=Guid.Empty.ToString("N")};
   var w=new RecallWindow(chat,new[]{chat});
   w.Width=w.MinWidth;w.Height=w.MinHeight;
   Show(w);
   Click(w.Import);w.UpdateLayout();
   var first=w.Status.Text;
   Check(first.Contains("無可匯入的舊記憶") && w.Rows.Items.Count==0,"empty S1 feedback");
   double distance=w.Status.TranslatePoint(new Point(),w).Y-w.Import.TranslatePoint(new Point(0,w.Import.ActualHeight),w).Y;
   Check(w.Status.IsVisible && w.Status.ActualHeight>15 && distance>=0 && distance<25,"result next to buttons at minimum window size");
   Click(w.Import);
   Check(w.Status.Text!=first && w.Status.Text.Contains("無可匯入"),"repeat empty click visible");
   Click(w.Extract);
   Check(w.Status.Text.Contains("擷取 0 筆") && w.Rows.Items.Count==0,"empty extraction feedback");
   chat.Messages.Add(new Message{Role="user",Text="我不喜歡咖啡"});
   Click(w.Extract);
   Check(w.Status.Text.Contains("沒有符合條件的新候選"),"ineligible extraction feedback");
   File.WriteAllText(Path.Combine(Storage.Root,"memory.json"),"{SYNTHETIC-INVALID");
   Click(w.Import);
   Check(w.Status.Text.Contains("匯入失敗") && w.Status.Text.Contains("格式") &&
    !w.Status.Text.Contains("SYNTHETIC"),"invalid S1 safe reason");
   MemoryNotes.Save("我偏好合成紅茶");
   Click(w.Import);
   Check(w.Status.Text.Contains("匯入 1 筆候選") && w.Rows.Items.Count==1,"import recovery");
   Click(w.Import);
   Check(w.Status.Text.Contains("已匯入過，略過 1 筆") && w.Rows.Items.Count==1,"repeat S1 count");
   using(File.Open(Path.Combine(DesktopRecall.DirectoryPath,"store.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    Click(w.Extract);
    Check(w.Status.Text.Contains("擷取失敗") && w.Status.Text.Contains("讀寫失敗"),"extraction lock reason");
   }
   chat.Messages.Add(new Message{Role="user",Text="我偏好條列回答"});
   Click(w.Extract);
   Check(w.Status.Text.Contains("擷取 1 筆候選") && w.Rows.Items.Count==2,"extraction recovery");
   Click(w.Extract);
   Check(w.Status.Text.Contains("擷取 0 筆") && w.Rows.Items.Count==2,"repeat extraction feedback");
   w.Close();
  }
  static void MondayImport(){
   Storage.Root=Path.Combine(SecureFiles.Home,"monday-"+Guid.NewGuid().ToString("N"));
   var main=new Conversation{Id=Guid.Empty.ToString("N")};
   var side=new Conversation();
   var chats=new[]{main,side};
   var w=new RecallWindow(main,chats);Show(w);
   var db=DesktopRecall.Open();
   Check(w.ImportMonday.IsVisible && db.DesktopHistory().Length==0,"Monday no startup import");
   int ignored;
   using(ChannelScope.DirectMessage())Check(Denied(()=>db.ImportMonday(Guid.Empty,out ignored)),"Monday DM denied");
   using(ChannelScope.PrivateQuestion())Check(Denied(()=>db.ImportMonday(Guid.Empty,out ignored)),"Monday private denied");
   var sw=new RecallWindow(side,chats);
   Check(sw.ImportMonday.Visibility==Visibility.Collapsed && Denied(()=>db.ImportMonday(Guid.Parse(side.Id),out ignored)),"Monday main only");
   sw.Close();
   Click(w.ImportMonday);
   Check(w.Status.Text.Contains("匯入 11 筆候選") && w.Rows.Items.Count==11,"Monday 11 imported via button");
   var items=db.DesktopHistory();
   Check(items.Length==11 && items.All(r=>r.State==RecallState.Candidate && r.Origin=="Monday 種子" &&
    r.Room==Guid.Empty && r.Scope==ContextScope.DesktopShared) && items.Select(r=>r.ImportId).Distinct().Count()==11,"Monday provenance and candidates");
   Check(SecureFiles.HashText(String.Join("\n",items.Select(r=>r.Text)))==
    "2763337ede2979cd1047cd40ad11558ccfabe712b0e0dc7388da5a3dba025111","Monday exact ordered content");
   bool suppressed;
   Check(DesktopRecall.Context(main,"demo",out suppressed)=="" && DesktopRecall.Context(side,"demo",out suppressed)=="","Monday no pending prompt");
   var path=Path.Combine(DesktopRecall.DirectoryPath,ChatRoomStore.RecallKey);
   var bytes=File.ReadAllBytes(path);
   Click(w.ImportMonday);
   Check(w.Status.Text.Contains("已匯入過，略過 11 筆") && File.ReadAllBytes(path).SequenceEqual(bytes),"Monday duplicate no rewrite");
   var language=items.Single(x=>x.Topic=="語言");
   Pick(w,language.Text,RecallState.Candidate);
   Check(w.SourceText.Text=="Monday 種子\n"+language.Text && !RecallRules.Safe(language.Text),"Monday exact preference only");
   w.Edit.Text=language.Text+"測試";Click(w.Confirm);
   Check(db.DesktopHistory().All(x=>x.State==RecallState.Candidate),"Monday altered exception denied");
   Click(w.ImportMonday);Pick(w,language.Text,RecallState.Candidate);Click(w.Confirm);
   Check(DesktopRecall.Context(main,"demo",out suppressed)==language.Text &&
    DesktopRecall.Context(side,"demo",out suppressed)==language.Text,"Monday confirmed enters desktop");
   Pick(w,items[0].Text,RecallState.Candidate);Click(w.Reject);
   foreach(var item in items.Skip(2))db.DecideRecall(item.Version,true);
   var c=new RoomContextBuilder(db,"demo",null,new RecallReader(db)).Build(Guid.Empty,8192);
   Check(c.MemoryBudget==450 && c.MemoryTokens>0 && c.MemoryTokens<=450 && c.Memories.Count<10 &&
    c.Memories.All(x=>x.Text!=items[0].Text) && DesktopRecall.Context(main,"demo",out suppressed)==String.Join("\n",c.Memories.Select(m=>m.Text)),
    "Monday 450 budget excludes rejected");
   w.Close();
   db=DesktopRecall.Open();
   Check(db.ImportMonday(Guid.Empty,out ignored)==0 && ignored==11 && db.DesktopHistory().Length==11,"Monday reopen no replay after review");
   Storage.Root=Path.Combine(SecureFiles.Home,"monday-conflict-"+Guid.NewGuid().ToString("N"));
   db=DesktopRecall.Open();
   var old=db.WriteNote(Guid.Empty,"稱呼",RecallKind.Setting,"合成舊稱呼");
   db.BeforePublish=k=>{throw new IOException();};
   bool failed=false;
   try{db.ImportMonday(Guid.Empty,out ignored);}catch(IOException){failed=true;}
   db.BeforePublish=null;
   Check(failed && db.DesktopHistory().Single().Text==old.Text,"Monday atomic failure");
   db.ImportMonday(Guid.Empty,out ignored);
   var next=db.DesktopHistory().Single(x=>x.ImportId==items[0].ImportId);
   Check(db.ConflictFor(Guid.Empty,next.Version).Version==old.Version &&
    Denied(()=>db.DecideRecall(next.Version,true)) && DesktopRecall.Context(main,"demo",out suppressed)==old.Text,
    "Monday never silently replaces");
  }
  internal static void Run(){
#if SYNTHETIC_ONLY
   Console.WriteLine("SKIP MondayImport (protected seeds)");
#else
   MondayImport();
#endif
   Feedback();
   Storage.Root=Path.Combine(SecureFiles.Home,"wiring-"+Guid.NewGuid().ToString("N"));
   var main=new Conversation{Id=Guid.Empty.ToString("N")};
   var side=new Conversation();var other=new Conversation();
   var chats=new[]{main,side,other};
   const string note="我偏好合成紅茶",fact="叫我合成甲",command="合成暗紫色",local="我偏好回答精簡";
   var doc=new MemoryDocument();
   doc.Pending.Add(new MemoryJob{Id="frozen",Text="我喜歡佇列咖啡"});
   doc.Facts.Add(new MemoryFact{Key="name",Text=fact});
   var dm=new Message{Role="user",Text="合成外部資料",Source="discord"};
   main.Messages.Add(dm);
   doc.Facts.Add(new MemoryFact{Key="workflow",Text=dm.Text,ConversationId=main.Id,SourceId=dm.Id});
   var file=Path.Combine(Storage.Root,"auto-memory.json");
   Storage.Write(file,doc);
   MemoryNotes.Save(note);
   var old=new MemoryStore(Storage.Root);
   old.Observe(new Message{Role="user",Text="記住："+command},side.Id);
   var original=File.ReadAllBytes(file);
   Check(Prompt(main).Contains(note) && !Directory.Exists(DesktopRecall.DirectoryPath),"no startup import");
   Check(!Prompt(main).Contains(command) && Prompt(side).Contains(command),"known side S1 scoped before import");
   var w=new RecallWindow(main,chats);Show(w);
   Check(w.Rows.Items.Count==0 && Prompt(main).Contains(note),"opening is passive");
   Click(w.Import);
   Check(w.Status.Text.Contains("匯入 3 筆候選") && w.Status.Text.Contains("不符合匯入條件，略過 1 筆"),"multi-room and excluded counts");
   Click(w.Import);
   Check(w.Status.Text.Contains("已匯入過，略過 3 筆") && w.Status.Text.Contains("不符合匯入條件，略過 1 筆"),"excluded never counted as imported");
   var db=DesktopRecall.Open();
   Check(db.DesktopHistory().Length==3 && db.DesktopHistory().All(x=>x.State==RecallState.Candidate),"three S1 kinds idempotent");
   Check(original.SequenceEqual(File.ReadAllBytes(file)) && MemoryNotes.Read()==note &&
    db.DesktopHistory().All(x=>!x.Text.Contains("佇列")),"frozen jobs and byte-identical legacy");
   Check(!Prompt(main).Contains(note) && !Prompt(main).Contains(fact) && !Prompt(side).Contains(command),"no S1 fallback for pending");
   Check(!Prompt(main).Contains(dm.Text) && !db.DesktopHistory().Any(x=>x.Text==dm.Text),"linked old Discord source excluded");
   Pick(w,fact,RecallState.Candidate);
   Check(w.SourceText.Text.Contains("來源室不明"),"unlocated fact");
   Click(w.Reject);
   Pick(w,note,RecallState.Candidate);Click(w.Confirm);
   Check(Prompt(main).Contains(note) && !Prompt(main).Contains(fact),"confirmed only in system prompt");
   main.Messages.Add(new Message{Role="user",Text="我偏好合成綠茶"});
   Click(w.Extract);
   Check(w.Conflict.Text.Contains(note) && w.SourceText.Text.Contains("合成綠茶"),"conflict alongside evidence");
   w.Edit.Text="我偏好合成白茶";Click(w.Confirm);
   Check(Prompt(main).Contains("合成白茶") && !Prompt(main).Contains(note),"edited replacement");
   Click(w.Import);Click(w.Extract);
   Check(w.Rows.Items.Count==1 && w.SourceText.Text.Contains("合成綠茶"),"revision provenance and no replay");
   w.Edit.Text="我偏好合成烏龍茶";Click(w.Confirm);
   Check(Prompt(main).Contains("合成烏龍茶") && !Prompt(main).Contains("合成白茶"),"active edit with version history");
   MemoryNotes.Save("我偏好合成青茶");
   Click(w.Import);
   Check(w.Conflict.Text.Contains("合成烏龍茶") && !Prompt(main).Contains("合成青茶"),"import conflict retains prior version");
   Click(w.Reject);
   w.Close();
   side.Messages.Add(new Message{Role="user",Text=local});
   side.Messages.Add(new Message{Role="user",Text="我喜歡私密咖啡",Source="private"});
   side.Messages.Add(new Message{Role="user",Text="我喜歡外部咖啡",Source="discord"});
   side.Messages.Add(new Message{Role="assistant",Text="我喜歡助手咖啡"});
   w=new RecallWindow(side,chats);Show(w);
   Click(w.Extract);
   Check(w.Rows.Items.Count==2 && !Prompt(side).Contains(local),"desktop plain user only");
   Pick(w,command,RecallState.Candidate);Click(w.Confirm);
   Check(Prompt(side).Contains(command) && !Prompt(main).Contains(command),"S1 known side isolated");
   Pick(w,local,RecallState.Candidate);Click(w.Confirm);
   Check(Prompt(side).Contains(local) && !Prompt(main).Contains(local) && !Prompt(other).Contains(local),"local 0/1/0");
   Pick(w,local,RecallState.Confirmed);Click(w.Promote);
   Check(!Prompt(main).Contains(local) && Prompt(side).Contains(local),"promotion pending");
   Pick(w,local,RecallState.Candidate);Click(w.Confirm);
   Check(chats.All(c=>Prompt(c).Contains(local)),"promotion confirmed 1/1/1");
   Pick(w,local,RecallState.Confirmed);Click(w.Revoke);
   Check(chats.All(c=>!Prompt(c).Contains(local)),"revoked 0/0/0");
   w.Close();
   old.SetSuppressed(true);
   Check(!Prompt(side).Contains(command) && !Prompt(main).Contains("合成烏龍茶"),"all memory suppression");
   old.SetSuppressed(false);
   using(ChannelScope.PrivateQuestion()){
    int ignored,repeated;
    Check(Denied(()=>db.ImportS1(chats,out ignored,out repeated)),"private import denied");
    Check(Denied(()=>db.ExtractDesktop(side)) && !Prompt(side).Contains(command),"private A");
   }
   using(ChannelScope.DirectMessage()){
    int ignored,repeated;
    Check(Denied(()=>db.ImportS1(chats,out ignored,out repeated)),"DM import denied");
    Check(Denied(()=>db.ExtractDesktop(main)) && Denied(()=>Prompt(main)) && Denied(()=>db.DesktopHistory()),"Discord isolation");
   }
   string big=new string('測',140);
   db.WriteNote(Guid.Empty,"短項",RecallKind.Fact,"短項測試");
   db.WriteNote(Guid.Empty,"過長",RecallKind.Fact,big);
   db.WriteNote(Guid.Empty,"優先",RecallKind.Fact,new string('x',160));
   db.WriteNote(Guid.Empty,"更優先",RecallKind.Fact,new string('y',160));
   var prompt=Prompt(main);
   Check(prompt.Contains(new string('x',160)) && prompt.Contains(new string('y',160)) &&
    !prompt.Contains(big.Substring(0,10)) && prompt.Contains("短項測試"),"450 whole items and continue");
   db.WriteNote(Guid.Empty,"恰好",RecallKind.Fact,new string('z',82));
   prompt=Prompt(main);
   Check(prompt.Contains(new string('x',160)) && prompt.Contains(new string('y',160)) &&
    prompt.Contains(new string('z',82)) && !prompt.Contains("短項測試"),"exact 450 including three frames");
   var journal=Path.Combine(DesktopRecall.DirectoryPath,ChatRoomStore.RecallKey);
   var bytes=File.ReadAllBytes(journal);
   using(var locked=File.Open(journal,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    prompt=Prompt(main);
    Check(!prompt.Contains(note) && !prompt.Contains(fact) && !prompt.Contains(dm.Text) &&
     !prompt.Contains(new string('z',82)),"unavailable journal fails closed");
   }
   Check(File.ReadAllBytes(journal).SequenceEqual(bytes),"no overwrite on failed read");
   Console.WriteLine("Desktop wiring {0} passed",passed);
  }
 }
}
