# 手機連線 05 · 桌面配對與 Tailscale Serve HTTPS

**僅供 Master 合併、部署並決定開放後親自操作。以下 Tailscale 指令皆未執行、未驗證。** 本次沒有建立憑證、修改防火牆、系統設定或 tailnet。實機結果請填入[驗收清單](05-device-checklist.md)。本節更新 [01](01-api-audit-and-design.md) 至 [04](04-memory-candidates.md) 的本次啟用方式，其他 API 合約沿用。

## 桌面操作與有效期

在「本機設定 → 連線與模型 → 手機連線與配對」或系統匣開啟同一視窗。設定頁若仍開著，先關閉設定頁再測聊天，以免桌面忙線。啟用與關閉會立即透過 Storage.SaveSettings 儲存，不需再按模型設定的儲存鍵。

- 新設定或舊檔缺少 MobileEnabled 時預設關閉。啟用只監聽 `127.0.0.1:17871`，下次 Sunday 啟動會恢復監聽。MobileServeHost 預設空白，額外來源需手動指定。要換主機名稱，先關閉 API，修改後再啟用。埠被占用或主機格式不符時不啟動，檢查系統匣狀態及頁面錯誤。寫檔失敗會停止服務，請重試「儲存關閉」，避免下次依舊檔啟動。
- 啟用不自動發碼。確認手機已開到配對頁後按「產生配對碼」，視窗保持開啟。八位數字、兩分鐘、最多五次嘗試，成功一次即作廢。重產或關窗取消未用碼。只允許一個瀏覽器，換機需先撤銷。名稱固定「手機瀏覽器」，不收集裝置指紋，時間為桌面本地時間，最後使用表示本次啟動後最近一次通過認證的時間。
- 只有配對成功的回應傳回 256 位元隨機 token。桌面以目前 Windows 使用者的 DPAPI 加密保存 SHA-256 摘要與配對時間至 `Data/Mobile/pairing.dpapi`。配對碼與 token 明文不寫入桌面檔案。內建備份排除此檔，避免復原時重新授權。沿用 01 的手機端同源 localStorage 自動重連，草稿留在分頁 sessionStorage。不可在共用裝置使用。權限包含所有可選室歷史、聊天、唯讀任務與狀態、記憶決策（含桌面共用），摘要只能看。
- 自配對起固定 30 天。同一 Windows 使用者保留原資料目錄與設定時，退出、更新再開可沿用配對，重啟不延長期限。舊版首次升級、缺檔、檔案損壞或解密失敗時需重配。撤銷、關閉 API 或到期會立即失效並清除配對檔，停機期間到期則於下次啟動清除。清除失敗時請依桌面提示重試。撤銷會取消該工作階段，重送鍵在撤銷或重啟後清空，已完成的寫入不會倒回。連線中斷或換工作階段後先核對桌面，再決定是否重送。

## Master 的 HTTPS 操作順序

手機的 localhost 指向手機。遠端純 HTTP 無法可靠提供 service worker 及 PWA 安裝需要的安全上下文。由 Serve 在 tailnet 內終止 HTTPS，再代理到 GUAVA 的本機 HTTP。Sunday 不監聽 LAN 或 Tailscale IP。

1. 在 GUAVA 和自己的手機安裝、登入 Tailscale，確認同一 tailnet、裝置已核准。以存取政策只允許自己的受信任裝置連入 GUAVA TCP 443。若無法確認限制，先停下。**不要使用 Funnel**，不要開放路由器或防火牆的 17871。
2. 先用下列唯讀範例核對本機版本語法與既有服務。若已有 443、根路徑、Funnel 或其他共用設定，先停下，避免覆寫服務或讓其他應用共用瀏覽器來源。確認 MagicDNS、HTTPS 憑證選項與完整 DNS 名稱。申請公開信任憑證可能在憑證透明度紀錄留下主機名稱，先評估再同意。

   ```powershell
   tailscale serve --help
   tailscale serve status
   ```

3. 在手機連線頁填入 GUAVA 實際完整名稱（形式如 `guava.example.ts.net`，不含協定、埠、尾點或路徑），啟用 API。若本機埠被占用，不要把 Serve 指向未知程式。確認狀態為已啟用後，以下範例在前景執行，保持終端機開啟，另開視窗查狀態。

   ```powershell
   tailscale serve --https=443 http://127.0.0.1:17871
   ```

   ```powershell
   tailscale serve status
   ```

4. 核對顯示為 tailnet 內 HTTPS 根路徑、目的端正確。手機開啟 Tailscale 連線，用瀏覽器開啟 Serve 回報的 `https://<完整名稱>/`。網址不帶碼或 token。憑證警告、轉址、主機不符皆停止，勿略過警告。
5. 建議先安裝再配對。iPhone 用 Safari 分享選單的「加入主畫面」，Android 用 Chrome 選單的「安裝應用程式」或「加到主畫面」。選項依系統而異。從圖示啟動再輸入桌面新碼。若瀏覽器與主畫面儲存區分離，請先撤銷原配對。
6. 代理必須保留精確 Host（不含 :443），POST 必須保留同名 HTTPS Origin。帶 Origin 的 GET 也要相符。後端只處理 HTTP/1.1，POST 需 Content-Length，不接受分塊。不能靠 X-Forwarded-* 或身分標頭取得權限。403 先查主機與來源，400 查轉送格式，502 查後端監聽，長回覆中斷查代理逾時。勿記錄請求本文、Authorization 或完整標頭。若代理改寫造成不相容，停止 Serve 回報，不要關閉來源驗證。實際轉送、安裝與四分鐘聊天等待皆未驗證。

## 關閉與外洩處置

- 單獨停權時選「撤銷配對… → 確認撤銷」。手機下次請求收到 API 的 401 才清除本地憑證。離線、服務已停止或舊畫面仍可能保留資料，請另清除瀏覽器和主畫面網站資料。
- 全面收回時先撤銷、關閉 API，再到該前景終端機按 Ctrl+C，查 `tailscale serve status`。若本次建立的獨占 443 映射仍在，先依本機說明確認範圍，僅移除本次映射，再查狀態。不要重設其他 Serve 服務。

  ```powershell
  tailscale serve --https=443 off
  tailscale serve status
  ```

- 手機遺失、配對來源不明或懷疑外洩時立即停權、停止暴露，移除或停用遺失裝置的 tailnet 存取。核對聊天與記憶決策，確認安全後再對可信手機發新碼。不要將舊碼、token、雜湊或原始紀錄貼入回報。

## 隔離預覽

以下指令不啟動正式 Sunday。每次建置在新的 TEMP 目錄，僅執行 Mobile01.exe，設定與合成資料寫在 fixture，監聽只用 127.0.0.1 隨機埠。無 Host 啟動、真模型、工具執行、Discord 或 Tailscale。不要從 TEMP 啟動 WhaleDesk.exe。請只輸入合成資料。

```powershell
Set-Location 'C:\Users\user\Documents\ChatGPT\Sunday-pwa-api'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1
node .\Tests\MobileShell01.cjs
foreach ($state in 'Off','Empty','Paired','Confirm','Error') {
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Desktop $state
}
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Desktop Confirm -Capture
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-Mobile01.ps1 -Preview
```

依序關窗進入下一案。Off 查未監聽、Empty 查空清單並試產碼、Paired 查時間與遮蔽、Confirm 先取消再確認撤銷、Error 查無效主機被拒。Empty 可另用同機私人視窗開頁面顯示的隨機本機網址配對。加上 -Capture 會改為離屏輸出 WPF 內容 PNG，路徑印在終端機，可替換五種狀態。固定 780 × 580，不含系統標題列，無法驗證真實 DPI 或視窗焦點。

最後的 -Preview 是獨立瀏覽器合成服務，使用終端機當次網址與短碼，依 01–04 檢查各頁。輸入 `revoke` 後在瀏覽器重新連線應回配對頁，空白 Enter 結束。關閉私人視窗。
