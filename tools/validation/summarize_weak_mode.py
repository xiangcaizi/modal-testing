"""Controlled input interventions, not a new algorithm admission test."""
import json
import sys
from collections import Counter
from pathlib import Path
from summarize_weighted_scan import selection, summarize


def identity(c):
    return c['Name'], c['Domain'], c['Seed'], c['Noise']


def compare(cases, baselines, condition, method, policy):
    paired = []
    for c in cases:
        old = baselines[identity(c)]
        methods = [dict(m, Method='baseline') for m in old['Methods'] if m['Method'] == method]
        methods += [dict(m, Method='weighted') for m in c['Methods'] if m['Method'] == method]
        paired.append(dict(c, Methods=methods, InputFailure=c['InputFailure'] or old['InputFailure']))
    row, adverse = summarize(paired, condition, policy)
    row['Method'] = method
    available = [c for c in paired if selection(c, 'baseline', policy) is not None and selection(c, 'weighted', policy) is not None]
    row['WeakTruthModes'] = sum(len(c['WeakTruthIndices']) for c in available)
    for side, key in [('Before', 'baseline'), ('After', 'weighted')]:
        row['MissedWeakModes' + side] = sum(len(set(c['WeakTruthIndices']) - {m['TruthIndex'] for m in selection(c, key, policy)['Evaluation']['Matches']}) for c in available)
    for item in adverse:
        item['Method'] = method
    return row, adverse


def main(path):
    report = json.loads(path.read_text(encoding='utf-8-sig'))
    cases = report['Cases']
    conditions = ['baseline', 'quieter-output', 'more-averages', 'finer-same-duration', 'finer-same-averages']
    if len(cases) != 160 or any(sum(c['Group'] == g for c in cases) != 32 for g in conditions):
        raise ValueError('Incomplete controlled study')
    baselines = {identity(c): c for c in cases if c['Group'] == 'baseline'}
    rows, domains, trajectories, adverse = [], [], [], []
    for condition in conditions:
        subset = [c for c in cases if c['Group'] == condition]
        for method in ['baseline', 'iterated']:
            for policy in ['strict', 'conditional-noise']:
                row, bad = compare(subset, baselines, condition, method, policy)
                rows.append(row)
                if condition != 'baseline':
                    adverse.extend(bad)
                for domain in ['covariance', 'time-h1']:
                    domains.append(compare([c for c in subset if c['Domain'] == domain], baselines, condition + '/' + domain, method, policy)[0])
            for name in sorted({c['Name'] for c in subset if c['WeakTruthIndices']}):
                targets = [t for c in subset if c['Name'] == name for d in c['Trajectories'] if d['Method'] == method for t in d['Targets']]
                trajectories.append(dict(Condition=condition, Method=method, Structure=name, Targets=len(targets),
                    Diagnoses=dict(Counter(t['Diagnosis'] for t in targets)),
                    Generated=sum(t['GeneratedOrders'] > 0 for t in targets),
                    ProductionStable=sum(t['ProductionStableCandidates'] > 0 for t in targets),
                    ActualStable=sum(t['ActualLongestTransitions'] >= 2 for t in targets),
                    OracleStable=sum(t['OracleLongestTransitions'] >= 2 for t in targets)))
    failures = [dict(Name=c['Name'], Condition=c['Group'], Domain=c['Domain'], Seed=c['Seed'], Noise=c['Noise'],
                     InputFailure=c['InputFailure'], Methods=[m for m in c['Methods'] if m['Failure'] or any(o['Failure'] for o in m['Orders'] or []) or any(s['Failure'] for s in m['Selections'])],
                     IterationStops=[t for t in c['Iterations'] if any(s['Failure'] for s in t['Steps'])]) for c in cases]
    failures = [f for f in failures if f['InputFailure'] or f['Methods'] or f['IterationStops']]
    result = dict(Study=report['Algorithm'], Cases=len(cases), Conditions=[next(c['Condition'] for c in cases if c['Group'] == g) for g in conditions],
                  Comparisons=rows, Domains=domains, Trajectories=trajectories,
                  Interpretation='Known-case controlled diagnosis. Inputs and independent validation noise change between conditions. Truth-guided path is an upper bound inside a 1% truth neighborhood, not a production matcher or hardware diagnosis.')
    for name, value in [('summary.json', result), ('adverse-cases.json', adverse), ('failures.json', failures)]:
        path.with_name(name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    for row in rows:
        print(row['Group'], row['Method'], row['Policy'], 'weak missed', row['MissedWeakModesBefore'], '->', row['MissedWeakModesAfter'],
              'all missed', row['MissedBefore'], '->', row['MissedAfter'], 'extra', row['ExtraBefore'], '->', row['ExtraAfter'])
    print('Failure records:', len(failures))


if __name__ == '__main__':
    main(Path(sys.argv[1]))
