# Sunday 桌面聊天資料邊界（S0 基準，S1 強制）

本規格依 D1–D32 與加嚴修正。S0 只建立測試及規格。桌面以單一主室、獨立副室為後續方向，目前仍使用既有 Conversation。S2 以後才能做新格式、遷移及聊天室介面。

**D13 修訂優先於原案。首次回填及日常聊天摘要一律先產生候選，經使用者確認才可生效。** 只有合成品質門檻達標且真人抽查通過後，才可另行提供預設關閉的自動生效開關。重生不得取代人工版。本規格不改日記摘要的既有狀態。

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
