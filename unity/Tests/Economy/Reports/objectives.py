"""Post-process recorded battles only. Never award money or alter a world state."""
import json,sys
from pathlib import Path
from summarize import DATA,csvout

def score(label,case,frames,begin=30,length=15,goal=3):
    line=[frames[i] for i in case['steps']]
    done,work,resets=0,0,0
    stamps=[]
    for t in range(begin,90):
        f=line[t]
        connected=f[2]==0 and f[6]==0
        if connected:
            work+=1
            if work>=length:
                done+=1
                stamps.append(t+1)
                work=0
        else:
            resets+=work>0
            work=0
    f=line[90]
    assert case['disrupted']==sum(z[6]==6 for z in line[:90])
    assert len(line)==91 and all(0<=z[6]<=6 for z in line)
    return dict(case=label,redOwner=f[0],homeGuard=f[1],recovery=f[20],keptHub=int(f[0]==0 and f[1]>0 and f[20]==8),
        allCut=case['disrupted'],loads=done,escorted=int(done>=goal),partial=work,interruptions=resets,
        completedAt=' '.join(map(str,stamps)),missingFood=round(case['missedF']/60,2),missingCoin=round(case['missedC']/60,2),
        defenceFood=f[12],defenceCoin=f[13],defenceSeconds=f[14],attackFood=f[15],attackCoin=f[16],attackSeconds=f[17],
        finalFreight=f[19],finalOverhead=f[18])

def scenarios(folder):
    data=json.loads((folder/'tactics.json').read_text(encoding='utf-8'))
    out=[score(k,c,data['frames']) for k,c in data['cases'].items()]
    tests={'3-1-0-0':(0,0),'3-1-1-12':(2,1),'3-1-1-13':(0,0),'3-1-3-13':(2,0),'3-1-2-13':(3,0),'3-1-2-0':(4,0),'272-1-0-0':(4,1)}
    assert len(out)==314
    assert all((r['loads'],r['keptHub'])==tests[r['case']] for r in out if r['case'] in tests)
    return out

if __name__=='__main__':
    folder=Path(sys.argv[1]) if len(sys.argv)>1 else DATA
    csvout(scenarios(folder),folder/'objectives.csv')
