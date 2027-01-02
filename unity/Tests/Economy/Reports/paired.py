"""Paired, independent holdout measurements. Requires only Python 3.9+."""
from pathlib import Path
from collections import defaultdict
from statistics import median
import sys
from summarize import DATA,load,csvout

SEEDS=[19,73,614,995,1039,1729,2048,4093,6007,8765,10007,65535]
TIMES=(14400,28800,86400)
def reserve(r):
    return r['food']>=200 and r['coins']>=120 and max(r['carry'],r['payDebt'])<100

def endpoint(seed,t,variant,tracked,events):
    lines=[v for (s,seat),v in tracked.items() if s==seed and v[-1]['t']==t]
    last=[v[-1] for v in lines]
    transitions=[[b['sites']-a['sites'] for a,b in zip(v,v[1:])] for v in lines]
    assert all(len(k)==12 for k in transitions)
    count=lambda f:sum(f(r) for r in last)
    holdings=sorted([r['sites'] for r in last],reverse=True)
    return dict(seed=seed,group=variant,t=t,alive=len(last),
        top=holdings[0],top3pct=round(100*sum(holdings[:3])/sum(holdings),3),maxArmy=max(r['troops']for r in last),
        pikeReserve=count(reserve),underfunded=count(lambda r:max(r['carry'],r['payDebt'])>=100),
        nonnegative=count(lambda r:r['inFood']>=r['outFood'] and r['inCoin']>=r['outCoin']) if variant=='rts' else '',
        both=sum(min(m)<0<max(m)for m in transitions),flat=sum(not any(m)for m in transitions),
        zeroNetWithChanges=sum(any(m) and sum(m)==0 for m in transitions),
        absChange=median(sum(map(abs,m))for m in transitions),
        everArrears=len(events[seed]))

def audit(folder,tag,seeds=SEEDS):
    files=['verifybase'] if tag=='base' else ['verifyrts1','verifyrts2']
    history={t:defaultdict(list) for t in TIMES}
    events={t:defaultdict(set) for t in TIMES}
    seen=defaultdict(set)
    live=defaultdict(set)
    for name in files:
        for r in load(folder/(name+'.csv')):
            s,t,seat=r['seed'],r['t'],r['side']
            if s not in seeds or seat>=72 or r['minor']: continue
            assert seat not in live[s,t]
            live[s,t].add(seat)
            seen[s].add(t)
            for end in TIMES:
                if t<=end and max(r['carry'],r['payDebt'])>=100:
                    events[end][s].add(seat)
                if end-3600<=t<=end:
                    history[end][s,seat].append(r)
    for s in seeds:
        assert seen[s]==set(range(0,86401,300)),(s,len(seen[s]))
        assert len(live[s,0])==72
        for t in range(300,86401,300):
            assert live[s,t]<=live[s,t-300],('seat revived',s,t,live[s,t]-live[s,t-300])
    return [endpoint(s,t,tag,history[t],events[t]) for t in TIMES for s in seeds]

def report(folder,seeds=SEEDS,destination=None):
    destination = destination or folder
    records=audit(folder,'base',seeds)+audit(folder,'rts',seeds)
    rows=[]
    for t in TIMES:
        group={name:[x for x in records if x['group']==name and x['t']==t]for name in ('base','rts')}
        for name,points in group.items():
            m=lambda k:median(p[k] for p in points)
            total=lambda k:sum(p[k] for p in points)
            row=dict(group=name,t=t,seeds=len(seeds),alive=total('alive'),leader=m('top'),top3pct=m('top3pct'),mostTroops=m('maxArmy'),
                reserve=total('pikeReserve'),both=total('both'),flat=total('flat'),churn=total('zeroNetWithChanges'),changes=m('absChange'),
                nonnegative=total('nonnegative') if name=='rts' else '',everDebt=total('everArrears'),endDebt=total('underfunded'))
            rows.append(row)
        for k in ['top','maxArmy','alive','top3pct']:
            delta=[a[k]-b[k] for a,b in zip(group['rts'],group['base'])]
            print(t,k,'lower',sum(d<0 for d in delta),'equal',delta.count(0),'median change',median(delta))
    csvout(records,destination/'verify-per-seed.csv')
    csvout(rows,destination/'verify-summary.csv')

if __name__=='__main__':
    report(Path(sys.argv[1]) if len(sys.argv)>1 else DATA)
