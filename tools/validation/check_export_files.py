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
    assert all(r["schema"] == "modal-result-export-v1" for r in rows), name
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
result = {"files_verified": len(verified), "h1_gap_rows_preserved": len(gaps), "files": verified}
(folder / "exports-check.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"Verified {len(verified)} files; {len(gaps)} H1 gap rows retained as empty cells.")
