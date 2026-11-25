"""Reconstruct the complete receptance matrix, and expose the retained modal equations.
Python standard library only. Run from any directory: python reconstruct_matrix.py [package_dir].
"""
import csv
import json
import math
import pathlib
import sys


def load_model(folder):
    with open(pathlib.Path(folder) / 'model.json', encoding='utf-8') as stream:
        model = json.load(stream)
    if model['schema'] != 'modal-matrix-dynamics-v1':
        raise ValueError('Unsupported matrix model schema')
    return model


def response_at(model, frequency_hz):
    if not math.isfinite(frequency_hz) or not model['minimum_hz'] <= frequency_hz <= model['maximum_hz']:
        raise ValueError('Frequency is outside the fitted band')
    d = len(model['coordinates'])
    s = complex(0, 2 * math.pi * frequency_hz)
    residual = model['residuals']
    h = [[complex(residual['upper_m_per_n'][i*d+j]) + residual['lower_m_per_n_s2'][i*d+j] / s**2
          for j in range(d)] for i in range(d)]
    for mode in model['modes']:
        if mode['mass_kg'] is None:
            if any(mode['static_vector_sqrt_m_per_n']):
                raise ValueError('Missing mass for nonzero contribution')
            continue
        denominator = mode['mass_kg'] * s**2 + mode['damping_n_s_per_m'] * s + mode['stiffness_n_per_m']
        for i in range(d):
            for j in range(d):
                h[i][j] += mode['shape'][i] * mode['shape'][j] / denominator
    return h


def modal_system(model):
    """Return Mq,Cq,Kq,Phi and first-order A,B,C,D for retained oscillators only.
    Forces follow model['coordinates']; z=[q;qd]. Frequency residuals are NOT time-domain dynamics.
    """
    modes = model['modes']
    if any(m['mass_kg'] is None for m in modes):
        raise ValueError('A zero-contribution mode has undefined normalization; review the fit')
    n, d = len(modes), len(model['coordinates'])
    def diagonal(key):
        return [[modes[i][key] if i == j else 0.0 for j in range(n)] for i in range(n)]
    mass, damping, stiffness = [diagonal(k) for k in ('mass_kg', 'damping_n_s_per_m', 'stiffness_n_per_m')]
    phi = [[m['shape'][i] for m in modes] for i in range(d)]
    a = [[0.0] * (2*n) for _ in range(2*n)]
    b = [[0.0] * d for _ in range(2*n)]
    for r, m in enumerate(modes):
        a[r][n+r] = 1.0
        a[n+r][r] = -m['stiffness_n_per_m'] / m['mass_kg']
        a[n+r][n+r] = -m['damping_n_s_per_m'] / m['mass_kg']
        for j in range(d):
            b[n+r][j] = phi[j][r] / m['mass_kg']
    return dict(Mq=mass, Cq=damping, Kq=stiffness, Phi=phi, A=a, B=b,
                C=[row + [0.0]*n for row in phi], D=[[0.0]*d for _ in range(d)])


def verify(folder):
    model = load_model(folder)
    maximum, count, cached_f, cached_h = 0.0, 0, None, None
    with open(pathlib.Path(folder) / 'frf.csv', encoding='utf-8-sig', newline='') as stream:
        for row in csv.DictReader(stream):
            f = float(row['frequency_hz'])
            if f != cached_f:
                cached_h, cached_f = response_at(model, f), f
            actual = cached_h[int(row['response_index'])][int(row['excitation_index'])]
            saved = complex(float(row['fitted_real']), float(row['fitted_imaginary']))
            error = abs(actual-saved)
            if error > 1e-16 + 1e-9*abs(saved):
                raise AssertionError('Matrix reconstruction mismatch at '+str(f))
            maximum, count = max(maximum, error), count+1
    print(f'Validated {count} matrix samples; max difference {maximum:.6g} m/N')
    print('Review status:', model['review_status'], '; '.join(model['review_reasons']))
    return model


if __name__ == '__main__':
    folder = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).resolve().parent
    verify(folder)
