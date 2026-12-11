# 隔離 Python 執行環境

Git 只保存 Sunday 的 `sunday_documents.py`，不保存 Python 執行檔或已安裝套件。

現行部署使用 Windows x64 的 Python 3.14 嵌入式環境及 `pypdf==7.2.0`。需將相容的嵌入式 Python 解壓至本目錄，使 `Runtime/Python/python.exe` 存在，並將 requirements.txt 所列套件安裝到本目錄的 `packages/`。

現行 `python314._pth` 內容為：

```text
python314.zip
.
packages
```

Python 套件與解譯器須保留其自身授權。未安裝此環境時，桌面程式仍可編譯，但 Python 工作與文件擷取功能無法使用。宿主會透過 AppContainer 執行擷取器，不應將普通主機程序當作隔離失敗的替代方式。
