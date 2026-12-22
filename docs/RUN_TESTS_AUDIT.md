# Run 腳本離線驗收紀錄

## 2026-12-20 連線與診斷複驗

以 `004cba8` 的已追蹤檔案獨立複驗。用 `git archive` 匯出 `Build.ps1`、`WhaleDesk.ico`、`Source` 和 `Tests`，共 210 個檔案。從含中文及空白的暫存路徑建置，另設工作目錄存放報告。未使用工作樹中的既有執行檔或文字報告。執行方式見[離線複驗](CONNECTION_DIAGNOSTICS.md#離線複驗)。

| 項目 | 通過 | 略過 | 範圍 |
|---|---:|---:|---|
| ConnectionPrerequisite | 25 | 0 | 缺件與嚴格模式使用隔離替身，驗證略過原因與報告更新 |
| DesktopBehavior | 24 | 0 | 僅執行 `-DiagnosticsOnly`，使用 WPF 控制項與替身剪貼簿 |
| Startup | 114 | 0 | 替身模型服務、測試子程序、取消與逾時 |
| Codex | 29 | 0 | 替身連線，未登入或發出真實請求 |
| Hardening | 261 | 0 | 含本機回送測試、診斷及監控替身，未指定 `-Installed` |
| 合計 | 453 | 0 | 無失敗 |

另在隔離工作樹每約 5 分鐘重跑 Startup 和 Hardening，12 輪全部通過。表中時間為台北時間，記錄每輪完成時刻。過程中逐步新增測試，以下結果不累加到前表。

| 輪次 | 時間 | 開始時的提交 | Startup | Hardening |
|---|---|---|---:|---:|
| 1 | 07:07:01 | `4642e59` | 89 | 207 |
| 2 | 07:12:02 | `de09461` | 89 | 212 |
| 3 | 07:17:03 | `4ce1099` | 101 | 225 |
| 4 | 07:22:03 | `5432816` | 101 | 237 |
| 5 | 07:27:04 | `dfe898a` | 114 | 237 |
| 6 | 07:32:05 | `b33c5e6` | 114 | 237 |
| 7 | 07:37:05 | `0129c78` | 114 | 241 |
| 8 | 07:42:06 | `6c0c4f5` | 114 | 254 |
| 9 | 07:47:07 | `0390e9a` | 114 | 261 |
| 10 | 07:52:08 | `9887eea` | 114 | 261 |
| 11 | 07:57:09 | `004cba8` | 114 | 261 |
| 12 | 08:02:10 | `004cba8` | 114 | 261 |

本輪未執行完整桌面模式、真實模型與實機硬體驗收，亦未重跑下方全部 31 支腳本。待確認事項見[真人驗收清單](CONNECTION_DIAGNOSTICS.md#待真人驗收)。

## 增量 E 的歷史盤點

2026-12-20，增量 E。31 支腳本以隔離副本或此 worktree 的 artifacts 執行，修正後重跑受影響項目。統計最後一次執行的 PASS 行或子套件回報數，重複執行的共用案例分列於各腳本。失敗欄計入中止該腳本的環境錯誤，未執行部分不算通過。

- Sandbox、SecureFeature 需要另行安裝的 Runtime/Python/python.exe 與相依套件，請見 Runtime/Python/README.md。兩者已編譯，未替換正式隔離環境。
- Run-Tests 在 ExperienceTests 建立 HKCU 測試機碼時遭拒。自動審核未允許提升權限，因為測試結束會刪除該測試機碼。
- Away 需要 Windows 工作排程器讀取權限及允許測試子程序脫離工作的環境。GoogleSearch 使用獨立 Edge 設定檔與合成網頁。
- 未執行 Live、Gateway、真實模型、帳號登入、預覽及效能觀測等選用模式。Discord 僅測試替身。檔案整理測試應在 AppData 以外執行，保留產品對系統資料夾的限制。

| 腳本 | 通過 | 失敗 |
|---|---:|---:|
| Run-AnimationTests.ps1 | 35 | 0 |
| Run-AutonomyTests.ps1 | 221 | 0 |
| Run-AwayTests.ps1 | 124 | 1 |
| Run-BilibiliTests.ps1 | 29 | 0 |
| Run-ChatTaskTests.ps1 | 60 | 0 |
| Run-ClockIntegrationTests.ps1 | 9 | 0 |
| Run-CodexTests.ps1 | 29 | 0 |
| Run-ConversationTests.ps1 | 101 | 0 |
| Run-DesktopBehaviorTests.ps1 | 7 | 0 |
| Run-DiaryAutomaticTests.ps1 | 30 | 0 |
| Run-DiaryQuestionTests.ps1 | 44 | 0 |
| Run-DiaryReferenceTests.ps1 | 51 | 0 |
| Run-DiaryScheduleTests.ps1 | 49 | 0 |
| Run-DiarySummaryTests.ps1 | 37 | 0 |
| Run-DiaryTests.ps1 | 28 | 0 |
| Run-Discord.ps1 | 51 | 0 |
| Run-DiscordCompletionTests.ps1 | 16 | 0 |
| Run-DiscordSpeechTests.ps1 | 68 | 0 |
| Run-GoogleSearchTests.ps1 | 17 | 0 |
| Run-HardeningTests.ps1 | 52 | 0 |
| Run-ModelFirstTests.ps1 | 34 | 0 |
| Run-P1Tests.ps1 | 51 | 0 |
| Run-ProactiveClockTests.ps1 | 83 | 0 |
| Run-RuntimeTests.ps1 | 69 | 0 |
| Run-SandboxTests.ps1 | 0 | 1 |
| Run-SecureFeatureTests.ps1 | 30 | 1 |
| Run-SpeechGateTests.ps1 | 30 | 0 |
| Run-Stage5Tests.ps1 | 56 | 0 |
| Run-StartupTests.ps1 | 30 | 0 |
| Run-TaskEngineTests.ps1 | 77 | 0 |
| Run-Tests.ps1 | 114 | 1 |

## 隔離報表

2026-12-20 補充。上表為較早的整批測試紀錄。隔離分支新增的 [連線診斷複驗](CONNECTION_DIAGNOSTICS.md#離線複驗) 單獨計數。桌面測試加上 `-DiagnosticsOnly` 時輸出 `DesktopDiagnosticsTests.txt`，不會覆蓋完整模式的 `DesktopBehaviorTests.txt`。兩種模式都支援 `-RequireComplete` 與 `-ReportInWorkDirectory`。

Run-StartupTests、Run-CodexTests、Run-DesktopBehaviorTests、Run-SandboxTests、Run-SecureFeatureTests 和 Run-Tests 可加上 `-ReportInWorkDirectory`，將文字報表寫到建置工作目錄。未加參數時沿用專案根目錄。若要保留前次報表，每次請用新的工作目錄。

```powershell
$work = Join-Path $env:TEMP ('Sunday Tests ' + [guid]::NewGuid())
.\Tests\Run-StartupTests.ps1 -WorkDirectory $work -ReportInWorkDirectory
.\Tests\Run-CodexTests.ps1 -WorkDirectory '.\artifacts\Codex Tests' -ReportInWorkDirectory
```

AI 與 AJ 分別用絕對路徑、切換 PowerShell 目錄後的相對路徑驗證，每輪 232 項通過。6 支腳本共產生 9 份報表，均寫在指定目錄。先決條件仍依下節判定。報表選項僅改變文字報表位置，SandboxTests 仍應在隔離副本執行。

## 受限環境複驗

完整驗收時，對 Run-Tests、Run-SandboxTests 和 Run-SecureFeatureTests 指定 `-RequireComplete`。任一報表出現 SKIP，腳本會在輸出結果後以非零退出碼結束。未指定時維持預設行為，略過項目仍會列出。Run-AwayTests 預設完整執行，請勿加上 `-RestrictedEnvironment`。受限模式會將略過原因寫入 AwayProcessTests.txt，避免沿用舊結果。

AF 驗證涵蓋上述三支腳本的預設及完整模式，共 6 組。缺少 Python 或 HKCU 寫入權限時分別回傳 0 與 1。另以 Run-Tests 指定 `-TestNames ProtocolTests -RequireComplete`，11 項通過，退出碼 0。

2026-12-20，R 至 V。以下為各腳本最後一次執行結果。退出碼 0 仍須查看 SKIP 行，略過項目不計入通過數。

| 腳本 | 通過 | 待補驗 |
|---|---:|---|
| Run-Tests | 115 | HKCU 測試機碼建立遭拒，略過登錄設定與原值核對共 4 項。 |
| Run-SandboxTests | 0 | 編譯成功，缺少 Runtime/Python/python.exe，整套略過。 |
| Run-SecureFeatureTests | 41 | 同一相依項缺失，略過執行與匯出 5 項及知識匯入整組。 |
| Run-AwayTests -RestrictedEnvironment | 123 | 只在指定此參數時排除排程器原生探測與 AwayProcessTests。完整模式在排程器探測遇到 0x80070003，仍須釐清。 |

Hardening 113 項與 Codex 替身 29 項通過。未重跑完整 31 支腳本。

### AX 乾淨副本

在隔離 worktree 的 artifacts 下以 git archive 匯出 `838bfa1`，各腳本使用獨立工作目錄。12 支腳本退出碼均為 0，共 719 項通過，0 項失敗。下列數字為單輪腳本計數，跨腳本共用的案例可能重複。另 19 支腳本本輪未跑。

| 覆蓋範圍 | 各腳本通過數 | 小計 |
|---|---|---:|
| 完整執行 | Animation 35、ChatTask 60、ModelFirst 34、Runtime 69、Startup 54、Codex 29、DesktopBehavior 17、Hardening 142 | 440 |
| 有 SKIP | Sandbox 0、SecureFeature 41、Run-Tests 115、Away 123 | 279 |

略過原因同上表，Away 指定 `-RestrictedEnvironment`。6 支支援隔離報表的腳本均指定 `-ReportInWorkDirectory`。未執行真人或真實服務驗收。

### AO 至 AQ 補驗

AO 乾淨副本的 Animation 35、ModelFirst 34、Runtime 69 項通過。ChatTask 在 AppData 下的暫存目錄執行時，檔案選取保護依設計擋下測試。改用隔離 worktree 的 artifacts 子目錄後，ChatTask 35、ChatTaskProtocol 11、ChatTaskPanel 14 項通過。AP 修正測試視窗的非同步警告後再驗 60 項。AQ 移除固定等待後，使用不同目錄連跑 3 輪，每輪 60 項通過。各輪不重複加總。

### AN 乾淨副本

以 git archive 匯出 `15b9f3d`，6 支支援隔離報表的腳本均指定 `-ReportInWorkDirectory`。Startup 32、Codex 29、DesktopBehavior 17、Hardening 142 項完整通過。受限範圍同上，Run-Tests 115、SecureFeature 41、Away 123、Sandbox 0 項。合計 499 項通過、0 項失敗，未將 SKIP 計入通過。此輪未執行其他 23 支腳本。

### AC 乾淨副本

以 git archive 匯出 `fe39f02`，重跑本批相關的 8 支腳本。完整執行的 Startup 30、Codex 29、DesktopBehavior 17、Hardening 131 項，共 207 項。上表四支腳本在相同限制下共通過 279 項，略過範圍不變。合計 486 項通過，0 項失敗。SandboxTests 僅完成編譯與先決條件檢查。Away 以 7 組子測試的通過數加總。這輪與 Q 的 1,401 項有重疊，不加總。

## 後續回歸

在 `12e363e` 的乾淨副本再次執行相同 26 支腳本，26 支皆成功，共 1,401 項通過、0 項失敗。相較下方第一輪，Hardening 新增 18 項、合計 103 項，其餘數量相同。另以 PowerShell 語法分析器檢查 31 支腳本，全數通過。這輪未重跑下列五支受限或需要額外權限的腳本。

在 `8f68cb6` 的乾淨副本重跑 26 支，全部回傳 0，共 1,383 項通過。未重跑上述四支受限腳本及需獨立 Edge 設定檔權限的 GoogleSearch。相較 E，DesktopBehavior 從 7 項增至 10 項，Hardening 從 52 項增至 85 項，其餘通過數相同。後續僅增加 Hardening 測試，在 `d441821` 與 `20af3ce` 分別通過 88 與 94 項。跨輪次數字不可直接相加。
