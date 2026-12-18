"""Project exact Blender source models to offline, mid-distance review meshes.

blender -b map.blend -t 1 --python-exit-code 1 -P unity/Tools/export_campaign_models.py
Leaves are disconnected triangles and folded quads. Preserve their distribution
with a spatial cover, and decimate only the structural mesh using Blender QEM.
"""

import bpy
import numpy as np

TREES='Pine OldPine Bamboo Gold Maple Green Elm Willow Evergreen Sapling Birch'.split()
RIDGES='PeakA PeakB SnowA SnowB CliffA CliffB CliffC'.split()
BLOCKS='BoulderA BoulderB BoulderC'.split()


def unpack(m):
    v=np.empty(len(m.vertices)*3,'f')
    m.vertices.foreach_get('co',v)
    f=np.empty(len(m.loops),'i')
    m.loops.foreach_get('vertex_index',f)
    c=np.empty(len(m.loops)*4,'f')
    m.color_attributes['Albedo'].data.foreach_get('color_srgb',c)
    return v.reshape(-1,3),f.reshape(-1,3),np.rint(c.reshape(-1,3,4)[:,:,:3].mean(axis=1)*255).astype('u1')


def compact(v,f,c):
    p=v[f]
    areas=np.linalg.norm(np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0]),axis=1)
    keep=areas>1.e-8
    use,indices=np.unique(f[keep].ravel(),return_inverse=True)
    return v[use],indices.reshape(-1,3),c[keep]


def reduce_shell(v,f,c,n):
    v,f,c=compact(v,f,c)
    if len(f)<=n:return v,f,c
    m=bpy.data.meshes.new('Decimation input')
    m.from_pydata(v.tolist(),[],f.tolist())
    m.update()
    a=m.color_attributes.new('Albedo','BYTE_COLOR','CORNER')
    rgba=np.ones((len(c),4),'f')
    rgba[:,:3]=c/255.
    a.data.foreach_set('color_srgb',np.repeat(rgba,3,axis=0).ravel())
    o=bpy.data.objects.new('Decimation',m)
    bpy.context.scene.collection.objects.link(o)
    try:
        mod=o.modifiers.new('Silhouette','DECIMATE')
        mod.ratio=n/len(f)
        mod.use_collapse_triangulate=True
        for _ in range(3):
            dg=bpy.context.evaluated_depsgraph_get()
            temp=o.evaluated_get(dg).data
            q=compact(*unpack(temp))
            if abs(len(q[1])-n)<.03*n or not len(q[1]):break
            mod.ratio*=n/len(q[1])
        return q
    finally:
        bpy.data.objects.remove(o,do_unlink=True)
        bpy.data.meshes.remove(m)


def reduce_tree(v,f,c,n):
    leaf=np.max(np.bincount(f.ravel())[f],axis=1)<=2
    if not leaf.any():return reduce_shell(v,f,c,n)
    # Ignore hairline secondary shoots which collapse into disconnected,
    # open triangular shards. Retain continuous connected support branches.
    shell=f[~leaf]
    parent=np.arange(len(v))
    for i in range(15):
        low=parent[shell].min(axis=1)
        for j in range(3):np.minimum.at(parent,shell[:,j],low)
        parent=parent[parent]
    area=np.linalg.norm(np.cross(v[shell[:,1]]-v[shell[:,0]],v[shell[:,2]]-v[shell[:,0]]),axis=1)
    root=parent[shell[:,0]]
    part=np.bincount(root,weights=area)
    good=part[root]>.077
    w,t,s=reduce_shell(v,shell[good],c[~leaf][good],485)
    # A shared base vertex identifies both halves of a folded leaf. Convert
    # these to a single blade with equivalent projected area for distance.
    lf=f[leaf]
    _,first,count=np.unique(lf[:,0],return_index=True,return_counts=True)
    p=v[lf[first]]
    tint=c[leaf][first]
    dual=(count==2)
    q=p[dual].copy()
    end=v[lf[first[dual]+1,2]]
    p[dual,0]=q[:,0]+(q[:,1]-end)*.61
    p[dual,1]=q[:,0]+(end-q[:,1])*.61
    span=p.mean(axis=1)
    size=np.linalg.norm(np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0]),axis=1)
    rnd=np.random.default_rng(28097)
    rank=size*rnd.uniform(.46,1.42,len(size))
    desired=min(n-len(t),len(span))
    lower,upper=.025,1.2
    origin=span.min(axis=0)
    for _ in range(11):
        step=(lower+upper)*.5
        cell=np.floor((span-origin)/step).astype('i')
        box=cell[:,0]+1000*cell[:,1]+1000000*cell[:,2]
        if len(np.unique(box))>desired:lower=step
        else:upper=step
    order=np.argsort(-rank)
    key=box[order]
    pick=order[np.unique(key,return_index=True)[1]]
    reserve=np.setdiff1d(order,pick)
    if len(pick)<desired:
        pick=np.r_[pick,reserve[np.argsort(-rank[reserve])[:desired-len(pick)]]]
    elif len(pick)>desired:
        pick=rnd.choice(pick,desired,replace=False)
    # The thinned canopy retains the original visual mass. Give the blades
    # extra width at distance without inflating the tree's outer envelope.
    a=p[pick]
    gain=np.clip((size.sum()/size[pick].sum())**.5,1.,2.9)
    d=(a[:,1]-a[:,0])*.5
    a[:,0]-=d*(gain*1.22-1)
    a[:,1]+=d*(gain*1.22-1)
    centre=a.mean(axis=1)
    a=centre[:,None,:]+(a-centre[:,None,:])*min(1.36,gain**.49)
    a=np.clip(a,v.min(axis=0)-.025,v.max(axis=0)+.025)
    verts=np.vstack((w,a.reshape(-1,3)))
    tris=np.vstack((t,len(w)+np.arange(a.size//3).reshape(-1,3)))
    return compact(verts,tris,np.vstack((s,tint[pick])))


from math import pi, sin, cos, tau
class Patch:
    def __init__(self):
        self.vertices=[];self.faces=[];self.tint=[]
    def add(self,points,triangles,colours):
        off=len(self.vertices)
        self.vertices.extend(points)
        self.faces.extend([(a+off,b+off,c+off) for a,b,c in triangles])
        self.tint.extend(colours)
    def arrays(self):
        return compact(np.array(self.vertices,'f'),np.array(self.faces,'i'),np.clip(np.rint(self.tint),1,254).astype('u1'))


def polar(a,r=1,dz=0):
    return np.array([cos(a)*r,sin(a)*r,dz])


def stem(out,points,radii,bark):
    for j,(lo,hi) in enumerate(zip(points,points[1:])):
        for k in range(3):
            a=tau*k/3
            left,right=polar(a),polar(a+tau/3)
            p=[lo+left*radii[j],lo+right*radii[j],hi+right*radii[j+1],hi+left*radii[j+1]]
            out.add(p,[(0,1,2),(0,2,3)],[bark*.83,bark*.91])


def crown(out,cloud,inks,levels,lobes,rng,kind):
    # Each sector is a lifted, four-facet spray rooted in the centre of the tree.
    # Its polar extent, local colour and slope come from the original leaves.
    low,high=np.percentile(cloud[:,2],[.5,99.5])
    origin=np.median(cloud,axis=0)
    z=cloud[:,2]
    spread=np.maximum(.1,np.ptp(cloud[:,:2],axis=0))
    start=rng.uniform(0,tau)
    for j in range(levels):
        band=(high-low)/levels
        mid=low+(j+.5)*band
        ids=np.where(abs(z-mid)<band*.83)[0]
        if len(ids)<7:ids=np.argsort(abs(z-mid))[:16]
        c=np.median(cloud[ids],axis=0)
        c[:2]=c[:2]*.67+origin[:2]*.33
        c[2]=mid
        delta=cloud[ids]-c
        for k in range(lobes):
            a=start+j*2.399963+k*tau/lobes+rng.uniform(-.21,.21)
            aim=polar(a)
            side=polar(a+pi*.5)
            score=delta@aim-.28*abs(delta@side)
            sel=ids[np.argsort(score)[-max(4,len(ids)//4):]]
            reach=max(.18,np.percentile((cloud[sel]-c)@aim,97))
            w=max(.15,min(reach*.76,np.mean(spread)*.30))
            depth=band*rng.uniform(.55,.9)
            tip=c+aim*reach+side*rng.uniform(-w*.3,w*.3)
            tip[2]=np.percentile(cloud[sel,2],24)
            if kind=='Willow' and j==0:
                tip[2]=np.min(cloud[sel,2])
                depth*=1.25
            hub=c-aim*.10
            hub[2]+=depth*.11
            l=c+aim*reach*.53-side*w
            r=c+aim*reach*.49+side*w*rng.uniform(.82,1.15)
            l[2]-=depth*rng.uniform(.09,.64)
            r[2]-=depth*rng.uniform(.12,.72)
            top=c+aim*reach*rng.uniform(.17,.60)
            top[2]+=depth*rng.uniform(.67,1.14)
            if j==levels-1 and k==0:top[2]=z.max()
            colour=np.percentile(inks[sel],56,axis=0)*rng.uniform(.93,1.03)
            if j==0:colour*=.88
            out.add([hub,l,tip,r,top],[(0,1,4),(1,2,4),(2,3,4),(3,0,4)],
                    [colour*.89,colour,colour*1.036,colour*.94])


def tree(key,v,f,c,seed):
    out=Patch()
    rng=np.random.default_rng(seed)
    leaves=np.max(np.bincount(f.ravel())[f],axis=1)<=2
    cloud=v[f[leaves]].mean(axis=1)
    inks=c[leaves]
    bark=np.median(c[~leaves],axis=0)
    low=v[:,2].min()
    high=v[:,2].max()
    if key=='Bamboo':
        angles=np.arctan2(cloud[:,1],cloud[:,0])
        for i in range(3):
            angle=i*tau/3+.16
            subset=np.cos(angles-angle)>.5
            apex=np.median(cloud[subset],axis=0)
            stem(out,[polar(angle,.29,low),apex],[.175,.08],bark)
            crown(out,cloud[subset],inks[subset],2,2,rng,key)
    else:
        pine=key in ('Pine','OldPine','Evergreen')
        centre=np.median(cloud,axis=0)
        h=np.percentile(cloud[:,2],10)
        elbow=np.array([centre[0]*.39,centre[1]*.39,max(.54,h*.93)])
        radii=np.array([.044,.030,.012])*high
        stem(out,[np.array([0,0,low]),elbow,centre],radii,bark)
        crown(out,cloud,inks,4 if pine else 3,3 if pine else 4,rng,key)
    return out.arrays()


def rock(key,v,f,c):
    # Remove disconnected pebbles before simplifying. Otherwise many tiny shells
    # reach their topological minimum before the dominant ridge is recognisable.
    idx=np.arange(len(v))
    for _ in range(12):
        lo=idx[f].min(axis=1)
        for k in range(3):np.minimum.at(idx,f[:,k],lo)
        idx=idx[idx]
    ids=idx[f[:,0]]
    pebble=key.startswith('Boulder')
    cliff=key.startswith('Cliff')
    area=np.linalg.norm(np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]]),axis=1)
    keep=np.argsort(np.bincount(ids,weights=area))[-(3 if pebble else 5 if cliff else 8):]
    sel=np.isin(ids,keep)
    target=46 if pebble else 96 if cliff else 190
    vs,fs,cols=reduce_shell(v,f[sel],c[sel],target)
    # Blender can emit two opposite triangles on a collapsed chip. The
    # runtime draws both sides, so keep only one side of each coincident pair.
    _,first=np.unique(np.sort(fs,axis=1),return_index=True,axis=0)
    vs,fs,cols=compact(vs,fs[first],cols[first])
    # Preserve snow and darker crevices after edge collapse by reprojecting
    # the nearest high-detail samples, in source space and before rescaling.
    centres=v[f].mean(axis=1)
    sample_points=vs[fs].mean(axis=1)
    near=np.argpartition(((sample_points[:,None]-centres[None])**2).sum(axis=2),7,axis=1)[:,:7]
    col=.35*cols+.65*c[near].mean(axis=1)
    if key.startswith('Snow'):
        icy=(sample_points[:,2]-v[:,2].min())/np.ptp(v[:,2])
        glaze=np.clip((icy-.74)*3.1,0,.77)[:,None]
        col=np.maximum(col,col*(1-glaze)+np.array([202,211,217])*glaze)
    return vs,fs,np.rint(np.clip(col,0,255)).astype('u1')


def field(key,v,f,c):
    out=Patch()
    centres=v[f].mean(axis=1)
    floor=np.median(c[centres[:,2]<0],axis=0)
    edge=np.array([[-4,-2.5,0],[4,-2.5,0],[4,2.5,0],[-4,2.5,0]])
    out.add(edge,[(0,1,2),(0,2,3)],[floor,floor])
    for j in range(4):
        a,b=edge[j],edge[(j+1)%4]
        down=np.array([0.,0.,-.65])
        out.add([a,b,b+down,a+down],[(0,2,1),(0,3,2)],[floor*.82,floor*.91])
    start=-3.75
    for j in range(8):
        y=-2.04+j*.58
        viable=(abs(centres[:,1]-y)<.36)&(centres[:,2]>.075)
        if key=='FieldFarm' and y>-.24:
            start=.14
            viable&=(centres[:,0]>.04)
        selected=np.where(viable)[0]
        if len(selected)<3:continue
        h=np.clip(np.percentile(centres[selected,2],68),.14,.88)
        paint=np.median(c[selected],axis=0)
        pts=[[x,y+dy,z] for x in (start,3.73) for dy,z in ((-.268,.03),(0,h),(.268,.03))]
        out.add(pts,[(0,3,1),(1,3,4),(1,4,2),(2,4,5)],
                [paint*.86,paint*.96,paint*1.08,paint])
    if key=='FieldFarm':
        p=[[x,y,z] for x in (-3.51,-.11) for y,z in ((-.17,1.86),(.98,2.34),(2.1,1.86))]
        ink=np.median(c[centres[:,2]>1.8],axis=0)
        out.add(p,[(0,3,1),(1,3,4),(1,4,2),(2,4,5)],[ink,ink,ink*.81,ink*.81])
        for j in (0,2):
            l,r=p[j],p[j+3]
            out.add([l,r,[r[0],r[1],0],[l[0],l[1],0]],[(0,2,1),(0,3,2)],[floor,floor*.88])
    return out.arrays()
