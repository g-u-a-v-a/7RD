# S5 聊天室上下文預算與隔離

2026-12-22，feature/chat-rooms-s5，基底 main 8ce18e619ca3977e25e1e201c1bb5537adefecf4。待 Master 真人驗收，未合併、未部署。只由 S5 腳本編譯組裝器，正式聊天與 Build.ps1 未接線。

以上為開工時的紀錄。後續合成預覽已通過真人驗收，見[進度紀錄](PROJECT_STATUS.md)。基準 `810193a` 的 `Build.ps1:31` 已納入 `ChatRoomContext.cs`，桌面記憶組裝使用 `RoomContextBuilder.AddMemories`（`Source/DesktopRecall.cs:30–34`）。部署狀態未核實。

## 配額與組裝

RoomContextBuilder 建構時指定 S2 store、純系統提示及可選的 ITokenCounter、IRoomContextReader。Build(roomId, limit) 回傳結構化內容與明細。系統提示是可信設定，呼叫端不可混入其他對話、日記或記憶。下表使用合成提示 1,008 個 ASCII 字元，單位為估算 token。

| 上限 | 系統含框架 | 回覆 | 近期起點 | 摘要上限 | 記憶上限 | 近期含餘裕、未回撥 | 空來源回撥後近期 |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 8192 | 1024 | 1024 | 1700 | 1100 | 450 | 4594 | 6144 |
| 4096 | 1024 | 1024 | 1072 | 693 | 283 | 1072 | 2048 |

- 系統依實際估算扣除。回覆固定留 1,024，讓兩種上限保有相同輸出空間。兩者放不下就拒絕組裝。
- 可用量低於 3,250 時按 1700／1100／450 等比縮小，摘要與記憶向下取整，餘數歸近期。超過 3,250 的餘裕給近期，避免短提示浪費容量。回覆值、縮放與餘裕分配待 Master 確認。
- 摘要整筆、記憶按讀取順序逐筆判斷，超額項目略過。近期額度等於可用量減去摘要和記憶實用量。回撥後不得再把兩個上限加進總量。Total 含回覆預留。
- 只依指定 ID 讀 S2，每批最多 64 則，由新往舊，到第一則放不下時取可容納的前綴，加上 [截斷] 並記 Truncated 序號，避免切開 UTF-16 代理對。連首字及標記都放不下則整則省略。OmittedThrough 是完整省略的最後序號，0 表示無。結果以時間正序呈現，不回寫。封存狀態取組裝結束時的目錄，ReadOnly 供顯示，寫入仍由 S2 管制。跨批讀取沒有交易快照。
- S2 寫入拒絕 Discord、未知來源和私人模式 A，儲存紀錄不保留私人旗標。S5 不讀 Discord、日記或舊記憶庫。S6／S8 的預設 EmptyContextReader 無內容。未來僅接受明確桌面來源、非私人、同室 Room 項目。S8 另可接受無室 ID 的 DesktopShared，不能把其他室資料重新貼標。主室 Guid.Empty 與共用 null 分開。來源提供者負責正確標示出處。測試探針僅用單字元驗證介面，沒有生成摘要或記憶。

## 保守估算與誤差

ByteTokenCounter 以嚴格 UTF-8 位元組數作原文上界。ASCII 英數、空白、標點每字 1，常見繁中每字 3，其他碼點按實際 2／3／4 計，混合逐項相加。「中英Qwen 9B🌱」為 17。以 byte-level BPE 未合併時的成本為基準，合併越多越高估。每段另留 16 給角色及分隔符。這是保守係數，未以真實 Qwen tokenizer 校準，無實測百分比。上限保證針對估算帳，未涵蓋未來聊天模板的額外提示、工具或思考格式。接線前應用實際模板複核，透過 ITokenCounter 替換估算器。

## 合成基準

唯讀 GET /api/v1/models 顯示 qwen3.5-9b-q4 載入 8,192。4K 是模擬設定。12K、16K 僅傳入組裝器。沒有重載模型。1,024 則交替角色，每則 82 UTF-8 bytes 加 16。各上限暖機一次後 31 次，含 S2 讀取解密、估算、組裝及封存查詢，不含造資料、輸出與推論。P95 取排序第 30 筆。

| 上限 | 近期估算 | 納入則數 | 序號（首則截斷） | 中位 ms | P95 ms |
|---:|---:|---:|---|---:|---:|
|4096|2048|21|1004–1024|1.328|1.817|
|8192|6144|63|962–1024|1.329|1.478|
|12288|10240|105|920–1024|3.796|4.741|
|16384|14336|147|878–1024|6.229|6.754|

## 重跑與驗收

在 Sunday-S5 執行下列指令，每次建立獨立暫存目錄，僅顯示統計、序號與合成來源字母。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-ChatRoomsS5.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-ChatRoomsS5.ps1 -Benchmark
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tests\Run-ChatRoomsS5.ps1 -Preview -Limit 8192
```

-Limit 可選 4096 或 8192。預覽從 A 開始，每次輸入後按 Enter。8K A 看 88–150，B 看 1–38，按 4 後 B 看 18–38，C 看唯讀和截斷 1，按 8 再回 A。確認每步來源字母只有該室，Q 結束。

S5 35/35、S4 33/33、S3 26/26、S2 24/24、隔離 51/51。一般回歸 31 支中 25 支完整通過，5 支在本分支與 main 獨立匯出基底同樣失敗（AwayProcessTests、DesktopBehavior CS0103、Sandbox、SecureFeature 與 Startup CS0246）。另 Run-Stage5Tests 在暫存副本略過 Stage5LaunchTests 的真機 Qwen 呼叫及相依檢查，離線部分 37+7+10 通過，不計完整通過。自動預覽已跑，真人未驗。
