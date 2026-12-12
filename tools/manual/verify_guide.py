"""Check portable references, numerical answers, Unicode text and PDF pages."""
import csv
import hashlib
import json
from pathlib import Path
import re
import zipfile
from urllib.parse import unquote

import pdfplumber
from guide_content import PAGES

root = Path(__file__).resolve().parents[2] / 'artifacts/user-manual/0.79.20-release'
bundle = root / 'ModalTesting-0.79.20-操作手册与练习'
verification = json.loads((root / 'verification.json').read_text(encoding='utf-8'))
assert verification['Status'] == 'passed' and verification['HardwareCalls'] == 0
assert len(verification['RelocatedProjects']) == 6
assert verification['RawUnchanged'] and not verification['BindingErrors']
assert verification['Navigation'] == {'PeakHz': 120, 'OverloadCount': 3, 'FirstOverloadSample': 4096,
                                      'FirstOverloadSeconds': 2, 'Volts': 10, 'H1RangeScreenCount': 4, 'FirstH1RangeScreenSample': 3072, 'LocatedVolts': 9.995, 'RawUnchanged': True}
quality_rows = list(csv.DictReader((bundle / '参考结果/05-质量检查与频谱.csv').read_text(encoding='utf-8-sig').splitlines()))
quality = {r['name']: r['value'] for r in quality_rows if r['kind'] == 'quality_raw_voltage'}
assert quality['at_or_above_range_count'] == '3' and quality['first_at_or_above_range_sample'] == '4096'
assert float(quality['absolute_peak']) == 10
assert quality['h1_range_screen_count'] == '4' and quality['first_h1_range_screen_sample'] == '3072'
assert float(quality['h1_range_screen_fraction']) == .999
assert (bundle / '练习数据/05-削顶定位练习.mtsignal').is_file()
report = verification['Reports']
assert report[0]['AverageCount'] == 7
assert abs(report[0]['Statistics']['Rms'] - 1.6093476939431082) < 1e-9
assert all(abs(v['FrequencyHz'] - f) < .25 and abs(v['DampingRatio'] - z) < .001 for v, f, z in zip(report[1]['Modes'], [60, 150], [.02, .03]))
assert all(abs(v['MassKg'] - m) / m < .01 for v, m in zip(report[1]['Equivalent'], [1.25, 1/.35]))
csv_path = bundle / '参考结果/02-实模态参数.csv'
checks = list(csv.DictReader((bundle / '参考结果/02-局部扰动检查.csv').read_text(encoding='utf-8-sig').splitlines()))
assert [r['check_status'] for r in checks] == ['未完成', '未完成', '通过', '通过']
assert all(r['frequency_change_percent'] == '' and r['detail'] for r in checks[:2])
rows = list(csv.DictReader(csv_path.read_text(encoding='utf-8-sig').splitlines()))
assert len(rows) == 2 and abs(float(rows[0]['等效质量 m (kg)']) - 1.25) < 1e-9
assert abs(float(rows[1]['等效刚度 k (N/m)']) - 2537898.2745658) < 1e-3
for index, filename, masses, components in [
        (2, '03-共同实模态完整参数.csv', [1.25, 1/.35], [.3125, -.225, 1, -.12/.35, .22/.35, 1]),
        (3, '04-双参考完整模态参数.csv', [2, 4], [1, .4, -.5, 1])]:
    actual = report[index]
    assert len(actual['Modes']) == 2
    for mode, hz, zeta, mass in zip(actual['Modes'], [60,150], [.02,.03], masses):
        assert abs(mode['FrequencyHz']-hz) < .01 and abs(mode['DampingRatio']-zeta) < 1e-5
        assert abs(mode['MassKg']/mass-1) < 1e-5
    assert all(abs(c['Real']-expected) < 1e-5 for c, expected in zip(actual['Components'], components))
    table = list(csv.DictReader((bundle/'参考结果'/filename).read_text(encoding='utf-8-sig').splitlines()))
    assert len(table) == 2
    for row, mode in zip(table, actual['Modes']):
        assert float(row['频率 Hz']) == mode['FrequencyHz']
        assert float(row['测点等效质量 kg']) == mode['MassKg']
        assert float(row['阻尼系数 N·s/m']) == mode['DampingNsPerM']
        assert float(row['刚度 N/m']) == mode['StiffnessNPerM']
        for c in actual['Components']:
            if c['Number'] == mode['Number']: assert float(row['振型分量 φ · '+c['Response']]) == c['Real']
    shape_name = '03-振型分量.csv' if index == 2 else '04-振型分量.csv'
    shape_rows = list(csv.DictReader((bundle/'参考结果'/shape_name).read_text(encoding='utf-8-sig').splitlines()))
    assert len(shape_rows) == len(actual['Components'])
    for row, component in zip(shape_rows, actual['Components']):
        assert int(row['模态序号']) == component['Number']
        assert row['响应自由度'] == component['Response']
        assert row['归一化参考'] == component['Reference']
        assert float(row['振型实部 φ']) == component['Real']
        assert float(row['振型虚部 φ']) == component['Imaginary']
        assert row['振型类型'] == '实振型' and '已测自由度' in row['坐标约定']
assert report[3]['ReferenceCount'] == report[3]['ResponseCount'] == report[3]['Records'] == 2
assert report[3]['HitsPerRecord'] == 3
cmif_saved = json.loads((bundle / '参考结果/04-双参考实模态完成.mtproj').read_text(encoding='utf-8-sig'))['cmif']
cmif_rows = list(csv.DictReader((bundle / '参考结果/04-CMIF奇异值.csv').read_text(encoding='utf-8-sig').splitlines()))
assert len(cmif_rows) == 1602 and len(cmif_saved['singularValues']) == 801
for k, values in enumerate(cmif_saved['singularValues']):
    for j, sigma in enumerate(values):
        row = cmif_rows[k * 2 + j]
        assert row['input_fingerprint'] == cmif_saved['inputFingerprint']
        assert float(row['frequency_hz']) == 20 + .25 * k
        assert int(row['singular_index']) == j + 1
        assert float(row['sigma_m_per_n']) == sigma
        assert float(row['sigma_squared_m2_per_n2']) == sigma * sigma
for project in bundle.rglob('*.mtproj'):
    data = json.loads(project.read_text(encoding='utf-8-sig'))
    def check_paths(node):
        if isinstance(node, dict):
            for k, v in node.items():
                if k == 'path' and isinstance(v, str) and v.endswith('.mtsignal'):
                    assert not Path(v).is_absolute(), (project, v)
                    assert (project.parent / v).is_file(), (project, v)
                check_paths(v)
        elif isinstance(node, list):
            for n in node: check_paths(n)
    check_paths(data)
html_text = (bundle / '开始阅读.html').read_text(encoding='utf-8')
for ref in re.findall(r'(?:src|href|data-image)="([^"]+)"', html_text):
    if not ref.startswith('#'):
        assert (bundle / unquote(ref)).is_file(), ref
pdf = pdfplumber.open(next(bundle.glob('*.pdf')))
assert len(pdf.pages) == len(PAGES)
for i, (page, specification) in enumerate(zip(pdf.pages, PAGES), 1):
    text = page.extract_text()
    assert specification['title'] in text, (i, specification['title'])
    assert '完成检查' in text and '0.79.20' in text
    assert '\ufffd' not in text and '\x00' not in text
    assert len(text) > 250, i
    for char in page.chars:
        assert char['x0'] >= 0 and char['top'] >= 0 and char['x1'] <= page.width + 1 and char['bottom'] <= page.height + 1, (i, char['text'])
checksums = json.loads((bundle / '文件校验.json').read_text(encoding='utf-8'))
assert all(hashlib.sha256((bundle / p).read_bytes()).hexdigest() == digest for p, digest in checksums.items())
with zipfile.ZipFile(root / (bundle.name + '.zip')) as archive:
    assert archive.testzip() is None
    assert not any(n.endswith('.lock') for n in archive.namelist())
    assert all('..' not in Path(n).parts for n in archive.namelist())
result = {'status': 'passed', 'pages': len(pdf.pages), 'screenshots': sum('shot' in p for p in PAGES), 'portableProjects': 6, 'peakAndOverloadNavigation': True,
          'localLinks': True, 'numericAnswers': True, 'pdfTextAndBounds': True, 'zipAndChecksums': True}
(root / 'guide-check.json').write_text(json.dumps(result, indent=2), encoding='utf-8')
print(json.dumps(result))
