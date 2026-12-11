"""Bounded document extraction; always invoked inside Sunday's AppContainer."""
import json
import pathlib
import zipfile
import xml.etree.ElementTree as ET

MAX_TEXT = 300_000


def extract(path):
    path = pathlib.Path(path)
    if path.stat().st_size > 20 * 1024 * 1024:
        raise ValueError("文件超過 20 MB 上限")
    extension = path.suffix.lower()
    sections = []
    warnings = []
    if extension == ".pdf":
        from pypdf import PdfReader
        reader = PdfReader(path)
        if reader.is_encrypted:
            raise ValueError("尚未支援加密 PDF，請先提供可閱讀的副本")
        total = 0
        for number, page in enumerate(reader.pages):
            if number >= 200 or total >= MAX_TEXT:
                warnings.append("已達 200 頁或文字上限，僅匯入前段內容")
                break
            text = page.extract_text() or ""
            text = text[:MAX_TEXT - total]
            total += len(text)
            if text.strip():
                sections.append({"location": f"第 {number + 1} 頁", "text": text})
        if not sections:
            raise ValueError("未擷取到文字；掃描型 PDF 需要 OCR，目前不會自行推測內容")
    elif extension == ".docx":
        with zipfile.ZipFile(path) as archive:
            entries = archive.infolist()
            if len(entries) > 2000 or sum(e.file_size for e in entries) > 40 * 1024 * 1024:
                raise ValueError("Word 壓縮內容超過上限")
            info = archive.getinfo("word/document.xml")
            if info.file_size > 8 * 1024 * 1024:
                raise ValueError("Word 文件本文過大")
            root = ET.fromstring(archive.read(info))
            ns = "{http://schemas.openxmlformats.org/wordprocessingml/2006/main}"
            total = 0
            for number, paragraph in enumerate(root.iter(ns + "p"), 1):
                text = "".join(node.text or "" for node in paragraph.iter(ns + "t"))
                if text.strip():
                    sections.append({"location": f"第 {number} 段", "text": text[:MAX_TEXT - total]})
                    total += len(text)
                if total >= MAX_TEXT:
                    warnings.append("已達文字上限，僅匯入前段內容")
                    break
    elif extension in {".txt", ".md", ".csv", ".json", ".py", ".cs", ".html", ".xml", ".log"}:
        data = path.read_bytes()
        if data.startswith((b"\xff\xfe", b"\xfe\xff")):
            text = data.decode("utf-16")
        else:
            try:
                text = data.decode("utf-8-sig")
            except UnicodeDecodeError:
                text = data.decode("cp950")
        if "\x00" in text:
            raise ValueError("文件含二進位內容，未當作文字匯入")
        if len(text) > MAX_TEXT:
            warnings.append("已達文字上限，僅匯入前段內容")
        text = text[:MAX_TEXT]
        for number, line in enumerate(text.splitlines(), 1):
            if line.strip():
                sections.append({"location": f"第 {number} 行", "text": line})
    else:
        raise ValueError("不支援的文件格式")
    if not sections:
        raise ValueError("文件沒有可索引的文字")
    return {"sections": sections, "warnings": warnings}


def main():
    inputs = list(pathlib.Path("input").glob("source.*"))
    if len(inputs) != 1:
        raise ValueError("匯入文件數量不正確")
    result = extract(inputs[0])
    pathlib.Path("out/document.json").write_text(json.dumps(result, ensure_ascii=False), encoding="utf-8")
    print("文件文字擷取完成")
