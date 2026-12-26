# Sunday 手機連線 02 · 聊天室與歷史

沿用 [01 配對、網路與送出合約](01-api-audit-and-design.md)。本片擴大配對裝置的讀取權限，啟用提示已更新。請只配對本人的私人瀏覽器。裝置取得的是全部可選室的讀取權，切換介面不改變授權，也不改桌面目前室。

## 讀取合約

- GET /api/rooms 沿用 rooms 陣列，每列只有 id、name、main。比照 DesktopSessions.Rows(false)，主室固定在前，副室保留 Chats 順序（載入時依 Updated 新到舊，執行中不另排）。桌面封存管理區可還原的室不在可選清單，手機不提供封存管理。排除重複或格式不符的識別碼。副室只用自訂名稱或「副室 ＋ 前八碼」，不用 Title。同名副室加前八碼，碰撞時延長。
- POST /api/history 是唯讀操作。使用第一片的固定路徑與 JSON 本文規則，避免把參數放進 URL。須有 Bearer、application/json，本文恰好兩個字串欄位，例如 `{"room":"00000000000000000000000000000000","cursor":""}`。不帶 Idempotency-Key。
- 首次空字串取得最新最多 24 則。回傳範例為 `{"messages":[{"role":"assistant","kind":"text","text":"你好","incomplete":false}],"next":null}`。每頁按該室 Messages 原順序由舊到新，前一頁插在目前內容之前。next 為 null 就停止，否則原樣傳回 cursor。沒有自訂頁長、搜尋或全量端點。
- 游標用前頁最舊一則的索引與室 ID、索引、訊息 ID 的摘要做一致性檢查，讀取時排除錨點。尾端新增不影響舊頁。游標不授權，也不保證歷史遭改寫時的快照。未知、偽造、封存、無效室與游標越界、跨室、錨點不符一律 404 `{"error":"room"}`，請重新連線從最新頁開始。未認證 401、本文格式錯誤 400、過大 413、私人問答或聊天室管理唯讀 409 busy。維持 ChannelScope.DesktopWrite 防護，私人與 DM 執行脈絡皆不能取資料。
- 每次在桌面 Dispatcher 重驗室別，只投影該室記憶體內的 user、assistant、tool。排除未知來源、系統內容與帶 Discord completion 的訊息。image、task、attachment、tool、other 只給種類、角色、未完成旗標和 null 文字，不回傳物件、路徑或檔案入口。一般文字按原文顯示，空字串、超過 12,000 個 UTF-16 單位及符合常見磁碟機絕對路徑、UNC 或 file URI 樣式者以 other 取代。樣式判斷可能誤判，也無法辨識所有私人文字。純文字送出與原回覆 API 維持 01。
- 只讀現有清單，沒有呼叫 DesktopSessions.Rows 的檔案時間查詢，沒有改動桌面選室、儲存、模型、工具或背景排程。

## 操作與狀態

840 CSS px 以上固定側欄，較窄時按「選室」展開，Esc、遮罩或「收起」關閉。上捲到頂或按「載入較早訊息」。切室、重連和送出成功後回到最新頁。Enter 換行，Ctrl + Enter 或按鈕送出。配對憑證沿用同源 localStorage，原室、逐室草稿與待確認鍵使用分頁的 sessionStorage，重整可復原，關閉分頁後不保證保留。401 清除配對與分頁資料。原室不可選就改選首室，不移轉草稿。瀏覽器禁止儲存時僅本頁有效。歷史不寫入 Web Storage 或 worker 快取。

一次處理一個要求。離線停送，可編輯草稿，回線只重連。失敗時先核對紀錄，按重新連線，原文重試沿用同鍵，變更文字或清空再輸入視為新意圖。第一片會記住同鍵失敗，重試可能得到同一錯誤。服務重啟或重新配對後先核對桌面，避免重複。只有收到送出成功回應才清除該室草稿。清除後若取歷史失敗，畫面提示重新連線。

## GUAVA 隔離驗收

```powershell
Set-Location 'C:\Users\user\Documents\ChatGPT\Sunday-pwa-api'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1
node .\Tests\MobileShell01.cjs
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Preview
```

每次在 TEMP 新建獨立目錄，僅執行 Mobile01.exe。DesktopSessions 使用暫存 fixture 存放合成偏好，訊息在記憶體。沿用 MobileTurn 和 SundayRuntime，模型、工具與執行儲存替換成假服務，不啟動正式 Host。只用 127.0.0.1 隨機埠。不要執行暫存的 WhaleDesk.exe，不輸入私人內容。

1. 私人瀏覽視窗開終端機顯示的網址，兩分鐘內輸入該次配對碼。確認「合成測試 · 無模型」、主室置頂、兩個同名副室短碼不同、未命名副室只有短碼。第五間封存室不可見。
2. 在主室輸入合成草稿，切到第二個同名副室，確認圖片、任務卡、附件、工具佔位。往上載入兩次到「航程 1」，共 57 則，檢查順序與捲動位置。
3. 第一個同名副室另寫草稿，重整確認選室與草稿，送出後核對只出現一輪合成回覆。回主室確認原草稿。測試 390、768、1024 px，橫直向、軟鍵盤、Tab、Esc 及 Ctrl + Enter。
4. 在預覽終端機輸入 offline 按 Enter，按重新連線驗證 503 與保留草稿。輸入 online 按 Enter 後再重連。這是服務未就緒模擬。另用瀏覽器開發工具切離線測停送、回線不自動送出。Node 測試另模擬送達後遺失回應、重整與同鍵重試。
5. 核對 worker 快取僅含 /、app.js、app.css、icon.svg、manifest.webmanifest。舊版 worker 需關閉舊頁後重新開啟。終端機空行按 Enter 停止，確認重連失敗並關閉私人視窗。
