using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;

namespace WhaleDesk {
 public sealed class DiscordPanel:StackPanel {
  // The isolated harness supplies a state string and never creates a store or starts the bot.
  public DiscordPanel(Settings settings,bool preview=false):this(settings,null,preview,null){}
  internal static string Connection(string raw){
   if(raw.StartsWith("已連線"))return "已連線"+(raw.Contains("已恢復原工作階段")?" · 已恢復原工作階段":"");
   if(raw.StartsWith("連線中斷"))return "重連中 · 等待自動重試";
   if(raw.StartsWith("連線中"))return "連線中 · 等待 Discord 回應";
   if(raw.StartsWith("尚未")||raw.StartsWith("已停止"))return "未連線 · 請核對帳號後連線";
   return "連線失敗 · 請檢查權杖、Windows 帳戶、應用程式權限及本機模型設定";
  }
  internal DiscordPanel(Settings settings,SpeechGate gate,bool preview=false,string simulated=null,Action<bool> online=null){
   bool fake=simulated!=null;
   if(fake)preview=true;
   NightPage.Theme(this);
   var header=JournalLayout.Card(this,"Discord 私訊");
   var state=NightPage.Label(header,"","Accent","Feedback");
   var scope=NightPage.Label(header,"","Ink");
   NightPage.Label(header,"只接受指定帳號文字私訊。由本機 Qwen 回覆至 Discord，與桌面聊天、日記及記憶隔離。");
   NightPage.Label(header,"恢復原工作階段時可能收到重播的私訊，重新登入不會查詢離線歷史。");
   var auth=JournalLayout.Card(this,"工作階段授權");
   if(gate!=null)auth.Children.Add(SpeechReviewPanel.ConnectionLine(gate));
   NightPage.Label(auth,"連線不會批准主動私訊。授權失效後請到「記憶 → 發言審核」重新啟用本次發言。已撤銷候選不補發。");
   var store=fake?null:DiscordStore.Desktop();
   string savedOwner="",savedBot="";
   bool auto=true,history=true,failed=false,tasks=false,games=false;

   if(fake)savedOwner="222222222222222222";
   else if(!preview){
    try{
     var saved=store.Load();
     if(saved!=null){savedOwner=saved.Owner;savedBot=saved.Bot;auto=saved.Automatic;history=saved.Remember;tasks=saved.Tasks;games=saved.Games;}
    }catch(Exception){failed=true;}
   }
   var account=JournalLayout.Card(this,"指定帳號與登入");
   NightPage.Label(account,"使用者 ID · 純數字，留空只上線");
   var owner=new TextBox{Padding=new Thickness(6),Text=savedOwner};
   System.Windows.Automation.AutomationProperties.SetName(owner,"使用者 ID");
   account.Children.Add(owner);
   var token=NightPage.Label(account,"");
   var secret=new PasswordBox{Padding=new Thickness(6)};
   secret.SetResourceReference(FocusVisualStyleProperty,"Ring");
   secret.SetResourceReference(Control.BackgroundProperty,"Canvas");
   secret.SetResourceReference(Control.ForegroundProperty,"Ink");
   System.Windows.Automation.AutomationProperties.SetName(secret,"Bot Token");
   account.Children.Add(secret);
   var save=InteractionPage.Option(account,"驗證成功後用 Windows 帳戶加密儲存",!preview);
   var automatic=InteractionPage.Option(account,"啟動時自動連線",auto&&!preview);
   var remember=InteractionPage.Option(account,"加密保留最近 6 輪私訊與指定記憶",history&&!preview);
   var access=JournalLayout.Card(this,"桌面權限");
   NightPage.Label(access,"桌面對話同步 · 關閉，舊綁定不再生效。變更帳號或輸入權杖會重設以下權限。");
   var jobs=InteractionPage.Option(access,"查詢背景進度與停止指定任務",tasks);
   var launch=InteractionPage.Option(access,"啟動已授權的三款遊戲及停止後續流程",games);
   var hint=NightPage.Label(access,"");
   owner.TextChanged+=(s,e)=>{jobs.IsChecked=launch.IsChecked=false;};
   secret.PasswordChanged+=(s,e)=>{if(secret.SecurePassword.Length>0)jobs.IsChecked=launch.IsChecked=false;};
   var controls=JournalLayout.Card(this,"連線控制");
   var buttons=new WrapPanel();controls.Children.Add(buttons);
   var start=NightPage.Button(buttons,"","Primary");
   var stop=NightPage.Button(buttons,"中斷連線");
   var error=NightPage.Label(controls,failed?"無法讀取先前設定，請確認 Windows 帳戶。":"","Warning","Feedback");
   NightPage.Label(controls,fake?"合成連線 · 請勿輸入真實憑證":preview?"測試視窗僅供單次連線。":"中斷只影響本次連線。停用自動連線請中斷後取消勾選，或移除登入設定。");
   NightPage.Label(controls,"!說明 查看指令　!狀態 查連線　!記住 內容 新增記憶　!記憶 查看\n!清除 清空近期對話　!忘記 清空近期對話與指定記憶");
   var danger=JournalLayout.Card(this,"移除本機資料");
   var row=new WrapPanel();danger.Children.Add(row);
   var forget=NightPage.Button(row,"移除登入設定","Destructive");
   var clear=NightPage.Button(row,"清除記憶","Destructive");
   bool writable=fake;
   var permission=NightPage.Label(controls,"唯讀或已停止 · 請先檢查權限。仍可中斷連線。","Warning");
   foreach(var button in new[]{start,stop,forget,clear}){
    button.PreviewMouseLeftButtonDown+=(s,e)=>{if(e.ClickCount>1)e.Handled=true;};
    button.PreviewKeyDown+=(s,e)=>{if(e.IsRepeat)e.Handled=true;};
   }
   Action refresh=()=>{
    string raw=fake?simulated:DiscordBot.Status;
    bool idle=fake?raw=="尚未連線":!DiscordBot.Active,hasOwner=owner.Text.Trim()!="";
    string connection=Connection(raw);
    if(!fake){
     string display=DiscordBot.Display;
     if(display.StartsWith(raw+"\n",StringComparison.Ordinal)){
      string warning=display.Substring(raw.Length).Trim();
      if(warning!="")connection+="\n"+warning;
     }
    }
    state.Text=connection;
    permission.Visibility=writable?Visibility.Collapsed:Visibility.Visible;
    var session=fake?null:DiscordBot.SpeechSession();
    scope.Text=session!=null?"本次指定帳號 · "+session.Address.Owner:
     raw.Contains("僅上線")||!hasOwner?"僅上線 · 不回覆私訊":"指定帳號 · "+(DiscordBot.ValidId(owner.Text.Trim())?owner.Text.Trim():"請核對數字 ID");
    token.Text="Bot Token · "+(secret.SecurePassword.Length>0?"已輸入":savedBot!=""&&savedOwner!=""&&savedOwner==owner.Text.Trim()?"已設定，可留空":"尚未設定，變更帳號須重新輸入");
    hint.Text=!idle?"連線期間鎖定，請中斷後修改。":!hasOwner?"輸入指定帳號才能設定。":preview||!DiscordBot.HasHost?"目前環境未開放桌面控制。":"僅適用於指定帳號。";
    start.Content=hasOwner?"連線並允許私訊回覆":"只連線";
    start.IsEnabled=owner.IsEnabled=secret.IsEnabled=idle&&writable;
    stop.IsEnabled=!idle;
    save.IsEnabled=remember.IsEnabled=idle&&writable&&hasOwner&&!preview;
    jobs.IsEnabled=launch.IsEnabled=save.IsEnabled&&DiscordBot.HasHost;
    automatic.IsEnabled=save.IsEnabled&&save.IsChecked==true;
    forget.IsEnabled=idle&&writable&&!preview&&store.Exists;
    clear.IsEnabled=idle&&writable&&!preview&&savedBot!="";
   };
   owner.TextChanged+=delegate{refresh();};
   save.Click+=delegate{refresh();};
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
   timer.Tick+=(s,e)=>refresh();
   Loaded+=(s,e)=>{writable=fake||JournalLayout.CanWrite();refresh();timer.Start();};
   Unloaded+=(s,e)=>{timer.Stop();secret.Clear();};
   if(fake){
    start.Click+=delegate{simulated="已連線";if(online!=null)online(true);secret.Clear();refresh();stop.Focus();};
    stop.Click+=delegate{simulated="尚未連線";if(online!=null)online(false);if(gate!=null)gate.Recheck();refresh();start.Focus();};
    refresh();return;
   }
   automatic.Click+=(s,e)=>{
    if(preview||savedOwner==""||owner.Text.Trim()!=savedOwner||secret.SecurePassword.Length>0)return;
    try{
     var profile=store.Load();
     if(profile==null||profile.Owner!=savedOwner||profile.Bot!=savedBot)throw new InvalidOperationException();
     profile.Automatic=automatic.IsChecked==true;
     store.Save(profile,CancellationToken.None);
     error.Text=profile.Automatic?"已啟用下次自動連線。":"已停用下次自動連線。";
    }catch(Exception){automatic.IsChecked=automatic.IsChecked!=true;error.Text="無法變更自動連線，請檢查權限。";}
   };
   start.Click+=(s,e)=>{
    error.Text="";
    try{
     string id=owner.Text.Trim(),key=secret.Password.Trim();
     if(id!=""&&!DiscordBot.ValidId(id)){error.Text="請貼上自己的數字使用者 ID。";return;}
     if(key==""&&(preview||id==""||id!=savedOwner)){error.Text="請輸入 Bot Token。";return;}
     bool keep=!preview&&id!=""&&save.IsChecked==true;
     if(!preview&&!keep&&store.Exists){
      error.Text="這是單次連線，原有登入與自動連線設定仍保留。";
     }
     DiscordBot.Start(settings,key,id,keep,keep&&automatic.IsChecked==true,!preview&&remember.IsChecked==true,
      !preview&&jobs.IsChecked==true,!preview&&launch.IsChecked==true);
     secret.Clear();
    }
    catch(ArgumentException){error.Text="請確認 Bot Token 及本機 Qwen 設定。";}
    catch(Exception){error.Text="請檢查 Sunday 權限、緊急停止狀態與本機模型位址。";}
    refresh();if(stop.IsEnabled)stop.Focus();
   };
   stop.Click+=(s,e)=>{
    DiscordBot.Stop();
    if(!preview){
     try{var saved=store.Load();if(saved!=null){savedOwner=saved.Owner;savedBot=saved.Bot;}}
     catch(Exception){error.Text="無法讀取登入設定。";}
    }
    refresh();start.Focus();
   };
   forget.Click+=(s,e)=>{
    if(MessageBox.Show("移除已儲存的權杖及自動連線設定？私訊記憶會保留。","7RD",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
    try{store.Forget();savedOwner="";error.Text="已移除登入設定。";}
    catch(Exception){error.Text="移除失敗，請檢查寫入權限。";}
    refresh();
   };
   clear.Click+=(s,e)=>{
    try{
     var saved=store.Load();
     string bot=saved==null?savedBot:saved.Bot;
     string id=saved==null?owner.Text.Trim():saved.Owner;
     if(!DiscordBot.ValidId(id)){error.Text="請輸入要清除的使用者 ID。";return;}
     if(MessageBox.Show("清除 Bot "+bot+" 與帳號 "+id+" 的本機對話及指定記憶？","7RD",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     store.SaveMemory(bot,id,new DiscordMemory(),CancellationToken.None);
     error.Text="已清除這組私訊的本機記憶。";
    }catch(Exception){error.Text="清除失敗，請檢查權限。";}
   };
  }
 }
}
