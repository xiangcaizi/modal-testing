"""Summarize the frozen representative benchmark, including adverse paired changes."""
import json
import sys
from collections import Counter
from pathlib import Path

path = Path(sys.argv[1])
data = json.loads(path.read_text(encoding="utf-8-sig"))
summary = []
for holdout in (False, True):
    cases = [c for c in data["Cases"] if c["Profile"]["Holdout"] == holdout]
    for policy in ("strict", "conditional-noise"):
        pairs = [(next(p for p in c["Policies"] if p["Policy"] == policy + "-baseline"),
                  next(p for p in c["Policies"] if p["Policy"] == policy + "-central")) for c in cases]
        changes = [next(p["Change"] for p in c["Comparisons"] if p["Policy"] == policy and "Change" in p) for c in cases]
        common = [m for c in changes for m in c["Common"]]
        row = dict(Holdout=holdout, Policy=policy, Cases=len(cases), TruthModes=sum(len(c["Profile"]["Frequencies"]) for c in cases),
                   ChangedCases=sum(a["SelectedKeys"] != b["SelectedKeys"] for a, b in pairs), CommonModes=len(common),
                   Gained=sum(len(c["Gained"]) for c in changes), Lost=sum(len(c["Lost"]) for c in changes),
                   Failures=sum(bool(p["Failure"]) for pair in pairs for p in pair))
        for i, name in enumerate(("Before", "After")):
            for metric in ("Missed", "Extra"):
                row[metric + name] = sum(pair[i]["Evaluation"][metric] for pair in pairs)
        for metric in ("Frequency", "Damping"):
            row[metric + "Better"] = sum(abs(m[metric + "After"]) < abs(m[metric + "Before"]) - 1e-12 for m in common)
            row[metric + "Worse"] = sum(abs(m[metric + "After"]) > abs(m[metric + "Before"]) + 1e-12 for m in common)
            for side in ("Before", "After"):
                row[metric + "MeanAbsolute" + side] = sum(abs(m[metric + side]) for m in common) / len(common) if common else None
        errors = [(a["IndependentError"], b["IndependentError"]) for a, b in pairs if a["IndependentError"] is not None and b["IndependentError"] is not None]
        row["IndependentBetter"] = sum(b < a - 1e-12 for a, b in errors)
        row["IndependentWorse"] = sum(b > a + 1e-12 for a, b in errors)
        rejected = Counter()
        for case, (baseline, _) in zip(cases, pairs):
            matched = {m["TruthIndex"] for m in baseline["Evaluation"]["Matches"]}
            stages = next(c["Stages"] for c in case["Comparisons"] if c["Policy"] == policy and "Stages" in c)
            for i, stage in enumerate(stages):
                if i in matched:
                    continue
                if not stage["Generated"]:
                    rejected["not-generated"] += 1
                elif not stage["Stable"]:
                    rejected["not-stable"] += 1
                elif stage["Recommended"]:
                    rejected["representative-or-match"] += 1
                else:
                    best = max(stage["Candidates"], key=lambda p: (p["Evidence"]["RecommendationConsecutive"], p["Consecutive"], int(p["Key"].split(":")[0])))
                    evidence = best["Evidence"]
                    if not evidence["Resolved"]:
                        rejected["resolution"] += 1
                    elif not evidence["BandCovered"]:
                        rejected["band-coverage"] += 1
                    elif policy == "strict" and not evidence["OverallQualityPassed"]:
                        rejected["overall-quality"] += 1
                    elif policy == "conditional-noise" and (evidence["Response"] is None or not evidence["Response"]["NoiseSupported"]):
                        rejected["noise-support"] += 1
                    else:
                        rejected["quality-continuity-or-amplitude"] += 1
        row["MissedStages"] = dict(rejected)
        summary.append(row)
text = json.dumps(summary, ensure_ascii=False, indent=2)
path.with_name("summary.json").write_text(text + "\n", encoding="utf-8")
print(text)
