"""对照局的逐种子终点和在五分钟快照中出现过的欠发记录。"""
import sys
import statistics as st
from collections import defaultdict
from pathlib import Path
from summarize import DATA,GROUPS,load,csvout

def records(folder,versions):
    for group,(seeds,horizon) in GROUPS.items():
        for variant in versions:
            name=group+variant
            if not (folder/(name+'.csv')).exists():continue
            last=defaultdict(list)
            episodes=defaultdict(set)
            restored=defaultdict(set)
            streak=defaultdict(int)
            longest=defaultdict(int)
            for r in load(folder/(name+'.csv')):
                a,s=r['side'],r['seed']
                if a>=72 or r['minor']:continue
                if r['t']==horizon:last[s].append(r)
                if r['carry']>=100 or r['payDebt']>=100:
                    episodes[s].add(a)
                    streak[s,a]+=1
                    longest[s]=max(longest[s],streak[s,a])
                else:
                    if streak[s,a]:restored[s].add(a)
                    streak[s,a]=0
            for s in seeds:
                rows=last[s]
                assert rows,(name,s)
                def m(k):return st.median(r[k] for r in rows)
                yield dict(group=name,seed=s,t=horizon,alive=len(rows),leaderSites=max(r['sites'] for r in rows),leaderTroops=max(r['troops'] for r in rows),sites=m('sites'),troops=m('troops'),food=m('food'),coins=m('coins'),everDebt=len(episodes[s]),laterClear=len(restored[s]),maxRunSamples=longest[s])

if __name__=='__main__':
    folder=Path(sys.argv[1]) if len(sys.argv)>1 else DATA
    versions=['base','rts']
    rr=list(records(folder,versions))
    csvout(rr,folder/'by-seed.csv')
    for name in dict.fromkeys(r['group'] for r in rr):
        rows=[r for r in rr if r['group']==name]
        print(name,'debt',sum(r['everDebt'] for r in rows),'laterClear',sum(r['laterClear'] for r in rows),'maxRun',max(r['maxRunSamples'] for r in rows),'max-sites',[r['leaderSites'] for r in rows])
