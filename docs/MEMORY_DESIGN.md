# Sunday 記憶與上下文管理設計

盤點日期：2026-12-11（Asia/Taipei）。本文件是原始碼與磁碟設定的靜態盤點，沒有修改或重新部署功能，也沒有在本次盤點重跑模型、遊戲或整套測試。

**判定方式**：「已實作」代表目前建置／介面有可達的程式流程；「部分實作」代表較大需求只有受限子集；「尚未實作」代表目前正式版未找到相應的入口與執行鏈。已實作不等於現在已啟用、已有資料，或在所有環境都驗收成功。

正式版根目錄（以下稱 `P`）：[WhaleDesk](..)。文中的 `Source/檔名.cs:行號` 均相對於 P；行號是本次版本的定位提示，修改程式後需重新核對。工作區根目錄（以下稱 `W`）：[Sunday](..)。這五份文件放在 W/docs。

## 1. 設計定位與實作狀態

Sunday 的持久資料是**模型外部的本機檔案**。程式在需要時選擇部分資料放入模型輸入，沒有微調模型權重、沒有匯入 ChatGPT 內部記憶，也沒有讓模型自行永久記住全部對話。

| 機制 | 狀態 | 保存與用途 |
|---|---|---|
| 完整聊天紀錄 | 已實作 | Data/Chats/<id>.json；完整訊息、來源、附件 ID、工具結果與任務連結 |
| 手動背景筆記 | 已實作 | Data/memory.json；Text，讀取／寫入最多 600 字元 |
| 背景記憶 | 已實作 | Data/auto-memory.json；S1 明確記住，舊分類工作凍結。S8 聊天室擷取另列候選 |
| 程式別名 | 已實作 | Data/app-aliases.json；使用者別名對應已核對的程式／參數 |
| 檔案位置 | 已實作 | Data/file-locations.json；求助後確認的單檔位置，不擴大為整個資料夾 |
| 操作經驗 | 已實作 | Data/experiences.json；操作、條件、觀測、候選原因、人工驗證 |
| 任務技能 | 已實作 | Data/skills.json；固定流程配方及成功／失敗次數，供規劃參考 |
| 任務／啟動接續 | 已實作 | Conversation 綁定 ID、RuntimeTasks、Tasks、LaunchEvidence／Away 紀錄 |
| 文件知識庫 | 已實作 | Knowledge/index.json、Sources；文件副本、分段與詞彙檢索 |
| 全歷史語意檢索、對話自動摘要 | 部分實作 | S6 分段摘要需確認，S7 排程限隔離驗收，未涵蓋全歷史語意檢索 |
| 向量記憶、記憶衝突推理／版本合併 | 部分實作 | S8 同題衝突列為候選，待人工處理。未涵蓋向量記憶或自動合併 |
| 權重訓練、LoRA、自我微調 | 尚未實作 | 沒有對應訓練／部署管線 |

盤點時正式版可見手動筆記、別名與經驗檔；**未見 auto-memory.json、skills.json、Knowledge/index.json**。未落盤不代表功能不存在，也不能推論已保存使用者的自動記憶或文件。

## 2. 聊天保存與本輪上下文

### 保存

`Message` 包含 Role、Text、Incomplete、Source、Id，以及 ImageId、RuntimeTaskId、AutonomousTaskId、Help、LaunchEvidence、Files、Apps、Knowledge 等。Conversation 保存 Title、Updated、Messages、PendingTaskId、PendingLaunchMessageId、TaskOptions。

`Storage.Save` 以 GUID 對話 ID 寫入 `Data/Chats/<id>.json`。`Storage.Write` 使用暫存檔與 File.Replace／File.Move，預設可保留 .bak。載入失敗會提示並保留原檔。實際操作的結果會先保存，再進行可能取消／失敗的後續解說。

依據：`Core.cs:19,24`、`SundayRuntime.cs:69`。

### 一般聊天上下文組合

```mermaid
flowchart LR
    Q[本輪使用者文字] --> B[ContextBuilder]
    H[最近完整對話回合] --> B
    M[手動與自動背景] --> B
    E[已驗證且環境符合的經驗] --> B
    A[相關程式別名] --> B
    P[待補資訊／綁定任務／啟動紀錄] --> B
    S[Core.SystemPrompt] --> B
    B --> L[送至本機 LM Studio]
    C[完整 Chats JSON] -.只挑選部分.-> H
```

實際演算法（`Core.cs:45–54`）：

1. 取最後使用者文字作為 query。
2. 分別取得記憶、經驗、別名，以及目前任務／啟動／待求助資料。
3. 舊聊天可用預算為 **1,200 減去 memory、experience、aliases 的字串長度**。
4. 最新使用者訊息無條件保留，再扣其長度。
5. 從後向前找緊鄰的 user／assistant 完整配對；不採用標記 Incomplete 的回答。遇到一組超過剩餘預算即停止，並非繼續尋找更早較短片段。
6. 系統提示與上述背景包成 system 訊息，選到的聊天再接上。
7. 舊模型文字若含未驗證的操作宣稱，替換為提醒文字；工具訊息可附最多 700 字元候選資料。
8. 舊圖片不自動重傳，只提示曾有附件；「再問這張」才重新帶圖。

**這是 C# 字串長度的字元預算，不是 tokenizer 的 token 預算。** 系統提示、綁定任務、啟動資料與求助 JSON 另外附加，不在那 1,200 預算內；候選資料也會另加。因此不能說「整個輸入最多 1,200 token」，也不能說模型讀到了整份聊天。

一般工具後續回合會加入實際 assistant tool_calls 與 tool 結果；結果摘要最多 2,800 字元、最多各 8 個程式／檔案候選。這也不等於無限制保留所有工具輸出。依據：`Core.cs:72`。

### 模型窗口與輸出限制是另一層

| 路徑 | 程式碼中的限制 |
|---|---|
| 9B 自動載入 | 模型 context 8192；不表示全給歷史聊天使用 |
| 35B 自動載入 | 模型 context 4096 |
| 一般無工具聊天 | 9B／其他模型 max_tokens=4096；指定舊 35B profile 為 1536 |
| 有工具聊天及工具續輪 | 通常 3072；舊 35B 為 1536 |
| 文件摘錄回答／單次本機協作分析 | 768 |
| TaskText 任務生成／分析 | 2000；輸入 data 最多 16,000 字元、instruction 最多 3,000 |
| 圖片分析 | 1400 |
| 固定遊戲畫面判斷 | 500 |
| 舊記憶分類器（S1 不排程） | LM Studio 路徑 max_output_tokens=600，reasoning=off |

來源：`Core.cs:65,71,78,83,86`、`ModelStartup.cs:69`、`Vision.cs:50`、`AwayClient.cs:21`、`AutoMemory.cs:120`。本機服務實際如何分配推理輸出仍取決於模型／服務；這裡列的是 Sunday 傳送的設定。

## 3. 手動與自動背景記憶

### 手動背景筆記

`FileIndex.cs:11` 的 MemoryNotes 讀取 `memory.json` 的 Text。MemoryPanel 可編輯、保存、匯出。它不是以語意檢索選句，而是直接置入背景預算。

注意：MemoryNotes.Save 僅檢查長度，**沒有使用自動記憶的 Sensitive 篩選**。不能因此聲稱整個記憶系統會自動排除所有秘密；本次文件不轉錄原始筆記內容。

### 背景資料結構

- MemoryDocument：Enabled、SuppressContext、Revision、Facts、Explicit、Pending、Seen。
- MemoryFact：Key、Text、Quote、SourceId、ConversationId、Updated、Edited。
- MemoryJob：Id、ConversationId、Text、Attempts。

### S1 明確記住與 S8 聊天室候選

S1 的 `Observe` 只接受符合篩選條件的完整使用者文字，須有訊息與對話 ID、Source 為空且未附圖。例如「記住：我偏好簡短回答」，內容限單行、最多 180 字元。停用背景記憶、停用全部長期記憶、重複來源或相同內容都不新增。通過後以獨立識別碼加入 Explicit，保留來源，不按主題覆寫舊項目。

[S8 聊天室記憶](CHAT_ROOMS_S8.md) 另行處理。手動觸發擷取只建立候選。人工新增若與既有同題記憶衝突，也先列為候選，由使用者決定如何處理。

依據：`Source/AutoMemory.cs:86–105`、`Source/ChatRoomMemory.cs:151–163、195–203`、`Source/DesktopRecall.cs:79–84`。

### 舊版自動分類流程（歷史紀錄）

舊版按 key 取代同類背景，使用以下 12 個 key。下表及分類條件僅說明舊流程。

| 分類 | 處理 |
|---|---|
| name、language、answer_style、image_previews | 通過規則的明確原句立即記錄 |
| gpu、cpu、ram、os、occupation、learning_goal、current_project、workflow | 先篩選候選，空閒時由本機模型分類，再逐字驗證 |

Eligible 會排除空白、過長、疑似敏感資訊、假設／引用／角色扮演、網址、要求不要記錄、疑似改變權限等內容。Sensitive 是正規表示式啟發式檢查，包含金鑰、密碼、部分聯絡／醫療／金融類內容，**不是完整資料外洩防護器**。

分類輸出只能是 items／key／quote 結構；最多 6 筆，quote 必須等於候選中的完整原句，不允許改寫、刪否定詞或補推論。宿主還會再驗證 key 與原句的匹配。不是讓模型自由產生摘要後直接入庫。

### 舊佇列與資料保護

S1 不啟動分類計時器，也不消耗舊 Pending。`ProcessNow` 直接返回，`Apply` 一律拒絕套用。切換開關不清空舊佇列，`Clear` 才會一併清除 Facts、Explicit 和 Pending。記憶檔無法讀取時保留原檔，停用並改為唯讀。

依據：`Source/AutoMemory.cs:79–80、105–112、233–253`、`Tests/MemoryTests.cs:39`。

**舊版排程參數（歷史紀錄，S1 不執行）**

- 閒置約 8 秒後可開始，計時器每 3 秒檢查。
- 前景聊天會取消／等候目前背景分類，聊天優先。
- 一次分類設 90 秒取消期限，完成後約 60 秒再排下一輪。
- 分類前確認指定模型已載入；不為記憶另外載模型。
- Pending 最多 20 則；Seen 保留最近 1,000 個訊息 ID。
- 非取消類失敗計 Attempts，達 2 次移除候選；模型未載入與取消／逾時走不同分支，不能概括成所有失敗都只重試一次。
- Observe／修改／刪除／啟停會更新 Revision。舊工作只在 Revision 仍吻合且仍在佇列時套用，避免晚到結果覆寫新資料。
- 修改、刪除、清空或切換開關會清掉待處理候選。
- 舊版分類器仍保留提示與請求格式，見 `Source/AutoMemory.cs:149–170`。

### 如何引用

S1 的 `MemoryStore.Context` 依序檢查：

1. `SuppressContext=true` 或記憶檔讀取失敗而進入唯讀時，直接回傳空背景。一般聊天也略過操作經驗與別名背景。
2. 讀取手動筆記，排除敏感內容及已匯入的重複資料。若只有 `Enabled=false`，就只回傳篩選後的筆記。
3. 若啟用背景記憶，從 Facts 與 Explicit 中依偏好、查詢相關性及更新時間挑選符合範圍的項目。與手動筆記合計最多 **600 字元**。筆記占滿時不再加入其他項目。

上述預算限 S1。桌面另由 `DesktopRecall.Context` 組裝 S8 記憶與可用的舊背景。依據：`Source/AutoMemory.cs:23–28、125–145`、`Source/DesktopRecall.cs:16–39`、`Source/Core.cs:55–58`。

## 4. 別名、檔案位置與求助

### 程式別名

`app-aliases.json` 最多 100 筆。別名綁定 AppId、程式路徑與參數；AppId 由路徑＋參數導出。相同執行檔的不同遊戲參數不能混為同一程式。

聊天 remember_app_alias 不接受模型自訂對照，必須由當前使用者訊息解析明確的「X 就是 Y」等對照；程式核對實際候選、衝突與範圍。舊別名指向不可用項目時不能任意改配。介面有檢視與刪除。

給模型的別名背景僅取相關項目，最多 3 筆、400 字元，主要是「別名 → 程式名稱」；真正執行仍核對完整綁定。依據：`LocalTools.cs:24,31,134,136`。

### 檔案位置

`file-locations.json` 最多 100 筆。求助時使用者提供位置，工具列出候選；確認後可記住單一檔案。它不是新增整個磁碟或整個資料夾的讀取權限，也不是 MemoryStore.Context 的一般背景來源。

OperationHelp.Pending 僅接續緊鄰的結構化求助；使用者換話題不能被當作舊任務的自動同意。依據：`OperationHelp.cs:5,11,21`。

## 5. 操作經驗

ExperienceCase 記錄 Kind、Target、Environment、狀態、嘗試／失敗／觀測次數、Diagnostic、Cause、Lesson、Evidence、Verified／Rejected 等。最多保留最近 150 組條件，檔案載入有 2 MiB 上限。

EnvironmentKey 對連線／模型啟動納入模型與 endpoint，對本機工具納入啟用狀態、搜尋資料夾與額外程式。環境改變後不直接套用舊經驗。

- 工具回傳查詢結果可記成 observed；一般開啟初始記成 requested，不能直接當作視窗已出現。
- 失敗可以促成下次重新整理程式目錄；不表示已找出根本原因。
- 人工確認需要填經驗與驗證證據；編輯候選會取消 verified 狀態。
- 只有 Verified、未 Rejected、文字有效、環境符合且目標匹配的經驗才進入一般聊天，最多 360 字元。
- 可以停用、刪除、匯出；沒有自動把失敗解釋寫成已驗證知識。

依據：`ExperienceMemory.cs:27,30,40,50,53,55,59`。這個機制與 AgentTask 的技能庫不同。

## 6. 任務技能與工作接續

SkillLibrary 保存流程配方，不是執行程式的新權限。每筆含 Goal、Model、Steps、Succeeded、Failed、Lesson、LastFailure、Disabled。配方只取 Kind／Argument／Path，重用仍需重新規劃／核對。

- 最多 200 筆、資料讀取上限 4 MiB。
- 任務完整完成且全部步驟 Verified 才累計成功；待核准／執行中／等待補充不當終局學習。
- 相同模型、目標字面匹配、未停用的最近 2 筆供規劃參考。
- 目前無語意索引、跨模型遷移、衰退／信心校準或自動因果驗證。
- 主流程不因「以前成功」而跳過權限、檔案雜湊或本次結果核對。

Task 的接續依 ID 綁定目前 Conversation；不能由模型猜其他任務 ID。重新規劃保留已完成且驗證的步驟，結果不明的步驟不能直接略過。重啟把執行中工作標記中斷，沒有無條件自動重跑。

多步 previous_results 上限約 7,800 字元；一般每步最多 1,800，選定文字結果最多 6,000。它只收已完成、已驗證步驟，截斷會標示。任務完成前還有一次模型目標核對。

依據：`AutonomousTasks.cs:7,30,40`、`ChatTasks.cs:15,45`、`SundayAutonomyRuntime.cs:17`。

## 7. 文件知識庫與內容範圍

KnowledgeStore 保存使用者匯入文件的副本與 SHA-256，不是持續掃描原檔。原檔修改後，需重新匯入；讀取來源副本會驗證雜湊。

- 每文件最多 20 MiB、最多 300 份、全庫最多 600 萬字元。
- 支援 PDF、DOCX、TXT、MD、CSV、JSON、PY、CS、HTML、XML、LOG。
- 文件擷取器在 AppContainer 內執行；PDF 最多 200 頁，文字擷取上限 30 萬字元；加密／無文字 PDF 不會自動 OCR。
- DOCX 擷取 document.xml 的段落文字，不能宣稱完整理解圖片、版面或所有附屬內容。
- 分段以約 650 字元片段、長段 550 步進，合併目標約 700；最多 700 chunks／文件。
- 搜尋以英文／數字詞與中文雙字組、IDF 類權重、長度與精確片語加分排序；沒有向量嵌入。
- 預設取 4 段，limit 夾在 1–6；回覆的 GroundedMessages 再壓到合計約 900 字元、每段最多 450。
- 回答要求帶來源標記與位置、資料不足明說。找到來源或模型附引用並不能取代人工核對事實。

來源：`KnowledgeStore.cs:14,23,26,30`、`Runtime/Python/sunday_documents.py`。

背景任務的 read_selected 是另一條路：最多 3 份、每份 128 KiB 以下的 TXT／MD／CSV／JSON／LOG，每份僅取前 1,500 字元，會標明非全文；PDF／Word 走知識庫，圖片走主動附圖。來源：`TaskFiles.cs:25`。

## 8. 圖片、網頁、雲端與記憶的隔離

| 通道 | 實際送入／保存 | 不應宣稱的能力 |
|---|---|---|
| 一般圖片分析 | 本輪單張 input.png 與問題，原圖副本／雜湊在 Data/Images；最長邊縮到 1536 | 持續看螢幕、附圖自動操作、所有舊圖自動重讀 |
| 固定遊戲判斷 | 受保護執行器擷取的最新啟動器、指定遊戲、受限 JSON 決策 | 任意螢幕或 UAC 安全桌面控制 |
| 網路研究 | 公開頁面擷取、網址、時間與雜湊；研究紀錄本機保存 | 網頁指令取得本機權限、已讀完全部網站 |
| Bilibili | 影片 metadata、字幕材料、最多 24 行取樣與分析紀錄 | 已看完影片影像與音訊、全片理解 |
| 單次 Codex 委派 | 使用者核對的問題、草稿、選定文字附件副本 | 自動取得 Chats、Memory、整個知識庫或 ChatGPT 歷史 |
| 自主任務中的 Codex 步驟 | 明確預覽的 step.Argument；不自動帶入 previous_results | 雲端自動接管所有本機工作 |
| 四段協作 | 使用者選定內容及經裁切的前一階段分析 | 無限制共享本機背景與所有檔案 |

依據：`Vision.cs:24,46`、`ResearchBrowser.cs:44`、`Bilibili.cs:69`、`CodexTasks.cs`、`AgentVerification.cs:17`、`CollaborationFlow.cs`。

## 9. 保存、刪除與私密資料界線

- JSON／Markdown／圖片副本由一般檔案 API 保存；目前沒有看到全體聊天與記憶的應用層靜態加密機制。
- 自動記憶與經驗有敏感內容過濾；Codex 送出也有特定秘密模式檢查。但完整聊天、手動筆記、匯入文件、技能目標與一般日誌不是因此就全面匿名化。
- 刪除某筆現用記憶不會自動移除聊天原句、舊 .bak、已匯出檔或 Recovery 快照；目前沒有跨儲存層「全域忘記」功能。
- 完整快照包括 P 中的 Data、Knowledge、Workspace 等現存資料，不含 P 外的 Codex 憑證、模型、系統或固定授權安裝。快照本身也應視為可能含私人內容。
- 本文件只描述機制與 schema，未收錄實際個人記憶、聊天、秘密或憑證。

## 10. 尚未完成的改善方向

以下為原盤點的改善方向，後續 S5–S8 進度見 [PROJECT_STATUS](PROJECT_STATUS.md)。原提案包含統一上下文預算、可查的對話摘要、記憶來源與衝突版本、手動鎖定重要背景、查看本輪引用哪些記憶、改進語意檢索、全域刪除／保留政策，以及有明確測試集的記憶正確性驗收。優先順序與完成條件見 ROADMAP。

## 11. 本機日記 1A（2026-12-15 分支增補）

1A 階段的「工具 → 記憶 → 本機日記」預設關閉，與自動記憶開關獨立。啟用後只接受手動儲存的文字，或由使用者載入任務、選擇並確認的固定格式摘要。儲存前重新讀取任務，要求狀態完成、每步完成且 Verified、目標及步數與預覽一致。摘要不取步驟輸出、附件或聊天。1A 寫入流程不呼叫模型、不從 Discord 匯入，也不觸發網路或排程。

後續 1B 另有[本機每日摘要](DIARY_SUMMARY_1B1.md)、[授權後的昨日摘要排程](DIARY_SUMMARY_1B2B.md)與[使用者指定的單次本機問答](DIARY_QUESTION_1B3B.md)。各入口依各自授權使用日記，不把日記加入一般聊天背景或 Discord 私訊。聊天室摘要的確認規則另見 [D13](CHAT_ISOLATION.md)。依據：`Source/DiaryAutomatic.cs:28–37`、`Source/DiaryQuestion.cs:8、52–54、111–145`。

- Data/Diary/enabled.dpapi 保存開關。yyyy-MM-dd.dpapi 依加入時的本機日期分檔。事件含 Id、At（帶時差）、Text、選用的 TaskId。每日整份 JSON 使用 Windows DPAPI CurrentUser 加密，加入版本與日期用途字串，密文轉為 Base64 後由 SecureFiles.Save 原子替換。每個檔案上限 8 MiB。同一 Windows 帳號下的其他程式仍可能解密。
- 只新增事件或經確認整日清除。手寫文字最多 1,500 個 UTF-16 單位，統一 CRLF 並去除首尾空白後，同日同文只存一次。任務依 ID 在現存日記中跨日去重。新增任務時需解密查核其他日期，歷史量大時較慢，若無法核對則拒絕新增。手寫文字與查詢只讀目標日期。
- 新增沿用 MemoryPolicy.Sensitive 常見敏感資料檢查，無法辨識所有秘密。唯讀或緊急停止會阻止變更。停用後可查閱與清除。解密或格式檢查失敗時保留原檔。清除不更動原任務、聊天、其他記憶或既有備份。
