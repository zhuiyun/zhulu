"""Measure consolidation and sampled changes in holding counts in the last simulated hour."""
import sys
from collections import defaultdict
from statistics import median
from pathlib import Path
from summarize import load, GROUPS, csvout, DATA

def audit(folder):
    for group,(seeds,end) in GROUPS.items():
        for label in ['base','rts']:
            kind=group+label
            active=defaultdict(list)
            for row in load(folder/(kind+'.csv')):
                if row['t']<end-3600 or row['minor'] or row['side']>=72: continue
                active[row['seed'],row['side']].append(row)
            rows=[tr for tr in active.values() if tr[-1]['t']==end]
            assert all([r['t'] for r in tr]==list(range(end-3600,end+1,300)) for tr in rows)
            size=[[v['sites'] for v in tr] for tr in rows]
            moves=[[y-x for x,y in zip(tr,tr[1:])] for tr in size]
            last=[tr[-1] for tr in rows]
            levels=[any(x>0 for x in m) and any(x<0 for x in m) for m in moves]
            result=dict(group=kind,active=len(last),flat=sum(not any(m) for m in moves),
                        gainAndLoss=sum(levels),netPositive=sum(sum(m)>0 for m in moves),
                        netNegative=sum(sum(m)<0 for m in moves),
                        medianAbsChange=median(sum(map(abs,m)) for m in moves),
                        medianNetChange=median(sum(m) for m in moves),
                        medianStepsChanged=median(sum(x!=0 for x in m) for m in moves),
                        hubs=sum(r['boroughLv']>0 for r in last))
            for name,fn in [
                ('cashFlowOK',lambda r:r['inFood']>=r['outFood'] and r['inCoin']>=r['outCoin']),
                ('allLinked',lambda r:r['isolated']==0),
                ('stillSettling',lambda r:r['unsettled']>0),
                ('operatingOverBudget',lambda r:r['excess']>0),
                ('wealthNow',lambda r:r['food']>=3000 and r['coins']>=1200 and r['carry']<100 and r['payDebt']<100),
                ('pikeReserve',lambda r:r['food']>=200 and r['coins']>=120 and r['carry']<100 and r['payDebt']<100)
            ]:result[name]=sum(fn(r) for r in last) if label=='rts' else ''
            yield result

if __name__=='__main__':
    folder=Path(sys.argv[1]) if len(sys.argv)>1 else DATA
    csvout(list(audit(folder)),folder/'pressure.csv')
