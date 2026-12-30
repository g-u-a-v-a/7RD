# Sunday 規則體檢｜2026-12-26

**先修正會引導錯誤操作的文件。** README 仍引導桌面同步，記憶設計仍描述自動取代，Codex 面板及兩個實機案例仍偏好舊 ID。八組使用者硬規則可並存。沒有刪除安全條款或整份檔案的理由。

基準為 `audit/rules-checkup-20261226` 的 `ed7d1d8`，與當時 main 相同。這是原始碼靜態檢查，未判定正式環境狀態。共 228 個檔案來源，保留 217、精簡 2、改寫 9、刪除 0。下列 10 組衝突含適用範圍與歷史版本歧義，過期配置 3 處屬同一選模問題，兩種數字不能相加。

## 一、範圍與判準

- 本次要求是裁決依據，不另算檔案。先守安全、權限及明確授權，再依使用者當前指令與專案硬約束處理。技能只在任務適用時補充方法。文件記載的核准僅對原次操作有效。程式可證明基準行為，不能自行定義使用者意圖。
- 遞迴含隱藏檔查找，本樹無 AGENTS.md、AGENTS.override.md、CLAUDE.md、.cursorrules、Cursor 規則、Copilot 指令或專案 SKILL.md。原區未追蹤約定僅唯讀摘要，未假定其他 worktree 會繼承。全域沒有看到 AGENTS.override.md。
- 盤點根目錄、Runtime 說明、docs 全部 38 份（含 3 份結果索引）、56 支 PowerShell、Source 與 Tests 共 215 份 C# 的規則關鍵字與相關段落，另查手機與 Python 文字程式。附錄只計列入判斷的來源，排除純實作、第三方授權、素材與無關測試。測試結果檔僅列用途，不重算驗收。以唯一路徑計，跨議題不重複；本報告不自計。
- 安全或業務判斷優先於縮短文字。可由解析器驗證的 JSON、欄位、引用、驗收輸出、人工同意、撤銷及隔離順序都要留。只有重複語句、無條件照表操作或失效現況需要縮減。未見全域要求每次操作都問、第一版即停或威嚇措辭。未以模型名稱推論工具、模式或原生能力。

## 二、衝突與裁決

|編號|來源及相左內容|建議裁決與理由|
|---|---|---|
|C1 高|README.md 37、49–59、docs/ROADMAP.md 64 說可選桌面同步。docs/CHAT_ISOLATION.md 41、Source/DiscordDesktop.cs 11–20、Source/DiscordBot.cs 67、158、534 拒絕綁定。|持續停用。移出更新指令和綁定教學，避免把舊版換檔當成功能啟用。指定私訊、獨立記憶、另授權的固定狀態通知仍分開管理。|
|C2 高|docs/MEMORY_DESIGN.md 25、100–104 和 docs/ARCHITECTURE.md 201 容易讓人以為背景仍按 key 覆寫。Source/AutoMemory.cs 86–105、Tests/MemoryTests.cs 39 已拒絕 Apply。|舊 Pending 凍結，S1 僅明確記住。Source/ChatRoomMemory.cs 162、203 的 S8 擷取只建候選，人工同題衝突也列候選。保留舊資料與人工版。|
|C3 高|docs/CHAT_ISOLATION.md 5 提到未來自動生效開關。docs/CHAT_ROOMS_S6.md、S7 規格 docs/CHAT_ROOMS_S7.md、Source/ChatRoomSummary.cs 62、78、101–119 限制讀取。|未來構想不授權。首次回填、日常及排程生成均待確認，只有 Confirmed 可讀。人工修正後確認是一個明確動作，重生不得蓋人工版。|
|C4|docs/MEMORY_DESIGN.md 137 說關閉仍傳筆記，docs/PROJECT_STATUS.md 285 說停用長期記憶時不加入。Source/AutoMemory.cs 126–133 有兩層判斷。|區分 Enabled 與 SuppressContext。前者關閉可能留下人工筆記，後者或唯讀錯誤會清空此背景。避免承諾單一開關涵蓋全部。|
|C5|docs/MEMORY_DESIGN.md 230 稱日記不供模型讀取。docs/DIARY_QUESTION_1B3B.md、Source/DiaryQuestion.cs 51 支援單次提問。|保留使用者指定的單次本機問答與獨立每日摘要，禁止延伸至一般上下文或 Discord。D13 明確區分日記與聊天室摘要。|
|C6|docs/SYSTEM_PROMPT.md 21、34、53 的主提示及分類入口快照落後 Source/Core.cs 47–48、Source/AutoMemory.cs 105、150。|以實際入口及測試為準。分類模板存在不代表會執行，舊全文標日期，保留身分、時間、工具及未完成狀態約束。|
|C7|docs/CHAT_ROOMS_S5.md、docs/CHAT_ROOMS_S6.md、docs/CHAT_ROOMS_S7.md 首段記錄當時未接線或待驗收。Build.ps1 25 已列 Context、Summary、RoomQwen，docs/PROJECT_STATUS.md 7–18 後續有驗收。|分列編譯、入口、真人驗收、部署。S7 排程未列於該編譯清單，S8 桌面接線不證明已部署。歷史原文保留。|
|C8|docs/ROADMAP.md 197–202 要每階段真實 UI 及五份文件同步，docs/ARCHITECTURE.md 229 也要求廣泛更新，與 ~/.codex/AGENTS.md 依風險驗證及本次單檔限制抵觸。|依交付物選入口與受影響文件，保留相容、復原及未驗證清單。純報告不觸發實機。|
|C9|原區 C:/Users/user/Documents/ChatGPT/Sunday/AGENTS.md 要求雲端逐次審核，Source/CodexTasks.cs 20–22、44–47 有宿主審核與內層 approvalPolicy=never。|區分每次委派與每個子命令。保留送出前審核、附件範圍和沙箱，不把內層設定套到全域。若逐次指每條命令，問用戶，現有證據不足以保證。|
|C10|~/.codex/config.toml 的模型與 Source/CodexPanel.cs 29、Tests/AutonomyCodexLive.cs 4、Tests/SundayTaskEngineLive.cs 15 的偏好不同。|全域與 Sunday 子工作階段可能有不同用途。先確認選模策略，勿硬換另一個版本或把測試結果當成全域模型實測。|

## 三、其餘硬規則與提示詞診斷

- **新功能預設關閉**　包括新增開關與舊檔缺欄位。docs/CHAT_ROOMS_S7.md 7、Source/ChatRoomSchedule.cs 135、docs/mobile-pwa/05-serve-and-pairing.md 9、docs/CONVERSATION_4B.md 36 為例。既有 Source/Core.cs 19 的模型啟動與本機工具、AutoMemory.cs 28 的 Enabled 不可一律翻轉，避免破壞相容。曾由使用者啟用後恢復有別於首次預設。
- **記憶與通道**　按 C1–C5。docs/CHAT_ROOMS_S8.md 8–16、40 與 docs/MONDAY_SEEDS.md 限制匯入、來源、撤銷與跨室晉升。副室預設僅本室，手機依 docs/mobile-pwa/04-memory-candidates.md 8、25 逐筆審核，不批次批准、不離線補送。私訊發言依 docs/SPEECH_GATE_3B.md 另授權，不恢復聊天同步。
- **人工作主**　合併、推送、部署分別由使用者決定，提交不含這三項。原區五項保護為 `Source/CodexPanel.cs`、`Tests/AutonomyCodexLive.cs`、`Tests/SundayTaskEngineLive.cs`、`.codex-attachments/`、`AGENTS.md`。不讀前三項原區版本或附件，不搬移、不複製、不暫存。C10 只指本分支基準。未查其他 worktree。
- **命名**　README.md 3、docs/PROJECT_STATUS.md 3 與 docs/ui-redesign/01-audit-and-design-language.md 114 支持 7RD 為系統、Sunday 為助手、7RD // SUNDAY 為介面字標。7WD 分層保留，未找到足以定義其用途的本樹文字，問用戶。WhaleDesk.exe 等相容名稱勿批次改名。
- **提示與技能**　Core.cs 48 的換話題提示可合一，保留否定、求助、工具真實結果和 submitted 只代表排隊。AutonomousTasks.cs 27 的 6 步是規劃目標，docs/SYSTEM_PROMPT.md 85 的 8 步是宿主上限。SundayAutonomyRuntime.cs 58、64、74–75 的固定決策格式與中斷重試防重複，不能因為模型會規劃就移除。CollaborationFlow.cs 的四段協作只限所選流程，不外推到普通聊天。Conversation.cs 14 對完成及未完成均指定 speak 屬產品偏好，問用戶是否仍要兩者均搭話，不移除發言閘門。
- **格式及風格**　保留繁中台灣用語、先結論、長短隨任務、文件回答標實際來源、摘要保留數字和否定、圖像及附件視為資料。保留夜航金方案的品牌層級與選取色區分，不把設計提案當成全面改版授權。技能同名或名稱含 audit 不足以觸發，須任務相符且本次可用。避開以模型能力取代權限檢查的做法。

## 四、過期配置與未定事項

「過期」指基準仍偏好與全域不同的舊 ID，不代表服務已下架。三處都寫死 `gpt-6.2-sol`。

|編號與路徑|現行選擇順序|風險與建議|
|---|---|---|
|P1 Source/CodexPanel.cs 29|現有選取、舊 ID、清單首項|重連與首次選取可能不同，保留有效選取，其餘明示選模。|
|P2 Tests/AutonomyCodexLive.cs 4|舊 ID、First()|清單空白會失敗，缺指定模型應列未驗證。|
|P3 Tests/SundayTaskEngineLive.cs 15|舊 ID、FirstOrDefault()、空值報錯|替代模型可能掩蓋測試差異，報告記錄請求與實選。|

- **Codex 不開 fast**　全域白名單見下方。Source/CodexPanel.cs 11 顯示標準速度，Source/CodexTasks.cs 47 傳 `serviceTierForTurn="default"`。未見上述腳本強開 fast，未驗證伺服器實際接受欄位或帳戶可用模式。未發現可證實的不支援模式，不自行改成 fast、priority 或新增未驗證鍵。Build.ps1 只見編譯引用，無雲端 ID 或推理覆寫。
- **本機與雲端分開**　Source/ModelStartup.cs 105–108、Source/Core.cs 19、Source/RoomQwen.cs 15 有 `qwen3.5-35b-a3b-q3`、`qwen3.5-9b-q4`。Tests/StartupTests.cs 38、90 也有載入名及遷移案例。Tests/Run-LocalTimeTests.ps1 16 固定 9B 作 Benchmark 前提。附錄測試自 AutonomyCodexLive 至 VisionLive 中，除 SundayTaskEngineLive、AutonomyTextLive、StartupTests 外均命中 9B Q4；StartupTests 另測載入名稱。固定樣本保留，實機先核對環境。
- Source/Core.cs 119 僅對 Qwen3.5 直接回答送 `reasoning_effort="none"`。Tests/LocalTimeTests.cs 60 和 Tests/ModelFirstChatTests.cs 20 分別檢查有送及工具規劃不送。不能據此推論 Codex 的推理設定。測試中的算術、result.txt、純文字單步及合成資料題只約束該測試。未見 PowerShell 另嵌雲端提示取代這些題目。

## 五、建議差異（語意 diff，未套用）

減號是現況摘要，非逐字原文。D1 只建議日後另訂受版控的短約定，原區受保護檔不動。D7 只針對基準，不能覆寫原區差異。

```diff
@@ D1 原區 AGENTS.md 的專案適用範圍 → 未來獨立專案約定 @@
- 專案約定只存在原區，其他分支缺乏共同邊界。
+ Sunday 優先本機 Qwen。重大方向先討論。雲端只送本次核准內容，逐次審核並維持隔離。
+ 新能力預設關閉。聊天摘要與擷取先列候選，人工版優先。禁止桌面與 Discord 同步。
+ 工作前核對分支和變更，保護既有工作。使用獨立輸出目錄，分報實機、模擬、未驗及重現方法。
+ 維持 7RD、Sunday、7WD 分層。Codex 不開 fast。合併、推送、部署各需明確授權。
@@ D2 README.md 37、49–59 @@
- 桌面對話可勾選同步，依舊版換檔與綁定步驟設定。
+ 桌面同步已停用，舊綁定不生效。私訊使用獨立記憶。任務及遊戲權限另行授權。
+ 歷史更新腳本不得用來恢復同步。隔離規格見 docs/CHAT_ISOLATION.md。
@@ D3 docs/ARCHITECTURE.md 108、201、229 @@
- 沿用舊 P/W 路徑推論備份範圍，預設啟用自動記憶，每次全面同步。
+ 基準 docs 位於儲存庫內，備份實際範圍須另驗。S1 凍結舊工作，Enabled 不代表允許擷取。
+ 變更涉及版本、功能、結構、預算或提示時更新相應章節。
@@ D4 docs/MEMORY_DESIGN.md 25、100–137、230 @@
- 同鍵自動取代，關閉仍送筆記，日記一概不供模型。
+ 舊流程列歷史。S1 只接受明確新增，S8 擷取待審。停用全部背景與停用自動事實分列。
+ 日記僅按各自授權進入本機摘要或單次問答，不加入一般聊天或私訊。
@@ D5 docs/ROADMAP.md 64、197–202 @@
- 已加入選定對話同步。每階段須有 UI 且五份文件全更新。
+ 桌面同步停用。依交付範圍核對可達入口、證據、相容與復原，更新受影響文件。
@@ D6 docs/SYSTEM_PROMPT.md 21、34、53、148 @@
- 維護整段現行提示副本，分類器與現行入口並列。
+ 現行行為以 Source/Core.cs 的 ContextBuilder.AssistantIdentity、SystemPrompt 及呼叫鏈核對。
+ 歷史原文標版本，現行只列約束、來源及回歸案例。分類器保留但 S1 不自動提交。
@@ D7a Source/CodexPanel.cs 29 @@
- 選取失效時偏好舊 ID 或第一項。
+ 保留有效選取，否則採經核准且可用的偏好，無符合項目時顯示待選。
@@ D7b Tests/AutonomyCodexLive.cs 4 @@
- 優先舊 ID 再取第一項。
+ 由測試參數指定可用模型，空清單或不符時不送出，列未驗證。
@@ D7c Tests/SundayTaskEngineLive.cs 15 @@
- 舊 ID 不可用就切換首項。
+ 核對指定模型再跑隔離讀寫，記錄實選，不符時列未驗證，完整驗收不可算通過。
```

精簡另兩處。Source/Core.cs 48 將兩段換話題指示合成「換話題時正常回答，不接續舊求助或任務」。docs/PROJECT_STATUS.md 首頁只列階段、基準、最近驗收與部署狀態，細節留在日期紀錄。

### 可貼用文字（供人工選擇）

全域設定保留既有三鍵即可，僅核對同一層級，不整檔覆寫、不重複新增。這是設定值，無法證明目前模型身分。

```toml
model = "gpt-6.3-astra"
model_reasoning_effort = "medium"
service_tier = "default"
```

全域偏好或自訂指令可共用一份，已有等義規則時不用疊加。

> 用繁體中文與台灣用語，先說結果，詳略依任務。安全和權限允許時，以我當前指令優先於技能。主動完成已授權工作，只有影響結果的歧義才問。保護私人資料、金鑰和憑證。刪除、付款、對外發布及不可逆操作須確認已有明確授權。維持業務格式、設計及下游相容性，依風險驗證並說明未驗項目。

專案記憶候選只保留長期偏好，勿把一次授權、五項暫時變更或型號寫成永久規則。

> 7RD 是系統，Sunday 是助手，保留 7WD 獨立名稱。優先本機，Codex 用標準速度。新增功能預設關閉。聊天摘要及自動擷取需人工確認，不靜默取代人工記憶。Discord 與桌面不同步。合併、推送、部署分別由我決定。

## 六、逐檔盤點

### 全域、原區與專案文件（43）

|路徑|處置|理由或用途|
|---|---|---|
|`~/.codex/AGENTS.md`|保留|五項偏好已涵蓋語言、優先序、授權、安全與驗證。|
|`~/.codex/config.toml`|保留|白名單值符合標準速度意圖。|
|`C:/Users/user/Documents/ChatGPT/Sunday/AGENTS.md`|改寫|隔離分支缺乏可攜的專案邊界，見 D1。|
|`README.md`|改寫|同步操作與實作相反，見 D2。|
|`Runtime/Python/README.md`|保留|隔離環境與文件擷取有相依條件。|
|`docs/ARCHITECTURE.md`|改寫|架構快照混用舊路徑與預設，見 D3。|
|`docs/CHAT_ISOLATION.md`|保留|D13 與通道隔離是現行底線。|
|`docs/CHAT_ROOMS_S2.md`|保留|儲存格式需相容。|
|`docs/CHAT_ROOMS_S3.md`|保留|保留主副室差異。|
|`docs/CHAT_ROOMS_S4.md`|保留|合成遷移不授權真實遷移。|
|`docs/CHAT_ROOMS_S5.md`|保留|上下文預算限制跨室資料。|
|`docs/CHAT_ROOMS_S6.md`|保留|分段候選需手動確認。|
|`docs/CHAT_ROOMS_S7.md`|保留|排程需關閉與忙線控制。|
|`docs/CHAT_ROOMS_S8.md`|保留|衝突並列與晉升須可追溯。|
|`docs/CHAT_SPEED_LOCAL_TIME.md`|保留|時間及效能證據限於當次條件。|
|`docs/CONNECTION_DIAGNOSTICS.md`|保留|模型可見與推論成功需分列。|
|`docs/CONVERSATION_4A.md`|保留|搭話仍須經閘門。|
|`docs/CONVERSATION_4A_RESULTS.txt`|保留|桌面驗收結果供追溯。|
|`docs/CONVERSATION_4B.md`|保留|私訊只取限定事件。|
|`docs/CONVERSATION_4B_RESULTS.txt`|保留|私訊測試不授予傳送權。|
|`docs/DIARY_QUESTION_1B3B.md`|保留|單次背景不得擴散。|
|`docs/DIARY_REFERENCE_1B3A.md`|保留|唯讀預覽不授予常駐權。|
|`docs/DIARY_SUMMARY_1B1.md`|保留|每日摘要保護人工版。|
|`docs/DIARY_SUMMARY_1B2A.md`|保留|模擬須與排程分列。|
|`docs/DIARY_SUMMARY_1B2B.md`|保留|昨日摘要重查授權與來源。|
|`docs/HARDENING_RESULTS.txt`|保留|歷史回歸供追溯。|
|`docs/MEMORY_DESIGN.md`|改寫|舊覆寫與日記說法易誤導，見 D4。|
|`docs/MONDAY_SEEDS.md`|保留|種子限逐筆確認。|
|`docs/PROACTIVE_CLOCK_2A.md`|保留|時段及額度需模擬。|
|`docs/PROACTIVE_CLOCK_2B.md`|保留|忙線後有恢復條件。|
|`docs/PROJECT_STATUS.md`|精簡|保留驗收時間線，首頁只列各期最新狀態。|
|`docs/ROADMAP.md`|改寫|同步與交付條件失準，見 D5。|
|`docs/RUN_TESTS_AUDIT.md`|保留|略過與完整模式需區別。|
|`docs/SPEECH_GATE_3A.md`|保留|桌面批准與送出分離。|
|`docs/SPEECH_GATE_3B.md`|保留|私訊另授權，接線狀態限當期。|
|`docs/SYSTEM_PROMPT.md`|改寫|逐字提示已落後，見 D6。|
|`docs/mobile-pwa/01-api-audit-and-design.md`|保留|手機 API 需限權。|
|`docs/mobile-pwa/02-rooms-and-history.md`|保留|可見室限制歷史讀取。|
|`docs/mobile-pwa/03-tasks-and-status.md`|保留|狀態查詢不擴權。|
|`docs/mobile-pwa/04-memory-candidates.md`|保留|逐筆確認且離線不排寫入。|
|`docs/mobile-pwa/05-device-checklist.md`|保留|真機不能以模擬替代。|
|`docs/mobile-pwa/05-serve-and-pairing.md`|保留|配對順序涉及授權。|
|`docs/ui-redesign/01-audit-and-design-language.md`|保留|品牌色彩與層級有設計用途。|

### 宿主、模板及測試（65）

|路徑|處置|理由或用途|
|---|---|---|
|`Source/App.cs`|保留|桌面入口與品牌。|
|`Source/AutoMemory.cs`|保留|明確記住及凍結舊工作。|
|`Source/AutonomousTasks.cs`|保留|規劃格式與工具白名單。|
|`Source/AwayClient.cs`|保留|畫面判斷及付款登入停止條件。|
|`Source/BilibiliPanel.cs`|保留|影片分析資料範圍。|
|`Source/ChatRoomContext.cs`|保留|可信提示與隔離。|
|`Source/ChatRoomSummary.cs`|保留|自動候選及人工保護。|
|`Source/ChatRoomMemory.cs`|保留|取代權限與範圍。|
|`Source/ChatRoomSchedule.cs`|保留|排程預設及忙線。|
|`Source/ChatTasks.cs`|保留|計畫與執行權分離。|
|`Source/CodexConnection.cs`|保留|隔離連線與權限。|
|`Source/CodexPanel.cs`|改寫|舊選模偏好見 D7。|
|`Source/CodexTasks.cs`|保留|雲端模式分流與標準速度。|
|`Source/CollaborationFlow.cs`|保留|四段複核是指定功能。|
|`Source/Conversation.cs`|保留|搭話決策格式。|
|`Source/Core.cs`|精簡|換話題規則重複一次。|
|`Source/DesktopRecall.cs`|保留|匯入後排除舊背景。|
|`Source/DiaryQuestion.cs`|保留|單次背景不可授權。|
|`Source/DiarySummarizer.cs`|保留|事件格式及不可信輸入。|
|`Source/DiaryAutomatic.cs`|保留|自動整理與取消。|
|`Source/DiarySummaryStore.cs`|保留|版本及人工保護。|
|`Source/DiscordBot.cs`|保留|私訊提示與拒絕綁定。|
|`Source/DiscordDesktop.cs`|保留|拒絕舊介面維持相容。|
|`Source/DiscordConversation.cs`|保留|限定私訊事件。|
|`Source/KnowledgeStore.cs`|保留|文件來源標記。|
|`Source/ModelStartup.cs`|保留|載入分工。|
|`Source/RoomQwen.cs`|保留|單室摘要保留否定與數字。|
|`Source/SundayAutonomyRuntime.cs`|保留|執行決策及完成證據。|
|`Source/Vision.cs`|保留|單張影像無操作權。|
|`Source/SafetyPolicy.cs`|保留|操作審核。|
|`Source/SpeechGate.cs`|保留|發言批准。|
|`Source/MobileApi.cs`|保留|手機能力邊界。|
|`Source/MondaySeeds.cs`|保留|匯入與審核分離。|
|`Source/MemoryPanel.cs`|保留|手動編修及停用。|
|`Source/SundayTaskEngine.cs`|保留|委派結果驗證。|
|`Source/SandboxRunner.cs`|保留|執行隔離。|
|`Source/SecureFiles.cs`|保留|通道存取防線。|
|`Tests/AutonomyCodexLive.cs`|改寫|算術題留用，選模見 D7。|
|`Tests/SundayTaskEngineLive.cs`|改寫|隔離讀寫留用，選模見 D7。|
|`Tests/AutonomyTextLive.cs`|保留|純文字單步題限制副作用。|
|`Tests/AutonomyLive.cs`|保留|自主任務基準。|
|`Tests/AwayVisionLive.cs`|保留|啟動器影像環境。|
|`Tests/ChatTaskLive.cs`|保留|聊天任務基準。|
|`Tests/ConversationTests.cs`|保留|搭話測試條件。|
|`Tests/DiscordConversationQuality.cs`|保留|私訊品質樣本。|
|`Tests/DiscordSpeechPreview.cs`|保留|發言隔離預覽。|
|`Tests/DiscordSpeechTests.cs`|保留|私訊發言回歸。|
|`Tests/Stage5LaunchTests.cs`|保留|啟動測試條件。|
|`Tests/StartupTests.cs`|保留|舊識別相容。|
|`Tests/SummaryTests.cs`|保留|模型替身及人工優先。|
|`Tests/SundayRuntimeLive.cs`|保留|本機執行基準。|
|`Tests/VisionLive.cs`|保留|圖片驗證。|
|`Tests/LocalTimeTests.cs`|保留|直接回答模式斷言。|
|`Tests/ModelFirstChatTests.cs`|保留|工具規劃推理斷言。|
|`Tests/MemoryTests.cs`|保留|禁止自動提交。|
|`Tests/ChatRoomsS8.cs`|保留|人工優先。|
|`Tests/DesktopRecallTests.cs`|保留|桌面記憶接線。|
|`Tests/ChatIsolationS1.cs`|保留|舊綁定拒絕。|
|`Tests/ChatSpeedProbe.cs`|保留|速度樣本。|
|`Tests/DiaryAutoLive.cs`|保留|日記排程實測。|
|`Tests/DiscordSmoke.cs`|保留|私訊提示檢查。|
|`Tests/ChatRoomsS5.cs`|保留|合成提示。|
|`Tests/ChatRoomsS6.cs`|保留|分段摘要驗收。|
|`Tests/ChatRoomsS7.cs`|保留|忙線驗收。|
|`Tests/Mobile01.cs`|保留|手機合成驗收。|

### 建置與自動化（56）

|路徑|處置|理由或用途|
|---|---|---|
|`Build.ps1`|保留|可指定獨立輸出，避免覆寫執行中版本。|
|`Source/New-Icon.ps1`|保留|圖示產製與模型選擇無關。|
|`Tests/ConnectionTestPrerequisites.ps1`|保留|缺件判斷影響略過統計。|
|`Tests/Run-AnimationTests.ps1`|保留|保留 AnimationTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-AppPicker04b.ps1`|保留|保留 AppPicker04b 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-AutonomyTests.ps1`|保留|保留 AutonomyTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-AwayTests.ps1`|保留|保留 AwayTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-BilibiliTests.ps1`|保留|保留 BilibiliTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatIsolation.ps1`|保留|保留 ChatIsolation 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS2.ps1`|保留|保留 ChatRoomsS2 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS3.ps1`|保留|保留 ChatRoomsS3 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS4.ps1`|保留|保留 ChatRoomsS4 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS5.ps1`|保留|保留 ChatRoomsS5 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS6.ps1`|保留|保留 ChatRoomsS6 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS7.ps1`|保留|保留 ChatRoomsS7 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatRoomsS8.ps1`|保留|保留 ChatRoomsS8 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatShell02a.ps1`|保留|保留 ChatShell02a 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ChatTaskTests.ps1`|保留|保留 ChatTaskTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ClockIntegrationTests.ps1`|保留|保留 ClockIntegrationTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-CodexTests.ps1`|保留|保留 CodexTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ConnectionPrerequisiteTests.ps1`|保留|保留 ConnectionPrerequisiteTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ConversationTests.ps1`|保留|保留 ConversationTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DesktopBehaviorTests.ps1`|保留|保留 DesktopBehaviorTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiaryAutomaticTests.ps1`|保留|保留 DiaryAutomaticTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiaryQuestionTests.ps1`|保留|保留 DiaryQuestionTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiaryReferenceTests.ps1`|保留|保留 DiaryReferenceTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiaryScheduleTests.ps1`|保留|保留 DiaryScheduleTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiarySummaryTests.ps1`|保留|保留 DiarySummaryTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiaryTests.ps1`|保留|保留 DiaryTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Discord.ps1`|保留|保留 Discord 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiscordCompletionTests.ps1`|保留|保留 DiscordCompletionTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-DiscordSpeechTests.ps1`|保留|保留 DiscordSpeechTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-GoogleSearchTests.ps1`|保留|保留 GoogleSearchTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-HardeningTests.ps1`|保留|保留 HardeningTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Interaction03d.ps1`|保留|保留 Interaction03d 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Journal03c.ps1`|保留|保留 Journal03c 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-LocalTimeTests.ps1`|保留|Benchmark 需固定 9B 作比較。|
|`Tests/Run-Mobile01.ps1`|保留|保留 Mobile01 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ModelFirstTests.ps1`|保留|保留 ModelFirstTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-P1Tests.ps1`|保留|保留 P1Tests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ProactiveClockTests.ps1`|保留|保留 ProactiveClockTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Recall03a.ps1`|保留|保留 Recall03a 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-RuntimeTests.ps1`|保留|保留 RuntimeTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-SandboxTests.ps1`|保留|保留 SandboxTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-SecureFeatureTests.ps1`|保留|保留 SecureFeatureTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Settings03b.ps1`|保留|保留 Settings03b 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-SpeechGateTests.ps1`|保留|保留 SpeechGateTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Stage5Tests.ps1`|保留|保留 Stage5Tests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-StartupTests.ps1`|保留|保留 StartupTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-TaskEngineTests.ps1`|保留|保留 TaskEngineTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-TaskViews05.ps1`|保留|保留 TaskViews05 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-Tests.ps1`|保留|保留 Tests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ToolPages04c.ps1`|保留|保留 ToolPages04c 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Run-ToolboxNavigationTests.ps1`|保留|保留 ToolboxNavigationTests 的獨立驗收入口，未見雲端選模覆寫。|
|`Tests/Start-DiscordPreview.ps1`|保留|預覽需與正式私訊區隔。|
|`Update-DiscordSync.ps1`|保留|只留歷史更新與復原參考，禁當作同步授權。|

### 技能路徑與用途（64）

以下相對於使用者家目錄，按磁碟目錄及名稱摘要用途，未載入技能內文。保留代表不建議動快取。兩組 visualize 及兩套 ponytail 分屬不同路徑，存在不代表本次啟用或同時生效。

|路徑|處置|理由或用途|
|---|---|---|
|`~/.codex/plugins/cache/openai-bundled/computer-use/26.1218.51550/skills/computer-use/SKILL.md`|保留|介面操作專用。|
|`~/.codex/plugins/cache/openai-bundled/plan/0.45.2/skills/plan/SKILL.md`|保留|任務規劃專用。|
|`~/.codex/plugins/cache/openai-bundled/visualize/1.1.1/skills/visualize/SKILL.md`|保留|視覺化專用。|
|`~/.codex/plugins/cache/openai-curated-remote/audiogen/1.0.25/skills/generate-audio/SKILL.md`|保留|音訊生成專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-analytics-dashboard/SKILL.md`|保留|分析儀表板範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-business-review/SKILL.md`|保留|業務回顧範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-design-report/SKILL.md`|保留|設計報告範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-experiment-analysis/SKILL.md`|保留|實驗分析範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-financial-budget/SKILL.md`|保留|財務預算範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-investment-committee-memo/SKILL.md`|保留|投資備忘錄範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-legal-memorandum/SKILL.md`|保留|法律備忘錄範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-market-trends-report/SKILL.md`|保留|市場趨勢範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-minimal-letterhead/SKILL.md`|保留|信頭範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-operating-calendar/SKILL.md`|保留|營運日曆範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-operating-review/SKILL.md`|保留|營運回顧範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-project-kickoff/SKILL.md`|保留|專案啟動範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-project-tracker/SKILL.md`|保留|專案追蹤範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-sales-pipeline/SKILL.md`|保留|銷售管線範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-simple-dark-mode/SKILL.md`|保留|深色版型範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-simple-light-mode/SKILL.md`|保留|淺色版型範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-strategy-memorandum/SKILL.md`|保留|策略備忘錄範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-system-design/SKILL.md`|保留|系統設計範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-team-alignment/SKILL.md`|保留|團隊共識範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/openai-templates/0.1.1/skills/artifact-template-three-statement-forecast/SKILL.md`|保留|三表預測範本專用。|
|`~/.codex/plugins/cache/openai-curated-remote/pages/0.1.50/skills/maintain-space/SKILL.md`|保留|空間維護專用。|
|`~/.codex/plugins/cache/openai-curated-remote/pages/0.1.50/skills/manage-schedules/SKILL.md`|保留|排程管理專用。|
|`~/.codex/plugins/cache/openai-curated-remote/pages/0.1.50/skills/organize-space/SKILL.md`|保留|空間整理專用。|
|`~/.codex/plugins/cache/openai-curated-remote/pages/0.1.50/skills/page-comments/SKILL.md`|保留|頁面留言專用。|
|`~/.codex/plugins/cache/openai-curated-remote/pages/0.1.50/skills/write-page/SKILL.md`|保留|撰寫頁面專用。|
|`~/.codex/plugins/cache/openai-curated-remote/plugin-management/0.1.2-proactive.1/skills/plugin-management/SKILL.md`|保留|外掛管理專用。|
|`~/.codex/plugins/cache/openai-curated-remote/sites/1.1.7/skills/sites/SKILL.md`|保留|網站建置專用。|
|`~/.codex/plugins/cache/openai-curated-remote/sites/1.1.7/skills/sites-remix/SKILL.md`|保留|網站改作專用。|
|`~/.codex/plugins/cache/openai-curated-remote/video-tool/0.3.6/skills/video-understanding/SKILL.md`|保留|影片理解專用。|
|`~/.codex/plugins/cache/openai-curated-remote/visualize/1.1.1/skills/visualize/SKILL.md`|保留|視覺化專用。|
|`~/.codex/plugins/cache/openai-curated-remote/work-pets/0.1.10/skills/create-pet/SKILL.md`|保留|建立寵物專用。|
|`~/.codex/plugins/cache/openai-curated-remote/work-pets/0.1.10/skills/pets/SKILL.md`|保留|寵物管理專用。|
|`~/.codex/plugins/cache/openai-curated-remote/work-pets/0.1.10/skills/update-pet/SKILL.md`|保留|更新寵物專用。|
|`~/.codex/plugins/cache/openai-primary-runtime/documents/26.1221.11919/skills/documents/SKILL.md`|保留|文件處理專用。|
|`~/.codex/plugins/cache/openai-primary-runtime/pdf/26.1221.11919/skills/pdf/SKILL.md`|保留|PDF 處理專用。|
|`~/.codex/plugins/cache/openai-primary-runtime/presentations/26.1221.11919/skills/presentations/SKILL.md`|保留|簡報製作專用。|
|`~/.codex/plugins/cache/openai-primary-runtime/spreadsheets/26.1221.11919/skills/excel-live-control/SKILL.md`|保留|Excel 即時操作專用。|
|`~/.codex/plugins/cache/openai-primary-runtime/spreadsheets/26.1221.11919/skills/spreadsheets/SKILL.md`|保留|試算表專用。|
|`~/.codex/plugins/cache/openai-primary-runtime/template-creator/26.1221.11919/skills/template-creator/SKILL.md`|保留|範本建立專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail/SKILL.md`|保留|簡化實作專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail-audit/SKILL.md`|保留|稽核專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail-debt/SKILL.md`|保留|技術債專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail-gain/SKILL.md`|保留|效益分析專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail-help/SKILL.md`|保留|使用說明專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail-review/SKILL.md`|保留|程式審查專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/.openclaw/skills/ponytail-task-to-pr/SKILL.md`|保留|任務轉 PR專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail/SKILL.md`|保留|簡化實作專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail-audit/SKILL.md`|保留|稽核專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail-debt/SKILL.md`|保留|技術債專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail-gain/SKILL.md`|保留|效益分析專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail-help/SKILL.md`|保留|使用說明專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail-review/SKILL.md`|保留|程式審查專用。|
|`~/.codex/plugins/cache/ponytail/ponytail/5.4.0/skills/ponytail-task-to-pr/SKILL.md`|保留|任務轉 PR專用。|
|`~/.codex/skills/.system/create-statusline/SKILL.md`|保留|狀態列專用。|
|`~/.codex/skills/.system/imagegen/SKILL.md`|保留|圖片生成專用。|
|`~/.codex/skills/.system/match-settings-to-the-task/SKILL.md`|保留|任務設定專用。|
|`~/.codex/skills/.system/openai-docs/SKILL.md`|保留|官方文件專用。|
|`~/.codex/skills/.system/review-agent/SKILL.md`|保留|代理審查專用。|
|`~/.codex/skills/.system/skill-creator/SKILL.md`|保留|建立技能專用。|
|`~/.codex/skills/.system/skill-installer/SKILL.md`|保留|安裝技能專用。|

## 七、結案與執行前確認

- 共 228 個來源，含全域與原區 3、專案文件 40、宿主與測試 65、腳本 56、技能 64。保留 217、精簡 2、改寫 9、刪除 0。建議減少 **4 條**獨立要求，即舊同步教學、每次更新五份文件、逐字維護主提示副本、重複換話題指示各一條。保留必要替代說明，歷史紀錄整理不計刪條。10 組衝突或歧義中，P1–P3 同屬 C10。
- **問用戶**　① 7WD 正式角色與可見位置。② Sunday 面板及實機測試是否共用選模政策、是否刻意保留舊版基準。③ 雲端逐次審核粒度。④ 是否另建受版控的專案約定。⑤ 完成與未完成事件是否都應提出搭話。未裁決前保留原狀。
- **未檢視（敏感）**　認證與秘密檔、非白名單設定、疑似秘密行、私有記憶與工作階段資料庫、實際附件、加密種子及正式資料。未查帳戶自訂指令或雲端記憶，貼用文字僅為提案。未讀其他工作樹或原區其餘四項。未使用未核實的外部規則。
- **驗證界線**　僅靜態核對路徑、分支、程式條件與文件。未執行建置、測試、實機或模擬，未登入、發送、部署或查詢模型清單。不可推定服務端支援或產品已上線。
- **僅待使用者回覆「執行」後**，按核准範圍重新核對 HEAD、差異和保護清單。以乾淨基準另建本機備份分支，記錄提交與受影響路徑，分批提交以便逐筆還原。全域變更另需明確授權，只留非敏感鍵原值與自訂文字版本於本機受限位置，不匯出整份設定或記憶庫。保護項目不備份、不覆寫。先用隔離輸出、合成資料核對候選、同步拒絕和標準速度，實機另依授權。回復只針對本次差異，禁止整樹重設或以舊版開啟正式資料。合併、推送、部署仍另行決定。本片不執行上述變更。

### 2026-12-31 用戶裁決紀錄

以下依序回覆本節「問用戶」的五項問題。受版控短約定位於專案根目錄 [CONVENTIONS.md](../CONVENTIONS.md)。

1. **7WD 歸屬**　7WD 是系統外首席助手 Monday 的代號／別名，不另設系統內角色，也不具 Sunday 本機執行權限。維持對話與辦公室顯示，不擴及系統內執行介面。
2. **選模政策**　Sunday 面板與全域共用選模政策。實機測試僅在明確需要回歸基準時保留舊模型 ID，並在測試處註明基準用途。
3. **雲端審核**　授權範圍內的一般操作免逐次審核。刪除、覆寫、部署、對外傳送及超出授權範圍的資料存取均須逐次審核，僅高風險層逐一審核子命令。保留沙箱與既有命令核准機制，不將內層 `approvalPolicy` 外推全域。
4. **短約定**　先將可獨立遵循的核心規則納入版控，供隔離分支使用，保留原工作區 `AGENTS.md` 的職責。
5. **搭話分級**　完成事件保留 `speak`。未完成僅在受阻、失敗或需要用戶決策時提出搭話，同任務同原因去重。兩者均須經發言閘門與批准，不自動發言。

本片只落實文件。第 2 項選模與第 5 項搭話的程式行為以短約定為準，各列為後續切片，本片未改程式。
