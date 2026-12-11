# dsh-bili-whale 1.0.3 改作說明

來源：使用者提供的 `dsh-bili-whale-1.0.3.zip`。

原作者：ALTERSSSS，Copyright (c) 2026。授權：MIT，完整條文見同目錄 `LICENSE`。

原始 ZIP SHA-256：`BD4F3DEFCA6A39CD47DBE479DF286635539B74909DD254ED1768F17FB0454E1E`。

Sunday 的 `Source/Bilibili.cs` 將 `tools/lib/bili-api.mjs` 的 WBI 置換表與簽名演算法移植為 C#。字幕語言排序、分 P 識別、快取及遇到平台限制暫停的設計也參考此套件。其餘整合介面、資料驗證、權限與本機模型連接為 Sunday 的實作。

未整包安裝或執行 DSH 插件；未採用其登入憑證、社交操作、自主活動排程、日記與心情功能。未打包其貼圖、qrcode 或 FFmpeg。此功能不是 Bilibili 官方 SDK，平台介面變更可能影響可用性。
