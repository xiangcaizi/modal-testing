"""Independent coverage/count/statistics audit of the frozen repeatability batch. Standard library only."""
import collections
import hashlib
import json
import math
from pathlib import Path
import statistics
import sys


def assign(truth, estimates):
    edges = [[j for j, e in enumerate(estimates) if abs(e['FrequencyHz'] / t['FrequencyHz'] - 1) <= .01] for t in truth]
    ambiguous = [i for i, row in enumerate(edges) if len(row) > 1 or any(sum(j in r for r in edges) > 1 for j in row)]
    # Independent dynamic-programming audit: each estimate used at most once.
    states = {0: (0., [])}
    for j, e in enumerate(estimates):
        nxt = dict(states)
        for mask, (cost, pairs) in states.items():
            for i, t in enumerate(truth):
                if j not in edges[i] or mask & (1 << i):
                    continue
                target = mask | (1 << i)
                candidate = cost + abs(e['FrequencyHz'] / t['FrequencyHz'] - 1)
                if target not in nxt or candidate < nxt[target][0]:
                    nxt[target] = (candidate, pairs + [(i, j)])
        states = nxt
    _, pairs = min(states.values(), key=lambda s: (-len(s[1]), s[0]))
    return len(truth) - len(pairs), len(estimates) - len(pairs), sorted(ambiguous), sorted(pairs)


def audit_score(truth, estimates, score):
    missed, extra, ambiguous, pairs = assign(truth, estimates)
    s = score['Selection']
    assert (missed, extra, ambiguous) == (s['Missed'], s['Extra'], score['AmbiguousTruthIndices'])
    stored = sorted((m['TruthIndex'], m['EstimateIndex']) for m in s['Matches'])
    assert stored == pairs, (stored, pairs)
    for m in s['Matches']:
        t, e = truth[m['TruthIndex']], estimates[m['EstimateIndex']]
        assert math.isclose(m['FrequencyRelativeError'], e['FrequencyHz'] / t['FrequencyHz'] - 1, abs_tol=1e-12)
        assert math.isclose(m['DampingRelativeError'], e['DampingRatio'] / t['DampingRatio'] - 1, abs_tol=1e-12)


def stats(values):
    assert all(math.isfinite(v) for v in values)
    if not values:
        return dict(Count=0, Mean=None, SampleSd=None, Minimum=None, Maximum=None)
    mean = math.fsum(values) / len(values)
    sd = math.sqrt(math.fsum((x - mean) ** 2 for x in values) / (len(values) - 1)) if len(values) > 1 else None
    if sd is not None:
        assert math.isclose(sd, statistics.stdev(values), rel_tol=1e-10, abs_tol=1e-12)
    return dict(Count=len(values), Mean=mean, SampleSd=sd, Minimum=min(values), Maximum=max(values))


def parameters(values, truth):
    return {
        'FrequencyHz': stats([p['FrequencyHz'] for p in values]),
        'DampingRatio': stats([p['DampingRatio'] for p in values]),
        'FrequencyRelativeBias': stats([p['FrequencyHz'] / truth['FrequencyHz'] - 1 for p in values]),
        'DampingRelativeBias': stats([p['DampingRatio'] / truth['DampingRatio'] - 1 for p in values]),
        'AbsoluteDampingRelativeError': stats([abs(p['DampingRatio'] / truth['DampingRatio'] - 1) for p in values]),
    }


def direction(before, after):
    return 'Improved' if after < before - 1e-12 else 'Worsened' if after > before + 1e-12 else 'Tied'


def summarize(path):
    data = json.loads(path.read_text(encoding='utf-8'))
    cases = data['Cases']
    assert len(cases) == data['ExpectedCases'] == 240
    assert len({(c['Group'], c['Repetition']) for c in cases}) == 240
    hashes, seeds = [], []
    for c in cases:
        assert c['Seed'] == 620003 + c['Group'] * 1000 + c['Repetition'] * 37
        assert c['IndependentSeed'] == c['Seed'] + 1000000
        seeds.extend([c['Seed'], c['IndependentSeed']])
        assert len(c['Policies']) in (0, 2)
        for key in ('Training', 'Independent'):
            if c[key]:
                hashes.append(c[key]['NumericHash'])
                assert c[key]['Averages'] == (8 if c['Domain'] == 'finite-impacts' else 64)
                assert c[key]['SampleRate'] == 1024 and c[key]['SegmentLength'] == 2048
        for p in c['Policies']:
            if p['Failure']:
                continue
            audit_score(c['Truth'], p['Selected'], p['Score'])
            if p['Refinement']:
                refined = p['Refinement']['Data']['Poles']
                assert {v['OriginalKey'] for v in refined} == {v['Key'] for v in p['Selected']}
                audit_score(c['Truth'], refined, p['Refinement']['Score'])
            for stage in p['Stages']:
                matched = {m['TruthIndex'] for m in p['Score']['Selection']['Matches']}
                assert stage['Selected'] == (stage['TruthIndex'] in matched)
    assert len(set(seeds)) == 480
    assert len(hashes) == len(set(hashes)) == data['UniqueNumericalInputs']
    source_mismatches = [p for p, digest in data['SourceHashes'].items() if hashlib.sha256(Path(p).read_bytes()).hexdigest().upper() != digest]
    assert not source_mismatches, source_mismatches

    groups = []
    for g in range(20):
        rows = [c for c in cases if c['Group'] == g]
        assert len(rows) == 12 and sorted(c['Repetition'] for c in rows) == list(range(12))
        first = rows[0]
        for name in ('whole-error', 'h1-noise'):
            outcomes = [(c, next((p for p in c['Policies'] if p['Policy'] == name), None)) for c in rows]
            valid = [(c, p) for c, p in outcomes if p and not p['Failure']]
            totals = collections.Counter({key: 0 for key in ('Selected', 'Matched', 'Extra', 'RecordsWithExtra', 'NoSelection',
                'RecordsWithAmbiguity', 'Reconstructed', 'ReconstructionFailures', 'EvaluationFailures', 'Refined',
                'ObjectiveIncreases', 'RecordsWith183HzFalseMode')})
            missing = collections.Counter()
            comparisons = {k: collections.Counter() for k in ('FrequencyError', 'DampingError', 'IndependentError')}
            stops, unavailable = collections.Counter(), collections.Counter()
            mode_rows = []
            for i, truth in enumerate(first['Truth']):
                selected_values, refined_values = [], []
                counts = collections.Counter()
                for c, p in outcomes:
                    if not p or p['Failure']:
                        missing['InputOrScanOrPolicyFailure'] += 1
                        continue
                    stage = p['Stages'][i]
                    for key in ('Generated', 'Stable', 'Recommended', 'Selected'):
                        counts[key] += int(stage[key])
                    match = next((m for m in p['Score']['Selection']['Matches'] if m['TruthIndex'] == i), None)
                    ambiguous = i in p['Score']['AmbiguousTruthIndices']
                    counts['AmbiguousRecords'] += ambiguous
                    if not match:
                        missing['NotGenerated' if not stage['Generated'] else 'NotStable' if not stage['Stable'] else 'QualityRejected' if not stage['Recommended'] else 'SelectionCompetition'] += 1
                    if p['Refinement']:
                        counts['RefinedMatched'] += any(m['TruthIndex'] == i for m in p['Refinement']['Score']['Selection']['Matches'])
                    if match and not ambiguous:
                        estimate = p['Selected'][match['EstimateIndex']]
                        selected_values.append(estimate)
                        if p['Refinement']:
                            refined = next(v for v in p['Refinement']['Data']['Poles'] if v['OriginalKey'] == estimate['Key'])
                            refined_values.append(refined)
                            counts['RefinedOutsideFrequencyGate'] += abs(refined['FrequencyHz'] / truth['FrequencyHz'] - 1) > .01
                            for field, kind in [('FrequencyHz', 'FrequencyError'), ('DampingRatio', 'DampingError')]:
                                comparisons[kind][direction(abs(estimate[field] / truth[field] - 1), abs(refined[field] / truth[field] - 1))] += 1
                mode_rows.append(dict(TruthIndex=i, Truth=truth, Weak=i in first['WeakTruthIndices'], Planned=12, Counts=dict(counts),
                    Selected=parameters(selected_values, truth), RefinedFixedIdentity=parameters(refined_values, truth)))
            control_values = []
            for c, p in valid:
                s = p['Score']['Selection']
                totals['Selected'] += len(p['Selected']); totals['Matched'] += len(s['Matches']); totals['Extra'] += s['Extra']
                totals['RecordsWithExtra'] += s['Extra'] > 0; totals['NoSelection'] += len(p['Selected']) == 0
                totals['RecordsWithAmbiguity'] += len(p['Score']['AmbiguousTruthIndices']) > 0
                totals['Reconstructed'] += p['Reconstruction'] is not None
                totals['ReconstructionFailures'] += p['ReconstructionFailure'] is not None
                totals['EvaluationFailures'] += len(p['EvaluationFailures'])
                r = p['Refinement']
                if r:
                    totals['Refined'] += 1; stops[r['Data']['Stop']] += 1
                    totals['ObjectiveIncreases'] += r['AfterObjective'] > r['BeforeObjective'] * (1 + 1e-8) + 1e-12
                    before, after = p['Reconstruction']['IndependentError'], r['IndependentError']
                    if before is not None and after is not None:
                        comparisons['IndependentError'][direction(before, after)] += 1
                else:
                    unavailable[p['RefinementUnavailable'] or 'Unknown'] += 1
                if first['Name'] == 'coherent-control':
                    near = [e for e in p['Selected'] if abs(e['FrequencyHz'] / 183 - 1) <= .01]
                    totals['RecordsWith183HzFalseMode'] += len(near) > 0
                    if len(near) == 1:
                        control_values.append(near[0])
            totals['MissedPlanned'] = len(first['Truth']) * 12 - totals['Matched']
            totals['PolicyUnavailable'] = 12 - len(valid)
            totals['InputRecordFailures'] = sum(c['Training'] is None or c['Independent'] is None for c in rows)
            groups.append(dict(Group=g, Name=first['Name'], Domain=first['Domain'], Noise=first['Noise'], Policy=name, Planned=12,
                Totals=dict(totals), MissingStages=dict(missing), Comparisons={k: dict(v) for k, v in comparisons.items()},
                RefinementStops=dict(stops), RefinementUnavailable=dict(unavailable), Modes=mode_rows,
                False183HzParameters=parameters(control_values, dict(FrequencyHz=183, DampingRatio=.012))))
    result = dict(Source=str(path.resolve()), SourceSha256=hashlib.sha256(path.read_bytes()).hexdigest(), Commit=data['Commit'],
        Cases=240, Conditions=20, UniqueNumericalInputs=len(hashes), SourceHashesVerified=True, IndependentAssignmentAudit=True,
        Scope='Descriptive finite-repeat diagnosis; missing and ambiguous observations retained; no confidence interval or hardware claim.', Groups=groups)
    destination = path.with_name('summary.json')
    destination.write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding='utf-8')
    lines = ['# 重复记录诊断汇总', '', '每行 12 次计划运行。误差判据与噪声判据分别统计；空缺没有被当作零波动。', '',
        '| 条件 | 噪声 | 判据 | 选中/真值机会 | 漏识别 | 额外候选 | 有额外候选的记录 | 精修 | 独立误差改善/变差 |',
        '| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: | --- |']
    for g in groups:
        t, change = g['Totals'], g['Comparisons']['IndependentError']
        lines.append(f"| {g['Name']} | {g['Noise']:g} | {g['Policy']} | {t['Matched']}/{len(g['Modes'])*12} | {t['MissedPlanned']} | {t['Extra']} | {t['RecordsWithExtra']}/12 | {t['Refined']} | {change.get('Improved',0)}/{change.get('Worsened',0)} |")
    path.with_name('summary.md').write_text('\n'.join(lines)+'\n', encoding='utf-8')
    print(json.dumps({k: v for k, v in result.items() if k != 'Groups'}, ensure_ascii=False))
    print(destination)


def self_test():
    p = lambda f, z=.01: dict(FrequencyHz=f, DampingRatio=z)
    assert assign([p(100), p(200)], [p(99.8), p(100.2), p(350)])[:3] == (1, 2, [0])
    assert assign([p(100), p(101)], [p(100.5)])[:3] == (1, 0, [0, 1])
    assert assign([], [p(183)])[:3] == (0, 1, [])
    assert stats([])['SampleSd'] is None and stats([3])['SampleSd'] is None
    assert stats([1, 2, 3]) == dict(Count=3, Mean=2, SampleSd=1, Minimum=1, Maximum=3)
    assert parameters([p(100, .04)], p(100))['DampingRelativeBias']['Mean'] == 3
    assert direction(.2, .3) == 'Worsened' and direction(.3, .2) == 'Improved'
    print('Repeatability summary self-checks passed.')


if __name__ == '__main__':
    if len(sys.argv) == 2 and sys.argv[1] == '--self-test':
        self_test()
    elif len(sys.argv) == 2:
        summarize(Path(sys.argv[1]))
    else:
        raise SystemExit('Usage: summarize_repeatability.py report.json | --self-test')
