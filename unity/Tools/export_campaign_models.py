"""Blender 4.3: blender -b Zhulu-Capital.blend -t 4 --python-exit-code 1 -P unity/Tools/export_campaign_models.py
One mesh per shared prototype, transform lists per tile. Only the simulation
can place the player's city, workers, troops and deposits.
"""
from collections import defaultdict
import gzip
import io
import math
from pathlib import Path
import struct
import sys
import bpy
import numpy as np
sys.path.insert(0,str(Path(__file__).resolve().parent))
from export_campaign_land import write
from campaign_lod import TREES, RIDGES, BLOCKS, unpack, reduce_tree, reduce_shell, tree, rock, field
from empire_land import sample,layout

scene=bpy.context.scene
def name(s):
    raw=s.encode('ascii')
    return struct.pack('B',len(raw))+raw

def packet(tag,payload):
    write(tag,gzip.compress(payload,compresslevel=6,mtime=0))

def mesh_data(v,f,c,smooth=False):
    # Unity's atlas uses (x, altitude, north). Reverse winding once.
    v=v[:,[0,2,1]].astype('f')
    f=f[:,[0,2,1]]
    a,b,t=v[f[:,0]],v[f[:,1]],v[f[:,2]]
    normal=np.cross(b-a,t-a)
    length=np.linalg.norm(normal,axis=1)
    good=length>1.e-10
    f=f[good];c=c[good]
    ns=normal[good]/length[good,None]
    n=np.repeat(ns,3,axis=0)
    if smooth:
        sums=np.zeros_like(v)
        np.add.at(sums,f.ravel(),n)
        avg=sums[f.ravel()]
        avg/=np.maximum(np.linalg.norm(avg,axis=1,keepdims=True),1e-6)
        n+=np.where(((n*avg).sum(1)>.51)[:,None],(avg-n)*.58,0)
        n/=np.linalg.norm(n,axis=1,keepdims=True)
    # Weld only equal colour/normal corners. Store an upload-ready 28 byte vertex.
    raw=np.empty((f.size,7),'<f4')
    raw[:,:3]=v[f.ravel()]
    raw[:,3:6]=np.rint(n*2048)/2048.
    paint=raw.view('u1').reshape(-1,28)
    paint[:,24:27]=np.repeat(c,3,axis=0)
    paint[:,27]=255
    unique,indices=np.unique(raw.view('V28').ravel(),return_inverse=True)
    assert 0<len(unique)<=1000000 and 0<f.size<=1100000 and np.isfinite(raw[:,:6]).all()
    return struct.pack('<II',len(unique),f.size)+unique.tobytes()+indices.astype('<u4').tobytes()

def bundle(group,items):
    data=bytearray(struct.pack('<4sH',b'ZCM1',len(items)))
    for k,(v,f,c) in sorted(items.items()):
        data+=name(k)+mesh_data(v,f,c,group=='Ridges')
    packet('CampaignModel_'+group,data)

def assembly(parts,avenue=False):
    v=[];f=[];c=[];offset=0
    for o in sorted(parts,key=lambda o:o.name):
        p,q,s=unpack(o.data)
        mat=np.array(o.matrix_world)
        p=p@mat[:3,:3].T+mat[:3,3]
        if avenue:
            # Store the stone crown and gutter height relative to the earth.
            # Runtime fits the same paving and lamps to any legal south gate.
            for pt in p:
                x,y=pt[:2]
                if o.data.name=='AvenueLamps':
                    x=372+math.copysign(2.636,x-372)
                    y=-917.8 if y>-922 else -926.4
                pt[2]-=sample(grid,x/2,-y/2)
        else:p[:,2]-=grid[360,149]
        p[:,:2]-=(372,-900)
        v.append(p);f.append(q+offset);c.append(s)
        offset+=len(p)
    return np.vstack(v),np.vstack(f),np.vstack(c)

def vecs(m,k):
    buf=np.empty(len(m.vertices)*3,'f')
    if k=='co':m.vertices.foreach_get('co',buf)
    else:m.attributes[k].data.foreach_get('vector',buf)
    return buf.reshape(-1,3)

grid=np.zeros((641,961))
for i in range(16):
    x,y=i%4*240,i//4*160
    grid[y:y+161,x:x+241]=vecs(bpy.data.meshes[f'Terrain.{i:02}'],'co')[:,2].reshape(161,241)
assert abs(grid[360,149]-4.5703125)<.001
objects=[o for o in scene.objects if o.type=='MESH']
keep=[o for o in objects if o.data.name.startswith(('Capital.','Podium','Imperial','Rampart','Yard'))]
avenue=[o for o in objects if o.data.name.startswith('Avenue')]
print("Models",len(keep),len(avenue),flush=True)
bpy.context.view_layer.update()
assert len(keep)==23 and len(avenue)==3
groups=defaultdict(dict)
scatter=[defaultdict(list) for i in range(16)]
anchors=[[] for i in range(16)]
bridges=[]
def add(group,k,v,t):
    x,z,_,_,sx,sz,sy=v
    i=min(3,max(0,int(x//600)))+4*min(3,max(0,int(-z//400)))
    scatter[i][group,k].append((x,v[2],z,-math.degrees(v[3]),sx,sy,sz))
    if t is not None:anchors[i].append(t)

def collect():
    from campaign_decks import deck
    for o in objects:
        m=o.data;k=m.name
        if o.name.startswith('Patch.'):
            k=o['species']
            group='Canopy' if k in TREES else 'Ridges' if k in RIDGES+BLOCKS else 'Herbs'
            groups[group][k]=bpy.data.objects['Source.'+k].data
            a=vecs(m,'co');r=vecs(m,'Rotation');s=vecs(m,'Scale')
            for vals in np.column_stack([a,r[:,2],s]).tolist():add(group,k,vals,None)
        elif k.startswith('Rockdetail_') or k.startswith(('Bridge','ArchBridge')) or k in ('Junk','Sampan'):
            path=None
            if k.startswith('Rockdetail_'):
                k=k.split('_')[-1];group='Ridges'
            else:
                group='Bridges'
                if k.startswith(('Bridge','ArchBridge')):
                    path=deck(o)
                    assert 2<=len(path)<=512
                    bridges.append(k)
            groups[group][k]=m
            add(group,k,(*o.location,o.rotation_euler.z,*o.scale),path)
    assert len(bridges)==204
    for i,items in enumerate(scatter):
        payload=bytearray(struct.pack('<4sBHH',b'ZCP1',i,len(items),len(anchors[i])))
        for (group,k),transforms in sorted(items.items()):
            payload+=name(group)+name(k)+struct.pack('<I',len(transforms))
            payload+=np.array(transforms,'<f').tobytes()
        for arr in anchors[i]:
            payload+=struct.pack('<H',len(arr))+np.array(arr,'<f').reshape(-1,4).tobytes()
        packet(f'CampaignProps4_{i}',payload)
    print('Draw instances',sum(len(v) for tile in scatter for v in tile.values()),'bridges',len(bridges),flush=True)

def export():
    for group,models in groups.items():
        items={}
        for k,m in models.items():
            src=items[k]=unpack(m)
            if k in TREES:
                items[k+'Mid']=reduce_tree(*src,1480)
                v,f,c=tree(k,*src,TREES.index(k)+374)
            elif k in RIDGES+BLOCKS:
                items[k+'Mid']=reduce_shell(*src,1110 if k in RIDGES else 400)
                v,f,c=rock(k,*src)
            elif k.startswith('Field'):
                items[k+'Far']=field(k,*src)
                continue
            else:continue
            p=src[0]
            v=(v-v.min(axis=0))*np.ptp(p,axis=0)/np.ptp(v,axis=0)+p.min(axis=0)
            items[k+'Far']=(v,f,c)
        bundle(group,items)

if __name__=='__main__':
    if '--props-only' not in sys.argv:
        bundle('base',{'base':assembly(keep)})
        bundle('Avenue',{'Avenue':assembly(avenue,True)})
        bundle('Village',{'Village':unpack(bpy.data.meshes['Village'])})
    if '--city-only' not in sys.argv:
        collect()
        if '--props-only' not in sys.argv:export()
