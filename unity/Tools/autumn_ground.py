"""Bake from an ungraded CampaignGround4 export directory, never the destination."""
from pathlib import Path
import sys
import numpy as np
from q_world import ROOT

def palette(x,y):
    wave=np.sin(x*.027+y*.012)+.72*np.cos(y*.039-x*.011)+.41*np.sin(x*.092+y*.063)
    t=np.clip(.48+wave*.36,0,1)[...,None]
    return (1-t)*[157,161,109]+t*[227,185,116]

def bake(source):
    assert source.resolve()!=ROOT.resolve()
    for i in range(16):
        name=f'CampaignGround4_{i}.bytes'
        p=np.fromfile(source/name,'u1').reshape(161,241,3).astype(float)
        y,x=np.indices(p.shape[:2])
        target=palette((x+240*(i%4))*2.5,(y+160*(i//4))*2.5)
        green=np.clip((p[:,:,1]-p[:,:,2]-5)/33,0,1)*np.clip((p[:,:,1]-p[:,:,0]+28)/32,0,1)
        target+=(p[:,:,1:2]-151)*.76
        out=p+(target-p)*green[:,:,None]*.91
        (ROOT/name).write_bytes(np.clip(out,0,255).astype('u1').tobytes())

if __name__=='__main__':
    bake(Path(sys.argv[1]))
