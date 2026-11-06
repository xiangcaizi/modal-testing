"""Independently parse generated PDFs and figure archives; render every PDF page for visual review.

Requires pypdf, pdfplumber, Pillow and pdftoppm in the validation environment only.
The desktop program does not depend on these tools.
"""
from pathlib import Path
import io
import json
import math
import subprocess
import zipfile
from pypdf import PdfReader
import pdfplumber
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[2]
folder = root / "artifacts/validation/reports"
names = ["five-point", "imported-single", "impact-single", "raw-frf", "raw-h1", "high-residual", "joint-h1", "averaged-h1"]
evidence = []
for name in names:
    pdf = folder / f"{name}.pdf"
    reader = PdfReader(pdf)
    with zipfile.ZipFile(folder / f"{name}-figures.zip") as archive:
        manifest = json.loads(archive.read("report-manifest.json"))
        assert manifest["Schema"] == "modal-analysis-report-v1"
        assert manifest["SoftwareVersion"] == "0.17.0"
        assert manifest["Id"] in reader.metadata.subject
        assert manifest["InputFingerprint"] in reader.metadata.subject
        assert len(manifest["InputFingerprint"]) == 64
        assert set(archive.namelist()) == {"report-manifest.json", *(f["Name"] for f in manifest["Figures"])}
        for figure in manifest["Figures"]:
            png = Image.open(io.BytesIO(archive.read(figure["Name"])))
            assert png.size == (1600, 900) and png.format == "PNG"
        text = "\n".join(page.extract_text() for page in reader.pages)
        compact = "".join(text.split())
        assert "\x00" not in text, (name, "missing PDF glyph")
        assert "模态分析报告" in text and manifest["InputFingerprint"] in compact
        assert "未提交草稿" not in text
        for warning in manifest["Warnings"] + manifest["Notes"]:
            assert "".join(warning.split()) in compact, (name, warning)
        for table in manifest["Tables"]:
            for row in table["Rows"]:
                for value in row:
                    assert "".join(value.split()) in compact, (name, value)
        if name == "five-point":
            project = json.loads((root / "artifacts/validation/structure/five-point-animation.mtproj").read_text(encoding="utf-8"))
            assert manifest["InputFingerprint"] == project["sharedModal"]["inputFingerprint"]
            assert len(manifest["Figures"]) == 12 and len(manifest["Structure"]["Edges"]) == 4
            modes = next(t["Rows"] for t in manifest["Tables"] if t["Title"] == "模态参数")
            for row, frequency, damping in zip(modes, [120, 175], [2, 2.5]):
                assert math.isclose(float(row[1]), frequency, rel_tol=1e-6)
                assert math.isclose(float(row[2]), damping, rel_tol=1e-6)
            shapes = next(t["Rows"] for t in manifest["Tables"] if t["Title"] == "相对振型与逐点误差")
            for row, expected in zip([r for r in shapes if r[1] == "2"], [.8, 1, .2, -1, -.9]):
                assert math.isclose(float(row[2]), expected, abs_tol=1e-6)
        if name == "high-residual":
            assert "重构误差偏大" in text and "未定义结构连线" in text
        if name in ("raw-h1", "impact-single"):
            assert "模拟敲击" in text and "相干不可用" in text
        with pdfplumber.open(pdf) as parsed:
            for number, page in enumerate(parsed.pages, 1):
                assert abs(page.width - 595.28) < .01 and abs(page.height - 841.89) < .01
                # Every glyph and embedded figure stays inside the printable page area.
                assert all(35 <= c["x0"] <= c["x1"] <= 560 and 35 <= c["top"] < c["bottom"] <= 824 for c in page.chars), (name, number)
                assert f"{number}/{len(parsed.pages)}" in "".join(page.extract_text().split())
        for stale in folder.glob(f"{name}-pdf-*.png"):
            stale.unlink()
        subprocess.run(["pdftoppm", "-scale-to", "1100", "-png", str(pdf), str(folder / f"{name}-pdf")], check=True, capture_output=True)
        evidence.append({"name": name, "pages": len(reader.pages), "figures": len(manifest["Figures"]), "fingerprint": manifest["InputFingerprint"]})

# Contact sheets support review of all actual PDF pages, rather than preview bitmaps alone.
for name in names:
    for stale in folder.glob(f"{name}-contact-*.png"):
        stale.unlink()
    files = sorted(folder.glob(f"{name}-pdf-*.png"))
    for start in range(0, len(files), 9):
        group = files[start:start + 9]
        sheet = Image.new("RGB", (900, 450 * math.ceil(len(group) / 3)), "#dce3eb")
        draw = ImageDraw.Draw(sheet)
        for index, file in enumerate(group):
            image = Image.open(file).convert("RGB"); image.thumbnail((286, 418))
            x, y = (index % 3) * 300 + 7, (index // 3) * 450 + 25
            sheet.paste(image, (x, y)); draw.text((x, y - 20), file.stem, fill="black")
        sheet.save(folder / f"{name}-contact-{start // 9 + 1}.png")
(folder / "independent-check.json").write_text(json.dumps(evidence, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Verified {len(evidence)} PDFs, {sum(x['pages'] for x in evidence)} pages and {sum(x['figures'] for x in evidence)} figures; all pages rendered for inspection.")
