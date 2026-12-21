# S2 聊天室儲存 v1

本階段只將 Source/ChatRoomStore.cs 編入建置。正式 Conversation 沒有呼叫此 API。建構時必須指定專用目錄，沒有正式路徑或舊資料回退。測試與預覽只使用每次新建的 %TEMP%\SundayRooms-<GUID>\fixture，離開後保留加密測試檔。

## 格式與讀寫

- 所有 .bin 都是 DPAPI CurrentUser 保護的 UTF-8 JSON。額外熵為 Sunday.Rooms/ 加檔名，避免誤換房間或段。檔名仍可看出室 ID、段起點與數量。相同 Windows 使用者下的程序仍可能解密。沒有防止整份舊快照回放的機制。
- rooms.bin 含 Version=1 與 Rooms 陣列，只有 Id、Name、Archived 及衍生 IsMain。第一筆必為 Guid.Empty，主室固定。副室以 GUID 識別，重名不合併。每次列室只解密目錄，成本隨室數增加。
- <室ID的32位十六進位字串>.tail.bin 是可追加段兼索引，含 Version=1、First 與 Items。最新序號為 First + Items.Count − 1。訊息包含 Id（GUID）、Sequence（每室從 1 起）、Source（1 桌面使用者、2 桌面助手）、UtcTicks（UTC DateTime ticks）及原文 Text。序號決定順序。
- v1 每段 64 則，第 65 則進新段。已滿段以 <室ID>.<First>.bin 固定保存。查序號 s 的起點為 s − ((s − 1) mod 64)。查詢只開該室尾段與命中的舊段。Range 含兩端，超出尾端截斷，結果按序號遞增。大範圍會具體化整份結果，呼叫端應分頁。
- 同目錄 store.lock 排他開啟，忙碌時回報 IOException。加密後才寫同目錄唯一暫存檔，Flush(true) 後以 Move 新建或 Replace 替換。一般追加只改尾段。換段先建立唯讀歷史副本，再替換尾段作為提交點。中斷後若歷史副本已存在，重試須驗證內容完全一致。建立房間先建空尾段再發布目錄。中斷可能留下未列入目錄的空段或加密暫存檔，沒有自動清理。首次初始化只容許重用通過驗證的空主室。
- 受影響的讀取若缺檔、解密失敗、版本未知或序號異常，擲出 InvalidDataException，僅帶檔案識別，不附原文或反序列化例外。保留原檔，沒有重建或跳過壞段的回退。未觸及的舊段不主動掃描，損壞到讀取該範圍才會發現。尾段受損會阻止該室查詢與追加。保留現場交人工處理。

## 後續交界與待確認值

S3 可用 ListRooms(false/true) 分列正常及封存，Create、Rename、Archive(id, true/false) 管理副室。主室不改名、不封存，無刪除 API。暫定封存可讀、可改名、禁止追加，名稱去首尾空白且輸入上限 128 個 UTF-16 單位。訊息不得為空字串，上限 32,768 個 UTF-16 單位，過長拒絕、不截斷。這些值與每段 64 則待 Master 確認。調整段長須另開版本並保留 v1 讀法，段界不約束未來摘要。

呼叫端須提供可信來源與私人模式旗標，私人模式 A 不應呼叫建室、改名或其他持久化操作。Append 在任何 I/O 前拒絕私人模式 A、Discord 與未知來源。儲存層無法辨識被錯標為一般桌面訊息的文字。沒有摘要、日記、長期記憶、Discord 私訊記憶或其他衍生寫入。

S4 另行設計舊 ID、時間、來源對照與可重入遷移，不能直接把匯入時間當原時間。S5 可用 Recent(id, n) 和 Range(id, first, last) 回溯，跨室不共用查詢。未實作遷移、預算或摘要。

## 驗證

從 worktree 執行 Tests\Run-ChatRoomsS2.ps1。無參數跑合成測試，-Stress 跑一萬次逐則追加、重開、查詢及讀段計數。記憶體為 GC.GetTotalMemory 前後差，查詢前強制回收，非峰值或程序工作集。中斷測試在暫存檔落盤後、尾段替換前注入 IOException，未測實體斷電。

-Preview 開啟獨立命令列，僅用合成資料。依序輸入下列指令，確認兩室各從 1 起，主室封存被拒，副室恢復後保留原文，填入後第一室共 66 則分兩段，第二室仍為一則。每室只顯示最近三則。

    new Alpha
    new Beta
    add 1 One
    add 2 Two
    archive 0
    archive 1
    restore 1
    rename 2 Bravo
    fill 1
    quit
