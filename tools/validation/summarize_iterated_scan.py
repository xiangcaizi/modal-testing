"""Frozen three-way SK research comparison; original matched-mode scoring is reused unchanged."""
import json
import sys
from pathlib import Path
from summarize_weighted_scan import mean, selection, summarize


def comparison(cases, group, policy, before):
    # Adapt method names to the frozen two-way scorer, without changing its matching or denominators.
    renamed = [{**c, "Methods": [{**m, "Method": "baseline" if m["Method"] == before else "weighted"}
                                for m in c["Methods"] if m["Method"] in (before, "iterated")]} for c in cases]
    row, adverse = summarize(renamed, group, policy)
    row["BeforeMethod"] = before
    row["AfterMethod"] = "iterated"
    paired = [c for c in renamed if selection(c, "baseline", policy) is not None and selection(c, "weighted", policy) is not None]
    row["WeakTruthModes"] = sum(len(c["WeakTruthIndices"]) for c in paired)
    for side, method in (("Before", "baseline"), ("After", "weighted")):
        row["MissedWeakModes" + side] = sum(len(set(c["WeakTruthIndices"]) -
                                                {m["TruthIndex"] for m in selection(c, method, policy)["Evaluation"]["Matches"]}) for c in paired)
    for a in adverse:
        a["BeforeMethod"] = before
        a["AfterMethod"] = "iterated"
    return row, adverse


def traces(cases, group):
    orders = [t for c in cases for t in c["Iterations"]]
    steps = [(t, s) for t in orders for s in t["Steps"]]
    scored = [(t["Steps"][0]["Objective"], next(s["Objective"] for s in t["Steps"] if s["Iteration"] == t["SelectedIteration"]))
              for t in orders if t["SelectedIteration"] >= 0]
    return dict(Group=group, Orders=len(orders), Steps=len(steps),
                OrdersWithNumericalStop=sum(any(s["Failure"] for s in t["Steps"]) for t in orders),
                FailedSteps=sum(bool(s["Failure"]) for _, s in steps),
                GuardedSteps=sum(s["FlooredPoints"] > 0 for _, s in steps),
                GuardedFrequencyOccurrences=sum(s["FlooredPoints"] for _, s in steps),
                RankDeficientDenominatorSteps=sum(not s["Failure"] and s["EffectiveRank"] < t["Order"] for t, s in steps),
                RankDeficientNumeratorSteps=sum(not s["Failure"] and s["NumeratorRank"] < t["Order"] + 1 for t, s in steps),
                KeptInitial=sum(t["SelectedIteration"] == 0 for t in orders),
                SelectedUpdated=sum(t["SelectedIteration"] > 0 for t in orders),
                InitialRationalObjectiveMean=mean([a for a, b in scored]),
                SelectedRationalObjectiveMean=mean([b for a, b in scored]),
                MinimumUsedWeight=min((s["MinimumWeight"] for _, s in steps), default=None))


def main(path):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    cases = data["Cases"]
    counts = {g: sum(c["Group"] == g for c in cases) for g in ("regression", "prior-development", "prior-validation", "finite-impacts", "validation")}
    if len(cases) != data["ExpectedCases"] or counts != dict(regression=120, **{"prior-development": 64, "prior-validation": 48, "finite-impacts": 6, "validation": 64}):
        raise ValueError("Incomplete frozen iteration study")
    groups = [(g, [c for c in cases if c["Group"] == g]) for g in counts]
    groups.append(("known-regression", [c for c in cases if c["Group"] != "validation"]))
    rows, domain_rows, adverse, trace_rows = [], [], [], []
    for group, subset in groups:
        trace_rows.append(traces(subset, group))
        for before in ("baseline", "weighted"):
            for policy in ("strict", "conditional-noise"):
                r, bad = comparison(subset, group, policy, before)
                rows.append(r)
                adverse.extend(bad if group != "known-regression" else [])
                for domain in ("covariance", "time-h1", "impact-h1"):
                    domain_cases = [c for c in subset if c["Domain"] == domain]
                    if domain_cases:
                        domain_rows.append(comparison(domain_cases, group + "/" + domain, policy, before)[0])
    structures = [comparison([c for c in cases if c["Group"] == "validation" and c["Name"] == name], name, policy, "baseline")[0]
                  for name in sorted({c["Name"] for c in cases if c["Group"] == "validation"}) for policy in ("strict", "conditional-noise")]
    held = next(r for r in rows if r["Group"] == "validation" and r["BeforeMethod"] == "baseline" and r["Policy"] == "strict")
    def no_increase(metric):
        a, b = held[metric + "Before"], held[metric + "After"]
        return a is not None and b is not None and b <= a + 1e-12
    checks = dict(AllValidationCasesPaired=held["PairedCases"] == held["Cases"] == 64,
                  FewerMissed=held["MissedAfter"] < held["MissedBefore"], NoMoreExtra=no_increase("Extra"),
                  NoMoreFalseControlSelections=no_increase("FalseControlSelections"),
                  NoWorseFrequencyMean=no_increase("FrequencyMeanAbsolute"), NoWorseDampingMean=no_increase("DampingMeanAbsolute"),
                  NoWorsePairedIndependentMean=no_increase("IndependentMean"),
                  NoWorseSameCoverageIndependentMean=no_increase("SameCoverageIndependentMean"),
                  NoMoreMissedWeakModes=held["WeakTruthModes"] > 0 and no_increase("MissedWeakModes"),
                  NoNewFailure=all(no_increase(m) for m in ("MethodFailuresOrUnavailable", "FailedOrders", "ReconstructionFailures")),
                  NoIterationNumericalStops=next(t for t in trace_rows if t["Group"] == "validation")["OrdersWithNumericalStop"] == 0)
    failures = []
    for c in cases:
        issues = []
        if c["InputFailure"]:
            issues.append(dict(Scope="input", Failure=c["InputFailure"]))
        for m in c["Methods"]:
            if m["Failure"]:
                issues.append(dict(Scope=m["Method"], Failure=m["Failure"]))
            issues.extend(dict(Scope=m["Method"], Order=o["Order"], Failure=o["Failure"]) for o in m["Orders"] or [] if o["Failure"])
            issues.extend(dict(Scope=m["Method"], Policy=s["Policy"], Failure=s["Failure"]) for s in m["Selections"] if s["Failure"])
        issues.extend(dict(Scope="iteration", Order=t["Order"], Step=s["Iteration"], Failure=s["Failure"])
                      for t in c["Iterations"] for s in t["Steps"] if s["Failure"])
        if issues:
            failures.append({k: c[k] for k in ("Group", "Name", "Domain", "Seed", "Noise")} | dict(Issues=issues))
    result = dict(Algorithm=data["Algorithm"], Cases=len(cases), GateChecks=checks, MinimumGatePassed=all(checks.values()),
                  Groups=rows, Domains=domain_rows, ValidationStructures=structures, IterationDiagnostics=trace_rows,
                  Interpretation="Prior 238 cases are known regression. Training rational objective precedes physical pole filtering and LSFD; its improvement does not imply modal accuracy. Paired and same-coverage independent errors have different populations. Descriptive offline results, not significance or hardware accuracy.")
    for name, value in (("summary.json", result), ("adverse-cases.json", adverse), ("failures.json", failures)):
        path.with_name(name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    for r in rows:
        if r["BeforeMethod"] == "baseline":
            print(f"{r['Group']:18} {r['Policy']:18} pairs={r['PairedCases']}/{r['Cases']} missed {r['MissedBefore']}->{r['MissedAfter']} extra {r['ExtraBefore']}->{r['ExtraAfter']} weak-missed {r['MissedWeakModesBefore']}->{r['MissedWeakModesAfter']}")
    print("Minimum gate:", json.dumps(checks), "PASS" if all(checks.values()) else "NOT MET")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
