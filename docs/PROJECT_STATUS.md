# 7RD 目前功能與開發進度

7RD（Seven Rest Days，七休日）是系統名稱，Sunday 是系統內的助手本體。

更新日期 2026-12-23（Asia/Taipei）。

- [主副聊天室 S8 長期記憶候選](CHAT_ROOMS_S8.md) 在 feature/chat-rooms-s8（基底 main 8d44eb4）完成手動觸發的規則擷取、人工審核、衝突追溯、僅本室與晉升共用、S5 隔離組裝。S8 75/75，合成 44 筆，誤擷取 0、遺漏 2。Master 真人預覽驗收全過，批准合併與推送，先不部署。
  - 已驗收候選待確認、確認生效、衝突並列、拒絕、人工修正取代、副室僅本室、晉升共用、人工筆記新增與撤銷。
  - 正式接線 feature/chat-rooms-s8-wiring（基底 c187d3c）已納入桌面建置。聊天室「記憶」開啟 WPF 審核，主室可手動匯入三類 S1 項目，各室可手動擷取。來源不明與衝突均待確認，已匯入項目不從 S1 重複帶入。正式聊天共用 S5 的 450 tokens 記憶配額，副室記憶需再次確認晉升才共用。
  - 隔離自驗 S8 75/75、桌面接線 31/31。未操作真實資料、未部署。舊佇列維持凍結，無自動匯入或擷取，未進行 S4 真實遷移。

- [主副聊天室 S7 摘要背景排程與忙線延後](CHAT_ROOMS_S7.md) 在 feature/chat-rooms-s7（基底 main 2b79414）完成預設關閉的隔離排程與合成預覽，只產待確認候選。S7 53/53，未接正式聊天。
  - 2026-12-23 01:59–02:01（台灣時間）Master 真人驗收合成預覽通過，批准合併進 main，先不部署。初始關閉 0/3，on 後 5 段待處理，忙線時 step 未產生候選。idle 後第一段候選待確認 1/3，計時器自動續跑至 3/3 停止，保留剩餘區間。off 後候選與佇列仍保留。
  - 保留事項：再次忙線延後一步的操作被計時器自動續跑蓋過，未單獨真人驗證，已有自動化測試覆蓋。真實本機 Qwen 的 `-Local` 因安靜時段未驗，待白天補驗。

- [主副聊天室 S6 本機分段摘要](CHAT_ROOMS_S6.md) 在 feature/chat-rooms-s6（基底 main 9538847）完成手動候選、人工修正、確認後供 S5 讀取及隔離預覽。S6 54/54。本機 Qwen 同組 96 則合成對話兩次各保留 12/12 項，1 處語意待抽查。2026-12-23 00:28–00:35（Asia/Taipei）Master 在 68047bd 完成 S6 合成預覽真人驗收，八項全過（候選生成、確認前組裝摘要數為 0、確認後進入 S5、重新生成不覆蓋、拒絕候選、人工修正、第二段確認、副室隔離）。Master 批准合併進 main，先不部署。正式聊天未接線。

- [主副聊天室 S5 上下文預算與隔離](CHAT_ROOMS_S5.md) 在 feature/chat-rooms-s5（基底 main 8ce18e6）完成合成組裝與隔離預覽。S5 35/35，8K 合成長對話納入 63 則。摘要與記憶來源預設為空，正式聊天未接線。2026-12-22 Master 合成預覽真人驗收全過（A/B/C 室隔離、4K/8K 切換、封存唯讀截斷），批准合併進 main，先不部署。

- [主副聊天室 S4 舊對話遷移](CHAT_ROOMS_S4.md) 在 feature/chat-rooms-s4（基底 main dae14da，已含 S3）完成合成遷移引擎與隔離預覽，2026-12-22 Master 合成預覽真人驗收全過（dry-run、IMPORT 67 則、冪等重跑、ROLLBACK 雜湊相符），批准合併進 main，先不部署。舊 Message 缺逐則時間，Source 無法可靠區分通道，預覽以合成對照表驗證，缺證據整室待決。正式聊天與舊資料維持原狀。S4 33/33、S3 26/26、S2 24/24、隔離 51/51，一般回歸重試後 26/31，五支既有失敗在 dae14da 重現。

- [主副聊天室 S3 基本介面](CHAT_ROOMS_S3.md) 在 feature/chat-rooms-s3（基底 main 9e5540a，已含 S2）完成隔離實作，2026-12-22 Master 隔離預覽真人驗收全過（主室置頂、建室、訊息與草稿隔離、改名、封存唯讀、取消封存、跨段分頁），批准合併進 main，先不部署。僅合成預覽接線，正式聊天與舊資料不變。S3 26/26、S2 24/24、隔離 51/51，一般回歸重試後 26/31，五支既有失敗在基底重現。

- [主副聊天室 S2 儲存層](CHAT_ROOMS_S2.md) 在 feature/chat-rooms-s2（基底 b808382）完成隔離實作，2026-12-22 Master 隔離預覽真人驗收全過（主室置頂、兩室序號隔離、主室封存被拒、封存／恢復保留、改名、66 則滾 2 段），批准合併進 main，先不部署。正式聊天與舊資料維持原狀。合成測試 24/24、既有隔離 51/51，既有 32 支腳本重試後 27 支通過。Away、DesktopBehavior、Sandbox、SecureFeature、Startup 五支失敗在基底亦重現。

## 隔離分支歷史紀錄（2026-12-20）

**未合併、未推送、未部署。** `fix/original-hardening-list` 以 main `d622a84` 為基準。以下記錄分支行為，正式 Sunday 未重啟。

`c25992d` 的六項補強涵蓋離線時提示重新連線、未知狀態獨立顯示、套件版本上下界與溢位、忽略大小寫去重、架構回退與未知架構測試，以及更新主線與歷史盤點的分界。

| 增量 | 提交 | 變更與驗收 |
|---|---|---|
| A | `cd8d903` | 啟動測試沿用 Build.ps1 相依清單。 |
| B | `7cb8554` | 觀察 Codex 和瀏覽器背景工作錯誤，記錄工作名稱與例外類型，不阻塞回覆。 |
| C | `564e551` | 拒絕異常模型識別名稱，涵蓋同版本套件排序及錯誤後恢復。 |
| D | `ca48d76` | 手動查看 Codex CLI 檔案資訊及最近一次完成的連線檢查。 |
| E | `4694498` | 修復編譯清單、測試目錄、跨日假時鐘和面板等待。31 支腳本中 27 支完整通過，詳見[逐支統計](RUN_TESTS_AUDIT.md)。 |
| F | `dea3ca7` | 在記憶體保留程式清單與登入設定讀取失敗提示，成功後清除。Hardening 57 項通過。 |
| G | `3285fdd` | 按下連線診斷才查詢模型載入狀態，提供系統版本和可複製摘要。Hardening 70、Startup 30、DesktopBehavior 7 項通過。 |
| H | `4606e4f` | 整理分支狀態與[連線診斷驗收清單](CONNECTION_DIAGNOSTICS.md)。 |
| I | `4a1fbb5` | 診斷文字區禁止全選複製本機細節，按鈕只複製摘要。桌面測試 10 項通過。 |
| J | `2e5198e` | 空白模型略過查詢，補上不安全位址、離線和清單格式測試，限制測試等待時間。Hardening 85 項通過。 |
| K | `8f68cb6` | 動畫預覽圖預設寫入測試目錄，可用 `-PreviewPath` 指定。兩種模式各 35 項通過。 |
| L | `d441821` | 驗證背景錯誤不含訊息或網址。Hardening 88 項通過。 |
| M | `20af3ce` | 以合成檔頭驗證 CLI 架構、版本缺失與讀取失敗。Hardening 94 項通過。 |
| N | `957bf6c` | 補上 I 至 M 的驗收結果與隔離副本回歸統計。 |
| O | `bdfb0cc` | 新寫入的 startup.log 改用固定失敗分類，隱藏自訂模型名稱。Hardening 100、Startup 30、DesktopBehavior 10 項通過。 |
| P | `12e363e` | 啟動記錄寫入失敗時顯示固定提示，後續成功寫入即清除。Hardening 103、Startup 30、DesktopBehavior 10 項通過。 |
| Q | `2bfca07` | 記錄 26 支腳本的隔離回歸，合計 1,401 項。 |
| R | `5c69b03` | Run-Tests 通過 115 項。HKCU 測試機碼建立遭拒，略過 4 項。 |
| S | `621d11c` | 缺少隔離 Python 時列出略過範圍。SecureFeature 通過 41 項，Sandbox 整套略過。 |
| T | `1dcdd25` | Away 加上選用的受限模式，通過 123 項。完整模式仍須驗收。 |
| U | `fd2c11a` | LM Studio 預先取消、精確名稱及異常清單測試，Hardening 通過 111 項。 |
| V | `4f5169f` | Codex 搜尋遇到無效 PATH 項目時只記錄固定警告。Hardening 113、Codex 29 項通過。 |
| W | `8c713cf` | 補列受限腳本的略過明細及待真人驗收項目。 |
| X | `6074d6a` | 驗證模型載入判斷不受清單順序影響，異常項目阻止誤判。Hardening 122 項通過。 |
| Y | `5de5f63` | 驗證 Codex 未啟動及關閉後的呼叫與取消。Hardening 128 項通過。 |
| Z | `7b23e13` | 驗證 LM Studio 拒絕重新導向及逾時、取消後恢復。Hardening 131 項通過。 |
| AA | `acbc6b0` | 窄視窗下複製範圍提示自動換行。DesktopBehavior 11 項通過。 |
| AB | `d57382e` | 手動診斷紀錄預設關閉，開啟後僅在本次設定視窗內保留最近 5 筆時間與狀態。DesktopBehavior 17、Hardening 131 項通過。 |
| AC | `fe39f02` | 同步診斷紀錄操作與驗收步驟。此提交的乾淨副本複驗 8 支腳本，486 項通過，4 支存在略過項目。 |
| AD | `1ec8fb6` | 記錄 AC 乾淨副本的驗收範圍及統計。 |
| AE | `eac5cd7` | Away 受限模式以 SKIP 更新舊的程序測試報表。123 項通過，另驗證 1 項殘留結果。 |
| AF | `f211113` | 三支會自動略過的腳本可指定 `-RequireComplete`。7 組退出碼驗證符合預期。 |
| AG | `9f58c4b` | 補充完整模式與真人驗收步驟，31 支腳本語法解析通過。 |
| AH | `afa0635` | 加入例外訊息、近似內建名稱與未知狀態的隱私測試。Hardening 138 項通過。 |
| AI | `4bb41d8` | 6 支腳本可將報表寫入指定工作目錄。232 項通過，另確認 9 份報表位置。 |
| AJ | `61e0df7` | 隔離報表支援切換目錄後的相對路徑，重跑 232 項及 9 份報表位置檢查。 |
| AK | `02f8c9f` | 說明報表位置、相對路徑與預設相容行為。 |
| AL | `c9250bf` | 取消後觀察 LM Studio 命令延遲發生的錯誤，診斷省略輸出。Hardening 140、Startup 30 項通過。 |
| AM | `f480cd7` | 驗證取消權杖、預先取消及後續命令復原。Startup 32 項通過。 |
| AN | `15b9f3d` | 停止命令失敗僅記錄固定警告。Hardening 142、Startup 32 項通過。乾淨副本 8 支腳本共 499 項通過，4 支有略過。 |
| AO | `6057160` | 補充 AN 驗收紀錄與啟動取消後的真人檢查。 |
| AP | `4fb91b5` | 等待聊天任務設定視窗檢查並確保關閉。ChatTask 60 項通過，CS4014 警告消失。 |
| AQ | `aba06eb` | 聊天任務面板改等 WPF 處理排隊的完成通知。3 輪各 60 項通過。 |
| AR | `9440830` | 記錄相鄰測試結果及檔案選取測試的目錄限制。 |
| AS | `a48b5b9` | 驗證 CLI 與 API 就緒判定及復原，Startup 37 項通過。 |
| AT | `eceda14` | 狀態查詢遇到逾時或 I/O 錯誤時保留呼叫端取消。Startup 43、Hardening 142 項通過。 |
| AU | `3e3308d` | 取消後不再發出首次檢查或後端啟動提示，Startup 45 項通過。 |
| AV | `72e2658` | 保留 10 次 API 驗證，移除最後一次失敗後的 500 毫秒等待。Startup 47 項通過。 |
| AW | `7d41200` | 驗證後端最後一次重試的兩種結果，Startup 53 項通過。 |
| AX | `838bfa1` | 最後一次後端重試失敗時保留取消結果。Startup 54、Hardening 142 項通過。乾淨副本 12 支腳本共 719 項通過，4 支有略過。 |
| AY | `2cfd3f5` | 查詢狀態時，CLI 或 API 回傳後檢查取消，避免回報過期狀態。Startup 56 項通過。 |
| AZ | `3014c7d` | 查詢模型目錄或服務狀態期間取消，停止後續啟動提示。Startup 58 項通過。 |
| BA | `6f7f7ac` | 初次模型檢查失敗進入復原流程時只寫固定 Trace 警告。Startup 61、Hardening 142 項通過。 |
| BB | `4d6cd48` | 四種無法解析的 CLI 清單維持離線，取消優先且可再次查詢。Startup 73 項通過。 |
| BC | `efae15b` | 驗證 API 逾時、取消與 I/O 失敗後的唯讀復原。Startup 82 項通過。 |
| BD | `6b50ca2` | Codex 啟動入口先檢查取消與已釋放狀態，避免寫設定或啟動 CLI。Hardening 145 項通過。 |
| BE | `02ede9c` | 獨立測試 Codex 回應逾時、遲到回應、取消及錯誤傳遞。隔離複驗 Startup 82、Codex 29、Hardening 149，共 260 項通過。 |
| BF | `c0aa54e` | Codex 釋放工作物件與停止程序失敗時分別記錄固定警告。Hardening 152 項通過。 |
| BG | `02ea000` | 多模型清單依識別碼精確比對，移除目標後清除就緒狀態。Startup 89 項通過。 |
| BH | `35834f5` | 建置和 Codex 測試依 Windows 系統資料夾定位 Framework64。三套共 270 項通過。 |
| BI | `2a42e92` | 三套連線測試支援缺少先決條件時明列 SKIP 與嚴格模式。替身測試 14 項、嚴格模式 270 項通過。 |
| BJ | `80da549` | 預設關閉的診斷暫存跨日時顯示日期，維持查詢順序。Hardening 156 項通過。 |
| BK | `7027f47` | 精靈讀取圖示大小、儲存拖曳位置失敗時保留備援行為，Trace 只記固定文字。Hardening 163 項通過。 |
| BL | `46f0661` | RAM 或磁碟容量無法取得時顯示「無法讀取」，保留真實剩餘 0 GB。Hardening 169 項通過。 |
| BM | `c1b3922` | 區分 GPU 閒置和無有效讀值。專用記憶體缺少任一介面卡數值時不顯示合計。Hardening 182 項通過。 |
| BN | `8634ec6` | CPU 取樣中斷即清除折線，恢復後從第二筆連續有效讀值重新繪製。Hardening 190 項通過。 |
| BO | `2e19c23` | 關閉監控時等進行中的取樣結束再釋放計數器，避免阻塞使用者介面。Hardening 200 項通過。 |
| BP | `394980b` | 釋放計數器失敗仍繼續清理，每批至多一則固定警告。引擎列舉失敗時捨棄不完整清單。Hardening 203 項通過。 |
| BQ | `4642e59` | 監控更新失敗依權限、中斷、讀取失敗及其他錯誤顯示固定提示。先決條件 14、Codex 29、Startup 89、Hardening 207，共 339 項通過。 |
| BR | `ca3a6a2` | 桌面測試可選擇只測診斷控制項。WPF 10、先決條件 18 項通過，完整桌面模式僅編譯。 |
| BS | `13bc8bb` | 跨年紀錄的顯示順序、換行、捲動、複製與清除。WPF 診斷 15 項通過。 |
| BT | `2d6d569` | 缺少 TEMP 時仍可取得測試工作目錄。先決條件 21 項通過。 |
| BU | `6ff51b6` | Trace 接收端異常時仍能完成清理及備援。以含中文及空白的相對路徑複驗，先決條件 21、WPF 診斷 15、Startup 89、Codex 29、Hardening 212，共 366 項通過。 |
| BV | `4f52cd8` | 載入後的模型清單若在取消後才回傳，保留原取消結果。Startup 94 項通過。 |
| BW | `f8cb57e` | LM Studio 子程序建立前檢查逾時秒數，避免無效期限留下子程序。Startup 101 項通過。 |
| BX | `108ce32` | Codex 在登記與送出請求前拒絕無效期限。Hardening 219 項通過。 |
| BY | `d458dba` | 兩個安裝套件來源都讀取失敗才記固定警告。先決條件 21、WPF 診斷 15、Startup 101、Codex 29、Hardening 225，共 391 項通過。 |
| BZ | `5432816` | 驗證台灣、土耳其、泰國地區格式下的時間、套件排序及容量顯示。Hardening 237 項通過。 |
| CA | `dfe898a` | 測試兩個內建模型的路徑、別名與已載入的自訂模型。Startup 114 項通過，未變更唯讀檢查規則。 |
| CB | `b33c5e6` | 驗證全部載入狀態的摘要複製範圍，以及成功、失敗、再試的提示。WPF 診斷 24 項通過。 |
| CC | `0129c78` | CLI 檔案資訊讀取異常時避免同時顯示找不到。先決條件 21、WPF 診斷 24、Startup 114、Codex 29、Hardening 241，共 429 項通過。 |
| CD | `6c0c4f5` | 設定頁的「檢查連線」以固定文字區分位址、逾時、傳輸和格式錯誤。Hardening 254 項通過。 |
| CE | `0390e9a` | 再次檢查、變更位址或關閉設定後，舊查詢的成功和失敗都不回寫畫面。Hardening 261 項通過。 |
| CF | `9887eea` | 嚴格模式略過時以 SKIP 取代舊報表，另核對 TEMP 缺失時的報表位置。先決條件 25、WPF 診斷 24、Startup 114、Codex 29、Hardening 261，共 453 項通過。 |

本批未合併、未部署。[受限測試明細](RUN_TESTS_AUDIT.md#受限環境複驗)與[待真人驗收](CONNECTION_DIAGNOSTICS.md#待真人驗收)另列。

以下為原有連線檢查和主線盤點。

隔離分支的連線檢查可用 `Tests/Run-HardeningTests.ps1` 離線驗收。Codex 套件名稱不分大小寫，先依架構相容順序，再依版本由新到舊選取。LM Studio 的 `/v1/models` 必須回傳 `data` 陣列，每筆 `id` 都須為非空白字串。清單格式錯誤會顯示回應異常，空陣列則顯示模型尚未就緒。

原始碼盤點日期 2026-12-20（Asia/Taipei），基準為 main `d622a84`（2026-12-19 合併）。本次未部署，未核對正式執行版本。

- `bf97bf0` 已整合日記 1A 至 1B-3B、生物鐘 2A/2B、發言批准 3A/3B、桌面主動搭話 4A 與 Discord 主動搭話 4B。依先前驗收紀錄，使用者於 12 月 19 日 16:39 確認 3B 收件一則、核銷一次，也確認 4B 收到一則私訊、核銷 1/3。
- `d622a84` 合併 `89b92dc`，保留批准後的新輸入取消分類。Codex 從使用者登錄檔和 WindowsApps 尋找套件，驗證 CLI 簽章。搜尋會優先選擇原生架構，含 ARM64。Build.ps1 仍建置 x64 主程式與兩個輔助程式，未驗證 ARM64 實機執行。
- LM Studio 已區分未連線、模型未就緒、已就緒、逾時及 API 回應異常。桌面僅在模型就緒且未忙碌時開放傳送。套件名稱解析與本機連線測試見 `Tests/HardeningTests.cs`。

## 歷史盤點（2026-12-11）

以下各節的「目前」、正式版設定、測試結果與行號均以 12 月 11 日為準。後續功能以各切片的驗收紀錄為準。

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
| 系統監控 | 已實作 | CPU、RAM、磁碟、Sunday 記憶體、GPU 最忙引擎及專用顯存合計，約 2 秒更新。讀取失敗與真實零值分開顯示。未涵蓋溫度、風扇或功耗。 | SystemMonitor.cs 的 MonitorCapacity、MonitorSamples、CounterLifetime |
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
