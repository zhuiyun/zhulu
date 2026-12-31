"""Summarize a pair of campaign exports with only Python's standard library."""
import collections
import csv
import statistics as stats
import sys
from pathlib import Path

DATA = Path(__file__).resolve().parent / 'data'
GROUPS = {'': (list(range(12)),14400), 'long': ([2718,2026,777],28800), 'day': ([4242,12345,314159],86400)}
def load(p):
    with p.open(encoding='utf-8-sig',newline='') as handle:
        for r in csv.DictReader(handle):
            yield {k:int(v) for k,v in r.items()}
def summarize(path,seeds,limit):
    group=collections.defaultdict(lambda:collections.defaultdict(list))
    for r in load(path):
        assert r['t']<=limit and r['seed'] in seeds
        if r['side']>=72 or r['minor']:
            continue
        group[r['t']][r['seed']].append(r)
    assert set(group) == set(range(0,limit+1,300)), path
    for t,byseed in sorted(group.items()):
        assert set(byseed)==set(seeds)
        for s,rows in byseed.items():
            assert len(rows)==len({r['side'] for r in rows}) and (t>0 or len(rows)==72)
        allrows=[r for rows in byseed.values() for r in rows]
        per=lambda k:[r[k] for r in allrows]
        maxima=lambda k:[max(r[k] for r in rs) for rs in byseed.values()]
        yield dict(group=path.stem,t=t,runs=len(seeds),survivors=len(allrows),
            activeMean=round(len(allrows)/len(seeds),3),
            sites=stats.median(per('sites')),leaderSites=stats.median(maxima('sites')),maxSites=max(per('sites')),
            tier=stats.median(per('tier')),workers=stats.median(per('workers')),troops=stats.median(per('troops')),
            leaderTroops=stats.median(maxima('troops')),maxTroops=max(per('troops')),
            food=stats.median(per('food')),coins=stats.median(per('coins')),
            foodDebt=sum(n>=100 for n in per('carry')),payDebt=sum(n>=100 for n in per('payDebt')),
            stress=sum(r['carry']>=100 or r['payDebt']>=100 for r in allrows),
            excess=sum(n>0 for n in per('excess')),isolatedSides=sum(n>0 for n in per('isolated')),
            under45=sum(per('lowLoyalty')),bought=sum(r.get('bought',0) for r in allrows),
            sold=sum(r.get('sold',0) for r in allrows))

def reports(folder,partial=False):
    rec=[]
    for key, (seeds,limit) in GROUPS.items():
        if partial and key=='day':continue
        for variant in ['base','rts']:
            rec += list(summarize(folder/(key+variant+'.csv'),seeds,limit))
    return rec

def csvout(r,fn):
    with fn.open('w',encoding='utf-8',newline='') as file:
        w=csv.DictWriter(file,fieldnames=r[0].keys(),lineterminator='\n')
        w.writeheader()
        w.writerows(r)
def scales(folder):
    by=collections.defaultdict(list)
    for r in load(folder/'scale.csv'):
        if 0<=r['seed']<12:
            by[r['sites'],r['investment']].append(r)
    for (n,m),rs in sorted(by.items()):
        assert len(rs)==12
        pos=sum(r['foodNetCents']>=0 and r['coinNetCents']>=0 for r in rs)
        med=lambda k:stats.median(r[k] for r in rs)
        yield dict(sites=n,investment=m,passBoth=pos,total=len(rs),grainMedian=round(med('foodNetCents')/100,3),cashMedian=round(med('coinNetCents')/100,3),
                   minCash=round(min(r['coinNetCents'] for r in rs)/100,2),maxCash=round(max(r['coinNetCents'] for r in rs)/100,2))
def flagcheck(folder):
    orig=list(r for r in load(folder/'longbase.csv') if r['seed']==2718 and r['t']<=7200)
    alt=list(load(folder/'off.csv'))
    assert len(orig)==len(alt)
    for x,y in zip(orig,alt):
        assert all(x.get(k,0)==y.get(k,0) for k in x.keys()|y.keys()),(x,y)
    return len(alt)
if __name__=='__main__':
    folder=Path(sys.argv[1]) if len(sys.argv)>1 else DATA
    rec=reports(folder,'--partial' in sys.argv)
    csvout(rec,folder/'summary.csv')
    csvout(list(scales(folder)),folder/'scale-summary.csv')
    print('Flag-off match',flagcheck(folder),'rows')
    print('Group   minutes  alive   sites  topSites tier   troops  topTroops   food    cash   stressed   overbudget  lots bought')
    for r in rec:
        if r['t'] not in [0,900,3600,7200,14400,28800,43200,86400]:continue
        if r['t']<14400 and r['group'] not in ['base','rts']:continue
        print('%-8s%5d'% (r['group'],r['t']//60),*(str(r[k]).rjust(7) for k in ['survivors','sites','leaderSites','tier','troops','leaderTroops','food','coins','stress','excess','bought']))
