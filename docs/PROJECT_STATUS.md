# 7RD 目前功能與開發進度

7RD（Seven Rest Days，七休日）是系統名稱，Sunday 是系統內的助手本體。

更新日期 2026-12-23（Asia/Taipei）。

- [主副聊天室 S6 本機分段摘要](CHAT_ROOMS_S6.md) 在 feature/chat-rooms-s6（基底 main 9538847）完成手動候選、人工修正、確認後供 S5 讀取及隔離預覽。S6 54/54。本機 Qwen 同組 96 則合成對話兩次各保留 12/12 項，1 處語意待抽查。2026-12-23 00:28–00:35（Asia/Taipei）Master 在 68047bd 完成 S6 合成預覽真人驗收，八項全過（候選生成、確認前組裝摘要數為 0、確認後進入 S5、重新生成不覆蓋、拒絕候選、人工修正、第二段確認、副室隔離）。Master 批准合併進 main，先不部署。正式聊天未接線。

- [主副聊天室 S5 上下文預算與隔離](CHAT_ROOMS_S5.md) 在 feature/chat-rooms-s5（基底 main 8ce18e6）完成合成組裝與隔離預覽。S5 35/35，8K 合成長對話納入 63 則。摘要與記憶來源預設為空，正式聊天未接線。2026-12-22 Master 合成預覽真人驗收全過（A/B/C 室隔離、4K/8K 切換、封存唯讀截斷），批准合併進 main，先不部署。

- [主副聊天室 S4 舊對話遷移](CHAT_ROOMS_S4.md) 在 feature/chat-rooms-s4（基底 main dae14da，已含 S3）完成合成遷移引擎與隔離預覽，2026-12-22 Master 合成預覽真人驗收全過（dry-run、IMPORT 67 則、冪等重跑、ROLLBACK 雜湊相符），批准合併進 main，先不部署。舊 Message 缺逐則時間，Source 無法可靠區分通道，預覽以合成對照表驗證，缺證據整室待決。正式聊天與舊資料維持原狀。S4 33/33、S3 26/26、S2 24/24、隔離 51/51，一般回歸重試後 26/31，五支既有失敗在 dae14da 重現。

- [主副聊天室 S3 基本介面](CHAT_ROOMS_S3.md) 在 feature/chat-rooms-s3（基底 main 9e5540a，已含 S2）完成隔離實作，2026-12-22 Master 隔離預覽真人驗收全過（主室置頂、建室、訊息與草稿隔離、改名、封存唯讀、取消封存、跨段分頁），批准合併進 main，先不部署。僅合成預覽接線，正式聊天與舊資料不變。S3 26/26、S2 24/24、隔離 51/51，一般回歸重試後 26/31，五支既有失敗在基底重現。

- [主副聊天室 S2 儲存層](CHAT_ROOMS_S2.md) 在 feature/chat-rooms-s2（基底 b808382）完成隔離實作，2026-12-22 Master 隔離預覽真人驗收全過（主室置頂、兩室序號隔離、主室封存被拒、封存／恢復保留、改名、66 則滾 2 段），批准合併進 main，先不部署。正式聊天與舊資料維持原狀。合成測試 24/24、既有隔離 51/51，既有 32 支腳本重試後 27 支通過。Away、DesktopBehavior、Sandbox、SecureFeature、Startup 五支失敗在基底亦重現。

- main bf97bf0 已整合日記 1A 至 1B-3B、生物鐘 2A/2B、發言批准 3A/3B、桌面主動搭話 4A 與 Discord 主動搭話 4B。3B 由使用者於 12 月 19 日 16:39 確認收件一則、核銷一次。
- 4B 已由使用者確認收到一則私訊，核銷 1/3。本次整合 89b92dc 的 Codex 搜尋與 LM Studio 連線狀態補強，保留批准後的新輸入取消分類。本次未部署，原始碼進度不代表執行中的版本。
- 以下保留 2026-12-11 的靜態盤點與當時的行號。後續功能以各切片的驗收紀錄為準。

**判定方式**：「已實作」代表目前建置／介面有可達的程式流程；「部分實作」代表較大需求只有受限子集；「尚未實作」代表目前正式版未找到相應的入口與執行鏈。已實作不等於現在已啟用、已有資料，或在所有環境都驗收成功。

正式版根目錄（以下稱 `P`）：[WhaleDesk](..)。文中的 `Source/檔名.cs:行號` 均相對於 P；行號是本次版本的定位提示，修改程式後需重新核對。工作區根目錄（以下稱 `W`）：[Sunday](..)。這五份文件放在 W/docs。

## 1. 本次盤點結論

目前已有可使用的 Windows 桌寵、本機模型聊天、受限本機工具、背景任務核心、可選 Codex 委派與三款遊戲的固定授權啟動流程。**尚未形成可以透過通訊軟體遠端完成所有電腦管理工作的通用助手。**

需分開看三件事：

1. **程式已實作**：有實際入口、呼叫鏈與保存／錯誤處理。
2. **部署設定／資料已存在**：例如目前模型設定是 9B、遊戲流程 Enabled=true；自動記憶、技能、知識庫資料檔目前未見。
3. **驗收證據**：既有測試與實機報告的適用範圍、版本及時間。本次沒有重新實測連線與遊戲。

## 2. 功能矩陣

| 功能 | 狀態 | 實際範圍與限制 | 主要程式碼依據 |
|---|---|---|---|
| Sunday 桌寵與七種動畫 | 已實作 | v2 PNG 影格；待機、思考、互動、工作、完成、錯誤、休息；大小依桌面 IconSize 約 1.5 倍計算 | App.cs:50；AnimatedSpirit.cs:20,60 |
| 點精靈開關聊天、系統匣、拖曳定位 | 已實作 | 再點可收起；子視窗仍開啟時先帶回子視窗 | App.cs:45,46,50 |
| 隨時喚出與緊急停止 | 已實作 | Ctrl+Alt+W；Ctrl+Alt+Esc 停止工作並進入停止狀態；快捷鍵衝突會提示 | App.cs:38；SafetyPolicy.cs |
| 登入 Windows 後啟動 | 已實作 | HKCU Run 選項；--startup 先只顯示桌寵，不含自動登入 Windows | WindowsStartup.cs:5；App.cs:42,158 |
| 開啟助手自動載入模型 | 已實作 | 9B Q4／35B Q3 固定 profile；沿用已載入模型、避免重複載入；不自動卸載其他模型或下載模型 | ModelStartup.cs:45,54 |
| 本機繁中聊天與串流 | 已實作 | LM Studio loopback；保存聊天、停止／逾時、不完整回答標示；模型品質仍有限 | Core.cs:43,57；App.cs:129 |
| 聊天動作先經模型 | 已實作 | 工具可用集合仍依請求規則挑選，最後須有有效模型工具呼叫；QuickCommand 不在聊天中直接代替模型執行 | SundayRuntime.cs:56；SundayProviders.cs；LocalTools.cs:57,63 |
| 多輪聊天上下文 | 部分實作 | 完整紀錄保存在 JSON，但送入模型只保留有限舊回合與本輪背景；沒有全歷史語意檢索或滾動摘要 | Core.cs:45；MEMORY_DESIGN |
| 長期背景與自動偏好記錄 | 已實作 | 手動 600 字筆記；自動記錄限定分類與明確原句；目前 auto-memory.json 未見，不能宣稱已積累自動背景 | AutoMemory.cs；MemoryPanel.cs；FileIndex.cs:11 |
| 操作經驗與失敗記錄 | 已實作 | 依目標／環境保存；人工確認的方法才進入聊天經驗上下文；未確認原因不當成事實 | ExperienceMemory.cs:40,59 |
| 程式別名與位置求助 | 已實作 | 明確對照、候選核對、確認／取消；不把一般聊天答應「記住」當保存成功 | LocalTools.cs:24,136；OperationHelp.cs |
| 新檔偵測與檔名搜尋 | 已實作 | 指定資料夾、FileSystemWatcher、增量更新、新檔已讀標記；依檔名／類型，不是內容理解或自動語意標籤 | FileIndex.cs:16,41,52 |
| 圖片縮圖與預覽 | 已實作 | 搜尋與任務結果有縮圖、放大；預覽本身不代表圖片已送入模型 | FilePreview.cs；TaskCards.cs |
| 開程式／一般遊戲捷徑 | 已實作 | 程式目錄、額外 exe、允許的 Steam／Epic URI；排除命令殼、安裝器等；同名要選擇 | LocalTools.cs:115,121,122,198 |
| 程式真的啟動的驗證 | 部分實作 | 區分已提交、程序、啟動器、遊戲視窗；有 PID／開始時間／路徑證據；無法保證遊戲已登入、載入主畫面或可玩 | LocalTools.cs:163；LaunchFlow.cs:9 |
| 找不到程式／檔案時求助 | 已實作 | 結構化待補資訊；本機模型整理追問；使用者提供正確位置後先核對候選再接續 | OperationHelp.cs；SundayRuntime.cs |
| 系統監控 | 已實作 | CPU、RAM、磁碟、Sunday 記憶體、GPU 最忙引擎及專用顯存合計，約 2 秒更新；不是溫度／風扇／功耗監控 | SystemMonitor.cs:28,31,48 |
| 權限開關、單次核准、稽核 | 已實作 | 唯讀、腳本與知識庫開關、緊急停止、內容 fingerprint、操作來源；不等於通用管理員代理 | SafetyPolicy.cs；SecurePanels.cs |
| 本機 Python 執行／開發 | 已實作 | 隔離、無網路、受限輸入副本、結果與失敗保存；不是任意主機 PowerShell 或套件安裝工具 | SandboxRunner.cs:19；WorkService.cs:14 |
| 工作檔寫入、版本與匯出 | 已實作 | 專用 Workspace/Projects、文字格式、寫入核對、版本副本；輸出匯出另核對目標 | WorkService.cs:25 |
| Sunday 完整備份與復原 | 已實作 | P 內快照、雜湊驗證、復原前快照、交易回滾、獨立復原程序；排除 Recovery、SandboxRuns | BackupService.cs；RecoveryEntry.cs |
| 整台電腦／模型／外部授權備份 | 尚未實作 | LM Studio 模型、Windows、外部帳戶憑證、Program Files 的授權器不在 P 快照範圍 | BackupService.cs:13,18 |
| 文件知識庫／基本 RAG | 已實作 | 匯入副本、PDF／DOCX／文字擷取、分段關鍵詞排序、來源引用；目前 Knowledge/index.json 未見 | KnowledgeStore.cs；Runtime/Python/sunday_documents.py |
| 向量檢索、掃描 PDF OCR、全資料自動知識庫 | 尚未實作 | 目前詞彙檢索與手動匯入；非向量庫，也不會自動讀取全磁碟文件 | KnowledgeStore.cs:26；SecurePanels.cs:44 |
| ChatGPT 登入與 Codex 連接 | 已實作 | 專用 Codex app-server、登入／帳戶／模型／額度查詢；不是 Sunday 自建 OAuth Token 儲存或直接 OpenAI Key API | CodexConnection.cs；CodexPanel.cs:25 |
| Codex 分析與副本開發 | 已實作 | 選定問題／附件、指定受限 profile、產物核對、核准後匯入；無隱式讀取全部私人記憶 | CodexTasks.cs；SundayTaskEngine.cs |
| Qwen＋雲端四段協作 | 已實作 | Qwen 分析→雲端審查→Qwen 修正→雲端統整；雲端經 Codex 選定模型，每段保留紀錄 | CollaborationFlow.cs |
| 任意聊天自動判斷後無提示送 GPT | 尚未實作 | 現有雲端入口為明確協作／任務設定與送出內容核對；無全局自動升級路由 | CodexPanel.cs；ChatTasks.cs；CodexTaskExecutor |
| 多步自主執行 | 已實作 | 固定種類、最多 8 步、模型逐步判斷、結果驗證、求助、剩餘步驟重排；不允許任意工具生成或擴權 | AutonomousTasks.cs:22,27；SundayAutonomyRuntime.cs |
| 背景佇列與任務卡片 | 已實作 | 最多 8 個待處理工作、循序執行、可收起聊天；關閉 Sunday 會中止，重啟需核對後接續 | ChatTasks.cs:40；TaskCards.cs |
| 經驗／技能累積 | 已實作 | 記錄流程成功失敗與配方，依目標及模型提供規劃參考；目前 skills.json 未見；不會更新模型權重 | AutonomousTasks.cs:7 |
| 自我訓練、微調、任意自我改程式 | 尚未實作 | 無訓練資料流程、LoRA／權重更新或自行部署核心的入口 | 現行建置來源、工具與任務 schema |
| Google 搜尋與公開頁面閱讀 | 部分實作 | 獨立 Edge、搜尋結果核對、公開 GET、截圖／文字；429／驗證挑戰會停止，無保證始終可讀 | ResearchBrowser.cs:9,20,36 |
| 通用已登入網站操作 | 尚未實作 | 不沿用日常瀏覽器登入狀態、不提交表單、不自動下載，沒有任意點擊頁面功能 | ResearchBrowser.cs |
| Bilibili 瀏覽與理解 | 部分實作 | 公開影片資訊＋可取得或手動匯入的字幕；最多取樣 24 行分析，沒有影片影像／音訊完整理解 | Bilibili.cs:50,69；BilibiliPanel.cs |
| B 站自主社交、日記與心情 | 尚未實作 | 原套件僅有限移植／參考，沒有整包啟用；無留言、私訊、投幣等執行鏈 | ThirdParty/dsh-bili-whale/NOTICE.md |
| 檔案整理／撤銷 | 已實作 | 指定資料夾頂層，類型／月份、日期篩選、指定檔案、預覽、備份、不覆寫、衝突保留 | FileOrganizer.cs；TaskFiles.cs |
| 單張圖片理解 | 已實作 | 選圖／貼圖、能力檢查、單圖分析與再問；不含持續螢幕讀取 | Vision.cs；VisionUi.cs |
| 無 API 應用程式的通用滑鼠鍵盤操作 | 尚未實作 | 只有受限遊戲啟動器的截圖／開始按鈕；沒有通用桌面操作工具 | AwayProtocol.cs:29；LocalTools.cs:72 |
| 原神／星穹鐵道／絕區零無人啟動 | 已實作（固定範圍） | 預先授權→模型辨識目前遊戲頁→一次開始→核對指定遊戲視窗；需已登入、未鎖定 | AwayGames.cs；AwayClient.cs；AwayBroker.cs |
| 通用 UAC 代按／最高權限任意管理 | 尚未實作 | 現行使用首次核准的受限執行器，不代按安全桌面；未授權的新操作仍會要求本人處理 | AwayNative.cs:25；AwayEntry.cs；AwayPanel.cs |
| 遊戲內操作、更新／登入／付款流程 | 尚未實作 | 畫面有相關狀態會等待或 ask_user，沒有自動完成這些操作 | AwayClient.cs:22 |
| 遊戲自動關閉 | 尚未提供一般功能 | 固定協定只含 start/observe/click_start/status/cancel；cancel 不是終止遊戲 | AwayProtocol.cs:29；AwayBroker.cs |
| Discord 私訊 | 部分實作 | 指定帳戶聊天、加密設定、選定對話與記憶、查停背景任務及固定遊戲啟動。未開放任意派工或傳檔 | DiscordBot.cs、DiscordStore.cs、DiscordPanel.cs |
| 手機端／遠端控制面板 | 尚未實作 | 目前是本機 Windows 桌面應用；沒有對外控制 API | App.cs；Core.cs:58 |
| 語音輸入／語音回覆 | 尚未實作 | 未找到 STT／TTS 入口與實作 | 現行 UI、建置來源與工具定義 |

## 3. 階段進度的可核對解讀

既有目錄為 `Tests/Reports/CoreStage1` 至 `CoreStage6`，另有 `GameExpansion`。不能把「第六階段完成」解讀為所有長期目標都完成。依現行程式可整理成：

| 累積階段 | 已形成的結果 |
|---|---|
| 核心抽離 | SundayRuntime 與提供者／儲存介面，任務生命週期與證據 |
| 可選執行器 | SundayTaskEngine、Codex 委派及結果核對 |
| 逐步自主核心 | 本機模型每步判斷、驗證、失敗求助、剩餘計畫調整 |
| 聊天任務／檔案處理 | 背景佇列、任務卡片、選定文字檔、篩選與報告 |
| 圖片與啟動證據 | 主動附圖、模型能力檢查、等待 Windows 與再檢查 |
| 固定授權遊戲流程 | 受保護執行器、單次按鈕、授權核對、安裝回滾 |
| 最新三款遊戲擴充 | 三個 profile、跨遊戲防串單、hover 按鈕、等待狀態與未點擊請求釋放 |

這是依現行模組對歷史階段的歸納；每階段詳細驗收請以相應報告為準，不把所有舊報告視為最新版本的重新測試。

## 4. 既有驗收證據

來源：[GameExpansion 報告目錄](../Tests/Reports/GameExpansion)。

本次只讀檢查發現：

- `candidate-manifest.json` 日期為 2026-12-11，61 個 Source 檔案雜湊與正式版相符。
- 清單中 18 份測試報告的實際雜湊均相符，所列通過數合計 **232**。
- `live-verification.json` 保存原神、星穹鐵道、絕區零各自 `game_window_observed` 的歷史實機結果；此狀態明確不保證已登入或已載入主畫面。
- `deployed-ui-verification.json` 記錄 9B 已連線、三款授權可用、聊天流程啟用，以及部署保留 96 個 Data 檔案。
- `production-chat-launch.json` 提供正式版聊天啟動驗證紀錄。這些都不是目前仍在執行遊戲或連線狀態的即時證據。

18 份報告的項目數：

| 報告 | 通過項目 |
|---|---:|
| AwayBrokerTests | 35 |
| AwaySetupTests | 14 |
| AwayProcessTests | 6 |
| AwayFlowTests | 23 |
| AwayPanelTests | 5 |
| AwayButtonTargetTests | 12 |
| AwayMultiGameBrokerTests | 24 |
| AwayMultiGameFlowTests | 11 |
| AwayGamesPreflight | 3 |
| LegacyApprovalCheck | 1 |
| AppAliasTests | 34 |
| SundayRuntimeTests | 24 |
| ProtocolTests | 10 |
| AwayChatRoutingCheck | 17 |
| AwayVisionGuardCheck | 2 |
| AwaySwitchPreview | 4 |
| AwayWaitingCheck | 3 |
| self-test | 4 |
| **合計** | **232** |

這組測試偏重最新遊戲擴充與相關回歸，不代表所有記憶、RAG、Google、Bilibili、Codex、備份功能都有同版本實機驗收。報告存在也不代表外部服務今日必定可用。

## 5. 已知限制與待處理點

1. **遠端入口仍缺**：現有按鈕核對、桌面登入與互動視窗假設仍在，不能稱為完整遠端無人管理。
2. **上下文容量不等於模型窗口**：聊天挑選舊訊息僅用 1,200 字元預算再扣背景；系統提示與任務資料另加。尚無一致的 token 計量與摘要。參見 MEMORY_DESIGN。
3. **程式已具備記憶機制，但現場資料須分開驗收**：目前自動記憶、技能與知識庫資料檔未見，不可憑功能存在宣稱使用者內容已儲存。
4. **外部來源限制**：Google 429／人工驗證、Bilibili 字幕缺失與平台限制都會影響工作；目前不繞過限制。
5. **固定遊戲授權維護**：依路徑、hash、ACL 與互動桌面；遊戲／啟動器更新後可能需要重新核對。
6. **備份範圍有限**：不含 P 外部資產、憑證與這份 W/docs；沒有異機災難復原或全系統快照。
7. **自動學習的範圍**：是外部筆記、經驗與技能參考，未包含權重學習；成功執行不代表學得正確知識。
8. **版本與入口容易混淆**：W 有多個歷史副本，P 為不同目錄；SundayView.cs 留存但未建置，文件與交付需以 Build.ps1 和 manifest 為準。

## 6. 本次文件交付與變更範圍

本次新增 W/docs 的 ARCHITECTURE.md、PROJECT_STATUS.md、ROADMAP.md、MEMORY_DESIGN.md、SYSTEM_PROMPT.md。只對程式、設定與報告進行只讀盤點；未建置、部署、載入模型、登入外部服務或啟動遊戲。

已確認五檔存在、UTF-8 可讀，Markdown 圍欄、檔案連結及所列來源行號檢查通過；ARCHITECTURE 的檔案表涵蓋全部 61 個 Source 檔案。SYSTEM_PROMPT 的一般聊天主提示直接擷取自原始碼常數。

盤點基準中的既有原始碼、建置檔、設定及可執行檔雜湊未變更。唯一偵測到的既有資料差異為 Data/file-index.json，其目前已收錄這五份新文件，符合執行中的背景索引更新；本次沒有直接編輯該索引。

文件未轉錄私人聊天、個人記憶內容、API Key、Token、密碼或帳戶憑證；常見秘密格式掃描為零命中。此掃描是交付檢查，不代表對整個專案完成秘密偵測或安全稽核。

## 2026-12-15 增補 · 本機日記 1A

已在隔離建置加入手動日記、已完成任務摘要確認、依日查詢與清除。詳見 MEMORY_DESIGN.md 第 11 節。未部署至使用中的桌面程式。

- 在專案根目錄執行 `.\Tests\Run-DiaryTests.ps1`，每次使用新暫存目錄建置並測試。D01–D18、任務與設定 6 項、WPF 4 項已通過。Windows 上實際使用 DPAPI、檔案及第二個程序。時間、文字、任務與 UI 操作使用測試資料和程式觸發。
- 執行 `.\Tests\Run-DiaryTests.ps1 -Preview` 可開啟獨立日記面板，附一筆合成任務。另一次執行會建立新的目錄。要重開同一份預覽，使用該次輸出目錄的 DiaryTests.exe --preview。
- 使用者已在隔離預覽模式完成人工驗收，六項全數通過。確認預設關閉、啟用後可儲存與查詢、重複儲存會被擋下、任務摘要可預覽並確認加入、清除前會要求確認，且現有版面可用。版面調整留待後續統一處理。此次驗收未涵蓋正式版部署或真實私人資料。

## 2026-12-22 增補 · 7RD 聊天隔離 S0＋S1（未部署）

Master 核准將 feature/chat-isolation-s0-s1（f5f7291、c02d439、d3337a0）以雙親合併提交納入 main（c69a8c8）。唯一衝突在 Source/MemoryPanel.cs，保留停用長期記憶時手動筆記不加入聊天的提示，儲存對話框標題採用 7RD。聊天視窗保留「7RD // SUNDAY」。移除 Discord 與桌面雙向同步，舊綁定不授權，私人模式 A 排除持久化，自動擷取暫停至 S8，明確記住可撤銷。未進入 S2，未變更程式本體名稱或資料路徑。

- **真人驗收**　Master 於 02:29–02:34 在合併前隔離預覽重跑全數通過。舊綁定遭拒、7 輪留 6、!記住／!清除／!忘記、私人模式 A 五項及重跑、自動取代遭拒、明確記住與撤銷、正常關窗均符合預期。
- **合併後隔離測試**　Tests/Run-ChatIsolation.ps1 預設模式 51/51。使用短路徑的獨立測試目錄及合成資料，未送真實 Discord 訊息。
- **合併後回歸**　依 docs/HARDENING_RESULTS.txt 的 35 組口徑計算，1,689 項通過、0 失敗，含跨組重複覆蓋。先前 702 項未附逐組對照，本次以實測明細為準。

| 測試組與通過數 | 小計 |
| --- | ---: |
| Hardening 30、Conversation 101、DiscordSpeech 68、SpeechGate 30、ClockIntegration 9、ProactiveClock 83 | 321 |
| DiaryQuestion 45、DiaryReference 51、Diary 28、DiarySummary 37、DiarySchedule 49、DiaryAutomatic 30 | 240 |
| Memory 34、Runtime 69、DiscordCompletion 16、DiscordSmoke 51、ChatTask 58、ModelFirst 34 | 262 |
| Animation 35、Autonomy 221、Away 130、Bilibili 29、Codex 29、GoogleSearch 17、P1 51、TaskEngine 77 | 589 |
| Stage5 56、Sandbox 11、DesktopBehavior 7、SecureFeature 59、Startup 30 | 163 |
| Run-Tests 預設四組 Protocol 11、LocalTools 31、Memory 34、Experience 38 | 114 |

建置使用 Build.ps1 -OutputPath。P1 測試目錄放在 AppData 外，Away 使用獨立 Windows 程序及已建置的測試組件。沙箱使用 d622a84 候選版的嵌入式 Python。DesktopBehavior 編譯補入 UIAutomationClient、UIAutomationTypes 參照，SecureFeature、Startup 以 Build.ps1 完整來源及各自測試入口編譯。以上只調整測試執行環境，未修改測試判準。CodexConnection.cs 與 ResearchBrowser.cs 的 CS4014 在基準原始碼已存在。未部署，未啟動或重啟正式 Sunday。
