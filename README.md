# Sunday

Sunday 是以 C#、WPF 與 .NET Framework 4.8 建置的 Windows 桌面助手，結合桌寵、本機模型聊天、受限工具、背景任務與可選 Codex 協作。

目前基線為 2026-12-11 的第六階段與三款遊戲啟動擴充。原神、崩壞：星穹鐵道、絕區零已有固定授權啟動流程；遊戲視窗出現不代表已登入或可遊玩。

## 目錄

- `Source/`：應用程式與介面原始碼。
- `Assets/`：桌寵動畫與圖示。
- `Tests/`：測試程式、執行腳本與合成測試素材。
- `Runtime/Python/`：文件擷取器與額外執行環境說明。
- `ThirdParty/`：第三方來源與授權聲明。
- `docs/`：功能盤點、架構、記憶設計及後續規劃。

本機的 `work/` 是歷史工作與備份，未納入 Git。聊天、記憶、帳戶設定、模型、執行紀錄和已編譯程式也不納入版本控制。

## 建置

需求為 Windows x64、.NET Framework 4.8，以及 Windows PowerShell。於專案根目錄執行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

產生 `WhaleDesk.exe`、`SundayRecovery.exe` 與 `SundayApprovedRunner.exe`。執行時須保留 `Source/Chat.xaml`、`Assets/` 和 `WhaleDesk.exe.config`。建置腳本明確列出編譯來源；`Source/SundayView.cs` 為保留檔案，未納入目前建置。

本機聊天另需 LM Studio 與相容模型；Codex、固定遊戲授權和遊戲安裝位置需在使用者電腦上設定。建置成功不代表這些外部功能已就緒。Python 隔離工作及文件擷取另見 [執行環境說明](Runtime/Python/README.md)。

## 測試與狀態

`Tests/Run-*.ps1` 提供各功能測試入口。部分測試需要模型、桌面視窗、外部服務或已安裝遊戲，請先閱讀對應腳本，不要把所有實機 probe 當成無副作用單元測試執行。

歷史交付清單記錄 18 份報告合計 232 項通過，主要涵蓋遊戲流程與相關回歸。私人實機紀錄未放入儲存庫；這個數字不是全專案覆蓋率或新環境的驗收結果。

- [目前功能與進度](docs/PROJECT_STATUS.md)
- [開發路線圖](docs/ROADMAP.md)
- [架構](docs/ARCHITECTURE.md)
- [記憶與上下文](docs/MEMORY_DESIGN.md)

上述文件保留 2026-12-11 的盤點背景；其中正式部署目錄與本機工作副本連結已改為相對路徑。GitHub 原始碼根目錄即為目前可維護來源，正式執行中的舊部署未因整理儲存庫而搬移。

## 授權

目前尚未為 Sunday 自有程式與素材指定開源授權。第三方部分依 `ThirdParty/` 內的授權與聲明處理；請勿將第三方 MIT 授權視為整個專案的授權。

