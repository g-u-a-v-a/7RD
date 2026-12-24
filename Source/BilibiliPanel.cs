using System;using System.IO;using System.Linq;using System.Diagnostics;using System.Threading;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using Microsoft.Win32;
namespace WhaleDesk {
 public class BilibiliPanel:SecurePanel {
  readonly Settings settings;readonly BiliService service=new BiliService();readonly TextBox address=EditBox(38),search=EditBox(35),question=EditBox(50),material=ReadBox("",180),answer=ReadBox("",200);readonly ListBox history=new ListBox{Height=80};BiliRecord current;
  public BilibiliPanel(Window owner,Settings config):base(owner,"Bilibili 影片理解","讀取指定影片的公開資訊與可用字幕，由本機 Sunday 分析。此版分析文字，未讀取影片畫面或音訊。"){
   settings=config;Body.Children.Add(PageLabel("B 站搜尋詞（在預設瀏覽器選片，再貼回完整影片網址）"));search.MaxLength=150;Body.Children.Add(search);Bar().Children.Add(ActionButton("開啟 Bilibili 搜尋",async t=>{if(String.IsNullOrWhiteSpace(search.Text))throw new IOException("請輸入搜尋詞。");CodexTasks.CheckSecrets(search.Text);await OpenBrowser("https://search.bilibili.com/all?keyword="+Uri.EscapeDataString(search.Text.Trim()),t);}));
   Body.Children.Add(PageLabel("影片完整網址、BV 或 av 編號（分 P 可在網址加 ?p=2）"));address.MaxLength=2500;Body.Children.Add(address);var fetch=Bar();fetch.Children.Add(ActionButton("讀取影片資料",async t=>{Status.Text="正在讀取公開資訊與字幕…";var loaded=await service.Fetch(address.Text,Work.Reviewer,t);current=loaded;Show();Refresh();Status.Text="來源已保存；24 小時內重用快取，紀錄會持續保留至你移除。";}));fetch.Children.Add(ActionButton("在瀏覽器觀看",async t=>{string url=BiliRequest.Parse(address.Text).Url;await OpenBrowser(url,t);}));
   fetch.Children.Add(ActionButton("匯入字幕",t=>{if(current==null)throw new IOException("請先讀取影片資料。");var picker=new OpenFileDialog{Title="選擇此影片的字幕（對應關係由你確認）",Filter="字幕|*.srt;*.vtt;*.json",CheckFileExists=true};if(picker.ShowDialog(owner)==true){BiliService.ImportSubtitles(current,picker.FileName);Show();Refresh();Status.Text="已匯入你選擇的字幕；尚未獨立驗證與影片相符。";}return Task.FromResult(0);}));

   Section("分析與提問");Body.Children.Add(PageLabel("來源資料與取得範圍"));Body.Children.Add(material);Body.Children.Add(PageLabel("想了解什麼（最多 400 字）"));question.MaxLength=400;question.Text="整理可確認的重點，附來源或字幕時間戳，並說明缺少的資料。";Body.Children.Add(question);
   Bar().Children.Add(ActionButton("交給 Sunday 分析",async t=>{if(current==null)throw new IOException("請先讀取影片。");var selected=current;string prompt=question.Text;Status.Text="本機 Qwen 分析中，可按停止…";answer.Text="";await service.Analyze(selected,settings,prompt,t);current=selected;Show();Status.Text="本機分析已保存；請對照原始來源核對。";}));Body.Children.Add(answer);

   Section("保存紀錄");Body.Children.Add(PageLabel("已保存影片（最多 60 筆）"));ToolPage.List(Body,history,"尚無紀錄。");history.SelectionChanged+=(s,e)=>{if(Active!=null)return;var selected=history.SelectedItem as BiliRecord;if(selected!=null){current=selected;Show();}};var saved=Bar();saved.Children.Add(ActionButton("重新整理紀錄",t=>{Refresh();return Task.FromResult(0);}));
   Danger("移除影片紀錄").Children.Add(ActionButton("移除所選紀錄",t=>{var selected=history.SelectedItem as BiliRecord;if(selected==null)throw new IOException("請先選擇紀錄。");BiliService.Remove(selected);if(current!=null&&current.Material.Url==selected.Material.Url){current=null;material.Text=answer.Text="";}Refresh();Status.Text="已移除本機影片紀錄；未操作 B 站內容。";return Task.FromResult(0);}));
   Body.Children.Add(PageLabel("字幕未取得時只整理簡介，不會猜測全片。匯入字幕保留來源名稱與指紋。遇到平台限制暫停讀取；不讀取瀏覽器 Cookie，不發留言、私訊、按讚或關注。",12));Refresh();
  }
  async Task OpenBrowser(string url,CancellationToken token){var review=new ActionReview("web","在一般瀏覽器開啟 Bilibili","使用 Windows 預設瀏覽器，可能沿用該瀏覽器登入狀態。Sunday 不讀取該瀏覽器的登入資料。",url,ActionOrigin.UserInterface);(await SafetyPolicy.Review(review,Work.Reviewer,token)).Consume(review);token.ThrowIfCancellationRequested();Process.Start(new ProcessStartInfo(url){UseShellExecute=true});Status.Text="已開啟瀏覽器；觀看行為不等於 Sunday 已讀取影片。";}
  void Show(){address.Text=current.Material.Url;material.Text=BiliService.Evidence(current)+"\n資料 SHA256："+current.Hash;answer.Text=String.IsNullOrEmpty(current.Analysis)?"尚未分析。":current.Analysis+"\n\n來源："+current.Material.Url+"\n資料 SHA256："+current.Hash;}
  void Refresh(){history.ItemsSource=BiliService.List();}
 }
}
