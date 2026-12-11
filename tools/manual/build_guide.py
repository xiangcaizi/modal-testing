"""Build the portable illustrated manual from actual offscreen WPF captures.

Run with the bundled Python runtime after OfflineValidation --user-manual.
No network resources, user records, or desktop automation are used.
"""
from pathlib import Path
import hashlib
import html
import json
import math
import re
import shutil
import zipfile

from PIL import Image, ImageDraw, ImageFont
from reportlab.pdfgen import canvas
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.lib.colors import HexColor, white
from reportlab.platypus import Paragraph, Table, TableStyle
from reportlab.lib.styles import ParagraphStyle

from guide_content import PAGES

ROOT = Path(__file__).resolve().parents[2]
WORK = ROOT / 'artifacts/user-manual/0.78.48-release'
OUT = WORK / 'ModalTesting-0.78.48-操作手册与练习'
IMAGES = OUT / 'images'
IMAGES.mkdir(parents=True, exist_ok=True)
FONT = Path('C:/Windows/Fonts/msyh.ttc')
BOLD = Path('C:/Windows/Fonts/msyhbd.ttc')
pdfmetrics.registerFont(TTFont('Guide', str(FONT), subfontIndex=0))
pdfmetrics.registerFont(TTFont('GuideBold', str(BOLD), subfontIndex=0))
pdfmetrics.registerFontFamily('Guide', normal='Guide', bold='GuideBold')
PSTYLE = ParagraphStyle('body', fontName='Guide', fontSize=14, leading=24, textColor=HexColor('#24344a'), wordWrap='CJK')
SMALL = ParagraphStyle('small', parent=PSTYLE, fontSize=11, leading=18)
TABLE_STYLE = ParagraphStyle('table', parent=PSTYLE, fontSize=13, leading=22)
ACCENT = '#cb4825'
BLUE = '#225bb0'
W, H = 1190.55, 841.89  # landscape A3, screen-first; screenshot UI text stays readable.


def node_rect(shot, selector):
    if isinstance(selector, list):
        return selector
    nodes = json.loads((WORK / 'source-images' / (shot + '.json')).read_text(encoding='utf-8'))
    key, target = selector[:1], selector[2:]
    field = {'n': 'Name', 't': 'Text', 'a': 'Automation'}[key]
    found = [n for n in nodes if n.get(field) == target]
    if key == 't':
        found.sort(key=lambda n: n['Type'] != 'Button')
    if not found:
        raise ValueError(f'Missing actual UI anchor: {shot} {selector}')
    n = found[0]
    return [n['X'], n['Y'], n['W'], n['H']]


def annotate(page, index):
    source = WORK / 'source-images' / (page['shot'] + '.png')
    im = Image.open(source).convert('RGB')
    draw = ImageDraw.Draw(im)
    font = ImageFont.truetype(str(BOLD), 32, index=0)
    resolved = []
    for i, spec in enumerate(page.get('boxes', []), 1):
        x, y, w, h = node_rect(page['shot'], spec)
        # Clip highlights to the captured page. Never draw over content with opaque fill.
        x0, y0 = max(4, x * 2 - 5), max(4, y * 2 - 5)
        x1, y1 = min(im.width - 5, (x + w) * 2 + 5), min(im.height - 5, (y + h) * 2 + 5)
        if x1 <= x0 or y1 <= y0:
            raise ValueError(f'Invisible annotation: {page["shot"]} {spec}')
        draw.rounded_rectangle((x0, y0, x1, y1), radius=7, outline=ACCENT, width=5)
        cx, cy = max(24, x0 - 6), max(24, y0 - 8)
        draw.ellipse((cx - 22, cy - 22, cx + 22, cy + 22), fill=ACCENT, outline='white', width=2)
        draw.text((cx, cy - 1), str(i), font=font, fill='white', anchor='mm')
        resolved.append({'number': i, 'selector': spec, 'rect': [x, y, w, h]})
    dest = IMAGES / f'{index:02d}-{page["shot"]}.png'
    im.save(dest, optimize=True)
    page['image'] = dest.relative_to(OUT).as_posix()
    page['anchors'] = resolved


def para(c, text, x, y, width, style=PSTYLE):
    p = Paragraph(html.escape(text).replace('\n', '<br/>'), style)
    _, height = p.wrap(width, 3000)
    p.drawOn(c, x, y - height)
    return y - height


def table(c, rows, x, y, width):
    columns = len(rows[0])
    ratios = [0.25, 0.43, 0.32] if columns == 3 else [0.29, 0.71]
    cells = [[Paragraph(html.escape(t), TABLE_STYLE) for t in row] for row in rows]
    t = Table(cells, colWidths=[width * r for r in ratios])
    t.setStyle(TableStyle([
        ('BACKGROUND', (0, 0), (-1, 0), HexColor('#eaf0f8')),
        ('FONTNAME', (0, 0), (-1, 0), 'GuideBold'),
        ('VALIGN', (0, 0), (-1, -1), 'TOP'),
        ('LEFTPADDING', (0, 0), (-1, -1), 13), ('RIGHTPADDING', (0, 0), (-1, -1), 13),
        ('TOPPADDING', (0, 0), (-1, -1), 10), ('BOTTOMPADDING', (0, 0), (-1, -1), 10),
        ('LINEBELOW', (0, 0), (-1, -1), 0.5, HexColor('#d6dfeb')),
        ('ROWBACKGROUNDS', (0, 1), (-1, -1), [white, HexColor('#fafbfd')]),
    ]))
    _, height = t.wrap(width, 3000)
    t.drawOn(c, x, y - height)
    return y - height


def expected(c, text):
    c.setFillColor(HexColor('#f0f5fb'))
    c.roundRect(36, 53, W - 72, 77, 8, fill=1, stroke=0)
    c.setFont('GuideBold', 12); c.setFillColor(HexColor(BLUE)); c.drawString(52, 107, '完成检查')
    bottom = para(c, text, 145, 113, W - 203, SMALL)
    if bottom < 60:
        raise ValueError('Completion check overflow: ' + text)


def write_pdf():
    path = OUT / '模态测试软件-0.78.48-图解操作手册.pdf'
    c = canvas.Canvas(str(path), pagesize=(W, H), pageCompression=1)
    c.setTitle('模态测试软件 0.78.48 · 图解操作手册与练习')
    c.setAuthor('Modal Testing Software')
    last_section = None
    for index, page in enumerate(PAGES, 1):
        c.bookmarkPage(f'p{index}')
        if page['section'] != last_section:
            c.addOutlineEntry(page['section'], f'p{index}', level=0)
            last_section = page['section']
        c.setFont('Guide', 11); c.setFillColor(HexColor(BLUE)); c.drawString(38, H - 33, page['section'])
        c.setFont('GuideBold', 27); c.setFillColor(HexColor('#15263e')); c.drawString(36, H - 77, page['title'])
        c.setStrokeColor(HexColor('#dbe3ef')); c.line(36, H - 96, W - 36, H - 96)
        if page.get('image'):
            image_x, image_w = 36, 790
            image_h = image_w * 900 / 1280
            image_y = H - 121 - image_h
            c.drawImage(str(OUT / page['image']), image_x, image_y, width=image_w, height=image_h, mask='auto')
            c.setStrokeColor(HexColor('#cdd8e8')); c.rect(image_x, image_y, image_w, image_h)
            c.setFont('Guide', 9); c.setFillColor(HexColor('#53657f'))
            c.drawString(36, image_y - 18, '当前版本实际页面 · 橙色编号框对应操作 · HTML 中点击图片可放大')
            x, y, width = 856, H - 119, W - 892
            for step, content in enumerate(page.get('steps', []), 1):
                c.setFillColor(HexColor(ACCENT)); c.circle(x + 8, y - 12, 10, fill=1, stroke=0)
                c.setFont('GuideBold', 11); c.setFillColor(white); c.drawCentredString(x + 8, y - 16, str(step))
                y = para(c, content, x + 29, y, width - 29) - 19
            if page.get('note'):
                y -= 2
                c.setFont('GuideBold', 11); c.setFillColor(HexColor(BLUE)); c.drawString(x, y, '操作提示')
                y = para(c, page['note'], x, y - 12, width, SMALL)
            if y < 145:
                raise ValueError(f'Instruction overflow on page {index}: {y}')
        else:
            y = H - 119
            if page.get('intro'):
                y = para(c, page['intro'], 38, y, W - 76) - 20
            for text in page.get('paragraphs', []):
                y = para(c, text, 38, y, W - 76) - 14
            if page.get('table'):
                y = table(c, page['table'], 38, y - 6, W - 76)
            if y < 145:
                raise ValueError(f'Text page overflow {index}: {y}')
        expected(c, page['expected'])
        c.setFont('Guide', 10); c.setFillColor(HexColor('#64758e'))
        c.drawString(36, 28, 'Modal Testing Software 0.78.48  |  教学数据，非实测  |  2026-12-11')
        c.drawRightString(W - 36, 28, f'{index:02d} / {len(PAGES):02d}')
        c.showPage()
    c.save()
    return path


def write_html():
    esc = html.escape
    sections, nav = [], []
    for n, page in enumerate(PAGES, 1):
        nav.append(f'<a href="#p{n}"><span>{n:02d}</span> {esc(page["title"])}</a>')
        body = ''.join(f'<p>{esc(t)}</p>' for t in page.get('paragraphs', []))
        if page.get('table'):
            body += '<div class="table-wrap"><table>' + ''.join('<tr>' + ''.join(f'<{"th" if i == 0 else "td"}>{esc(t)}</{"th" if i == 0 else "td"}>' for t in row) + '</tr>' for i, row in enumerate(page['table'])) + '</table></div>'
        if page.get('image'):
            body += f'<div class="instruction"><figure><button class="image-button" data-image="{page["image"]}" aria-label="放大截图：{esc(page["title"])}"><img src="{page["image"]}" alt="{esc(page["title"])}，橙色框标出操作位置" loading="lazy"></button><figcaption>点击图片放大 · 橙色编号框对应操作步骤</figcaption></figure><div class="steps"><ol>'
            body += ''.join(f'<li>{esc(t)}</li>' for t in page.get('steps', [])) + '</ol>'
            if page.get('note'):
                body += f'<div class="note"><strong>操作提示</strong><p>{esc(page["note"])}</p></div>'
            body += '</div></div>'
        if page.get('intro'):
            body = f'<p class="intro">{esc(page["intro"])}</p>' + body
        sections.append(f'<section id="p{n}"><div class="eyebrow">{esc(page["section"])} · {n:02d}/{len(PAGES)}</div><h2>{esc(page["title"])}</h2>{body}<div class="check"><strong>完成检查</strong><p>{esc(page["expected"])}</p></div></section>')
    document = '''<!DOCTYPE html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>模态测试软件 0.78.48 · 图解操作手册</title><style>
    :root{font-family:"Microsoft YaHei","Noto Sans SC",sans-serif;color:#24344a;background:#eef2f7;font-size:16px;line-height:1.75}*{box-sizing:border-box}body{margin:0}a{color:#225bb0;text-decoration:none}a:hover{text-decoration:underline}header{position:sticky;top:0;z-index:2;background:#162c45;color:white;padding:12px 26px;display:flex;align-items:center;justify-content:space-between;gap:20px}header a{color:#d5e6ff}header strong{font-size:19px}nav{width:270px;position:fixed;left:0;top:62px;bottom:0;overflow:auto;background:white;padding:20px 16px;border-right:1px solid #dbe3ef}nav a{display:block;padding:6px 7px;font-size:13px}nav span{color:#8998aa;margin-right:4px}main{margin-left:270px;padding:22px;max-width:1900px}section{background:#fff;border:1px solid #dde5ef;border-radius:9px;padding:30px;margin-bottom:25px;scroll-margin-top:80px}.eyebrow{color:#225bb0;font-size:13px;font-weight:700}h2{font-size:26px;line-height:1.4;color:#15263e;margin:8px 0 24px}.intro{color:#52667f}p{margin:12px 0}.instruction{display:grid;grid-template-columns:minmax(0,3fr) minmax(240px,1fr);gap:26px;align-items:start}figure{margin:0}img{display:block;width:100%;height:auto}.image-button{padding:0;background:white;border:1px solid #cbd6e6;width:100%;cursor:zoom-in}figcaption{font-size:12px;color:#6d7b91;margin:7px 0}ol{margin:0;padding-left:29px}li{padding-left:6px;margin:0 0 18px}li::marker{font-weight:bold;color:#cb4825}.note{font-size:13px;border-top:1px solid #e1e7ef;padding-top:13px;color:#52667f}.note strong{color:#225bb0}.check{background:#f0f5fb;border-radius:6px;padding:16px 20px;margin-top:22px;display:flex;gap:22px;align-items:start}.check strong{white-space:nowrap;color:#225bb0}.check p{margin:0}.table-wrap{overflow-x:auto}table{border-collapse:collapse;width:100%;font-size:15px}td,th{text-align:left;vertical-align:top;padding:13px;border-bottom:1px solid #dbe3ef}th{background:#eaf0f8}tr:nth-child(2n+1){background:#fafbfd}.downloads{font-size:13px;display:flex;gap:20px}.filelinks{padding:20px;background:#eaf0f8;border-radius:5px}.filelinks a{display:block;margin:6px 0}dialog{max-width:96vw;max-height:96vh;width:1450px;border:0;border-radius:8px;padding:0;box-shadow:0 18px 70px #0006}dialog::backdrop{background:#14243bc7}.zoom-bar{position:sticky;top:0;background:white;display:flex;justify-content:space-between;padding:10px;z-index:2}.zoom-bar button{padding:7px 17px;border:1px solid #bbc9dc;border-radius:5px;background:#f2f6fb;cursor:pointer}.zoom-body{overflow:auto;max-height:84vh}.zoom-body img{width:100%}.zoom-body.original img{width:2560px;max-width:none}footer{text-align:center;color:#6b7d92;font-size:12px;padding:10px}
    @media(max-width:1450px){.instruction{grid-template-columns:1fr}.steps{max-width:none}ol{display:grid;grid-template-columns:1fr 1fr;gap:0 28px}.note{margin-top:0}}@media(max-width:800px){header{position:static;display:block}nav{position:static;width:auto;max-height:240px}main{margin:0;padding:10px}section{padding:18px}ol{display:block}.check{display:block}.check strong{display:block;margin-bottom:8px}}@media print{header,nav,dialog{display:none}main{margin:0;padding:0}section{break-before:page;border:0}.instruction{grid-template-columns:1fr}section:first-child{break-before:auto}.check{break-inside:avoid}img{max-height:60vh;width:auto;max-width:100%}}
    </style><header><strong>模态测试软件 0.78.48 · 图解操作手册</strong><div class="downloads"><a href="模态测试软件-0.78.48-图解操作手册.pdf">打开 PDF</a><a href="#files">练习文件</a></div></header><nav aria-label="手册目录">''' + ''.join(nav) + '''</nav><main>''' + ''.join(sections) + '''<section id="files"><h2>练习与参考文件</h2><p>在软件中使用“打开记录…”或“打开工程”。浏览器点击文件链接可能下载文件，不会自动导入软件。移动工程时带上同名 .data 文件夹。</p><div class="filelinks">'''
    for file in sorted(OUT.rglob('*')):
        if file.suffix in {'.mtsignal', '.mtproj', '.csv'} and '.data' not in ''.join(file.parts):
            rel = file.relative_to(OUT).as_posix()
            document += f'<a href="{esc(rel)}">{esc(rel)}</a>'
    document += '''</div></section><footer>所有截图来自 0.78.48 的实际 WPF 页面。练习数据为解析生成，非实测；未调用硬件。</footer></main><dialog id="viewer"><div class="zoom-bar"><button id="actual">原尺寸 / 适合窗口</button><button id="close">关闭 ×</button></div><div class="zoom-body"><img alt="放大的步骤截图"></div></dialog><script>
    const viewer=document.querySelector('#viewer'), zoom=viewer.querySelector('.zoom-body');
    document.querySelectorAll('[data-image]').forEach(b=>b.addEventListener('click',()=>{zoom.classList.remove('original');viewer.querySelector('img').src=b.dataset.image;viewer.querySelector('img').alt=b.getAttribute('aria-label');viewer.showModal();}));
    document.querySelector('#close').onclick=()=>viewer.close(); document.querySelector('#actual').onclick=()=>zoom.classList.toggle('original');
    viewer.addEventListener('click',e=>{if(e.target===viewer)viewer.close();});
    </script></html>'''
    (OUT / '开始阅读.html').write_text(document, encoding='utf-8')


def main():
    verification = json.loads((WORK / 'verification.json').read_text(encoding='utf-8'))
    assert verification['Status'] == 'passed' and verification['HardwareCalls'] == 0
    for i, page in enumerate(PAGES, 1):
        if page.get('shot'):
            annotate(page, i)
    pdf = write_pdf()
    write_html()
    (OUT / '先读我.txt').write_text(
        '适用软件版本：0.78.48\n\n'
        '1. 将整个压缩包解压到本地文件夹，不要在 ZIP 内直接运行示例。\n'
        '2. 双击“开始阅读.html”，按顺序完成练习；截图可点击放大。\n'
        '3. 启动已安装的 ModalTesting.Desktop.exe。软件不包含在这个资料包内。\n'
        '4. 在“信号后处理 → 打开记录…”打开“练习数据”中的 .mtsignal。\n'
        '5. 用“打开工程”打开 .mtproj；工程及同名 .data 文件夹必须一起保留。\n'
        '6. 将练习复制一份或另存到自己的目录。参考结果用于查看完成状态。\n\n'
        '教学数据为解析生成，文件保留模拟/非实测来源标记。没有增加软件仿真采集入口。\n'
        'PDF 为横向 A3 大页面，优先屏幕阅读；纸质打印可缩放，但截图文字会变小。\n'
        '本手册覆盖连续采集、实时敲击、离线后处理、H1、单条、单参考及双参考共同模态、精修和导出。\n'
        '空间几何建模与旧格式兼容不作为本次入门练习内容。\n'
        '本项目原创手册与练习采用 GPL-3.0-only，见 LICENSE；第三方声明见 THIRD-PARTY-NOTICES.md，源码见 SOURCE.txt。\n', encoding='utf-8-sig')
    for notice in ('LICENSE', 'THIRD-PARTY-NOTICES.md'):
        shutil.copy2(ROOT / notice, OUT / notice)
    (OUT / 'SOURCE.txt').write_text(
        'GPL-3.0-only\nSource repository: https://github.com/xiangcaizi/modal-testing\n'
        'Manual version: 0.78.48 (2026-12-11)\n'
        'Application source: https://github.com/xiangcaizi/modal-testing/tree/v0.78.48\n'
        'Application commit: 8dc176208095f05a91e3ac1dd55d7e9c672dda6f\n'
        'Manual generator: tools/manual/ and tools/validation/OfflineValidation/UserManual*.cs on the default branch.\n'
        'Screenshots: actual application pages with generated teaching data; no hardware calls.\n', encoding='utf-8')
    shutil.copy2(WORK / 'verification.json', OUT / '练习验证记录.json')
    (WORK / 'page-manifest.json').write_text(json.dumps(PAGES, ensure_ascii=False, indent=2), encoding='utf-8')
    deliver = sorted(p for p in OUT.rglob('*') if p.is_file() and p.suffix != '.lock' and p.name != '文件校验.json')
    manifest = {p.relative_to(OUT).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest() for p in deliver}
    (OUT / '文件校验.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
    archive = WORK / (OUT.name + '.zip')
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
        for p in sorted(OUT.rglob('*')):
            if p.is_file() and p.suffix != '.lock':
                z.write(p, OUT.name + '/' + p.relative_to(OUT).as_posix())
    print(json.dumps({'pdf': str(pdf), 'pages': len(PAGES), 'annotated_screenshots': sum('shot' in p for p in PAGES), 'zip': str(archive), 'bytes': archive.stat().st_size}, ensure_ascii=False))


if __name__ == '__main__':
    main()
