"""Load and reconstruct the exported receptance model. Python 3, standard library only."""
import csv
import json
import math
import pathlib
import sys


def load_model(folder):
    with (pathlib.Path(folder) / "model.json").open(encoding="utf-8") as source:
        model = json.load(source)
    if model.get("schema") != "modal-dynamics-v1" or model.get("response_unit") != "m/N":
        raise ValueError("Unsupported model schema or units")
    return model


def response_at(model, frequency_hz, *, allow_extrapolation=False):
    """Return displacement / force (m/N), with s = +j*2*pi*f; f is in Hz."""
    f = float(frequency_hz)
    if not math.isfinite(f) or f <= 0:
        raise ValueError("Frequency must be finite and positive (Hz)")
    if not allow_extrapolation and not model["minimum_hz"] <= f <= model["maximum_hz"]:
        raise ValueError("Frequency outside the fitted band; extrapolation is not validated")
    s = 2j * math.pi * f
    h = model["upper_residual_m_per_n"] + model["lower_residual_m_per_n_s2"] / s**2
    for mode in model["modes"]:
        p = complex(mode["pole_real_per_s"], mode["pole_imaginary_per_s"])
        r = complex(mode["residue_real_m_per_n_s"], mode["residue_imaginary_m_per_n_s"])
        h += r / (s - p) + r.conjugate() / (s - p.conjugate())
    return h


def response_at_mck(model, frequency_hz):
    """Real modal equations: include BOTH participation gains, especially for transfer FRFs."""
    if not model.get("real_modal"):
        raise ValueError("This export has no real modal m/c/k model")
    f = float(frequency_hz)
    if not math.isfinite(f) or f <= 0 or not model["minimum_hz"] <= f <= model["maximum_hz"]:
        raise ValueError("Frequency must be positive and within the fitted band")
    s = 2j * math.pi * f
    h = model["upper_residual_m_per_n"] + model["lower_residual_m_per_n_s2"] / s**2
    for p in model["real_modal"]["parameters"]:
        if p["mass_kg"] is None and p["static_compliance_m_per_n"] == 0:
            continue  # Zero-contribution mode, explicitly flagged for review.
        h += p["input_gain"] * p["response_gain"] / (p["mass_kg"] * s**2 + p["damping_n_s_per_m"] * s + p["stiffness_n_per_m"])
    return h


def verify_export(folder):
    """Check serialization/reconstruction against frf.csv, not physical model validity."""
    model = load_model(folder)
    with (pathlib.Path(folder) / "frf.csv").open(encoding="utf-8-sig", newline="") as source:
        rows = list(csv.DictReader(source))
    expected = [complex(float(r["model_real_m_per_n"]), float(r["model_imaginary_m_per_n"])) for r in rows]
    actual = [response_at(model, float(r["frequency_hz"])) for r in rows]
    scale = max(abs(h) for h in expected)
    max_error = max(abs(a - b) for a, b in zip(actual, expected))
    if max_error > 1e-10 * scale + 1e-30:
        raise ValueError("Reconstructed model does not match frf.csv")
    if model.get("real_modal"):
        mck = [response_at_mck(model, float(r["frequency_hz"])) for r in rows]
        if max(abs(a-b) for a,b in zip(mck, expected)) > 1e-10*scale + 1e-30:
            raise ValueError("m/c/k plus gains do not match frf.csv")
        print("m/c/k and participation gains verified; normalization:", model["real_modal"]["basis"])
    print("Result:", model["result_origin"], "Review:", model["review_status"])
    print("Modes:", len(model["modes"]), "Points:", len(rows), "Max difference (m/N):", max_error)
    return model, actual


if __name__ == "__main__":
    verify_export(pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).resolve().parent)
