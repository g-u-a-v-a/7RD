# 連線診斷與驗收

2026-12-20 隔離分支，未合併、未部署。

進入設定，確認服務位址和模型識別名稱後按「連線診斷」。每次點擊只查一次目前欄位的值，不需先儲存。關閉視窗後不會持續輪詢。原有自動啟動模型設定獨立運作。

- 上方摘要列出 Sunday、.NET Framework、CLR、Windows 版本和本次模型載入狀態。按「複製診斷文字」才會寫入剪貼簿。只保留內建的兩個模型名稱，其他名稱一律隱藏。
- 下方只供本機查看，包含選取的模型名稱、Codex CLI 路徑、檔案版本、架構及最近一次連線檢查時間。找不到 CLI 或略過非固定磁碟時會顯示原因。程式清單更新或 Windows 登入設定讀取失敗時會顯示固定提示。
- 診斷不執行 CLI、不載入模型、不傳送聊天、不儲存或上傳報告。回報時請使用複製按鈕，避免截圖帶出路徑。

啟動模型時另有既有的 `startup.log`。增量 O 之後，新的 FAILED 行只記錄固定分類，READY 行將自訂模型名稱替換為 `custom`。舊記錄未回溯修改。若寫入失敗，手動診斷會顯示「無法寫入啟動記錄」，下次成功寫入後清除。此提示和記錄內容都不會進入剪貼簿摘要。

依 [LM Studio 模型清單規格](https://lmstudio.ai/docs/developer/rest/list)，手動查詢使用本機 `GET /api/v1/models`，比對模型 key 和 loaded_instances 的 id。服務清單有模型但無執行個體時顯示未載入。自訂別名未載入時可能找不到，無法由此推斷磁碟上是否有模型。舊版 API、驗證要求或格式異常可能無法判定。查詢限時 3 秒，不使用代理伺服器、Cookie 或重新導向。既有連線測試使用另一個端點，最近一次檢查和本次查詢的時間與結果可能不同。

## 暫存手動診斷紀錄

預設關閉。在「連線診斷」勾選暫存後，關閉診斷視窗，保留設定視窗。下次按「連線診斷」時，往下捲動可查看最近 5 筆本機時間與載入狀態，最新一筆在最下方。每次手動查詢算一筆，變更模型或服務位址後仍接續記錄，無法依模型區分。

最近 5 筆若跨日，每筆會顯示年月日和時間。全部回到同一天後只顯示時分秒。即使本機時鐘回撥，仍按查詢順序排列。

紀錄只保留在記憶體，沒有模型名稱、路徑、網址或回應內容。複製摘要不含紀錄。取消勾選或關閉設定視窗即清空，下次開啟設定時要重新勾選。

## 離線複驗

在隔離工作樹根目錄執行下列 PowerShell 命令。請保留 `-ReportInWorkDirectory`，以免覆蓋根目錄的同名報告。Hardening 使用獨立暫存目錄和回送測試伺服器，預設不做已安裝 CLI 的檢查。

```powershell
$work = Join-Path ([IO.Path]::GetTempPath()) ('Sunday checks ' + [guid]::NewGuid().ToString('N'))
& .\Tests\Run-ConnectionPrerequisiteTests.ps1
& .\Tests\Run-DesktopBehaviorTests.ps1 -DiagnosticsOnly -WorkDirectory (Join-Path $work 'Desktop') -ReportInWorkDirectory -RequireComplete
& .\Tests\Run-CodexTests.ps1 -WorkDirectory (Join-Path $work 'Codex') -ReportInWorkDirectory -RequireComplete
& .\Tests\Run-StartupTests.ps1 -WorkDirectory (Join-Path $work 'Startup') -ReportInWorkDirectory -RequireComplete
& .\Tests\Run-HardeningTests.ps1 -RequireComplete
```

桌面、Codex、Startup 與 Hardening 測試會先檢查 Windows、Framework64 編譯器和必要的 WPF 元件。缺少任一項時列出 `SKIP:` 與原因，加上 `-RequireComplete` 時還會拋出錯誤。編譯錯誤和測試失敗仍直接報錯。先決條件測試用替身驗證略過與嚴格模式。

`-DiagnosticsOnly` 只建立記憶體中的 WPF 控制項，使用替身接收複製內容。這個模式不開啟視窗、不載入正式設定，也不操作系統剪貼簿。請保留這個參數，完整桌面驗收另在隔離桌面進行。

Codex 關閉連線時，若關閉工作物件或停止程序失敗，Trace 會分別記下 `Codex cleanup: job close failed` 或 `Codex cleanup: process stop failed`。警告不含例外訊息、命令輸出或路徑。

Codex 搜尋已安裝套件時，若登錄和安裝目錄兩個來源都讀取失敗，Trace 會記下 `Codex CLI search: package sources unavailable`。此時無法斷定是否已安裝。任一來源可讀取或僅取得空清單時，都不會出現這則警告。

LM Studio 的子程序執行與 Codex 的請求送出都會先檢查取消狀態，再檢查期限。0 秒直接回報逾時，負值或超過 2,147,483 秒則回報參數超出範圍。既有呼叫的正數期限未變。

## 待真人驗收

- [ ] 用替身 CLI 在模型載入後延遲回傳空清單，於等待時按停止。確認只出現取消結果，之後可手動重新連線。

- [ ] 在隔離副本放大與縮小桌面圖示，檢查精靈比例與拖曳後重開的位置。以替身模擬讀取或儲存失敗，確認 Trace 僅有 `Sunday pet: icon size unavailable` 或 `Sunday pet: position save failed`。
- [ ] 開啟工具箱的系統監控，對照工作管理員檢查 CPU、RAM、系統磁碟及多顯卡讀值。用替身模擬取樣失敗，確認 CPU 折線清除、磁碟不會誤顯示全滿、專用記憶體不顯示部分合計。
- [ ] 在取樣中快速切換頁籤、關閉並重開工具箱。確認沒有卡住或跳出例外，下一個視窗仍能取樣。若模擬釋放失敗，Trace 每批至多出現一則 `Sunday monitor: counter disposal failed`。

- [ ] 用隔離副本的合成跨年紀錄檢查窄視窗換行與複製摘要，無需調整系統時鐘。
- [ ] 在 Windows 安裝於其他磁碟的測試機執行上述命令，確認能找到 Framework64，且各套測試沒有 SKIP。

- [ ] 使用替身 CLI 延遲回覆，核對 Codex 逾時與手動取消提示。確認不會自動重送，上一筆遲到的結果也不會出現在下一筆。

- [ ] 在隔離測試副本用模擬 CLI 回傳破損清單，再改回正常清單，確認先顯示未連線，後續查詢可恢復。
- [ ] 以隔離測試帳戶及替身 CLI 驗證預先取消或已釋放的 Codex 連線不會改寫設定或建立程序。無需登入。

- [ ] 在隔離副本查詢模型目錄與服務狀態時分別取消，確認不再提示載入模型或啟動 API。狀態查詢取消後，確認遲到的回應不會更新畫面。
- [ ] 模擬首次模型清單查詢失敗後復原，確認 Trace 只出現一次 `LM Studio startup: initial model check failed`，沒有命令輸出或錯誤內容。正常啟動時不應出現此警告。

- [ ] 縮窄診斷視窗，確認複製範圍提示與暫存選項能完整換行，高 DPI 下仍可捲動查看內容。
- [ ] 確認預設未勾選，啟用後連續手動查詢 6 次，只顯示後 5 筆。複製摘要後確認沒有紀錄。
- [ ] 分別驗證取消勾選再勾選、關閉設定再開啟，兩種操作都應清空先前紀錄。

- [ ] 在隔離環境比對 CLI 路徑、版本與架構，確認找不到 CLI 時仍可讀取其餘資訊。ARM64 實機另驗。
- [ ] 核對 Sunday、.NET、Windows 版本與高 DPI 顯示，檢查長路徑可捲動閱讀。
- [ ] 使用既有離線、未載入、已載入狀態核對 LM Studio，確認診斷不會啟動模型或改變送出按鈕。
- [ ] 在可覆寫剪貼簿的測試桌面，以合成自訂名稱確認複製結果沒有路徑、網址、自訂名稱、對話、日記或憑證，並檢查剪貼簿忙碌提示。
- [ ] 在隔離副本檢查 startup.log，確認新記錄不含自訂模型名稱與例外訊息，寫入恢復後提示消失。
- [ ] 在可用的隔離測試機取消 LM Studio 啟動，再手動重連。檢查取消與逾時提示能區分，若命令清理發生警告，確認 Trace 不含程序輸出或例外訊息。
- [ ] 核對僅列在 API 清單、尚未載入的模型不會被判成就緒。後端準備時取消，確認不會接著顯示新的啟動進度或將取消顯示成連線失敗。
- [ ] 用合成資料開啟聊天任務設定後關閉，確認能回到任務中心。執行本機測試任務後切換對話，確認完成通知只出現在原對話。
- [ ] 在具備隔離 Python 的測試副本執行 Run-SandboxTests 與 Run-SecureFeatureTests，兩者均加上 `-RequireComplete`，確認沒有 SKIP。
- [ ] 在允許寫入測試機碼的隔離帳戶執行 `Run-Tests.ps1 -RequireComplete`，核對登入啟動原值不變。
- [ ] 在允許工作排程器、WMI 與工作脫離的測試機，執行不帶受限參數的 Run-AwayTests，確認排程器探測與子程序測試完整通過。詳見[受限環境複驗](RUN_TESTS_AUDIT.md#受限環境複驗)。

本批未合併、未部署，未測真實服務、登入或 Discord 實際傳送。
