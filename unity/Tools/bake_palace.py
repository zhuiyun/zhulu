"""Bake the raw Blender base packet once after export, before q_world.py.
Run python bake_palace.py <raw CampaignModel_base.bytes> on Linux with g++ and NumPy.
No secondary texture or Android runtime shadow pass is required.
"""
import ctypes as ct
import sys
import tempfile
import subprocess
from pathlib import Path
import numpy as np
import q_world as q


def bake(source):
    old=q.ROOT
    q.ROOT=source.parent
    try:
        (key,v,f),=q.read('base')
    finally:
        q.ROOT=old
    assert key=='base' and source.name=='CampaignModel_base.bytes'
    v=v.copy()
    xyz=v['p']
    normals=v['n']
    center=(xyz.max(0)+xyz.min(0))/2
    light=np.zeros(len(v))
    total=light.copy()
    with tempfile.TemporaryDirectory() as d:
        lib=d+'/depth.so'
        subprocess.run(['g++','-O3','-shared','-fPIC',str(Path(__file__).with_name('bake_depth.cpp')),'-o',lib],check=True)
        render=ct.CDLL(lib).render
        render.restype=None
        w=1024
        for j in range(32):
            y=(j+.5)/32
            a=j*2.39996323
            sun=np.array([np.cos(a)*np.sqrt(1-y*y),y,np.sin(a)*np.sqrt(1-y*y)])
            right=np.array([-np.sin(a),0,np.cos(a)])
            basis=np.stack([right,np.cross(sun,right),sun],axis=1)
            points=np.zeros((len(v),6),'f')
            points[:,:3]=(xyz-center)@basis
            points[:,:2]=points[:,:2]*30+w/2
            buf=np.full((w,w,4),-100,'f')
            render(ct.c_void_p(points.ctypes.data),ct.c_void_p(f.ctypes.data),f.size//3,
                   ct.c_void_p(buf.ctypes.data),w,w)
            px,py=np.rint(points[:,:2]).astype(int).T
            gap=buf[py,px,0]-points[:,2]
            weight=np.maximum(normals@sun,0)+.07
            light+=weight*np.clip((gap-.052)*9,0,1)*np.clip(1-gap/8,0,1)
            total+=weight
    rgb=v['c'][:,:3].astype(float)
    r,g,b=rgb.T
    gold=(r>125)&(g>.54*r)&(b<.57*g)&(xyz[:,1]>4)
    stone=(np.ptp(rgb,axis=1)<48)&(r>=b)&(r>65)
    roof=(b>=r+8)&(b>60)&(xyz[:,1]>4)
    stone |= (np.ptp(rgb,axis=1)<48)&(r>55)&(xyz[:,1]<=4)&(b>r)
    red=(r>90)&(g<.49*r)
    rgb[gold]*=[1.36,1.24,.81]
    rgb[stone]=rgb[stone]*[.90,.85,.89]+[63,43,38]
    rgb[roof]*=[.84,1.13,1.24]
    rgb[red]*=[1.29,1.09,1.04]
    v['c'][:,:3]=np.clip(rgb*(1-.49*light/total)[:,None],0,255)
    q.write('base',{key:(v,f)})


if __name__=='__main__':
    bake(Path(sys.argv[1]))
