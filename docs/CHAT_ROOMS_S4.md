# S4 舊對話遷移與合成驗收

基底為 main `dae14da`。本切片只在隔離測試程式編入遷移引擎和 S2 的 `S4_PREVIEW` 匯入方法。正式 Build.ps1 沒有遷移入口。未合併、未部署、待 Master 真人驗收。

## 先試合成預覽

在 Sunday-S4 工作樹執行下列命令。省略 `-Preview` 即為自動測試。無資料目錄、正式帳號、模型或 Discord 參數。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-ChatRoomsS4.ps1 -Preview
```

1. 啟動時在 `%TEMP%\SundayRoomsS4-<GUID>\fixture-<GUID>` 建立全新合成來源、S2 空主室及一間既有副室。初始化完成才開始唯讀掃描。預覽結束保留測試檔，下次建立新沙箱。
2. 檢查 10 個 JSON 檔、9 個可辨識對話、76 個訊息槽位。混有 Discord 的 1 室 2 則整室排除，6 室 7 則待決。來源不明、缺時間、超長、不支援、重複各 1，損壞 2（破損檔和缺正文）。異常是分項計數，可能重疊，破損檔無法推算訊息數。沒有標題或正文。
3. 輸入 `IMPORT` 確認只匯入完整的兩室，主室 65 則、副室 2 則，合計 3 段。確認驗證通過及新增 67 則。
4. 在同一視窗再輸入 `IMPORT`，確認核對 67 則、新增 0 則。每輪顯示的可匯入數是來源合格總數。
5. 輸入 `ROLLBACK`，確認兩個目錄的雜湊都相符。直接按 Enter 離開。未輸入確認字串不執行遷移。

## 舊格式盤點

只依程式碼盤點，沒有開啟現存資料。下列欄位以 `Source/Core.cs` 的 Storage、Conversation、Message 為準。

- Storage.Root 預設為程式基底目錄下的 `Data`。Save 以 `Chats/<Conversation.Id>.json` 儲存整份對話，UTF-8 無 BOM，先寫 .tmp 再移入或取代，取代時可保留 .bak。LoadChats 掃描頂層 *.json，依 Updated 降冪排列。讀取器會建目錄，型別建構子會補 ID、標題和時間，所以 S4 用原始字典解析，避免補值掩蓋損壞。這裡的 Conversation 與 Source/Conversation.cs 的主動搭話紀錄不同。
- 對話有 Id、Title、Updated、Messages，另有 PendingLaunchMessageId、PendingTaskId、TaskOptions。ID 預設為 GUID 的 N 格式。Updated 是儲存當下 DateTime.Now，JavaScriptSerializer 以 `\/Date(Unix 毫秒)\/` 表示。它是整份對話的修改時間。**Message 沒有時間戳**。Messages 陣列的先後是唯一原始順序，沒有舊段號。
- 訊息有 Id、Role、Text、Incomplete、Source。App.cs 和 SundayRuntime.cs 的一般 user、assistant 可沒有 Source，tool 和 vision 代表功能種類。內部 DiscordCompletion Completion 不屬於公開 JSON 欄位。舊格式沒有可靠的對話通道或私人模式欄位。角色、檔名、標題、正文都不能證明來源。
- 圖片用 ImageId 指向 Vision.cs 的 `Data/Images/<id>/input.png`。工具結果可攜帶 Files、Apps、Knowledge 陣列，Help、LaunchEvidence 物件、LaunchedAppId、LaunchProcessId 及 TaskId、AutonomousTaskId、RuntimeTaskId。S4 不開啟附件、不讀任務資料、不還原動作。Conversation 本身沒有可安全重建上述資訊的純文字替代格式。

## 對映與待決規則

以下保守選擇待 Master 確認。

- 由外部明確指定一個對話 GUID 為主室，保留固定主室名稱。其他合格對話各建新副室，保留完整標題，同名依 ID 區別。主對話不存在、待決或被排除就禁止執行。已有訊息的主室在暫存匯入前拒絕混入，既有副室原樣保留。目標須已初始化。
- **證據只由合成產生器提供**。LegacyEvidence 以舊對話 GUID 和舊訊息 GUID 為鍵，在記憶體指定 DesktopUser、DesktopAssistant 和 UTC ticks。角色只用來核對。真實舊格式本身無法提供這份對照，若缺證據就列待決，絕不套用 Updated、順序推算、現在時間或預設桌面來源。合成時間刻意遞減，以驗證沒有按時間重新排序。
- 對話或其中任一訊息明示 discord（忽略大小寫），或證據指向 Discord，整室排除。此為防禦規則，沒有假設所有歷史 Discord 都有這個字樣。未辨識的非空來源與無證據者均待決。獨立 Discord 儲存不納入掃描。原始完整目錄備份會包含被排除的合成檔，這些訊息不進 S2。
- 主室與副室都重用原訊息 GUID，來源對照見 mapping。相同舊 ID 在不同對話互不衝突。每室序號由 1 開始，依陣列順序每 64 則分段。任一訊息超過 32,768 UTF-16 單位、空文、缺時間、重複鍵、損壞、未完成、含附件或工具等不支援欄位，整室暫緩，避免抽走中間訊息。空室、標題無效或需修剪、待續任務也暫緩。對話 ID 重複時停止整批。破損檔不猜測歸屬，舊檔全部保留。
- 私人模式 A 在掃描前拒絕，辨識到私人欄位則全批禁止備份與執行。沙箱另以合成目錄雜湊鎖定來源。**不具備從真實歷史檔判定私人模式的能力**。若不能在備份前證明整個來源（含 .bak、.tmp、損壞檔）符合持久化規則，真實遷移須停止。

## 流程與復原

1. DryRun 只讀合成目錄，產生記憶體計數、來源計畫指紋及目標樹雜湊。不建 S2、不寫日誌。來源樹雜湊依序納入相對名稱、檔案位元組與子目錄，拒絕重新解析點。使用者確認後才取得 migration.lock，重掃比對計畫和目標。
2. 在 pending 下完整複製 Chats 和 Rooms 成 source-copy、target-copy，含巢狀目錄及備份檔。逐樹核對 SHA-256 後寫入 backup，五行依序是來源備份相對位置、來源雜湊、目標備份相對位置、目標雜湊、計畫指紋。失敗不切換。這是檔案內容備份，沒有複製 NTFS 權限或額外資料流。
3. 從目標備份建 stage，透過 S2 寫入目前使用者 DPAPI 保護的區段。mapping 每行為舊對話 GUID 與新室 GUID。切換前後都重新讀取每個匯入室，核對名稱、總數、連續序號及每則 ID、來源、ticks、正文的 SHA-256，涵蓋所有凍結段。published 記錄整個新樹雜湊。報告不列正文或個別訊息雜湊。
4. 同磁碟將原 Rooms 改名至 pending/original，再將 stage 改名至 Rooms。驗證通過才將 pending 改名為 committed。兩次改名間可能短暫沒有 Rooms，故限離線獨占使用，不能與正式讀寫並行。失敗會移開新樹並還原雜湊與備份一致的 original。還原若受阻會報錯並保留現場。
5. 重跑同一快照必須通過指紋、整樹和逐室鍵值核對，新增 0 則。來源變更或目標被改寫時拒絕增量合併。手動回滾須確認、檢查現況與 original，將 committed 改為 undo 後復原。下次在同一沙箱執行時，若有 pending 或 undo，先復原再安全重來。已還原的交易移至 restored-<GUID>，無須刪除原始資料。測試用子程序在兩次改名之間、切換後驗證前直接退出，均由父程序重新開啟引擎驗證。未測實體斷電。

## 未來正式操作清單草案

- [ ] 另案取得部署、實際資料存取、主室指定與遷移批准。確認可信通道、逐則時間來源、待決清單處理、附件策略和私人模式排除證明。任一前提缺失先停。
- [ ] 規劃備份加密、權限、可用空間、保留期限及還原演練。確認 Windows 使用者與 DPAPI 身分、同磁碟切換、停寫和程序中斷後優先復原機制。
- [ ] 在正式介面另行實作受控入口，離線掃描並由 Master 審閱數量、異常、排除與目標快照。逐次確認後才備份及匯入。
- [ ] 核對備份、分段、全數雜湊及重跑零新增。失敗還原，還原不完整時維持停寫。驗收後另議正式聊天切換，舊檔與備份保留，清除另行批准。

## 本次自動驗證

S4 33/33，S3 26/26，S2 24/24，隔離 51/51。一般回歸重試後 26/31。Away、DesktopBehavior、Sandbox、SecureFeature、Startup 在獨立 dae14da 工作樹出現相同失敗。合成預覽以自動輸入完成匯入、重跑與回滾。未做真人驗收或實際資料遷移。
