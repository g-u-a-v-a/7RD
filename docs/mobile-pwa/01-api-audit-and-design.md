# Sunday 手機連線 01

基準 752741c5。這一片是桌面使用者授權的單裝置文字通道。手機具有讀取所有可選室名稱、向各室發問及取得該輪答案的權限。答案可能引用該室脈絡與已允許的共享記憶，僅可配對自己的受信任瀏覽器。

## 唯讀盤點（路徑相對於 Source）

|範圍|既有邊界與限制|HTTP 取捨|
|---|---|---|
|桌面選室|DesktopSessions.cs 的 DesktopSessions.Chats、Name、Archived 與 Core.cs 的 Conversation、Storage.LoadChats。主室為零 GUID，重複或損毀時已有保護。副室預設標題可能源自首句。|包裝記憶體中的清單，排除封存與無效識別碼。只給 ID、顯示名稱、主室旗標。送出時重驗，不切換桌面聊天室。|
|聊天|App.cs 的 ChatWindow.Send 綁定輸入框、附件、通知與目前室，不能直接模擬點擊。SundayRuntime.cs 的 SundayRuntime.Run 已接受指定 Conversation、取消權杖及事件，LocalSundayRunStore 保存同一份聊天與執行紀錄。SundayProviders.cs 的 LocalSundayModel 走 Core.cs 的 LocalClient、ContextBuilder。|新增 Dispatcher 轉接與純文字呼叫，沿用同一個 runtime、互斥、前景優先、停止、模型及記憶觀察。禁止提出工具，不代按確認、不帶附件或 Discord completion。只回該次完成的 assistant 純文字。|
|分室與私人資料|ChatRoomsWindow.cs 的 Append 及 ChatRoomStore.cs 的 Append 只記錄，不會執行聊天。ChatRoomContext.cs 的 RoomContextBuilder 排除私人模式 A 和非桌面來源。DesktopRecall.cs 的 DesktopRecall.Context 依 GUID 過濾並套用預算。SecureFiles.cs 的 ChannelScope 隔離 DM、私人問答與持久化。|不用分段儲存當第二套對話。私人問答期間拒送，無日記或 Discord 路由，不變更授權範圍。|
|任務與進度|ChatTasks.cs 的 ChatTaskService.Bound 核對 PendingTaskId、ConversationId 與工具訊息，Count、IsRunning、Changed 提供佇列資訊。AutonomousTasks.cs 的 AutonomousTasks.Read 及 SundayRuntime.cs 的 SundayRun 是不同層級的紀錄。|只用忙線訊號。後續 GET /api/rooms/{id}/task 需先核對 Bound，只回 status、步驟進度與是否需輸入，不回路徑、工具輸出或跨室 ID。禁止從手機推進任務。|
|記憶與摘要|AutoMemory.cs 的 AutoMemoryService、MemoryStore 與 DesktopRecall.cs 的 ExtractDesktop、DesktopHistory 各有來源。ChatRoomMemory.cs 的 RecallReader、DecideRecall 區分候選、確認、拒絕與取代。ChatRoomSummary.cs 的 Review 另有版本。|後續 GET /api/rooms/{id}/candidates 需依來源與室過濾，POST …/candidates/{version}/decision 需核對範圍、版本和明確確認，衝突回 409。摘要另審，不自動生效。|
|狀態|App.cs 的 ChatWindow.ScheduleActivity、ready、host.Settings.Model 及 Core.cs 的 LocalClient.ModelBusy。IdlePolicy.cs、ChatRoomSchedule.cs、ProactiveClockPolicy.cs 的忙線退避與配額各管各自背景工作。|讀快照，不喚醒或探測模型，不把背景配額當作聊天配額，不改排程。online 表示桌面 API 回應，ready 是桌面最近狀態。|

## 同源合約

|方法與路徑|輸入|成功 JSON|
|---|---|---|
|POST /api/pair|{"code":"八位數字"}|{"token":"…"}|
|GET /api/status|無|{"online":true,"ready":true,"model":"…","busy":false}|
|GET /api/rooms|無|{"rooms":[{"id":"…","name":"…","main":true}]}|
|POST /api/messages|{"room":"…","text":"…"}，另帶 Idempotency-Key（32 位小寫十六進位）|{"reply":"…"}|

僅外殼 GET 與配對免 Bearer 驗證。其餘帶 Authorization: Bearer <token>。POST 限 application/json、UTF-8、明確長度、8 KiB，文字去前後空白後 1–1000 個 UTF-16 單位。拒絕未知或重複欄位、查詢字串、跨來源與分塊上傳。不啟用 CORS。錯誤如 {"error":"busy"}，400 格式、401 認證、403 來源、404 路由或房間、409 忙線或鍵衝突、413 超限、429 容量、503 無法完成。失敗不表示桌面沒有留下使用者訊息。

同步等候一輪，沿用桌面四分鐘期限。相同鍵與內容共用該輪結果，含失敗，換內容拒絕。每次啟用最多 256 鍵，滿額拒絕新鍵，避免淘汰後重送。網路中斷不自動重送。關閉或重啟後鍵失效，先核對桌面紀錄。

## 配對與網路

系統匣明確啟用連線，預設關閉。僅 127.0.0.1:17871，獨占 TCP，固定 HTTP/1.1 路徑、Host 與 Origin。桌面顯示一次性亂數碼，兩分鐘、五次。成功後以密碼學亂數換發 256 位元 token。桌面以 DPAPI 加密保存 SHA-256 摘要與配對時間，固定長度逐位元組比對。重啟沿用原配對的 30 天期限，詳見 [05](05-serve-and-pairing.md)。系統匣關閉撤銷，再啟用重新配對即可輪替。瀏覽器以同源 localStorage 保留憑證自動連線，401 清除。避免共用瀏覽器，信任本機帳號與該埠，防範本機其他程式冒用。無 URL 憑證、請求日誌或 API 快取。

loopback 可供同機安全上下文測試。手機的 localhost 指手機自己。Tailscale IP 純 HTTP 不保證安全上下文，無法假設能註冊 service worker 或安裝。後續由 Master 授權後才規劃 Tailscale Serve HTTPS → 此 loopback，限制 tailnet 存取及固定 HTTPS 主機與 Origin，核對代理 Host、轉送標頭及逾時後才開放。此版只接受本機來源，未啟用代理、Funnel、憑證或防火牆。安裝及全螢幕依瀏覽器支援，圖示是中性佔位，待 Master 選定。

下一片先驗真機 HTTPS、斷線恢復與撤銷，再做唯讀任務卡、候選審核。設定、通知、上傳、語音、Discord 入口及舊安卓專屬支援另議。

## 隔離驗收

在 GUAVA 的 PowerShell 執行。第一行測試指令執行 HTTP 整合檢查，第二行用 Node 內建模組啟動並關閉一次合成預覽，第三行讓人操作。

```powershell
Set-Location 'C:\Users\user\Documents\ChatGPT\Sunday-pwa-api'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1
node .\Tests\MobileShell01.cjs
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Preview
```

每次在 TEMP 新建目錄，建置後只執行 Mobile01.exe。它沒有建立 Host、讀取正式設定或啟動桌面程式。合成服務使用兩個記憶體內的 Conversation，同一個 MobileTurn 與 SundayRuntime，替換模型、工具和儲存。無真實 WPF 操作或對外傳送。預覽不應輸入私人資料。

1. 用同機私人瀏覽視窗開啟終端機列出的 127.0.0.1 隨機埠網址。兩分鐘內輸入本次八位碼，核對「合成測試 · 無模型」。
2. 依序選測試主室、合成副室，各送一句合成文字，確認回覆標示的室別。重整頁面，確認自動連線。副室只列自訂名稱或短碼，正式轉接不回傳從首句產生的標題。
3. 用響應式檢視測手機與平板，檢查 manifest、service worker、Cache Storage。快取只應有 /、app.js、app.css、icon.svg 和 manifest.webmanifest。用瀏覽器離線模擬確認無成功假象。
4. 在啟動預覽的終端機按 Enter 停止，再按重新連線應失敗。每次重新啟動都是獨立配對，結束後關閉私人視窗。

Node 檢查以模擬 DOM 和 worker 事件跑內嵌 JS，不能證明實體瀏覽器安裝、排版、WPF 系統匣或真模型運作。測試與正式產物分離，勿從暫存目錄啟動 WhaleDesk.exe。
