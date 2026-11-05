"""Independent dimensional multi-spring FRFs; never imports the C# fitter."""
import hashlib
import json
import math
from pathlib import Path
import random


def main():
    destination = Path(__file__).resolve().parents[2] / 'data/fixtures/synthetic'
    manifest = {'schema_version': 1, 'kind': 'analytical synthetic FRFs; not acquired data',
                'generator': 'tools/validation/generate_joint_fixtures.py', 'files': []}
    cases = [('joint-close.frf', [498, 506], [1, 1], 0),
             ('joint-noisy.frf', [480, 520], [1, 1], 0.002),
             ('joint-four.frf', [400, 460, 525, 590], [1, -1, 1, -1], 0)]
    for name, frequencies, signs, noise_fraction in cases:
        modes = [dict(frequency_hz=f, damping_ratio=.02 - .002 * i, mass_kg=2 + .5 * i, sign=signs[i])
                 for i, f in enumerate(frequencies)]
        axis = [350 + .5 * i for i in range(601)]
        values = []
        for f in axis:
            w = 2 * math.pi * f
            h = complex(2e-9, -1e-9)
            for m in modes:
                wn = 2 * math.pi * m['frequency_hz']
                k = m['mass_kg'] * wn ** 2
                c = 2 * m['damping_ratio'] * m['mass_kg'] * wn
                h += m['sign'] / complex(k - m['mass_kg'] * w ** 2, c * w)
            values.append(h)
        sigma = max(map(abs, values)) * noise_fraction
        random_generator = random.Random(20261105)
        values = [h + complex(random_generator.gauss(0, sigma), random_generator.gauss(0, sigma)) for h in values]
        rows = [f'{f:.17g}\t{h.real:.17g}\t{h.imag:.17g}' + ('\tFreq Hz Real m/N Imag m/N' if i == 0 else '')
                for i, (f, h) in enumerate(zip(axis, values))]
        contents = ('\n'.join(rows) + '\n').encode('utf-8')
        (destination / name).write_bytes(contents)
        manifest['files'].append(dict(file=name, points=len(axis), sha256=hashlib.sha256(contents).hexdigest(),
                                     modes=modes, background_real=2e-9, background_imaginary=-1e-9,
                                     seed=20261105, noise_component_sigma=sigma))
    (destination / 'joint-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')


if __name__ == '__main__':
    main()
