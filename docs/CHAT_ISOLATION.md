# Sunday 桌面聊天資料邊界（S0 基準，S1 強制）

本規格依 D1–D32 與加嚴修正。S0 只建立測試及規格。桌面以單一主室、獨立副室為後續方向，目前仍使用既有 Conversation。S2 以後才能做新格式、遷移及聊天室介面。

**D13 修訂優先於原案。首次回填及日常聊天摘要一律先產生候選，經使用者確認才可生效。** 只有合成品質門檻達標且真人抽查通過後，才可另行提供預設關閉的自動生效開關。重生不得取代人工版。本規格不改日記摘要的既有狀態。

現況（`810193a`）：上述開關仍是構想。S6 自動生成的摘要只列為候選，S5 只讀取已確認版本。人工修正並確認可建立已確認版本。S7 隔離排程同樣只產生候選。見 `Source/ChatRoomSummary.cs:62、78、101–119` 與 [S7 規格](CHAT_ROOMS_S7.md)。

## 來源矩陣

依 Source 目錄程式盤點。只允許表內用途，其餘跨層讀寫預設拒絕。DM 指 Discord 私訊，A 指一次性的日記引用問答。模型輸出延續來源限制。任何背景資料均不能授權工具。

|來源與實際入口|允許讀取／寫入|禁止的出口或副作用|
|---|---|---|
|App.cs、SundayRuntime.cs、Core.cs 的一般聊天|Storage.Save 寫 Chats，ContextBuilder.Recent 取同對話完整問答，SundayProviders.cs 處理本次工具|其他室、DM、A 回寫。未完成回答不當成完整輪|
|日後聊天摘要（尚無實作）|本室合格原文→待確認版本→使用者確認→本室背景|跨室、DM、A、敏感與拒絕記憶來源、直接更新偏好|
|FileIndex.cs 的 MemoryNotes|使用者編輯 memory.json，桌面 Context 或 A 可按既有權限讀|DM、A 寫回、自動覆寫|
|AutoMemory.cs 的 MemoryStore|auto-memory.json 既有 Facts、Seen、Pending，MemoryPanel.cs 編修，明確保存可撤銷|DM、A、候選未確認即生效或取代原記憶；S1 暫停自動直接寫入及舊工作消費|
|ExperienceMemory.cs|一般操作結果寫 experiences.json，按條件提供桌面背景|DM、A、新摘要推斷操作結果|
|LocalTools.cs 的 AppAliasStore|明確程式對照寫 app-aliases.json，桌面查詢|DM、A、從摘要建立別名|
|DiaryStore.cs|手動輸入與驗證完成的任務→Data/Diary 每日 DPAPI|一般聊天自動收入、DM、A 問答回寫|
|DiarySummaryStore.cs、DiaryAutomatic.cs、DiaryReference.cs|日記事件→獨立日記摘要；已確認且版本相符才可選取；既有明確啟用之桌面主動搭話仍需閘門|一般聊天自動讀取、DM、A 反向建立日記事件或摘要|
|DiaryQuestion.cs、DiaryQuestionWindow.cs|A 僅讀已選項、合格近期原文和背景；一次性本機請求 store=false→本視窗顯示；取消、切換、關閉清除|問題、引用副本、回答及改寫不得送一般聊天、摘要、記憶、日記、索引、快取、佇列、工具、任務、經驗、別名、發言、日誌、備份或 DM|
|DiscordStore.cs、DiscordBot.cs|依安裝位置及 Bot/使用者區分 DPAPI；DM 自有六輪與指定筆記→DM 模型及回覆；停用持久化僅限連線|讀桌面背景、聊天、摘要、日記，寫桌面聊天、草稿、Observe 或透過舊 ChatId 取得能力|
|DiscordTasks.cs、DiscordConversation.cs、DiscordSpeech.cs|另行授權之結構化任務狀態，限固定欄位與允許狀態；非內容的識別只可用有效識別碼|目標、標題、自由文字結果、聊天與日記、偏好、模型重述、跨室內容；不可把陪聊或工具權限當同步授權|
|SpeechGate.cs、SpeechDelivery.cs、SafetyPolicy.cs|指定路由、工作階段、來源有效及配額檢查，逐次批准、逾時撤銷，稽核只記必要狀態|A、未批准發言、沿用舊批准、將桌面發言轉 DM|
|AutoMemory.cs、DiarySchedule.cs、ProactiveClock.cs、SundayRuntime.cs|各自工作狀態與取消，RuntimeTasks 僅一般執行；共用推論執行槽不共享正文|A 進佇列或任務紀錄；DM 進桌面記憶工作；排程恢復舊同步|
|FileIndex.cs、KnowledgeStore.cs|file-index.json 收檔名與屬性，Knowledge/index.json 收明確匯入文件|自動索引 A、DM 或從聊天衍生私人搜尋快取；未發現桌面全文聊天索引|
|Core.cs、SecureFiles.cs、視窗暫存|儲存時 .tmp、.bak 繼承原層級限制；A 顯示限本視窗生命週期|不得建立 A 落地快取、歷史或重試副本|
|BackupService.cs|安裝目錄快照含既有檔案及清單，排除 Recovery、SandboxRuns；DM 正常位於 LocalApplicationData 外部|A 新增資料、DM 搬入桌面；備份不是隔離機制，明文會原樣進 ZIP|
|App.cs、SafetyPolicy.cs|error.log、startup.log、Data/Audit 記必要診斷；私密路徑攔截錯誤只給固定提示|私人內容、模型輸入、例外夾帶正文、憑證；禁止讓 A 例外流入全域未處理例外記錄|

## 基準缺口與歷史演練

S0 確認舊 DiscordPanel.cs 可綁定，DiscordDesktop.cs 讀桌面並寫 Source=discord，另以同 Id 交給 Observe。AutoMemory.cs 的 Put 依 Key 取代，背景 Apply 可生效。S1 必須切斷這些能力。舊檔不清除、不搬移。經授權的未來預演先按 Conversation.Id 與 Message.Id 對照明確 Source=discord，再對照 MemoryFact.ConversationId/SourceId 與 MemoryJob.ConversationId/Id。缺值、重複、草稿或無法溯源的副本列未知，不用正文推測。歷史污染不因停止同步自動消失。

## 測試界線

Tests/Run-ChatIsolation.ps1 使用每次全新隔離目錄及合成資料。驗證請求邊界、投遞、持久化、正常解密後的資料及 ZIP。使用不同室、不同層標記與已知語意變體作負控制，搭配檔案不變與禁止呼叫檢查。不能據此推論任意語意皆可被字串掃描辨識。測試不連線 Discord 或真實模型，不讀正式資料。

## S1 實作與回復

* DiscordPanel 已移除同步選項。自動恢復連線忽略 ChatId，舊入口不授予能力。DiscordBot.Answer 只組裝私訊歷史、指定記憶及本次輸入。DiscordDesktop 保留簽章以拒絕舊呼叫。既有個別授權的工具與任務控制指令沒有新增權限。舊綁定仍可使日記引用或發言驗證保守拒絕，不能取得內容。
* 完成通知檢查工作／執行識別、完成狀態、工作階段與授權，僅送出執行識別及固定完成狀態。進度查詢僅含識別、白名單狀態、驗證計數及必要停止指令。主動搭話走原有生物鐘、頻率、發言批准及撤銷流程，Discord 候選只保留固定「桌面任務已完成」，不可改為自由文字。正式傳送端也拒絕舊預覽的任意文句。
* SecureFiles.cs 的 ChannelScope 隨非同步工作傳遞。A 的模型及顯示回呼禁止寫入，私訊處理禁止桌面聊天與記憶存取。這是應用程式內的第二層防護。主要防線仍是 A 的獨立資料流。日後新增儲存、索引、追蹤或快取入口都要套用相同檢查，禁止繞過閘門直接寫檔或傳送。例外對外只傳固定訊息。既有日記原件及已確認的摘要仍可依原規則保存，不能保存這次引用的副本。
* 自動記憶的計時器與擷取工作已停用，舊 Pending 凍結，Apply 一律拒絕。一般桌面使用者可輸入「記住：內容」或「請記住：內容」，一次一行，內容最多 180 字，通過敏感與引用檢查才會新增。auto-memory.json 新增 Explicit 與 SuppressContext 欄位，既有 Facts 保留。從記憶頁刪除所選項目可撤銷指定記憶，手動筆記可留空儲存。兩者均不移除聊天原文。此版沒有 S8 的候選審核及衝突合併。
* 關閉「使用既有背景記憶並允許明確記住」仍會提供手動筆記。勾選「聊天停止使用所有長期記憶」後，聊天不注入筆記、背景、操作經驗與程式別名。獨立工具的功能設定與任務權限維持原規則。取消勾選可恢復既有背景，不能啟用自動擷取或解除通道隔離。
* 發現問題時先停用背景記憶、關閉單次提問或中斷 Discord。回復須使用保留 S1 通道防護的修正版，先在隔離副本驗證。禁止直接以 S0 或舊版開啟新版資料，舊程式可能忽略新增欄位、重跑舊工作或恢復雙向同步。若要回復記憶檔，先保存目前版，再由使用者明確指定已驗證備份與回復範圍，避免覆蓋新增或已撤銷的條目。停用一般開關不會回復舊綁定或容許 A 寫入。

## 隔離預覽

從專案目錄執行 `Tests\Run-ChatIsolation.ps1` 跑測試，加 `-Preview` 開啟獨立 WPF 視窗。兩者都將建置結果及資料放在全新暫存目錄。假私訊僅使用回送介面的臨時連接埠、合成回覆與記憶體內收件匣。預覽不連線正式模型、Gateway 或真實帳戶，不呼叫批准或消耗發言配額。

1. 按「嘗試舊綁定」，應拒絕建立草稿且桌面檔案不變。
2. 按「模擬 7 輪」，應只見第 2 到 7 輪。按「!記住」及「!記憶」，再按「!清除」確認指定筆記仍在，按「!忘記」後兩者皆空。
3. 按「模擬單次提問並檢查」，應只出現檢查結果。檢查會向禁止的寫入入口提供合成改寫，要求拒絕且資料樹不變。
4. 按「嘗試自動取代人工記憶」，人工記憶與凍結工作維持。按「記住」再按「撤銷明確新增」，確認新增筆數回到零。
5. 關閉即結束。需要重置時重新啟動預覽，每次使用不同隔離目錄。
