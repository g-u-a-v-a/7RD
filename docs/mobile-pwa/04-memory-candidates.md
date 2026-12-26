# Sunday 手機連線 04 · 記憶候選

沿用 [01 配對](01-api-audit-and-design.md)、[02 可見室](02-rooms-and-history.md)及 [03 任務與狀態](03-tasks-and-status.md)。手機連線預設關閉，沿用本次工作階段的桌面確認與配對。啟用提示與配對頁均告知可審核記憶，含桌面共用。只在自己的私人裝置上配對。

## 可見與可操作範圍

- 由桌面 Dispatcher 重建 MobileView。私人問答、唯讀管理、忙線時拒絕。沿用 ChannelScope，取唯一可見聊天室與 DesktopRecall 未封存目錄的交集。只開啟既有儲存庫，不初始化目錄或修復索引。尚無儲存目錄時清單為空，已有目錄卻缺鎖檔、索引損壞或無法解密時回報失敗。
- 依 RecallWindow.Reload，只取 DesktopHistory 中來源室相符、仍為 Candidate 的記憶。主室的桌面共用記憶可能影響其他室。僅本室記憶只在該室生效。未加入自動批准、舊記憶匯入、候選編輯、直接寫入或批量操作。
- 桌面 Inspect 會顯示既有版本和衝突內容。手機不展開私人原文，衝突、本室例外、晉升共用及內容遮蔽的記憶一律留給桌面處理。批准與拒絕均重查來源及狀態，呼叫 RecallSource 核對來源，不回傳原文。最後呼叫 DecideRecall，沿用鎖內 Candidate、可寫室及批准時 replace=0 的檢查。不傳修訂文字或取代版本。
- **聊天室摘要唯讀**。RecallWindow.ShowSummaries 明訂「本室摘要 · 唯讀 · 不加入聊天」。只列 Summaries 的 Candidate，不開放底層 Review，不接日記、私人引用、Discord、其他記憶庫或未展開草稿。手機不會觸發擷取或摘要生成。

## HTTP 合約

沿用 Bearer、同源、固定 URL、no-store 及錯誤格式。識別碼放在 JSON 本文，沒有授權效力。

|請求|回應與限制|
|---|---|
|GET /api/candidates|僅 candidates、limited。最多 24 筆，先記憶（版本降冪），再按目錄室序列出各室摘要（版本降冪）。超出時提示回桌面。此上限限制回傳數，不限制既有儲存庫讀取量。|
|POST /api/candidate|application/json 扁平字串物件，恰為 `{"id":"清單識別碼","action":"approve","confirm":"yes"}`。拒絕用 `reject`。必須由使用者確認才送出。成功僅回 `{"result":"approved"}` 或 `{"result":"rejected"}`。|

卡片欄位僅 id（室、版本、建立時間的雜湊，摘要為 null）、kind（記憶或摘要）、room（安全顯示名）、scope（僅本室或桌面共用）、summary、created（UTC ISO 8601）、status（待確認）、reviewable（可否在手機操作）。reviewable 是當下的介面提示，伺服器再次判定。內容先檢查全文，限字母、數字、空格與少量標點，套用 MemoryPolicy.Sensitive 並遮蔽路徑、憑證樣式、長數字、草稿與私人等標記。最多顯示前 64 個 UTF-16 單位加省略號。短且通過檢查的候選文字可能完整顯示。規則可能誤遮，也無法辨認所有自然語言隱私。

- 400 json／confirmation 拒絕缺欄、重複欄位、額外欄位、錯誤型別、不支援的動作或確認值。401 認證失效，403 來源不符，413 本文過大。
- 未知、已處理、不可見與過期識別碼同為 404 `{"error":"candidate"}`。重送同一或相反操作都不會再次生效。409 desktop 表示需在桌面核對，409 busy 表示目前不可用。服務、鎖定或儲存失敗可回 503。回應遺失時先重新整理核對，不自動重送。
- 獨立 dialog 顯示來源、範圍、摘要與後果，預設焦點在取消。確認前離線即關閉對話，不排程寫入。操作後重新讀取，區分已知成功但刷新失敗、候選已不可用及結果未確認。候選不寫入 Web Storage，worker 僅快取五項靜態外殼。

## GUAVA 隔離驗收

```powershell
Set-Location 'C:\Users\user\Documents\ChatGPT\Sunday-pwa-api'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1
node .\Tests\MobileShell01.cjs
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Preview
```

每次使用新的 TEMP 子目錄。只執行 Mobile01.exe，合成聊天、偏好、候選與任務搭配假模型、假工具及假執行儲存。候選用暫存 ChatRoomStore 與真實審核服務。僅監聽 127.0.0.1 隨機埠。不要啟動建置產物 WhaleDesk.exe。只輸入合成文字。

1. 私人視窗開終端機顯示的本次網址，兩分鐘內輸入配對碼。留一筆主室草稿。從選單開「記憶候選」，核對兩筆記憶、長摘要省略、路徑遮蔽、摘要無按鈕，封存室不出現。
2. 點第一張副室記憶的批准，核對僅本室、烏龍茶及生效後果。取消或 Esc 後仍待確認。再明確批准。主室共用記憶選拒絕，確認移至歷史提示後再送出。核對回饋與清單，回聊天確認草稿。
3. 以下指令在預覽終端機逐行輸入。輸入 candidates 後在頁面重新整理以重建合成情境。打開第一張批准對話，輸入 race 模擬桌面先拒絕，**不要重新整理**，直接確認，應提示已處理或無法查看並更新清單。
4. clear 後重新整理驗空清單。candidates 還原。busy、idle 模擬忙線及復原。offline、online 模擬 503 及復原。另在開啟對話時用瀏覽器開發工具切離線，確認未送出，回線重讀仍待確認。
5. 於 390、768、1024 CSS px 檢查橫直向、捲動、觸控、Tab、Enter、Esc 和焦點回復。終端機空行 Enter 停止，關閉私人視窗。
