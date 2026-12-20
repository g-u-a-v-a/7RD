using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WhaleDesk {
 public static class RuntimePanel {
  public static string StateName(string state){switch(state){case "submitted":return "已交付背景任務";case "awaiting_review":return "等待內容核對";case "connecting":return "連接執行引擎中";case "queued":return "準備中";case "planning":return "模型判斷中";case "executing":return "工具執行中";case "verifying":return "結果驗證中";case "needs_input":return "等待補充或確認";case "completed":return "完成";case "unverified":return "已送出，視窗尚未確認";case "failed":return "失敗";case "cancelled":return "已停止";case "interrupted":return "工作階段中斷";case "incomplete":return "尚未完成";default:return state;}}
  public static void Show(Window owner,string id){
   Guid parsed;if(!Guid.TryParseExact(id,"N",out parsed))throw new IOException("任務識別碼無效。");
   var run=SecureFiles.Load<SundayRun>(Path.Combine(LocalSundayRunStore.Folder,id+".json"),128*1024);
   if(run==null||run.Id!=id)throw new IOException("無法核對任務紀錄。");
   var text=new StringBuilder();text.AppendLine("狀態："+StateName(run.State));text.AppendLine(run.Notice);text.AppendLine();text.AppendLine("執行引擎："+(run.Engine=="codex"?"Codex（可選）":run.Engine=="autonomous"?"Sunday 自主任務（本機規劃）":"本機"));text.AppendLine("模型："+run.Model);if(!String.IsNullOrEmpty(run.ExecutorTaskId))text.AppendLine("引擎任務："+run.ExecutorTaskId);text.AppendLine("任務："+run.Id);if(!String.IsNullOrEmpty(run.ContinuesRunId))text.AppendLine("接續任務："+run.ContinuesRunId);text.AppendLine((run.Engine=="codex"?"委派次數：":"工具步驟：")+run.Steps);text.AppendLine();
   foreach(var e in run.Events)text.AppendLine(e.Sequence+". "+e.AtUtc.ToLocalTime().ToString("HH:mm:ss")+"  "+StateName(e.State)+(String.IsNullOrEmpty(e.Tool)?"":"  · "+e.Tool)+(String.IsNullOrEmpty(e.Evidence)?"":"  · "+EvidenceName(e.Evidence)));
   text.AppendLine();text.AppendLine(run.Engine=="codex"?"完成代表已核對本次 Codex 回合及檔案完整性；不代表程式一定正確。實際測試與限制請查看回答，結果不會自動匯入。":"完成代表這次任務的工具結果已回報；程式啟動另外核對視窗。中斷任務不會自動重做。");
   var box=new TextBox{Text=text.ToString(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(18),Background=Brushes.Transparent,Foreground=Brushes.White,BorderThickness=new Thickness(0)};
   new Window{Title="7RD // SUNDAY · 任務紀錄",Width=570,Height=540,Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=(Brush)new BrushConverter().ConvertFromString("#1B1E33"),Content=box}.ShowDialog();
  }
  static string EvidenceName(string state){switch(state){case "autonomy_verified":return "各步驟執行證據已核對";case "project_file":return "報告內容已核對";case "organized_files":return "搬移結果已核對";case "python_run":return "程式結束及輸出檔已核對";case "model_answer":return "模型回答已產生（內容仍需判斷）";case "knowledge_hits":return "知識庫來源已取得";case "file_matches":return "檔案位置已核對";case "web_sources":return "網頁來源已保存";case "empty_folder":return "沒有可整理檔案";case "codex_result_verified":return "已核對回合及結果檔案";case "window_observed":return "觀察到視窗";case "process_observed":return "觀察到程序，視窗未確認";case "exited":return "程序已退出或轉交";case "identity_changed":return "原程序已退出";case "unavailable":return "無法讀取程序狀態";default:return "Windows 已接受請求";}}
 }
}
