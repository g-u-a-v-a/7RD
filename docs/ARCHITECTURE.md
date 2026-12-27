# Sunday 系統架構

盤點日期：2026-12-11（Asia/Taipei）。本文件是原始碼與磁碟設定的靜態盤點，沒有修改或重新部署功能，也沒有在本次盤點重跑模型、遊戲或整套測試。

**判定方式**：「已實作」代表目前建置／介面有可達的程式流程；「部分實作」代表較大需求只有受限子集；「尚未實作」代表目前正式版未找到相應的入口與執行鏈。已實作不等於現在已啟用、已有資料，或在所有環境都驗收成功。

原盤點以 `P` 表示正式版根目錄，`W` 表示當時的工作區。下方目錄樹與磁碟狀態沿用當時記錄。在[本儲存庫](..)中，`Source/` 與 `docs/` 位於同一層。原始碼行號僅供定位，版本變更後需重新核對。

## 1. 版本與專案邊界

- 對外名稱是 **Sunday**；可執行檔與 C# 命名空間仍為 `WhaleDesk.exe`／`WhaleDesk`。Sunday 是桌面助手，不是重新訓練或改名後的 Qwen 權重。
- 原盤點時，W 主要存放工作階段、測試候選與備份資料，階段原始碼位於 `work/SundayCoreStage6Games/Source`，部署位置為 P。
- 以 `P/Tests/Reports/GameExpansion/candidate-manifest.json` 為版本依據，本次核對 61 個 Source 檔案均符合清單；最新階段副本也符合。主程式 SHA-256：
  `D4283629F38CE22DADBDD0E2190D18F5956E86BF40C23C3395495266FBF350F4`。
- `work/games-current-state.json` 的 `ProductionExpectedHash` 是部署前的版本守門值，不能誤當目前正式版雜湊。
- Source 共 59 個 C#、1 個 XAML、1 個 PowerShell。P 未找到 csproj；建置由 [Build.ps1](../Build.ps1) 直接呼叫 .NET Framework 的 C# 編譯器。
- 下列架構描述自有程式及依賴接點；不把第三方 Python／pypdf 的內部實作、歷史候選、聊天資料或備份當作 Sunday 現行功能。原始碼盤點也不等同反編譯每個外部二進位檔。

## 2. 整體架構

```mermaid
flowchart TD
    U[使用者：桌寵／聊天／工具面板] --> UI[WPF 桌面介面]
    UI --> RT[SundayRuntime：一般聊天與工具回合]
    RT --> LP[LocalSundayModel／LocalClient]
    LP --> LM[LM Studio 本機 API／Qwen]
    RT --> LT[LocalSundayTools／LocalTools]
    LT --> POL[SafetyPolicy／範圍與參數核對]
    LT --> FS[檔名索引／程式目錄／檔案預覽]
    RT --> DATA[本機 JSON：對話／背景／經驗／任務]
    LT --> TASK[ChatTaskService：背景佇列]
    TASK --> AUTO[SundayAutonomyRuntime：逐步判斷與驗證]
    AUTO --> ACT[AgentActions／AgentVerification]
    ACT --> WEB[ResearchBrowser／Bilibili]
    ACT --> WORK[WorkService／知識庫／檔案整理]
    WORK --> BOX[離線 Python AppContainer]
    ACT --> TE[SundayTaskEngine]
    UI --> TE
    TE --> CX[CodexTaskExecutor／app-server]
    CX --> CLOUD[使用者選定的 Codex 雲端模型]
    LT --> AWAY[AwayFlow：三款固定遊戲流程]
    AWAY --> BROKER[受保護的 SundayApprovedRunner]
    BROKER --> GAME[HoYoPlay／指定遊戲]
    UI --> REC[BackupService／SundayRecovery]
```

### 三種執行生命週期

1. **一般聊天**：`ChatWindow.Send → SundayRuntime.Run → ISundayModel.Plan → 已提供工具檢查 → ISundayTools.Execute → 結果保存／驗證`。查詢後可再交模型決定下一步，一輪最多 3 個工具步驟。遇到缺資訊會保存結構化求助，交模型整理追問；不把文字「已完成」當操作證據。
2. **背景多步任務**：聊天工具 `create_task` 產生計畫，確認後 `continue_task` 排入 `ChatTaskService`。每個步驟由本機模型判斷 `execute/ask_user`，宿主再執行與驗證；最後另核對原始目標。最多 8 步，佇列最多 8 個工作，循序處理。規劃提示建議最多 6 步，結構驗證硬上限仍是 8 步。
3. **可選 Codex 委派**：`SundayTaskEngine → ISundayTaskExecutor → CodexTaskExecutor`。核對送出內容、帳戶、工作目錄與權限設定，保存執行識別碼與結果，核對完成紀錄與產物雜湊。不是所有聊天自動送到 GPT。

依據：`App.cs:82,129`、`SundayRuntime.cs:10,56`、`SundayProviders.cs:17`、`ChatTasks.cs:11,40`、`SundayAutonomyRuntime.cs:20`、`SundayTaskEngine.cs:17,27`。

### 核心狀態與中斷

一般核心紀錄包含 `queued/planning/executing/verifying/completed/needs_input/incomplete/failed/cancelled/unverified`，委派另外使用 `connecting/awaiting_review`。背景 AgentTask 另有中文狀態，不是同一個 enum。重啟會把未結束工作標記中斷，保留證據，不自動重送有副作用的步驟。

`ResultVerified`、`AgentStep.Verified` 的意義依證據類型而異：可能是視窗已出現、檔案雜湊一致、Python 正常結束，或已生成分析。不能概括成「答案已證明正確」。參見 `AgentVerification.cs:29`。

## 3. 目錄結構與資料位置

```text
W/
├─ docs/                         本次新增的五份文件
└─ work/
   ├─ SundayCoreStage6Games/      最近階段來源與 Validation 驗收材料
   ├─ SundayCoreStage*/           歷史階段
   ├─ Sunday-before-*/            歷史還原副本
   ├─ *-review*/、*.zip           審查副本
   ├─ Prepare-* / Deploy-*        建置準備與部署腳本
   └─ *-deployment.json / *-current-state.json

P/
├─ WhaleDesk.exe / WhaleDesk.exe.config / WhaleDesk.ico
├─ SundayRecovery.exe
├─ SundayApprovedRunner.exe      安裝來源副本
├─ Build.ps1
├─ Source/                       自有 C#、Chat.xaml、圖示複製腳本
├─ Assets/SundayV2/               manifest、PNG 影格、動畫、圖示
├─ Data/                         設定、聊天、記憶、任務與稽核
├─ Runtime/Python/               嵌入式 Python、pypdf、文件擷取器
├─ Runtime/dependencies.json     已打包依賴的版本紀錄
├─ ThirdParty/dsh-bili-whale/     LICENSE、NOTICE.md
├─ Tests/                        測試原始碼、執行腳本與 Reports
├─ Recovery/Snapshots/           Sunday 快照；其他復原子目錄依操作產生
└─ SandboxRuns/                  隔離執行暫存

依功能按需建立、目前不一定存在：
P/Knowledge/                     index.json、Sources 文件副本
P/Workspace/                     Projects、Tasks、Versions、CodexJobs
P/Data/Tasks、Collaborations、WebResearch、Bilibili
```

目前 Data 已觀察到 `Chats/Images/RuntimeTasks/AwayRuns/AwayDecisions/Audit`，以及設定、手動背景筆記、程式別名、經驗與檔名索引。**未觀察到** `auto-memory.json`、`skills.json`、`safety.json` 與 `Knowledge/index.json`；這表示未落盤／使用預設或尚無資料，不能直接推論模組未實作。

程式目錄外的接點：

| 位置／資源 | 用途 | 備份邊界 |
|---|---|---|
| `%LOCALAPPDATA%/Sunday/Codex` | Sunday 專用 Codex 設定、由 Codex 管理登入 | 不在 P 快照內；文件不讀取或匯出登入憑證 |
| `%LOCALAPPDATA%/Sunday/BrowserRuns/<id>` | 獨立 Edge 暫存設定檔 | 不沿用使用者日常瀏覽器狀態 |
| `%ProgramFiles%/SundayApprovedRunner` | 受保護執行器、approval.json、固定流程紀錄、ACL 備份 | 不在 P 快照內 |
| Windows 排程 `Sunday-Approved-ZZZ` | 固定授權按需啟動；名稱保留舊版相容 | 不是一般背景排程工作引擎 |
| HKCU Run 的 `Sunday.DesktopAssistant` | 使用者登入 Windows 後啟動桌寵 | 不等於開機前服務或自行登入 |
| LM Studio 模型與 HoYoPlay 遊戲目錄 | 外部模型／遊戲資產 | 不在 P 快照內 |

`docs/` 已納入版本控制。部署時是否包含文件、完整備份是否涵蓋文件，須另核對部署內容與備份清單。

## 4. Source 檔案責任對照

以下涵蓋 Source 的全部 61 個檔案；「入口」不代表每個功能本次都重新實測。

| 模組 | 檔案 | 責任／建置關係 |
|---|---|---|
| 桌面啟動 | App.cs | Main、Host、PetWindow、ChatWindow、設定、快捷鍵、聊天入口 |
| 聊天畫面 | Chat.xaml | 執行時由 XamlReader 載入，不能只保留 exe 就移除它 |
| 動畫 | AnimatedSpirit.cs | 素材驗證、影格載入、狀態時間軸、呈現 |
| 歷史外觀 | SundayView.cs | 舊程式繪製與資產輸出；目前 Build.ps1 未編入主程式 |
| 圖示工具 | New-Icon.ps1 | 將 SundayV2 圖示複製到程式圖示；不是執行時入口 |
| 設定／模型 | Core.cs | Settings、Message、Conversation、Storage、ContextBuilder、LocalClient、串流協定 |
| 模型啟動 | ModelStartup.cs | lms CLI、已載模型檢查、9B／35B 設定、本機 API 準備 |
| 登入啟動 | WindowsStartup.cs | HKCU Run 開關 |
| 一般核心 | SundayRuntime.cs | 模型／工具／儲存介面、單回合狀態、證據、中斷紀錄 |
| 提供者 | SundayProviders.cs | 本機模型與工具 adapter、求助、參數及來源核對 |
| 執行紀錄 UI | RuntimePanel.cs | 核心任務紀錄檢視 |
| 委派核心 | SundayTaskEngine.cs | 任務執行器介面、Codex adapter、結果驗證 |
| 自主任務 | AutonomousTasks.cs | 計畫 schema、技能庫、AgentActions、歷史與重規劃 |
| 逐步核心 | SundayAutonomyRuntime.cs | 每步模型判斷、執行、驗證、最終目標核對、失敗求助 |
| 證據核對 | AgentVerification.cs | 本機操作／委派、各種類型的結果驗證 |
| 聊天任務 | ChatTasks.cs | 對話綁定、零參數任務工具、背景佇列、停止／恢復 |
| 任務呈現 | TaskCards.cs | 任務卡片、結果縮圖／預覽、任務中心與選項 |
| 選定檔案 | TaskFiles.cs | 類型／日期篩選、雜湊核對、文字擷取、選定檔案整理 |
| 一般工具 | LocalTools.cs | 工具 schema、程式目錄、別名、啟動／檔案開啟、搜尋範圍 |
| 求助接續 | OperationHelp.cs | 候選位置、確認／取消、單檔位置記憶 |
| 工具 UI | Toolbox.cs | 所有工具頁籤及入口、搜尋範圍管理 |
| 檔名索引 | FileIndex.cs | FileSystemWatcher、增量更新、新檔標記；也含 MemoryNotes |
| 檔案預覽 | FilePreview.cs | 搜尋結果圖片縮圖與放大 |
| 系統資訊 | SystemMonitor.cs | CPU、RAM、磁碟、GPU 引擎與專用顯存取樣 |
| 背景記憶 | AutoMemory.cs | S1 明確記住、驗證與儲存，舊分類佇列已凍結 |
| 記憶 UI | MemoryPanel.cs | 手動／自動背景筆記、修改、刪除、開關與匯出 |
| 經驗資料 | ExperienceMemory.cs | 操作條件、失敗／觀測、人工驗證、引用、匯出 |
| 經驗 UI | ExperiencePanel.cs | 經驗的確認、修正、停用、刪除 |
| 檔案邊界 | SecureFiles.cs | 限定路徑、連結檢查、JSON、雜湊、原子保存；三個 exe 共用 |
| 權限 | SafetyPolicy.cs | ActionOrigin、單次核准、唯讀／停止、稽核、隔離自檢 |
| 隔離 | SandboxRunner.cs | AppContainer、Job Object、Python 子程序限制 |
| 工作產物 | WorkService.cs | 隔離執行、輸入副本、工作檔寫入、版本、匯出 |
| 聊天工作工具 | SecureTools.cs | 知識查詢、Python、工作檔讀寫工具 adapter |
| 安全 UI | SecurePanels.cs | 具體操作核准、權限、工作區、知識庫、備份頁 |
| 快照 | BackupService.cs | ZIP 清單、完整性驗證、還原交易及回滾 |
| 復原程式 | RecoveryEntry.cs | SundayRecovery.exe 入口；待主程式退出後復原 |
| 文件檢索 | KnowledgeStore.cs | 匯入副本、分段、關鍵詞排序、來源引用 |
| 雲端連線 | CodexConnection.cs | 專用設定、CLI app-server、JSON-RPC、通知、拒絕額外授權 |
| 雲端任務 | CodexTasks.cs | 輸入預覽／敏感字串檢查、副本、結果保存／匯入 |
| 雲端 UI | CodexPanel.cs | ChatGPT 登入、帳戶／可用模型／用量、分析／開發 |
| 四段協作 | CollaborationFlow.cs | Qwen 分析 → Codex 模型審查 → Qwen 修正 → Codex 模型統整 |
| 研究／任務 UI | AgentPanels.cs | 研究瀏覽器、檔案整理、任務與技能 |
| 公開網頁 | ResearchBrowser.cs | 獨立 Edge CDP、Google 搜尋、GET／公開網址限制、內容與截圖 |
| 影片材料 | Bilibili.cs | 公開影片資料、字幕、快取、文字材料分析 |
| 影片 UI | BilibiliPanel.cs | 選片入口、讀取、字幕匯入、分析、歷史 |
| 整理檔案 | FileOrganizer.cs | 類型／月份預覽、完整副本、搬移、撤銷及衝突處理 |
| 圖片分析 | Vision.cs | 圖片匯入／雜湊、模型能力確認、單圖分析 |
| 圖片 UI | VisionUi.cs | 選圖、貼上、原圖檢視、再問這張 |
| 啟動證據 | LaunchFlow.cs | 等待 Windows、啟動器／遊戲辨別、原請求再檢查 |
| 啟動 UI | LaunchUi.cs | 再檢查與遊戲主程式驗證位置 |
| 固定遊戲 | AwayGames.cs | 三款遊戲 profile、名稱與參數、授權格式相容 |
| 固定協定 | AwayProtocol.cs | 設定、請求／回覆、路徑／雜湊／ACL 驗證、named pipe framing |
| 固定流程客戶端 | AwayClient.cs | 排程／pipe、圖片判斷、有限等待、單次啟動、紀錄與清理 |
| 按鈕核對 | AwayButtonTarget.cs | 畫面候選按鈕幾何、黃底與 hover 狀態、位置修正 |
| 固定流程 UI | AwayPanel.cs | 環境檢查、安裝／更新／移除、啟用與執行紀錄 |
| 固定流程 broker | AwayBroker.cs | 單工作序列、身份綁定、防重送、觀察／點擊／取消 |
| 原生畫面 | AwayNative.cs | 互動桌面、指定視窗、截圖、新鮮度、受限點擊 |
| 受控程序 | AwayProcess.cs | 固定路徑啟動、程序／帳戶／工作階段驗證 |
| ACL 管理 | AwayAcl.cs | 授權目錄權限預覽、備份、套用與條件式還原 |
| 安裝回滾 | AwaySetupRollback.cs | 安裝各階段出錯時的復原步驟 |
| 授權程式入口 | AwayEntry.cs | SundayApprovedRunner.exe 安裝、檢查、移除、服務入口 |

## 5. 模型與執行依賴

| 依賴 | 程式碼所用方式與限制 |
|---|---|
| Windows x64、.NET Framework 4.8 | WPF + WinForms 系統匣／檔案對話框；P/WhaleDesk.exe.config 宣告 v4.8 |
| LM Studio | HTTP loopback API；一般聊天 /v1/chat/completions，模型能力檢查 /api/v1/models。舊記憶分類器保留 /api/v1/chat 路徑，S1 不排程分類 |
| lms.exe | 啟動／載入由 CLI 處理，不包含下載模型功能；設定中的自訂模型可沿用已載入狀態 |
| Qwen 9B Q4 | 預設識別名 qwen3.5-9b-q4；自動載入指定 GGUF，context 8192、gpu 0.75、parallel 1 |
| 舊 Qwen 35B Q3 | 保留識別名 qwen3.5-35b-a3b-q3；context 4096、gpu 0.35、parallel 1 |
| 嵌入式 Python | dependencies.json 記錄 3.14.10，文件擷取依賴 pypdf 7.2.0；這是打包紀錄，不代表線上最新版本 |
| Codex CLI | 從 PATH 或已安裝 Codex app 路徑尋找，以 app-server --stdio 連接；不是直接 OpenAI API Key 呼叫 |
| Edge | Sunday 建立獨立 profile 及 CDP 連線，不操控使用者既有登入分頁 |
| HoYoPlay | 固定安裝位置、遊戲與版本雜湊；更新後可能需要重新核對授權 |

依據：`ModelStartup.cs:45,54`、`Core.cs:58,86`、`AutoMemory.cs:114`、`CodexConnection.cs:14,23`、`ResearchBrowser.cs:20`、`Runtime/dependencies.json`。

## 6. 設定檔清單

| 設定／資料 | 結構與用途 | 目前盤點狀態 |
|---|---|---|
| Data/settings.json | Endpoint、Model、AutoStartModel、PetX/Y、LocalToolsEnabled、SearchFolders、ExtraApps | loopback:1234、9B、自動載入與工具啟用；4 個搜尋資料夾、3 個額外程式。未列私人路徑 |
| Data/away-settings.json | Enabled | true；實際固定授權仍需獨立驗證 |
| Data/safety.json | Version=1、ReadOnly、ScriptsEnabled、KnowledgeEnabled、AutoBackup | 未見檔案；程式預設 ReadOnly=false，其餘三項 true；損毀時拒絕操作 |
| Data/auto-memory.json | Enabled、SuppressContext、Revision、Facts、Explicit、Pending、Seen | 原盤點未見檔案。新建時 Enabled 預設為 true，允許在符合條件時明確記住，舊 Pending 不自動套用（AutoMemory.cs:23–28、86–105） |
| Data/memory.json | Text | 已存在；不在文件轉錄內容 |
| Data/experiences.json | Version、Enabled、Cases | 已存在；不轉錄個人經驗內容 |
| Data/app-aliases.json | Alias、AppId、Name、Path、Arguments、SourceMessageId、Updated 陣列 | 已存在；不轉錄私人名稱與路徑 |
| Data/file-locations.json | Name、Path、Source、Updated 陣列 | 按確認位置時建立 |
| Data/game-launch-profiles.json | 啟動器／請求名稱對應的遊戲路徑與雜湊 | 用於一般啟動的後續驗證，不等同高權限授權 |
| Data/skills.json | Version、Enabled、Items | 未見檔案；參見 MEMORY_DESIGN |
| Assets/SundayV2/manifest.json | 512×768、24fps、七個狀態的影格／循環／長度 | 已存在；idle/thinking/touch/work/done/error/rest |
| Sunday 專用 Codex/config.toml | sunday-read/sunday-work、keyring、停用外部工具與網路等 | 已存在；只核對非敏感設定 |
| 受保護 approval.json | 版本、帳戶綁定、固定路徑、各遊戲與 UI 程式雜湊 | 由安裝器管理，不在文件複製帳戶識別或完整內容 |

`Source/Chat.xaml` 是畫面定義；`Build.ps1` 是建置設定。`*.bak`、`settings.json.pre-codex` 是歷史副本，不是另外的有效設定來源。此表保留 schema 與必要非敏感值，未匯出任何 API Key、Token、密碼或登入資料。

## 7. 權限與信任邊界

- 本機模型只提出已提供 schema 的呼叫。字串、檔名、網頁、文件、經驗與外部建議均以資料處理；實際權限由宿主檢查。
- `SafetyPolicy` 區分 UserInterface／LocalModel／ExternalAdvisor。外部 advisor 不能直接操作本機。對外資料與寫入／程式執行有具體核對視窗；單次 permit 綁定內容 fingerprint 並只消耗一次。
- Python 使用無網路 capability 的 AppContainer，單一程序、512 MiB 記憶體、32 MiB 輸出監測與時間限制；隔離自檢失敗時不降級成普通程序。這和 Codex 自己的受限工作區是兩套不同機制。
- Codex 只取得核對過的問題、草稿與附件副本；專用設定要求 OS keyring 管理憑證。原始專案不直接交給開發引擎寫入，結果匯入另行核對。
- 固定遊戲執行器在首次安裝時取得管理員核准，後續只接受固定動作。它沒有任意 shell、任意鍵盤滑鼠、替人登入或操作 UAC 安全桌面的能力。詳細現況見 PROJECT_STATUS。
- 部分工具面板屬使用者直接操作入口；「模型先判斷」適用聊天與自主步驟，不應寫成每個 UI 按鈕或背景索引事件都經過模型。

## 8. 建置、測試與文件維護

Build.ps1 產生主程式、SundayRecovery、SundayApprovedRunner。核心、復原、授權程式各有不同來源清單；不得因 Source 內有某檔就當作正在使用。執行時還需 Chat.xaml、動畫及對應依賴。

Tests 包含單元／協定／面板／實機 probe 與各階段報告。本次核對 GameExpansion manifest 的 18 份報告雜湊一致、列計 232 個通過項目；並非全專案最新總覆蓋率。本次未重跑測試。來源、設定與可執行檔的未變更核對結果記錄於 PROJECT_STATUS。

下一次修改後應同步更新：版本來源與雜湊、功能矩陣、資料 schema、上下文預算及行為提示。SYSTEM_PROMPT.md 是說明文件，現行程式不會自動讀取它。
