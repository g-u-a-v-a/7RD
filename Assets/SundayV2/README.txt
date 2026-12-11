Sunday 動畫素材 v2.0
以最新確認的星環花靈圖為參考重新繪製的向量動畫，非原插畫逐像素拆件。
Sunday_preview.html：離線瀏覽器互動預覽，點擊角色或按鈕切換狀態。
Sunday.svg / Sunday.png：透明背景靜態角色。
Sunday.ico：Windows 捷徑或程式圖示。
frames/<state>/0000.png 起：512×768 透明 PNG，24fps。
animations/<state>.png：透明 APNG，可由支援 APNG 的介面播放。
manifest.json：每個狀態的影格數、長度及循環設定。
待機 idle、思考 thinking、執行 work、休息 rest 循環；點擊 touch、完成 done、錯誤 error 播放一次後回到 idle。
HTML 可透過 window.Sunday.setState('thinking') 切換。若整合到原生 Python/Qt 等框架，建議使用 PNG 序列與計時器自行控制。
未在實際 Sunday 專案中測試。
