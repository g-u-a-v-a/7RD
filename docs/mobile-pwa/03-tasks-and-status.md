# Sunday 手機連線 03 · 任務與系統狀態

沿用 [01 配對與網路](01-api-audit-and-design.md)、[02 可見室與歷史](02-rooms-and-history.md)。手機連線仍預設關閉。配對裝置可讀全部可選室的目前任務與桌面狀態。只在自己的私人裝置配對。

## 來源與界線

- 每次在 Dispatcher 重新建立 MobileView，套用 02 的私人問答、唯讀管理、ChannelScope、唯一室 ID 與封存限制。只處理 PendingTaskId 對應的可見、完整、無 Discord completion 的工具訊息。由 ChatTaskService.Bound 呼叫 AutonomousTasks.Read 驗證任務和 ConversationId。未掃描 AutonomousTasks.History，未把 SundayRun 的單次推論、未綁定工作或舊計畫列入清單。
- 標題採首步類別。結果摘要只列「完成」且 Verified 的步驟類別，依序列出，超過 32 個 UTF-16 單位就退到完整項目加省略號。即使結果非常長，也不取用 Goal、Result、Error、Question、路徑、參數、證據、草稿或任何工具原文。室名沿用 02 同名消歧。室名與模型標籤另限 80 字、字母數字及少量標點，含斜線、常見憑證樣式等改用安全室名或「未顯示」。可能遮掉合法名稱，也無法辨識所有自然語言隱私。
- 建立時間取 AgentTask.Created。任務沒有 Updated 欄位，核對後僅取該筆 RecordPath 的檔案最後寫入時間作更新參考。檔案替換或還原會影響時間，與任務內容非原子快照。Bound 會沿用原有計畫驗證，可能檢查所選資料夾是否存在。沒有額外讀取檔案內容、執行步驟或修復資料。
- 生物鐘讀取 Schedule.Proactive.Last 的 Attempts、Seconds、Quiet 與既有 Limit、DailySeconds。Quiet 僅調整為組件內可讀。未喚醒、重算、扣額或改動排程。停用或跨日尚未更新時，最近快照可能與現在不同。

## 認證後的唯讀合約

|請求|回傳|
|---|---|
|GET /api/tasks|tasks 陣列、limited、unavailable。依 02 室序核對最多 24 筆候選，每室一筆。limited 表示仍有候選，unavailable 表示有候選無法核對。|
|POST /api/task|application/json 本文恰為 `{"id":"卡片識別碼"}`，回傳 task。可透過歷史取得上限外單張。無冪等鍵。|
|POST /api/history|保留 02 合約。當前綁定的工具任務佔位可附 card，點擊後再核對詳情。其他佔位保持桌面查看。|
|GET /api/status|online、ready、busy、model 沿用原來源。新增 attempts、attemptLimit、seconds、secondsLimit、quiet。無生物鐘快照時用量與安靜時段為 null。背景生成配額與聊天分開。|

卡片只有 id（室和任務 ID 組合摘要，沒有授權效力）、room（顯示名稱）、title、status、created、updated（UTC ISO 8601，更新時間可能為 null）、verified、total、failed（失敗步數）、summary。待核准顯示「等待批准」，標題固定「背景任務」，計數及摘要皆 null。其餘只接受排隊中、執行中、等待補充、完成、未完成、失敗、已停止、中斷，需確認後繼續。未完成可以含失敗步驟，保留原任務狀態。沒有任何任務寫入路由。

沿用 01 的 Bearer、固定 URL、同源、no-store 與錯誤格式。缺少或無效認證 401，本文格式錯誤 400、過大 413，私人問答／唯讀管理時任務要求 409 busy，無法服務 503。未知、過期、封存、跨室、無法核對的詳情同為 404 `{"error":"task"}`。清單失敗與空清單分開顯示。頁面進入、重新整理、恢復連線時讀取，不輪詢。卡片不存入 Web Storage 或 worker 快取。

## GUAVA 隔離驗收

```powershell
Set-Location 'C:\Users\user\Documents\ChatGPT\Sunday-pwa-api'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1
node .\Tests\MobileShell01.cjs
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Preview
```

每次在 TEMP 建立新目錄，僅執行 Mobile01.exe。合成偏好與任務寫在該次目錄，聊天在記憶體，模型、工具及執行儲存用假服務。只聽 127.0.0.1 隨機埠。不啟動正式 Host，勿執行建置產物 WhaleDesk.exe。只輸入合成文字。

1. 私人視窗開本次終端機顯示的網址，兩分鐘內輸入配對碼。主室留一段草稿，從選單開任務。確認執行中、完成（長摘要省略號）、等待批准（無進度與操作）、未完成（含失敗步驟）。
2. 第二個同名副室開「查看任務卡」，確認單張等待批准。回主室核對草稿。在 390、768、1024 CSS px 測橫直向、觸控、Tab、Enter、Esc、焦點、捲動與軟鍵盤。
3. 回任務清單。以下指令都在預覽終端機逐行輸入，按 Enter 後在頁面按重新整理。failed 顯示失敗，alternate 切換排隊中、等待補充、中斷與已停止，empty 模擬空清單，tasks 恢復初始四卡。
4. 系統狀態確認合成模型與用量。busy、quiet 分別模擬忙線和安靜時段，idle、day 還原。只切換合成訊號，未實作任何排程判定。
5. 兩頁分別用 offline 模擬 503，online 還原。另用瀏覽器開發工具離線，確認清空卡片並提示離線，回線後重讀。核對 worker 僅快取 02 五項外殼。空行 Enter 停止預覽，關閉私人視窗。
