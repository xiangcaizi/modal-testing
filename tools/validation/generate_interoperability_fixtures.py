"""Original analytical FRF/CMP fixtures. No third-party samples are read.

SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 xiangcaizi and contributors
"""
import hashlib
import json
import math
from pathlib import Path

OUT = Path(__file__).resolve().parents[2] / 'data/fixtures/interoperability'
OUT.mkdir(parents=True, exist_ok=True)
FRF_IMPERIAL_TO_SI = 0.0254 / 4.4482216152605
POUND_TO_KG = 0.45359237
STIFFNESS_IMPERIAL_TO_SI = 1 / FRF_IMPERIAL_TO_SI
files = []


def save(name, text, truth):
    payload = text.encode('utf-8')
    (OUT / name).write_bytes(payload)
    files.append(dict(file=name, sha256=hashlib.sha256(payload).hexdigest(), truth=truth))


def frf(name, count, modes, unit):
    rows = []
    factor = FRF_IMPERIAL_TO_SI if unit == 'in/lbf' else 1
    for f in range(count):
        w = 2 * math.pi * f
        value = sum(1 / complex(m * ((2 * math.pi * fn)**2 - w*w),
                                2 * zeta * m * (2 * math.pi * fn) * w)
                    for fn, zeta, m in modes) / factor
        row = f'{f} {value.real:.16e} {value.imag:.16e}'
        if f == 0 and unit:
            row += f' Freq Hz Real {unit} Imag {unit}'
        rows.append(row)
    save(name, '\n'.join(rows) + '\n', dict(points=count, modes_hz_zeta_kg=modes,
        formula='sum(1/(m*(wn^2-w^2)+i*2*zeta*m*wn*w))', unit=unit or 'unspecified'))


def cmp(name, modes, shapes, locations_mm, unit, with_mass=True):
    rows = [f'MODES {len(modes)}', f'PNTS {len(locations_mm)}', 'REALM 1']
    for fn, zeta, mass in modes:
        rows += [f'WN {fn:.16g}', f'ZETA {zeta:.16g}']
        if with_mass:
            k = mass * (2 * math.pi * fn)**2
            rows += [f'MASS {mass / (POUND_TO_KG if unit == "IMPERIAL" else 1):.16g}',
                     f'STIFK {k / (STIFFNESS_IMPERIAL_TO_SI if unit == "IMPERIAL" else 1):.16g}']
    rows += [f'LOCNS {x / (25.4 if unit == "IMPERIAL" else 1):.16g}' for x in locations_mm]
    rows += ['MODSH ' + ','.join(f'{v:.16g}' for v in shape) for shape in shapes]
    if unit:
        rows.append(unit)
    save(name, '\n'.join(rows) + '\n', dict(modes_hz_zeta_kg=modes, shapes=shapes,
        locations_mm=locations_mm, mass_and_stiffness_present=with_mass, unit=unit or 'unspecified'))


three = [(1280, .015, .8), (640, .025, 1.25), (2300, .04, 2)]
pair = [(125, .02, 2), (330, .035, 1.5)]
frf('three-mode-metric.frf', 5001, three, 'm/N')
frf('three-mode-legacy.frf', 5001, three, None)
frf('unit-metric.frf', 900, pair, 'm/N')
frf('unit-imperial.frf', 900, pair, 'in/lbf')
cmp('three-mode-metric.cmp', three, [[1], [-1], [1]], [0], 'METRIC')
cmp('unit-metric.cmp', [pair[0]], [[1.2]], [0], 'METRIC')
cmp('unit-imperial.cmp', [pair[0]], [[1.2]], [0], 'IMPERIAL')
cmp('cross-metric.cmp', [(180, .045, -2.5)], [[-.4]], [0], 'METRIC')
cmp('single-legacy.cmp', [(500, .01, 1.75)], [[.8]], [0], None)
cmp('multi-point-legacy.cmp', [(90*(i+1), .01+.005*i, None) for i in range(6)],
    [[1, -.5], [.8, .2], [.6, -.3], [-.4, 1], [.2, -.8], [.25, 1.5]], [0, 25], None, False)
(OUT / 'manifest.json').write_text(json.dumps(dict(schema_version=1,
    kind='Original analytical teaching/test data; not measured and not copied from third-party software',
    license='GPL-3.0-only', generator='tools/validation/generate_interoperability_fixtures.py', files=files),
    indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
print(f'Generated {len(files)} original interoperability fixtures.')
