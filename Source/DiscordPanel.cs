using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading;

namespace WhaleDesk {
 public sealed class DiscordPanel:StackPanel {
  TextBlock Label(string text,int size=15){
   var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.White,FontSize=size,Margin=new Thickness(0,6,0,4)};
   Children.Add(label);
   return label;
  }
  CheckBox Option(string title,bool enabled){
   var box=new CheckBox{Content=title,IsChecked=enabled,Foreground=Brushes.White,Margin=new Thickness(0,6,0,2)};
   Children.Add(box);
   return box;
  }
  public DiscordPanel(Settings settings,bool preview=false){
   Margin=new Thickness(12);
   Label("Discord 私訊",22);
   Label("只回覆指定帳號。使用本機 Qwen，回覆會送到 Discord。下方同步權限預設關閉。");
   var state=Label("");
   state.Foreground=Brushes.Wheat;
   var store=DiscordStore.Desktop();
   string savedOwner="",savedBot="";
   bool auto=true,history=true,failed=false,tasks=false,games=false;
   string bound=null;
   if(!preview){
    try{
     var saved=store.Load();
     if(saved!=null){savedOwner=saved.Owner;savedBot=saved.Bot;auto=saved.Automatic;history=saved.Remember;tasks=saved.Tasks;games=saved.Games;bound=saved.ChatId;}
    }catch(Exception){failed=true;}
   }
   Label("你的使用者 ID（純數字，留空只上線）");
   var owner=new TextBox{Padding=new Thickness(5),Text=savedOwner};
   Children.Add(owner);
   Label("Bot Token（已儲存時可留空，變更帳號需重新輸入）");
   var secret=new PasswordBox{Padding=new Thickness(5)};
   Children.Add(secret);
   var save=Option("驗證成功後，用目前 Windows 帳戶加密儲存權杖與設定",!preview);
   var automatic=Option("啟動 Sunday 時自動連線",auto&&!preview);
   var remember=Option("加密保留這組私訊最近 6 輪對話與指定記憶",history&&!preview);
   var share=Option("同步目前對話及偏好（私訊存入桌面聊天紀錄，回覆可引用本機記憶）",bound!=null&&bound==DiscordBot.SelectedChat);
   var jobs=Option("允許查背景任務進度、停止指定執行中的任務",tasks);
   var launch=Option("允許啟動本機已授權的三款遊戲及停止後續流程",games);
   if(!preview)share.Checked+=(s,e)=>DiscordBot.BeginSharing();
   if(bound!=null&&bound!=DiscordBot.SelectedChat)Label("已綁定其他對話。重新連線時依上方選擇更新。");
   owner.TextChanged+=(s,e)=>{share.IsChecked=jobs.IsChecked=launch.IsChecked=false;};
   secret.PasswordChanged+=(s,e)=>{if(secret.SecurePassword.Length>0)share.IsChecked=jobs.IsChecked=launch.IsChecked=false;};
   var buttons=new WrapPanel{Margin=new Thickness(0,12,0,0)};
   Children.Add(buttons);
   var start=new Button{Padding=new Thickness(10,6,10,6)};
   var stop=new Button{Content="中斷連線",Padding=start.Padding};
   var forget=new Button{Content="移除登入設定",Padding=start.Padding};
   var clear=new Button{Content="清除記憶",Padding=start.Padding};
   foreach(var b in new[]{start,stop,forget,clear}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
   var error=Label(failed?"無法讀取先前設定，請確認 Windows 帳戶。":"");
   error.Foreground=Brushes.Wheat;
   Label(preview?"測試視窗僅供單次連線。":"中斷只影響本次連線。要停用自動連線，請中斷後取消勾選，或移除登入設定。");
   Label("!說明 查看已開放指令　!狀態 查連線　!記住 內容 新增記憶　!記憶 查看\n!清除 清空近期對話　!忘記 清空近期對話與指定記憶");
   Action refresh=()=>{
    state.Text=DiscordBot.Display.Trim();
    bool idle=!DiscordBot.Active,hasOwner=owner.Text.Trim()!="";
    start.Content=hasOwner?"連線並允許私訊回覆":"只連線";
    start.IsEnabled=owner.IsEnabled=secret.IsEnabled=idle;
    stop.IsEnabled=!idle;
    save.IsEnabled=remember.IsEnabled=idle&&hasOwner&&!preview;
    jobs.IsEnabled=launch.IsEnabled=share.IsEnabled=save.IsEnabled&&DiscordBot.SelectedChat!=null;
    automatic.IsEnabled=save.IsEnabled&&save.IsChecked==true;
    forget.IsEnabled=idle&&!preview&&store.Exists;
    clear.IsEnabled=idle&&!preview&&savedBot!="";
   };
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
   timer.Tick+=(s,e)=>refresh();
   Loaded+=(s,e)=>{refresh();timer.Start();};
   Unloaded+=(s,e)=>{timer.Stop();secret.Clear();};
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
      !preview&&jobs.IsChecked==true,!preview&&launch.IsChecked==true,
      !preview&&share.IsChecked==true?DiscordBot.BindChat():null);
     secret.Clear();
    }
    catch(ArgumentException){error.Text="請確認 Bot Token 及本機 Qwen 設定。";}
    catch(Exception){error.Text="請檢查 Sunday 權限、緊急停止狀態與本機模型位址。";}
    refresh();
   };
   stop.Click+=(s,e)=>{
    DiscordBot.Stop();
    if(!preview){
     try{var saved=store.Load();if(saved!=null){savedOwner=saved.Owner;savedBot=saved.Bot;}}
     catch(Exception){error.Text="無法讀取登入設定。";}
    }
    refresh();
   };
   forget.Click+=(s,e)=>{
    if(MessageBox.Show("移除已儲存的權杖及自動連線設定？私訊記憶會保留。","Sunday",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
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
     if(MessageBox.Show("清除 Bot "+bot+" 與帳號 "+id+" 的本機對話及指定記憶？","Sunday",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     store.SaveMemory(bot,id,new DiscordMemory(),CancellationToken.None);
     error.Text="已清除這組私訊的本機記憶。";
    }catch(Exception){error.Text="清除失敗，請檢查權限。";}
   };
  }
 }
}
