"""Fit timber viaducts to the road landings of the Blender capital review scene.

blender -b capital/before-bridges.blend -t 1 --python-exit-code 1 \
    -P world/unity/Tools/capital_crossings.py -- capital/roads_checked.blend --checked
"""
import bpy
import sys
import math
from pathlib import Path
from math import hypot, dist, ceil, sin, cos, atan2
import numpy as np
sys.path.insert(0,str(Path(__file__).resolve().parent))
from empire_land import layout, read_tiles, read_roads, sample
from empire_roads import filter_paths
from capital_highways import trunk_routes
from natural_bridges import Mason, OAK, PLANK, TEAK, IRON

scene=bpy.context.scene
grid=np.empty((641,961))
for i in range(16):
    m=bpy.data.meshes[f'Terrain.{i:02}']
    coords=np.empty(len(m.vertices)*3,'f')
    m.vertices.foreach_get('co',coords)
    x,y=i%4*240,i//4*160
    grid[y:y+161,x:x+241]=coords[2::3].reshape(161,241)

def height(p):
    return sample(grid,p[0]*.5,p[1]*.5)

def mix(a,b,f):
    return (a[0]+(b[0]-a[0])*f,a[1]+(b[1]-a[1])*f)

def axis(a,b):
    d=max(dist(a,b),.000001)
    return (b[0]-a[0])/d,(b[1]-a[1])/d

def shift(p,q,d):
    return (p[0]+d*q[0],p[1]+d*q[1])

def rectangle(a,b,r):
    x,y=axis(a,b)
    return (mix(a,b,.5),(x,y),dist(a,b)/2,r)

def conflicts(box,other):
    # Four-axis separating-plane test for the oriented deck footprints.
    (x,y),(u,v),s,r=box
    (X,Y),(U,V),S,R=other
    if (x-X)**2+(y-Y)**2>(s+r+S+R)**2:return False
    for a,b in ((u,v),(-v,u),(U,V),(-V,U)):
        limit=s*abs(u*a+v*b)+r*abs(v*a-u*b)+S*abs(U*a+V*b)+R*abs(V*a-U*b)
        if abs((X-x)*a+(Y-y)*b)>limit+.09:return False
    return True

occupied=[]
for o in scene.objects:
    if o.type=='MESH' and o.data.name in ('ArchBridge','Bridge'):
        x,y,z=o.location
        t=-o.rotation_euler.z
        occupied.append(((x,-y),(cos(t),sin(t)),5*o.scale.x,1.45*o.scale.y))

collection=bpy.data.collections.new('驿路 · 溪桥与长栈')
scene.collection.children.link(collection)

# Reuse one linked timber bridge master. Its foot rings are extended, leaving
# the arches beneath the deck free for water and bank relief.
master=bpy.data.meshes['Bridge'].copy()
master.name='BridgeCreek'
for p in master.vertices:
    if p.co.z<-.565:p.co.z=-4.35
master.update()

def short(i,a,b,z,sz=1.,sy=1.49):
    box=rectangle(a,b,sy*1.45)
    if any(conflicts(box,t) for t in occupied):return False
    (x,y),(u,v),s,r=box
    o=bpy.data.objects.new(f'BridgeCreek_{i:03}',master)
    o.location=(x,-y,z)
    o.rotation_euler.z=-atan2(v,u)
    o.scale=(s/5,sy,sz)
    o['road']=i
    collection.objects.link(o)
    occupied.append(box)
    return True


def panels(key,v,f,c):
    m=bpy.data.meshes.new(key)
    m.from_pydata(v.tolist(),[],f.tolist())
    m.update()
    color=m.color_attributes.new(name='Albedo',type='BYTE_COLOR',domain='CORNER')
    rgba=np.ones((len(c),4),'f')
    rgba[:,:3]=c/255
    color.data.foreach_set('color_srgb',np.repeat(rgba,3,axis=0).ravel())
    m.color_attributes.active_color=color
    m.materials.append(master.materials[0])
    assert not m.validate() and len(m.vertices)<65536
    return m


def long_crossing(i,points):
    # Continuous offset-plank deck with bent-plan joints, timber transverse
    # bearers every 5–6 metres, paired piles extending below the true bed.
    m=Mason(3500+i)
    path=np.array(points,float)
    arc=np.r_[0,np.cumsum(np.linalg.norm(np.diff(path,axis=0),axis=1))]
    total=arc[-1]
    def locate(s):
        return (np.interp(s,arc,path[:,0]),np.interp(s,arc,path[:,1]))
    h0,h1=height(points[0])+.107,height(points[-1])+.107
    top=max(.98,h0,h1)
    def pos(s,w=0,z=0):
        x,y=locate(s)
        a,b=axis(locate(s-2.2),locate(s+2.2))
        crest=min(top,h0+s*.19,h1+(total-s)*.19)
        return x-w*b,-y-w*a,crest+z
    boxes=[]
    n=max(2,ceil(total/5.7))
    for j in range(n):
        box=rectangle(locate(total*j/n),locate(total*(j+1)/n),2.34)
        if any(conflicts(box,t) for t in occupied):return False
        boxes.append(box)
    count=ceil(total/.37)
    for j in range(count):
        a=j*total/count
        b=(j+1)*total/count
        # Each panel owns the shared cross section at the next bend.
        m.sweep([[pos(s,w,z) for w,z in [(2.16,-.142),(-2.16,-.142),(-2.16,0.),(2.16,0.)]]
                for s in (a,b-.008)],m.aged(PLANK))
    for j in range(n+1):
        s=j*total/n
        m.rod(pos(s,-2.22,-.25),pos(s,2.22,-.25),.215,TEAK,4,angle=math.pi/4)
        for sign in (-1,1):
            x,y,z=pos(s,sign*1.57,-.27)
            m.rod((x,y,min(z-.45,height((x,-y))-.4)),(x,y,z),.19,m.aged(OAK),9)
            if j<n:
                s1=(j+1)*total/n
                m.rod(pos(s,sign*1.57,-.178),pos(s1,sign*1.57,-.178),.176,TEAK,4,angle=math.pi/4)
    count=ceil(total/1.78)
    for j in range(count+1):
        s=j*total/count
        for sign in (-1,1):
            w=sign*1.978
            m.rod(pos(s,w,-.095),pos(s,w,.947),.125,m.aged(OAK),4,angle=math.pi/4)
            m.rod(pos(s,w,.824),pos(s,w,.885),.14,IRON,4,angle=math.pi/4)
            if j<count:
                t=(j+1)*total/count
                for off in (.308,.736):
                    m.rod(pos(s,w,off),pos(t,w,off),.082,m.aged(OAK),4,angle=math.pi/4)
    origin=pos(total*.5)
    m.xyz=np.array(m.xyz)-origin
    o=bpy.data.objects.new(f'BridgeTrestle_{i:03}',m.build(panels,f'BridgeTrestle_{i:03}'))
    o.location=origin
    o['road']=i
    collection.objects.link(o)
    occupied.extend(boxes)
    print('TRESTLE',i,round(total,2),n,'spans',flush=True)
    return True


def probe(path):
    out=[]
    for a,b in zip(path,path[1:]):
        a=(2*a[0],2*a[1])
        b=(2*b[0],2*b[1])
        count=ceil(dist(a,b)*10)
        out.extend(mix(a,b,j/count) for j in range(count))
    out.append(b)
    return out


def parts(path):
    # Merge wet spots separated by a sliver of gravel. Ignore a small
    # distance past the shore when the road ends at the landing itself.
    windows=[]
    for j,p in enumerate(path):
        if height(p)>=0:continue
        if not windows or j>windows[-1][1]+54:windows.append([j,j])
        else:windows[-1][1]=j
    for a,b in windows:
        yield max(0,a-1), min(b+1,len(path)-1)


def ends(path,lo,hi):
    def bank(k,step):
        out=[]
        for j in range(k,k+step*61,step):
            if not 0<=j<len(path):break
            h=height(path[j])
            if h>.091 and abs(j-k)>=10:out.append((j,h))
        if not out:out.append((max(0,min(k+step*22,len(path)-1)),max(.095,height(path[k]))))
        return out
    # Keep both ramps flush with the landings. Do not let a steep bank on
    # one side lift the opposite end above the ground.
    a=bank(lo,-1)
    b=bank(hi,1)
    def scores():
        for j,h0 in a:
            for k,h1 in b:
                length=dist(path[j],path[k])
                cost=abs(h0-h1)*8+abs(length-max(6.1,dist(path[lo],path[hi])+4))*.15
                yield cost,j,k,h0,h1
    _,j,k,h0,h1=min(scores())
    return j,k,min(h0,h1)


def build():
    records,_=layout()
    paths=filter_paths(read_roads(records),records)
    selected=trunk_routes(paths,records,read_tiles()[1])|{13,608}
    assert len(selected)==309
    # These two approaches have surveyed landings on sloping banks.
    if not short(13,(327.81,908),(335.01,908),.80,1.22,1.48):
        raise ValueError('Occupied crossing on the western approach')
    d=axis((0,0),(28,2))
    if not short(14,shift((432.66,968.62),d,-3.8),shift((432.66,968.62),d,3.8),.32,.93,1.22):
        raise ValueError('Occupied crossing east of the capital')
    count=0
    overlap=[]
    for i in sorted(selected):
        path=probe(paths[i])
        for lo,hi in parts(path):
            count+=1
            a,b,z=ends(path,lo,hi)
            if b-a>225:
                added=long_crossing(i,path[a:b+1])
            else:
                added=short(i,path[a],path[b],max(.04,z),.96)
            if not added:overlap.append(i)
    if '--checked' in sys.argv:
        # Small side channels close to existing bridges need narrower,
        # individually surveyed decks to keep both sets of landings clear.
        for i,a,b,width in ((158,(1021.97,642.76),(1028.14,640.09),1.40),
                            (729,(1761.72,297.74),(1770.82,303.42),1.24)):
            if not short(i,a,b,min(height(a),height(b))+.013,.85,width):
                raise ValueError(f'Occupied side channel on road {i}')
    print('REVIEW',len(selected),'roads',count,'reaches',len(collection.objects),'new objects',flush=True)
    print('EXISTING FOOTPRINTS',overlap,flush=True)
    for o in collection.objects:
        print('ADDED',o.name,[round(t,2) for t in o.location],round(o.scale.x*10,2),flush=True)
    scene['Added highway crossings']=len(collection.objects)


if __name__=='__main__':
    dest=Path(sys.argv[sys.argv.index('--')+1]).resolve()
    if dest==Path(bpy.data.filepath).resolve() or scene.get('Added highway crossings'):
        raise ValueError('Load the original scene and use a separate output path')
    build()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(dest),compress=True)
