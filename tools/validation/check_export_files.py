"""Independently read OfflineValidation exports using Python stdlib CSV/float parsers."""
import csv
import hashlib
import json
import math
from pathlib import Path

root = Path(__file__).resolve().parents[2]
folder = root / "artifacts/validation/assistant"
report = json.loads((folder / "report.json").read_text(encoding="utf-8"))
verified = []


def read_csv(name):
    path = folder / name
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    assert rows and all(None not in r and None not in r.values() for r in rows), name
    assert all(r["schema"] == "modal-result-export-v2" for r in rows), name
    verified.append({"file": name, "rows": len(rows), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()})
    return rows


for case in report:
    if "Modes" not in case:
        continue
    name = case["Sample"]
    curve = read_csv(f"{name}-Curve.csv")
    comparison = read_csv(f"{name}-Comparison.csv")
    parameters = read_csv(f"{name}-Parameters.csv")
    checks = read_csv(f"{name}-Stability.csv")
    assert len(curve) == len(comparison) and len(parameters) == len(case["Modes"]) and len(checks) == 4
    assert all(r["response_unit"] == "m/N" for r in curve)
    for actual, expected in zip(parameters, case["Modes"]):
        assert float(actual["frequency_hz"]) == expected["FrequencyHz"]
        assert float(actual["damping_ratio"]) == expected["DampingRatio"]
        assert float(actual["damping_percent"]) == expected["DampingPercent"]
        assert float(actual["static_compliance_m_per_n"]) == expected["StaticCompliance"]
    for c, d in zip(curve, comparison):
        assert c["frequency_hz"] == d["frequency_hz"]
        for part in ("real", "imaginary"):
            assert float(c[part]) == float(d[f"fitted_{part}"])
            assert math.isclose(float(d[f"measured_{part}"]) - float(d[f"fitted_{part}"]), float(d[f"residual_{part}"]), rel_tol=1e-12, abs_tol=1e-25)
    assert all(r["passed"] == "true" for r in checks)
    path = folder / f"{name}-fitted.frf"
    lines = [line.split() for line in path.read_text(encoding="utf-8").splitlines()]
    assert lines[0][3:] == ["Freq", "Hz", "Real", "m/N", "Imag", "m/N"]
    assert len(lines) == len(curve)
    for cells, row in zip(lines, curve):
        assert [float(x) for x in cells[:3]] == [float(row[k]) for k in ("frequency_hz", "real", "imaginary")]
    verified.append({"file": path.name, "rows": len(lines), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()})

h1 = read_csv("time-domain-h1.csv")
assert len(h1) == 32768 // 2 + 1
gaps = [r for r in h1 if r["availability"] == "力谱不足"]
assert gaps and all(r[k] == "" for r in gaps for k in ("real", "imaginary", "magnitude", "phase_deg", "coherence"))
assert all(r["response_unit"] == "m/s²/N" and r["average_count"] == "2" for r in h1)
# Independently check measurement metadata, order and signed modal coefficients in the new collection.
multi_folder = root / "artifacts/validation/multi-point"
multi = json.loads((multi_folder / "report.json").read_text(encoding="utf-8"))
project = json.loads((multi_folder / "five-point-example.mtproj").read_text(encoding="utf-8"))
assert project["version"] == 10 and len(project["measurements"]) == 5
assert [m["id"] for m in project["measurements"]] == multi["Order"]
assert project["selectedMeasurementId"] == multi["Order"][2]
for point in range(5):
    path = multi_folder / f"point-{point + 1}-parameters.csv"
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    assert len(rows) == 2
    for mode, row in enumerate(rows):
        assert row["schema"] == "modal-result-export-v2"
        assert row["measurement_id"] == multi["Order"][point]
        assert row["response_point"] == f"P{point + 1}" and row["excitation_point"] == "F1"
        assert row["response_direction"] == ("NegativeZ" if point == 2 else "PositiveZ")
        assert row["excitation_direction"] == "PositiveZ"
        assert math.isclose(float(row["response_x_m"]), (point + 1) / 5, abs_tol=1e-12)
        assert math.isclose(float(row["frequency_hz"]), multi["FrequenciesHz"][mode], abs_tol=.001)
        assert math.isclose(float(row["damping_ratio"]), multi["DampingRatios"][mode], abs_tol=1e-5)
        assert math.isclose(float(row["static_compliance_m_per_n"]), multi["Coefficients"][point][mode], rel_tol=1e-4)
    verified.append({"file": "../multi-point/" + path.name, "rows": 2, "sha256": hashlib.sha256(path.read_bytes()).hexdigest()})

# Shared-modal truth is independently evaluated here, without reading expected values from the fitter report.
shared_folder = root / "artifacts/validation/shared-modal"
shared = json.loads((shared_folder / "five-point-shared.mtproj").read_text(encoding="utf-8"))
assert shared["version"] == 10 and len(shared["sharedModal"]["channels"]) == 5
shared_rows = {}
for name in ("Parameters", "Shapes", "Comparison"):
    path = shared_folder / (name + ".csv")
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    assert rows and all(None not in r and None not in r.values() for r in rows)
    assert all(r["schema"] == "shared-modal-export-v1" and r["reference_confirmed"] == "true" for r in rows)
    assert all(r["input_fingerprint"] == shared["sharedModal"]["inputFingerprint"] for r in rows)
    shared_rows[name] = rows
    verified.append({"file": "../shared-modal/" + path.name, "rows": len(rows), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()})
frequencies = [120, 175]
damping = [.02, .025]
shapes = [[.35, .7, 1, .75, .4], [.8, 1, .2, -1, -.9]]
assert len(shared_rows["Parameters"]) == 2 and len(shared_rows["Shapes"]) == 10 and len(shared_rows["Comparison"]) == 2205
for j, row in enumerate(shared_rows["Parameters"]):
    assert math.isclose(float(row["frequency_hz"]), frequencies[j], abs_tol=.001)
    assert math.isclose(float(row["damping_ratio"]), damping[j], abs_tol=1e-5)
for row in shared_rows["Shapes"]:
    i, j = int(row["response_point"][1:]) - 1, int(row["mode_number"]) - 1
    sign = -1 if i == 2 else 1
    coefficient = sign * shapes[j][i] * (1 - j * .15) / ((1.7 + j * .5) * (2 * math.pi * frequencies[j]) ** 2)
    assert math.isclose(float(row["coefficient_m_per_n"]), coefficient, rel_tol=1e-4)
    assert math.isclose(float(row["axis_corrected_coefficient_m_per_n"]), coefficient * sign, rel_tol=1e-4)
    assert math.isclose(float(row["relative_component"]), shapes[j][i], abs_tol=1e-4)
    assert row["measurement_id"] == shared["measurements"][i]["id"]
    assert row["anchor_measurement_id"] == shared["measurements"][[2, 1][j]]["id"]
for row in shared_rows["Comparison"]:
    i = int(row["response_point"][1:]) - 1
    w = 2 * math.pi * float(row["frequency_hz"])
    expected = sum(((-1 if i == 2 else 1) * shapes[j][i] * (1 - j * .15) /
                    complex((1.7 + j * .5) * ((2 * math.pi * frequencies[j]) ** 2 - w * w),
                            2 * damping[j] * (1.7 + j * .5) * 2 * math.pi * frequencies[j] * w)) for j in range(2))
    measured = complex(float(row["measured_real_m_per_n"]), float(row["measured_imaginary_m_per_n"]))
    fitted = complex(float(row["fitted_real_m_per_n"]), float(row["fitted_imaginary_m_per_n"]))
    residual = complex(float(row["residual_real_m_per_n"]), float(row["residual_imaginary_m_per_n"]))
    assert abs(measured - expected) < 1e-18
    assert abs(measured - fitted - residual) < 1e-18
    assert abs(residual) < 1e-10

# Independently verify structure identity and display-only displacement at four phases.
structure_folder = root / "artifacts/validation/structure"
geometry = json.loads((structure_folder / "report.json").read_text(encoding="utf-8"))
structure_project = json.loads((structure_folder / "five-point-animation.mtproj").read_text(encoding="utf-8"))
assert structure_project["version"] == 10 and structure_project["structure"]["format"] == "measured-edges-v1"
assert len(structure_project["structure"]["edges"]) == 4
ids = [m["id"] for m in structure_project["measurements"]]
assert all(e["start"] == ids[i] and e["end"] == ids[i + 1] for i, e in enumerate(structure_project["structure"]["edges"]))
assert geometry["Axis"] == "Z" and geometry["ModeNumber"] == 2
assert math.isclose(geometry["Span"], .8, abs_tol=1e-12)
assert structure_project["sharedModal"]["inputFingerprint"] == geometry["UnchangedModalFingerprint"] == shared["sharedModal"]["inputFingerprint"]
for frame in geometry["Frames"]:
    for i, p in enumerate(frame["Positions"]):
        assert math.isclose(p["X"], (i + 1) / 5, abs_tol=1e-12) and p["Y"] == 0
        expected_z = .8 * .15 * shapes[1][i] * math.cos(math.radians(frame["Phase"]))
        assert math.isclose(p["Z"], expected_z, abs_tol=1e-8)
assert all(n["MeasurementId"] == ids[i] for i, n in enumerate(geometry["Nodes"]))

result = {"files_verified": len(verified), "structure_phases_verified": 4, "h1_gap_rows_preserved": len(gaps), "files": verified}
(folder / "exports-check.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"Verified {len(verified)} files; {len(gaps)} H1 gap rows retained as empty cells; 4 structure phases verified.")
