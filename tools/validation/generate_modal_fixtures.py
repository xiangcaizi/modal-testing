"""Generate independent mass-spring-damper FRFs; no production fitter is imported."""
import hashlib
import json
import math
from pathlib import Path
import random

DESTINATION = Path(__file__).resolve().parents[2] / 'data' / 'fixtures' / 'synthetic'


def response(frequency, natural_frequency, damping, mass):
    omega = 2 * math.pi * frequency
    omega_n = 2 * math.pi * natural_frequency
    stiffness = mass * omega_n ** 2
    viscous_damping = 2 * damping * mass * omega_n
    return 1 / complex(stiffness - mass * omega ** 2, viscous_damping * omega)


def main():
    DESTINATION.mkdir(parents=True, exist_ok=True)
    frequencies = [350 + 0.5 * i for i in range(601)]
    truth = {'frequency_hz': 503.25, 'damping_ratio': 0.02, 'mass_kg': 2.0,
             'background_real_m_per_n': 2e-9, 'background_imag_m_per_n': -1e-9}
    clean = [response(f, truth['frequency_hz'], truth['damping_ratio'], truth['mass_kg']) + complex(2e-9, -1e-9)
             for f in frequencies]
    random_generator = random.Random(20261104)
    sigma = max(abs(v) for v in clean) * 0.002
    noisy = [v + complex(random_generator.gauss(0, sigma), random_generator.gauss(0, sigma)) for v in clean]
    overlap = [response(f, 480, 0.02, 2) + response(f, 520, 0.018, 2.5) for f in frequencies]
    manifest = {'schema_version': 1, 'kind': 'synthetic analytical truth; not acquired data',
                'generator': 'tools/validation/generate_modal_fixtures.py', 'files': []}
    for name, values, metadata in [
        ('isolated-mode-clean.frf', clean, truth),
        ('isolated-mode-noisy.frf', noisy, dict(truth, seed=20261104, noise_component_sigma=sigma)),
        ('overlapping-modes.frf', overlap, {'modes': [{'frequency_hz': 480, 'damping_ratio': 0.02, 'mass_kg': 2},
                                                   {'frequency_hz': 520, 'damping_ratio': 0.018, 'mass_kg': 2.5}]})]:
        rows = [f'{f:.17g}\t{v.real:.17g}\t{v.imag:.17g}' + ('\tFreq Hz Real m/N Imag m/N' if i == 0 else '')
                for i, (f, v) in enumerate(zip(frequencies, values))]
        contents = ('\n'.join(rows) + '\n').encode('utf-8')
        (DESTINATION / name).write_bytes(contents)
        manifest['files'].append({'file': name, 'points': len(values), 'sha256': hashlib.sha256(contents).hexdigest(), 'truth': metadata})
    (DESTINATION / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')


if __name__ == '__main__':
    main()
