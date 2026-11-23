"""Audit and score the frozen VF cohort; independent assignment and complex-response arithmetic."""
import collections
import hashlib
import json
import math
from pathlib import Path
import sys
from summarize_repeatability import audit_score, stats


def error(band, selected, residues, upper, lower):
    poles = {p['Key']: complex(-p['DampingRatio'] * 2 * math.pi * p['FrequencyHz'],
                              2 * math.pi * p['FrequencyHz'] * math.sqrt(1 - p['DampingRatio'] ** 2)) for p in selected}
    scale = max(abs(complex(s['Real'], s['Imaginary'])) for s in band)
    residual, energy = [], []
    for row in band:
        w = 2 * math.pi * row['Hz']; s = complex(0, w)
        h = complex(row['Real'], row['Imaginary'])
        fitted = complex(upper - lower / (w * w), 0)
        for r in residues:
            p = poles[r['PoleKey']]; c = complex(r['Real'], r['Imaginary'])
            fitted += c / (s - p) + c.conjugate() / (s - p.conjugate())
        residual.append(abs((h - fitted) / scale) ** 2); energy.append(abs(h / scale) ** 2)
    return math.sqrt(math.fsum(residual) / math.fsum(energy))


def vf_error(band, weights, step):
    scale = max(abs(complex(r['Real'], r['Imaginary'])) for r in band)
    residual, energy = [], []
    for row, weight in zip(band, weights, strict=True):
        h = complex(row['Real'], row['Imaginary']) / scale; s = complex(0, row['Hz'] / 400)
        c = step['ResidueCoefficients']; fitted = complex(c[-1], 0); j = 0
        for re, im in zip(step['Real'], step['Imaginary'], strict=True):
            p = complex(re, im)
            if im == 0:
                fitted += c[j] / (s - p); j += 1
            else:
                r = complex(c[j], c[j+1]); fitted += r/(s-p) + r.conjugate()/(s-p.conjugate()); j += 2
        assert j == len(c)-1
        residual.append(abs(weight*(h-fitted))**2); energy.append(abs(weight*h)**2)
    return math.sqrt(math.fsum(residual)/math.fsum(energy))


def select(case, method, policy):
    return next(p for m in case['Methods'] if m['Method'] == method for p in m['Selections'] if p['Policy'] == policy)


def aggregate(cases, method, policy):
    totals = collections.Counter(Cases=len(cases)); errors = []
    for c in cases:
        p = select(c, method, policy); s = p['Score']['Selection']; matched = {m['TruthIndex'] for m in s['Matches']}
        totals.update(TruthOpportunities=len(c['Truth']), Selected=len(p['Selected']), Matched=len(matched), Missed=s['Missed'], Extra=s['Extra'],
                      WeakOpportunities=len(c['Weak']), WeakMissed=sum(i not in matched for i in c['Weak']), ControlExtras=s['Extra'] if not c['Truth'] else 0,
                      NoSelection=int(not p['Selected']), AmbiguousRecords=int(bool(p['Score']['AmbiguousTruthIndices'])), Failures=len(p['Failures'])+len(c['Failures']))
        for stage in p['Stages']:
            for key in ('Generated','Stable','Recommended'):
                totals[key] += int(stage[key])
        if p['IndependentError'] is not None: errors.append(p['IndependentError'])
    return dict(totals, IndependentError=stats(errors))


def compare(cases, method, policy):
    freq = [[], []]; damping = [[], []]; independent = [[], []]; same = [[], []]
    gained = lost = ambiguous = 0; adverse = []
    for c in cases:
        a, b = select(c,'production',policy), select(c,method,policy)
        am = {m['TruthIndex']:m for m in a['Score']['Selection']['Matches']}; bm = {m['TruthIndex']:m for m in b['Score']['Selection']['Matches']}
        gained += len(bm.keys()-am.keys()); lost += len(am.keys()-bm.keys())
        reasons=[]
        if am.keys()-bm.keys(): reasons.append('lost truth')
        if b['Score']['Selection']['Extra'] > a['Score']['Selection']['Extra']: reasons.append('more extras')
        ambiguities=set(a['Score']['AmbiguousTruthIndices'])|set(b['Score']['AmbiguousTruthIndices'])
        for i in am.keys() & bm.keys():
            if i in ambiguities: ambiguous += 1; continue
            for key, arr in [('FrequencyRelativeError',freq),('DampingRelativeError',damping)]:
                arr[0].append(abs(am[i][key])); arr[1].append(abs(bm[i][key]))
                if abs(bm[i][key]) > abs(am[i][key])+1e-12: reasons.append(key+' worsened')
        if a['IndependentError'] is not None and b['IndependentError'] is not None:
            independent[0].append(a['IndependentError']); independent[1].append(b['IndependentError'])
            if am.keys()==bm.keys() and a['Score']['Selection']['Extra']==b['Score']['Selection']['Extra']==0:
                same[0].append(a['IndependentError']); same[1].append(b['IndependentError'])
            if b['IndependentError'] > a['IndependentError']+1e-12: reasons.append('independent error worsened')
        if reasons: adverse.append(dict(Cohort=c['Cohort'],Name=c['Name'],Domain=c['Domain'],Seed=c['Seed'],Noise=c['Noise'],Policy=policy,Method=method,
            Reasons=sorted(set(reasons)),Lost=sorted(am.keys()-bm.keys()),Gained=sorted(bm.keys()-am.keys()),
            Before=a['Score']['Selection'],After=b['Score']['Selection'],BeforeIndependent=a['IndependentError'],AfterIndependent=b['IndependentError']))
    def pair(arr):
        return dict(Before=stats(arr[0]),After=stats(arr[1]),Improved=sum(b<a-1e-12 for a,b in zip(*arr)),Worsened=sum(b>a+1e-12 for a,b in zip(*arr)))
    return dict(Gained=gained,Lost=lost,AmbiguousCommonExcluded=ambiguous,Frequency=pair(freq),Damping=pair(damping),Independent=pair(independent),SameCoverageIndependent=pair(same)), adverse


def summarize(path):
    report=json.loads(path.read_text(encoding='utf-8')); cases=report['Cases']; assert len(cases)==report['ExpectedCases']==371
    assert collections.Counter(c['Cohort'] for c in cases)=={'repeat-regression':240,'new-validation':128,'prior-adverse':3}
    assert sum(c['PriorBaselineVerified'] is True for c in cases)==240
    hashes=[c[k] for c in cases for k in ('TrainingHash','IndependentHash') if c[k]]
    assert len(hashes)==len(set(hashes))==report['UniqueNumericalInputs']
    expected={(name,noise,domain,seed+10000*i+1000*ni+500*di) for i,name in enumerate(['vf-close-three','vf-weak-low','vf-weak-high','vf-separated','vf-edge-broad','vf-six','vf-noise','vf-coherent'])
              for ni,noise in enumerate([.001,.004]) for seed in [740011,740051,740083,740117] for di,domain in enumerate(['covariance','time-h1'])}
    assert {(c['Name'],c['Noise'],c['Domain'],c['Seed']) for c in cases if c['Cohort']=='new-validation'}==expected
    failures=[]; rank_events=[]; flips=0; audited_errors=audited_vf=0
    for c in cases:
        assert c['IndependentSeed']==c['Seed']+1000000
        assert [m['Method'] for m in c['Methods']]==['production','iterated-sk','vector-fit']
        def fail(where, message): failures.append(dict(Cohort=c['Cohort'],Name=c['Name'],Domain=c['Domain'],Seed=c['Seed'],Where=where,Message=message))
        for e in c['Failures']: fail('input',e)
        for m in c['Methods']:
            for e in m['Failures']: fail(m['Method'],e)
            for o in m['Orders']:
                if o['Failure']: fail(m['Method']+' order '+str(o['Order']),o['Failure'])
            if m['IteratedTrace']:
                for o in m['IteratedTrace']:
                    for step in o['Steps']:
                        if step['Failure']: fail('iterated-sk iteration',step['Failure'])
            if m['VectorTrace']:
                for o in m['VectorTrace']:
                    if o['Failure']: fail('vector-fit iteration',o['Failure'])
                    else:
                        assert len(o['Steps'])==9
                        assert o['BestIteration']==min(o['Steps'],key=lambda s:s['Error'])['Iteration']
                        best=o['Steps'][o['BestIteration']]
                        independent_score=vf_error(c['TrainingBand'],c['Weights']['RowWeights'],best)
                        assert math.isclose(independent_score,best['Error'],rel_tol=1e-7,abs_tol=1e-12),(c['Name'],o['Order'],independent_score,best['Error'])
                        audited_vf+=1
                    for s in o['Steps']:
                        flips+=s['FlippedPoles']
                        if s['ResidueRank']<o['Order']+1 or s['Iteration']>0 and s['RelocationRank']<2*o['Order']+1:
                            rank_events.append(dict(Cohort=c['Cohort'],Name=c['Name'],Seed=c['Seed'],Domain=c['Domain'],Order=o['Order'],Iteration=s['Iteration'],RelocationRank=s['RelocationRank'],ResidueRank=s['ResidueRank']))
            for p in m['Selections']:
                audit_score(c['Truth'],p['Selected'],p['Score'])
                for e in p['Failures']: fail(m['Method']+'/'+p['Policy'],e)
                evidence={e['Key']:e for e in p['Evidence']}; poles=[v for o in m['Orders'] for v in o['Poles']]
                for s in p['Stages']:
                    truth=c['Truth'][s['TruthIndex']]; near=[v for v in poles if abs(v['FrequencyHz']/truth['FrequencyHz']-1)<=.01]
                    assert s['Generated']==bool(near) and s['Stable']==any(v['Consecutive']>=2 for v in near)
                    assert s['Recommended']==any(evidence[str(v['Order'])+':'+str(v['Index'])]['Status']=='Recommended' for v in near)
                    assert s['Selected']==any(x['TruthIndex']==s['TruthIndex'] for x in p['Score']['Selection']['Matches'])
                for band,key in [('TrainingBand','TrainingError'),('IndependentBand','IndependentError')]:
                    if p[key] is not None:
                        computed=error(c[band],p['Selected'],p['Residues'],p['UpperResidual'],p['LowerResidual'])
                        assert math.isclose(computed,p[key],rel_tol=1e-8,abs_tol=1e-12),(c['Name'],m['Method'],key,computed,p[key])
                        audited_errors+=1
    for name,sha in report['SourceHashes'].items(): assert hashlib.sha256(Path(name).read_bytes()).hexdigest().upper()==sha
    groups=[]; comparisons=[]; adverse=[]
    scopes={'all':cases}
    for cohort in ['repeat-regression','new-validation','prior-adverse']: scopes[cohort]=[c for c in cases if c['Cohort']==cohort]
    for c in cases: scopes.setdefault(c['Cohort']+'/'+c['Name']+'/'+c['Domain'],[]).append(c)
    for scope,items in scopes.items():
        for policy in ['whole-error','h1-noise']:
            for method in ['production','iterated-sk','vector-fit']:
                groups.append(dict(Scope=scope,Method=method,Policy=policy,**aggregate(items,method,policy)))
            for method in ['iterated-sk','vector-fit']:
                comparison,bad=compare(items,method,policy); comparisons.append(dict(Scope=scope,Method=method,Policy=policy,**comparison))
                if scope=='all': adverse.extend(bad)
    g=lambda scope,method,policy:next(r for r in groups if (r['Scope'],r['Method'],r['Policy'])==(scope,method,policy))
    cmp=lambda scope,policy:next(r for r in comparisons if (r['Scope'],r['Method'],r['Policy'])==(scope,'vector-fit',policy))
    gate={}
    gate['all_records_available']=len(hashes)==742
    gate['no_new_numerical_failure']=not any(f['Where']=='input' or f['Where'].startswith('vector-fit') for f in failures)
    gate['primary_new_misses_decrease']=g('new-validation','vector-fit','whole-error')['Missed']<g('new-validation','production','whole-error')['Missed']
    for p in ['whole-error','h1-noise']:
        a,b=g('new-validation','production',p),g('new-validation','vector-fit',p)
        gate[p+'_extras_nonincrease']=b['Extra']<=a['Extra']; gate[p+'_controls_nonincrease']=b['ControlExtras']<=a['ControlExtras']
        gate[p+'_weak_misses_nonincrease']=all(g('new-validation/'+name+'/'+domain,'vector-fit',p)['WeakMissed']<=g('new-validation/'+name+'/'+domain,'production',p)['WeakMissed'] for name in ['vf-weak-low','vf-weak-high'] for domain in ['covariance','time-h1'])
        comparison=cmp('new-validation',p)
        for key in ['Frequency','Damping','Independent','SameCoverageIndependent']:
            before,after=comparison[key]['Before'],comparison[key]['After']
            gate[p+'_'+key+'_nonincrease']=before['Count']>0 and after['Mean']<=before['Mean']+1e-12
        gate[p+'_regression_no_losses']=cmp('repeat-regression',p)['Lost']==0 and g('repeat-regression','vector-fit',p)['Extra']<=g('repeat-regression','production',p)['Extra']
        gate[p+'_prior_adverse_no_losses']=cmp('prior-adverse',p)['Lost']==0 and g('prior-adverse','vector-fit',p)['Extra']<=g('prior-adverse','production',p)['Extra']
    summary=dict(Commit=report['Commit'],Source=str(path),SourceSha256=hashlib.sha256(path.read_bytes()).hexdigest(),Cases=len(cases),UniqueNumericalInputs=len(hashes),PriorCasesReproduced=240,
                 AuditedReconstructionErrors=audited_errors,AuditedVfScores=audited_vf,SourceHashes=report['SourceHashes'],Groups=groups,Comparisons=comparisons,
                 Gates=gate,ReadyForIntegration=all(gate.values()),FailureCount=len(failures),RankDeficientSteps=len(rank_events),FlippedPoles=flips,ElapsedSeconds=report['ElapsedSeconds'])
    for name,value in [('summary.json',summary),('failures.json',failures),('rank-events.json',rank_events),('adverse-cases.json',adverse)]:
        path.with_name(name).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')
    print(json.dumps({k:v for k,v in summary.items() if k not in ['Groups','Comparisons','SourceHashes']},ensure_ascii=False,indent=2))


if __name__=='__main__':
    summarize(Path(sys.argv[1]))
