"""Independent arithmetic and guard audit for the frozen single-gap subset study."""
import collections
import hashlib
import itertools
import json
import math
from pathlib import Path
import sys
from summarize_repeatability import audit_score, stats
from summarize_vector_fit import error


def same(a, b):
    assert math.isclose(a, b, rel_tol=1e-8, abs_tol=1e-12), (a, b)


def audit_decisions(case, method, selection):
    decision = selection['Decision']
    if decision is None:
        return 0
    orders = method['Orders']; poles = {}; roots = {}; chains = collections.defaultdict(list)
    for order in orders:
        for p in order['Poles']:
            key = str(p['Order']) + ':' + str(p['Index']); poles[key] = p
            prior = p['PreviousIndex']; root = key if prior is None else roots[str(p['Order']-2)+':'+str(prior)]
            roots[key] = root; chains[root].append(p)
    before = {p['Key']: p for p in selection['Before']['Selected']}
    assert set(decision['Before']) == set(before)
    assert set(decision['After']) == {p['Key'] for p in selection['After']['Selected']}
    assert set(decision['After']) <= set(before)
    def near(a, b):
        return abs(a['FrequencyHz']-b['FrequencyHz'])/min(a['FrequencyHz'],b['FrequencyHz']) <= .01 and abs(a['DampingRatio']-b['DampingRatio'])/min(a['DampingRatio'],b['DampingRatio']) <= .1
    edges = []
    for a, b in itertools.combinations(before, 2):
        if not near(poles[a], poles[b]): continue
        ca, cb = chains[roots[a]], chains[roots[b]]
        if ca[0]['Order'] > cb[0]['Order']: a,b,ca,cb = b,a,cb,ca
        if cb[0]['Order'] - ca[-1]['Order'] == 4: edges.append((a,b,ca[-1]['Order']+2))
    edges.sort(key=lambda e:(e[2],poles[e[0]]['FrequencyHz'],e[0]))
    assert [(d['Earlier'],d['Later'],d['MissingOrder']) for d in decision['Decisions']] == edges
    degree = collections.Counter(k for e in edges for k in e[:2]); current = set(before); audited = 0
    original = selection['Before']; band = case['TrainingBand']
    for d,(a,b,gap) in zip(decision['Decisions'],edges,strict=True):
        same(d['FrequencyDifference'],abs(poles[a]['FrequencyHz']-poles[b]['FrequencyHz'])/min(poles[a]['FrequencyHz'],poles[b]['FrequencyHz']))
        same(d['DampingDifference'],abs(poles[a]['DampingRatio']-poles[b]['DampingRatio'])/min(poles[a]['DampingRatio'],poles[b]['DampingRatio']))
        same(d['GlobalBefore'],original['TrainingError'])
        if next(o for o in orders if o['Order']==gap)['Failure']:
            assert d['Status']=='failed-order'; continue
        coexist = any(near(x,poles[a]) and near(y,poles[b]) for o in orders for x,y in itertools.permutations(o['Poles'],2))
        if coexist:
            assert d['Status']=='coexisting-poles'; continue
        if degree[a]!=1 or degree[b]!=1:
            assert d['Status']=='ambiguous-partner'; continue
        if d['Status']=='numerical-failure':
            assert d['Failure']; continue
        removed = sorted([a,b],key=lambda k:(-poles[k]['Consecutive'],-poles[k]['Order'],poles[k]['FrequencyHz']))[1]
        proposed = current-{removed}; assert {r['PoleKey'] for r in d['ProposedResidues']}==proposed
        spacing = max(b['Hz']-a['Hz'] for a,b in zip(band,band[1:]))
        width = max(3*spacing,5*max(poles[a]['FrequencyHz']*poles[a]['DampingRatio'],poles[b]['FrequencyHz']*poles[b]['DampingRatio']))
        local = [p for p in band if min(poles[a]['FrequencyHz'],poles[b]['FrequencyHz'])-width <= p['Hz'] <= max(poles[a]['FrequencyHz'],poles[b]['FrequencyHz'])+width]
        selected = [before[k] for k in proposed]
        ga = error(band,selected,d['ProposedResidues'],d['ProposedUpper'],d['ProposedLower'])
        lb = error(local,original['Selected'],original['Residues'],original['UpperResidual'],original['LowerResidual'])
        la = error(local,selected,d['ProposedResidues'],d['ProposedUpper'],d['ProposedLower'])
        for actual,stored in [(ga,d['GlobalAfter']),(lb,d['LocalBefore']),(la,d['LocalAfter'])]: same(actual,stored)
        audited += 3
        passed = ga <= 1.01*original['TrainingError']+1e-12 and la <= 1.01*lb+1e-12
        assert d['Status'] == ('removed' if passed else 'residual-guard')
        if passed:
            assert d['Removed']==removed; current.remove(removed)
        else: assert d['Removed'] is None
    assert current==set(decision['After'])
    return audited


def summarize(path):
    report=json.loads(path.read_text(encoding='utf-8')); cases=report['Cases']
    assert len(cases)==report['ExpectedCases']==435 and report['PriorCasesReproduced']==371
    assert collections.Counter(c['Cohort'] for c in cases)=={'known-replay':371,'new-validation':64}
    assert collections.Counter(c['PriorCohort'] for c in cases if c['Cohort']=='known-replay')=={'repeat-regression':240,'new-validation':128,'prior-adverse':3}
    assert [c['PriorRecord'] for c in cases[:371]]==list(range(1,372))
    hashes=[c[k] for c in cases for k in ['TrainingHash','IndependentHash'] if c[k]]
    assert len(hashes)==len(set(hashes))==report['UniqueNumericalInputs']
    names=['gap-close-pair','gap-close-weak','gap-close-damping','gap-three','gap-weak-low','gap-weak-high','gap-noise','gap-coherent']
    expected={(name,n,d,s+10000*i+1000*ni+500*di) for i,name in enumerate(names) for ni,n in enumerate([.0005,.003]) for s in [840019,840061] for di,d in enumerate(['covariance','time-h1'])}
    assert {(c['Name'],c['Noise'],c['Domain'],c['Seed']) for c in cases if c['Cohort']=='new-validation'}==expected
    errors=guard_errors=0; failures=[]; decisions=[]; rows=[]
    for c in cases:
        assert c['IndependentSeed']==c['Seed']+1000000
        identity={k:c[k] for k in ['Cohort','PriorCohort','PriorRecord','Name','Domain','Seed','Noise']}
        def fail(where,messages):
            for message in messages: failures.append(dict(**identity,Where=where,Message=message))
        fail('input',c['Failures'])
        assert [m['Method'] for m in c['Methods']]==['production','iterated-sk','vector-fit']
        for m in c['Methods']:
            fail(m['Method'],m['Failures'])
            assert [p['Policy'] for p in m['Selections']]==['whole-error','h1-noise']
            for s in m['Selections']:
                fail(m['Method']+'/'+s['Policy'],s['Failures'])
                for label in ['Before','After']:
                    f=s[label];audit_score(c['Truth'],f['Selected'],f['Score']);fail(m['Method']+'/'+s['Policy']+'/'+label,f['Failures'])
                    for band,key in [('TrainingBand','TrainingError'),('IndependentBand','IndependentError')]:
                        if f[key] is not None:
                            same(error(c[band],f['Selected'],f['Residues'],f['UpperResidual'],f['LowerResidual']),f[key]);errors+=1
                guard_errors += audit_decisions(c,m,s)
                if s['Decision']:
                    decisions.extend(dict(**identity,Method=m['Method'],Policy=s['Policy'],**d) for d in s['Decision']['Decisions'])
                a,b=s['Before'],s['After'];am={r['TruthIndex']:r for r in a['Score']['Selection']['Matches']};bm={r['TruthIndex']:r for r in b['Score']['Selection']['Matches']}
                changed={x['Key'] for x in a['Selected']}!={x['Key'] for x in b['Selected']}
                ambiguity=set(a['Score']['AmbiguousTruthIndices'])|set(b['Score']['AmbiguousTruthIndices']);common=am.keys()&bm.keys()-ambiguity
                row=dict(**identity,Method=m['Method'],Policy=s['Policy'],Changed=changed,Removed=len(a['Selected'])-len(b['Selected']),Lost=sorted(am.keys()-bm.keys()),
                    Gained=sorted(bm.keys()-am.keys()),Truth=len(c['Truth']),Weak=len(c['Weak']),
                    BeforeMissed=a['Score']['Selection']['Missed'],AfterMissed=b['Score']['Selection']['Missed'],BeforeExtra=a['Score']['Selection']['Extra'],AfterExtra=b['Score']['Selection']['Extra'],
                    BeforeWeakMissed=sum(i not in am for i in c['Weak']),AfterWeakMissed=sum(i not in bm for i in c['Weak']),
                    BeforeIndependent=a['IndependentError'],AfterIndependent=b['IndependentError'],SameCoverage=am.keys()==bm.keys() and a['Score']['Selection']['Extra']==b['Score']['Selection']['Extra']==0,
                    CommonExcluded=len((am.keys()&bm.keys())&ambiguity),Common=[dict(TruthIndex=i,FrequencyBefore=am[i]['FrequencyRelativeError'],FrequencyAfter=bm[i]['FrequencyRelativeError'],DampingBefore=am[i]['DampingRelativeError'],DampingAfter=bm[i]['DampingRelativeError']) for i in sorted(common)])
                rows.append(row)
    for name,h in report['SourceHashes'].items(): assert hashlib.sha256(Path(name).read_bytes()).hexdigest().upper()==h
    scopes={'all':lambda r:True,'known-replay':lambda r:r['Cohort']=='known-replay','new-validation':lambda r:r['Cohort']=='new-validation'}
    for prior in ['repeat-regression','new-validation','prior-adverse']: scopes['known-replay/'+prior]=lambda r,p=prior:r['Cohort']=='known-replay' and r['PriorCohort']==p
    for name in names:
        for domain in ['covariance','time-h1']: scopes['new-validation/'+name+'/'+domain]=lambda r,n=name,d=domain:r['Cohort']=='new-validation' and r['Name']==n and r['Domain']==d
    groups=[]
    for scope,predicate in scopes.items():
        for method in ['production','iterated-sk','vector-fit']:
            for policy in ['whole-error','h1-noise']:
                items=[r for r in rows if predicate(r) and r['Method']==method and r['Policy']==policy]; changed=[r for r in items if r['Changed']]
                def pair(items):
                    paired=[r for r in items if r['BeforeIndependent'] is not None and r['AfterIndependent'] is not None]
                    return dict(Count=len(paired),Before=stats([r['BeforeIndependent'] for r in paired]),After=stats([r['AfterIndependent'] for r in paired]),Worsened=sum(r['AfterIndependent']>r['BeforeIndependent']+1e-12 for r in paired))
                totals={k:sum(r[k] for r in items) for k in ['Truth','Weak','Changed','Removed','BeforeMissed','AfterMissed','BeforeExtra','AfterExtra','BeforeWeakMissed','AfterWeakMissed','CommonExcluded']}
                groups.append(dict(Scope=scope,Method=method,Policy=policy,Cases=len(items),Lost=sum(len(r['Lost']) for r in items),Gained=sum(len(r['Gained']) for r in items),**totals,
                    ChangedIndependent=pair(changed),SameCoverageChangedIndependent=pair([r for r in changed if r['SameCoverage']]),
                    CommonFrequencyBefore=stats([abs(p['FrequencyBefore']) for r in items for p in r['Common']]),CommonFrequencyAfter=stats([abs(p['FrequencyAfter']) for r in items for p in r['Common']]),
                    CommonDampingBefore=stats([abs(p['DampingBefore']) for r in items for p in r['Common']]),CommonDampingAfter=stats([abs(p['DampingAfter']) for r in items for p in r['Common']])))
    gates={'all_inputs':len(hashes)==870,'no_numerical_failure':len(failures)==0}
    targets=[r for r in rows if r['PriorRecord'] in [40,41,257,263] and r['Method']=='vector-fit']
    gates['four_known_duplicates_resolved_both_policies']=len(targets)==8 and all(r['Removed']==1 and r['AfterExtra']==0 and not r['Lost'] for r in targets)
    for g in groups:
        if g['Scope'] in ['known-replay/repeat-regression','known-replay/new-validation','known-replay/prior-adverse','new-validation']:
            prefix='/'.join([g['Scope'],g['Method'],g['Policy']])
            gates[prefix+'/coverage']=g['Lost']==0 and g['AfterExtra']<=g['BeforeExtra'] and g['AfterWeakMissed']<=g['BeforeWeakMissed']
        if g['Scope']=='all':
            for key in ['ChangedIndependent','SameCoverageChangedIndependent']:
                p=g[key];gates[g['Method']+'/'+g['Policy']+'/'+key]=p['Count']==0 or p['After']['Mean']<=p['Before']['Mean']+1e-12
    gates['true_neighbor_coverage']=all(not r['Lost'] for r in rows if r['Cohort']=='new-validation' and r['Name'] in names[:4])
    adverse=[r for r in rows if r['Lost'] or r['AfterExtra']>r['BeforeExtra'] or r['BeforeIndependent'] is not None and r['AfterIndependent'] is not None and r['AfterIndependent']>r['BeforeIndependent']+1e-12]
    summary=dict(Commit=report['Commit'],Source=str(path),SourceSha256=hashlib.sha256(path.read_bytes()).hexdigest(),PriorReportSha256=report['PriorReportSha256'],SourceHashes=report['SourceHashes'],
        Cases=len(cases),UniqueInputs=len(hashes),KnownReplayed=371,AuditedErrors=errors,AuditedGuardErrors=guard_errors,FailureCount=len(failures),DecisionCounts=dict(collections.Counter(d['Status'] for d in decisions)),
        Groups=groups,Gates=gates,ReadyForIntegration=all(gates.values()),ElapsedSeconds=report['ElapsedSeconds'])
    for name,data in [('summary.json',summary),('decisions.json',decisions),('adverse-cases.json',adverse),('failures.json',failures),('case-scores.json',rows)]:
        path.with_name(name).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:v for k,v in summary.items() if k not in ['Groups','Gates','SourceHashes']},ensure_ascii=False,indent=2))
    print('Failed gates:',[k for k,v in gates.items() if not v])


if __name__=='__main__': summarize(Path(sys.argv[1]))
