using System;
using System.IO;
using System.Text;

namespace WhaleDesk {
 internal enum TraceEvent {
  gateway_ready, gateway_end, gateway_retry, gateway_reconnected, heartbeat_timeout,
  speech_revoked, task_binding, candidate_rejected, candidate_discarded, candidate_accepted, clock_deferred
 }
 internal enum TraceReason {
  none, heartbeat_timeout, reconnect_requested, invalid_session, socket_closed, rejected, network_error,
  setup_timeout, ready_timeout, protocol_error, permission_denied, stopped, channel_off, disposed,
  source_unbound, reconfigured, superseded, expired, cancelled, background_busy, identity_failed,
  generation_failed, backoff, probe_failed, wake_delay, input_failed, foreground_failed, gpu_failed, resources_failed,
  connection_replaced, connection_lost, binding_mismatch, verification_failed, review_disabled,
  unauthorized, source_bound, source_unknown, invalid_source, route_invalid, paused, cooldown,
  quota, quiet, occupied, duplicate, clock_disabled, clock_rejected, storage_error, disabled,
  interval, locked, chat, draft, model, jobs, recent_chat, fullscreen, shell_busy, recent_input,
  cpu, ram, gpu, diary_priority, diary_failed
 }
 // No free-form fields. Diagnostic I/O must never prevent cancellation or change a decision.
 internal static class ProactiveDiagnostics {
  internal static void Write(TraceEvent kind,TraceReason reason=TraceReason.none,long connection=0,int? idle=null){
   try{
    ChannelScope.DesktopWrite();
    lock(SecureFiles.Gate){
     var now=DateTime.UtcNow;
     var dir=SecureFiles.Area("Data/Diagnostics");
     Directory.CreateDirectory(dir);
     var entry=new{utc=now.ToString("o"),@event=kind.ToString(),reason=reason.ToString(),connection,idle_seconds=idle};
     File.AppendAllText(Path.Combine(dir,now.ToString("yyyy-MM-dd")+".jsonl"),
      SecureFiles.Json().Serialize(entry)+Environment.NewLine,new UTF8Encoding(false));
    }
   }catch{}
  }
  internal static string Label(TraceReason reason){
   switch(reason){
    case TraceReason.connection_replaced:return "連線已替換";
    case TraceReason.connection_lost:return "連線已失效";
    case TraceReason.binding_mismatch:return "綁定不一致";
    case TraceReason.verification_failed:return "綁定驗證失敗";
    case TraceReason.review_disabled:return "發言審核未啟用";
    case TraceReason.unauthorized:return "本次 Discord 發言未授權";
    case TraceReason.source_bound:return "任務來源已綁定";
    case TraceReason.source_unknown:return "任務來源綁定無法確認";
    case TraceReason.invalid_source:return "來源無效";
    case TraceReason.route_invalid:return "路線或授權失效";
    case TraceReason.paused:return "連續拒絕暫停";
    case TraceReason.cooldown:return "冷卻中";
    case TraceReason.quota:return "配額不足";
    case TraceReason.quiet:return "安靜時段";
    case TraceReason.occupied:return "已有候選";
    case TraceReason.duplicate:return "重複候選";
    case TraceReason.clock_disabled:return "生物鐘未啟用";
    case TraceReason.clock_rejected:return "生物鐘未接受";
    case TraceReason.storage_error:return "紀錄讀寫失敗";
    case TraceReason.disabled:return "功能未啟用";
    case TraceReason.interval:return "間隔未滿";
    default:return "—";
   }
  }
  internal static TraceReason Delay(string reason){
   switch(reason){
    case "螢幕鎖定或工作階段非使用中":return TraceReason.locked;
    case "正在聊天":return TraceReason.chat;
    case "正在編輯 Sunday 草稿":return TraceReason.draft;
    case "模型或工具正在使用":return TraceReason.model;
    case "背景任務排隊或執行中":return TraceReason.jobs;
    case "聊天結束未滿 3 分鐘":return TraceReason.recent_chat;
    case "前景全螢幕":return TraceReason.fullscreen;
    case "Windows 忙線、簡報或勿擾狀態":return TraceReason.shell_busy;
    case "最近 5 分鐘有輸入":return TraceReason.recent_input;
    case "CPU 忙線":return TraceReason.cpu;
    case "可用記憶體不足":return TraceReason.ram;
    case "GPU 忙線，等待降至 35%":return TraceReason.gpu;
    case "每日摘要優先":return TraceReason.diary_priority;
    case "摘要排程核對失敗":return TraceReason.diary_failed;
    case "輸入閒置偵測失敗":return TraceReason.input_failed;
    case "前景活動偵測失敗":case "前景視窗偵測失敗":return TraceReason.foreground_failed;
    case "GPU偵測失敗":return TraceReason.gpu_failed;
    case "CPU／RAM偵測失敗":return TraceReason.resources_failed;
    default:return TraceReason.probe_failed;
   }
  }
 }
}
