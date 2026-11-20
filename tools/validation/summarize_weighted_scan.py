"""Summarize the preregistered weighted-scan experiment, including losses and failures."""
import json
import math
import statistics
import sys
from pathlib import Path


def mean(values):
    return statistics.fmean(values) if values else None


def percentile(values, fraction):
    if not values:
        return None
    values = sorted(values)
    return values[max(0, math.ceil(len(values) * fraction) - 1)]


def selection(case, method, policy):
    method = next((m for m in case["Methods"] if m["Method"] == method), None)
    if not method or method["Failure"]:
        return None
    return next((s for s in method["Selections"] if s["Policy"] == policy), None)


def summarize(cases, group, policy):
    pairs = [(c, selection(c, "baseline", policy), selection(c, "weighted", policy)) for c in cases]
    available = [(c, a, b) for c, a, b in pairs if a is not None and b is not None]
    row = dict(Group=group, Policy=policy, Cases=len(cases), PairedCases=len(available),
               TruthModes=sum(len(c["Truth"]) for c in cases), InputFailures=sum(bool(c["InputFailure"]) for c in cases),
               UnpairedCases=len(cases) - len(available), CommonModes=0, Gained=0, Lost=0, SameCoverageIndependentPairs=0)
    adverse = []
    common = []
    errors, same_errors = [], []
    for side, index in (("Before", 1), ("After", 2)):
        for metric in ("Missed", "Extra"):
            row[metric + side] = sum(p[index]["Evaluation"][metric] for p in available)
        row["FalseControlSelections" + side] = sum(p[index]["Evaluation"]["Extra"] for p in available if not p[0]["Truth"])
        row["ReconstructionFailures" + side] = sum(bool(p[index]["Failure"]) for p in available)
        for stage in ("Generated", "Stable", "Recommended"):
            row[stage + "TruthPresence" + side] = sum(s[stage] > 0 for p in available for s in p[index]["Stages"])
        method = "baseline" if side == "Before" else "weighted"
        methods = [m for c in cases for m in c["Methods"] if m["Method"] == method]
        row["MethodFailuresOrUnavailable" + side] = sum(bool(m["Failure"]) for m in methods)
        row["FailedOrders" + side] = sum(bool(o["Failure"]) for m in methods for o in (m["Orders"] or []))
        row["MedianScanMilliseconds" + side] = statistics.median(m["ScanMilliseconds"] for m in methods) if methods else None
    for c, a, b in available:
        ma = {m["TruthIndex"]: m for m in a["Evaluation"]["Matches"]}
        mb = {m["TruthIndex"]: m for m in b["Evaluation"]["Matches"]}
        gained, lost = sorted(mb.keys() - ma.keys()), sorted(ma.keys() - mb.keys())
        row["Gained"] += len(gained)
        row["Lost"] += len(lost)
        diffs = []
        for i in ma.keys() & mb.keys():
            delta = dict(TruthIndex=i)
            for metric in ("Frequency", "Damping"):
                delta[metric + "Before"] = abs(ma[i][metric + "RelativeError"])
                delta[metric + "After"] = abs(mb[i][metric + "RelativeError"])
            common.append(delta)
            if any(delta[m + "After"] > delta[m + "Before"] + 1e-12 for m in ("Frequency", "Damping")):
                diffs.append(delta)
        ea, eb = a["IndependentError"], b["IndependentError"]
        if ea is not None and eb is not None:
            errors.append((ea, eb))
            if ma.keys() == mb.keys() and a["Evaluation"]["Extra"] == b["Evaluation"]["Extra"] == 0:
                same_errors.append((ea, eb))
        if lost or b["Evaluation"]["Extra"] > a["Evaluation"]["Extra"] or diffs or b["Failure"] or ea is not None and eb is not None and eb > ea + 1e-12:
            adverse.append(dict(Group=group, Policy=policy, Name=c["Name"], Domain=c["Domain"], Seed=c["Seed"], Noise=c["Noise"],
                                Gained=gained, Lost=lost, ExtraBefore=a["Evaluation"]["Extra"], ExtraAfter=b["Evaluation"]["Extra"],
                                ParameterRegressions=diffs, IndependentBefore=ea, IndependentAfter=eb, Failure=b["Failure"]))
    row["CommonModes"] = len(common)
    for metric in ("Frequency", "Damping"):
        row[metric + "Better"] = sum(d[metric + "After"] < d[metric + "Before"] - 1e-12 for d in common)
        row[metric + "Worse"] = sum(d[metric + "After"] > d[metric + "Before"] + 1e-12 for d in common)
        for side in ("Before", "After"):
            values = [d[metric + side] for d in common]
            row[metric + "MeanAbsolute" + side] = mean(values)
            row[metric + "P90Absolute" + side] = percentile(values, .9)
            row[metric + "MaximumAbsolute" + side] = max(values) if values else None
    for label, values in (("Independent", errors), ("SameCoverageIndependent", same_errors)):
        row[label + "Pairs"] = len(values)
        row[label + "Better"] = sum(b < a - 1e-12 for a, b in values)
        row[label + "Worse"] = sum(b > a + 1e-12 for a, b in values)
        row[label + "MeanBefore"] = mean([a for a, _ in values])
        row[label + "MeanAfter"] = mean([b for _, b in values])
    return row, adverse


def main(path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    if len(data["Cases"]) != data["ExpectedCases"]:
        raise ValueError("Incomplete frozen study")
    summaries, adverse = [], []
    for group in ("regression", "development", "validation", "finite-impacts"):
        cases = [c for c in data["Cases"] if c["Group"] == group]
        for policy in ("strict", "conditional-noise"):
            row, bad = summarize(cases, group, policy)
            summaries.append(row)
            adverse.extend(bad)
    domain_rows = [summarize([c for c in data["Cases"] if c["Group"] == group and c["Domain"] == domain], group + "/" + domain, policy)[0]
                   for group in ("regression", "development", "validation", "finite-impacts")
                   for domain in ("covariance", "time-h1", "impact-h1")
                   if any(c["Group"] == group and c["Domain"] == domain for c in data["Cases"])
                   for policy in ("strict", "conditional-noise")]
    held = next(r for r in summaries if r["Group"] == "validation" and r["Policy"] == "strict")
    def no_increase(metric):
        a, b = held[metric + "Before"], held[metric + "After"]
        return a is not None and b is not None and b <= a + 1e-12
    checks = dict(AllValidationCasesPaired=held["PairedCases"] == held["Cases"] == 48,
                  FewerMissed=held["MissedAfter"] < held["MissedBefore"],
                  NoMoreExtra=no_increase("Extra"), NoMoreFalseControlSelections=no_increase("FalseControlSelections"),
                  NoWorseFrequencyMean=no_increase("FrequencyMeanAbsolute"), NoWorseDampingMean=no_increase("DampingMeanAbsolute"),
                  NoWorsePairedIndependentMean=no_increase("IndependentMean"),
                  NoNewFailure=held["MethodFailuresOrUnavailableAfter"] <= held["MethodFailuresOrUnavailableBefore"] and
                  held["FailedOrdersAfter"] <= held["FailedOrdersBefore"] and held["ReconstructionFailuresAfter"] <= held["ReconstructionFailuresBefore"])
    result = dict(Algorithm=data["Algorithm"], Cases=len(data["Cases"]), GateChecks=checks, MinimumGatePassed=all(checks.values()),
                  Groups=summaries, Domains=domain_rows,
                  Interpretation="Paired errors exclude unavailable reconstructions; same-coverage subset also requires identical matched truth sets and no extras. Group means are descriptive, not statistical significance or real-hardware accuracy.")
    path.with_name("summary.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    path.with_name("adverse-cases.json").write_text(json.dumps(adverse, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for r in summaries:
        print(f"{r['Group']:15} {r['Policy']:18} pairs={r['PairedCases']}/{r['Cases']} missed {r['MissedBefore']}->{r['MissedAfter']} extra {r['ExtraBefore']}->{r['ExtraAfter']} gained/lost {r['Gained']}/{r['Lost']} independent better/worse {r['IndependentBetter']}/{r['IndependentWorse']}")
    print("Minimum gate:", json.dumps(checks), "PASS" if all(checks.values()) else "NOT MET")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
