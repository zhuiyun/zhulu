"""Add the seat of power and the regional roads in Blender, retaining the natural scene."""
import bpy, bmesh,sys,math,struct,random
import numpy as np
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from empire_land import layout,read_roads,read_tiles,sample
from empire_roads import filter_paths,build_roads,_Lane,_SPUR,_TRAIL,_MAIN
from natural_materials import shader
from capital_hall import make_palace
from capital_podium import make_podium
from capital_walls import make_walls
from capital_yard import make_yard
from capital_towers import make_towers
from mathutils import Vector
dest=Path(sys.argv[sys.argv.index('--')+1]).resolve()
test='--trial' in sys.argv
s=bpy.context.scene
s.name='万里山河 · 王城'
X,Y,H=372.,-900.,4.5703125
palace=bpy.data.collections.new('王城 · 中轴与城门')
s.collection.children.link(palace)
grid=np.zeros((641,961))
def coords(m):
    v=np.empty(len(m.vertices)*3,'f')
    m.vertices.foreach_get('co',v)
    return v.reshape(-1,3)
for i in range(16):
    x,y=i%4*240,i//4*160
    grid[y:y+161,x:x+241]=coords(bpy.data.meshes[f'Terrain.{i:02}'])[:,2].reshape(161,241)

def mesh(name,v,f,c):
    v,f,c=np.array(v),np.array(f),np.array(c)
    assert v.shape[1]==3 and f.shape[1]==3 and c.shape==f.shape
    assert len(v)<65536 and f.max()<len(v) and f.min()>=0 and np.isfinite(v).all(),(name,len(v))
    g=bpy.data.meshes.new(name)
    g.from_pydata(v.tolist(),[],f.tolist())
    g.update()
    a=g.color_attributes.new(name='Albedo',type='BYTE_COLOR',domain='CORNER')
    rgb=np.ones((len(f),4),np.float32)
    rgb[:,:3]=np.clip(c,0,255)/255
    a.data.foreach_set('color_srgb',np.repeat(rgb,3,axis=0).ravel())
    g.color_attributes.active_color=a
    material='Timber' if name.startswith(('Gatehouse','Turret','Imperial','YardSilk','YardPoles')) else 'Masonry'
    g.materials.append(shader(material))
    return g

def plaque():
    curve=bpy.data.curves.new('门额雕字','FONT')
    curve.font=bpy.data.fonts.load('/usr/share/fonts/opentype/noto/NotoSerifCJK-Bold.ttc')
    curve.body='逐 鹿'
    curve.align_x=curve.align_y='CENTER'
    curve.resolution_u=4;curve.extrude=.012
    obj=bpy.data.objects.new('Gate blank',curve)
    palace.objects.link(obj)
    bpy.context.view_layer.update()
    bm=bmesh.new()
    blank=bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bm.from_mesh(blank)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    bm.verts.index_update()
    p=np.array([v.co for v in bm.verts],'f')
    p-=(p.min(0)+p.max(0))*.5
    p*=np.array([.765,.265,.017])/np.ptp(p,axis=0)
    p=p[:,[0,2,1]]
    p[:,1]*=-1
    p+=np.array([0,-1.129,1.455])
    tris=np.array([[v.index for v in face.verts] for face in bm.faces])
    bm.free()
    font=curve.font
    bpy.data.objects.remove(obj,do_unlink=True);bpy.data.curves.remove(curve);bpy.data.fonts.remove(font)
    bpy.data.meshes.remove(blank)
    return mesh('ImperialPlaque',p,tris,np.tile([240,196,94],(len(tris),1)))

def link(g,x=0,y=0,h=0,rot=0):
    o=bpy.data.objects.new(g.name,g)
    palace.objects.link(o)
    o.location=(X+x,Y+y,H+h)
    o.rotation_euler.z=rot
    return o

def height(x,y):return sample(grid,(x+X)*.5,-(y+Y)*.5)-H
for o in list(s.objects):
    if o.type!='MESH':continue
    x,y,z=o.location
    if abs(x-X)>8 or abs(y-Y)>8:continue
    name=o.data.name
    if name in ('Village','Court','Banners'):
        bpy.data.objects.remove(o,do_unlink=True)
    elif name in ('Caravan','Farmer','Guard'):
        u,v,angle={'Caravan':(-2.22,-15.8,-.05),'Farmer':(-1.37,-15.46,.47),'Guard':(1.78,-10.22,.11)}[name]
        o.location=(X+u,Y+v,H+height(u,v)+(.094 if name=="Guard" else .115))
        o.rotation_euler.z=angle
        if name=='Guard':
            b=o.copy()
            palace.objects.link(b)
            b.location.x=X-u;b.rotation_euler.z=-angle
for f in (make_walls,make_yard,make_podium):
    for g in f(mesh).values():link(g)
for g in make_palace(mesh).values():link(g,h=2.20)
towers=make_towers(mesh)
link(towers['Gatehouse'],0,-8.3,2.65)
link(plaque(),0,-8.3,2.65)
for dx in (-7.55,7.55):
    for dy in (-8.3,6.3):
        link(towers['Turret'],dx,dy,2.12,math.pi if dy>0 else 0)
if not test:
    from capital_avenue import make_avenue
    for g in make_avenue(mesh,height).values():link(g)
print('Fortress',len(palace.objects),sum(len(o.data.polygons) for o in palace.objects),flush=True)

def camera(name,frame,center,span,yaw,pitch):
    lens=bpy.data.cameras.new(name)
    lens.lens=66;lens.clip_end=10000
    view=bpy.data.objects.new(name,lens)
    s.collection.objects.link(view)
    a,b=math.radians(yaw),math.radians(pitch)
    off=Vector((math.sin(a)*math.cos(b),-math.cos(a)*math.cos(b),math.sin(b)))
    view.location=Vector(center)+off*span*lens.lens/36
    view.rotation_euler=(-off).to_track_quat('-Z','Y').to_euler()
    mark=next((m for m in s.timeline_markers if m.frame==frame),None)
    if mark:mark.name=name
    else:mark=s.timeline_markers.new(name,frame=frame)
    mark.camera=view
camera('宫城',7,(372,-901,9.65),36,-23,24)
camera('城门大道',8,(372,-911,8.30),60,-18,30)
camera('正殿',9,(372,-900,10.1),17,15,22)
camera('御道',10,(372,-908,8.1),24,0,10)
s.frame_end=10;s.frame_set(7)

records,_=layout()
_,props=read_tiles()
paths=read_roads(records)
for x,y,h,record,spots in records:
    for u,v in spots:paths.append([(x,y),((x+u)*.5-(v-y)*.058,(y+v)*.5+(u-x)*.058),(u,v)])
paths=filter_paths(paths,records)
if not test:
    from capital_highways import trunk_routes
    trunk=set(trunk_routes(paths,records,props))
else:trunk={13,608}
trunk.update((13,608))
print('Trunks',len(trunk),flush=True)
high=(1.58,(-1.,-.87,-.79,-.67,-.52,-.43,-.28,0.,.28,.43,.52,.67,.79,.87,1.),
      (-.026,.036,.092,.085,.104,.078,.104,.116,.104,.078,.104,.085,.092,.036,-.026),
      ((93,86,62),(130,120,96),(115,107,89),(169,149,116),(141,119,94),(168,147,113),(179,161,131),
       (180,162,132),(166,147,116),(141,119,94),(169,149,116),(115,107,89),(130,120,96),(93,86,62)))
avenue=(1.73,(-1.,-.88,-.70,0.,.70,.88,1.),(-.016,.036,.053,.062,.053,.036,-.016),
        ((100,88,67),(130,116,95),(132,118,98),(132,118,98),(130,116,95),(100,88,67)))
def lane(section,pts):
    return _Lane([((x+X)*.5,-(y+Y)*.5) for x,y in pts],section)
main=[lane(avenue,[(0,-10.0),(0,-14.5),(0,-21),(0,-30.3)])]
local=[lane(_SPUR,[(0,-15),(-5,-14.2),(-10.6,-11.5),(-12,-6),(-12.1,-1.1),(-17.78,-.31)]),
       lane(_SPUR,[(0,-13.2),(5.3,-13.1),(10.78,-10.95),(12.38,-8.32),(14.22,-6.64)]),
       lane(_TRAIL,[(12.38,-8.32),(11.48,-3.95),(11.30,.92),(11.95,6.3),(14.39,10.45)])]
# Connect the ore mine, woodlot and granary to the front gate, clear the keep.
assert abs(paths[906][0][0]-186)<3
others=[]
for i,p in enumerate(paths):
    if i in (906,907,908):continue
    if i in trunk:main.append(_Lane(p,high))
    else:others.append(p)
network=main+local+others
# A distance field avoids burying tree trunks, outcrops and grass in the new lanes.
mask=np.zeros((3201,4801),np.uint8)
for path in main+local:
    width=path.section[0]*2
    samples=[]
    for (u,v),(a,b) in zip(path,path[1:]):
        n=max(1,math.ceil(math.hypot(u-a,v-b)*6))
        samples.extend([(u+(a-u)*k/n,v+(b-v)*k/n) for k in range(n+1)])
    for u,v in samples:
        x,y=round(u*4),round(v*4)
        R=math.ceil((width*.5+1.2)*4)
        a=max(0,x-R);b=max(0,y-R);c=min(x+R+1,4801);d=min(y+R+1,3201)
        yy,xx=np.ogrid[b:d,a:c]
        dist=(xx-x)**2+(yy-y)**2
        patch=mask[b:d,a:c]
        np.maximum(patch,np.where(dist<(width*2+2)**2,1,0).astype('u1'),out=patch)
        patch[dist<(width*2+.4)**2]=2
def blocked(v,level):
    x,z=v[:,0],-v[:,1]
    city=(abs(x-X)<9.28)&(z<910.56)&(z>892.0)
    return city|(mask[np.clip(np.rint(z*2).astype(int),0,3200),np.clip(np.rint(x*2).astype(int),0,4800)]>=level)
pruned=0
for o in list(s.objects):
    if o.type!='MESH':continue
    if o.name.startswith('Patch.'):
        m=o.data;k=o['species']
        v=coords(m)
        tiny=k in ('Fescue','Tuft','WildOat','Yarrow','Bracken','Flowers','Reedbed','Cattail','Sedge','Reeds','Shingle','Foreshore','MossBank')
        keep=~blocked(v,2 if tiny else 1)
        if keep.all():continue
        pruned+=len(v)-keep.sum()
        attrs={}
        for attr in ('Scale','Rotation'):
            buf=np.empty(v.size,'f')
            m.attributes[attr].data.foreach_get('vector',buf)
            attrs[attr]=buf.reshape(-1,3)[keep]
        m.clear_geometry()
        m.vertices.add(int(keep.sum()))
        m.vertices.foreach_set('co',v[keep].ravel())
        for attr,b in attrs.items():
            data=m.attributes.get(attr) or m.attributes.new(attr,'FLOAT_VECTOR','POINT')
            data.data.foreach_set('vector',b.ravel())
        m.update()
    elif o.data.name.startswith('Rockdetail_') and blocked(np.array([o.location]),1)[0]:
        bpy.data.objects.remove(o,do_unlink=True)
print('Regraded verge instances',pruned,flush=True)

def replace(i,verts,tris,colors):
    v=np.asarray(verts,dtype='d')*[2,-2,1]
    v=np.rint(v*[100,100,512])/[100,-100,512]
    tri=np.array(tris,dtype='i');rgb=np.array(colors,dtype='f')
    cr=np.cross(v[tri[:,1]]-v[tri[:,0]],v[tri[:,2]]-v[tri[:,0]])
    ok=cr[:,2]>1e-8
    rgb=rgb[ok]
    tri=tri[ok]
    used,tri=np.unique(tri.ravel(),return_inverse=True)
    old=bpy.data.meshes[f'Roads.{i:02}']
    old.name=f'ObsoleteRoads.{i:02}'
    new=mesh(f'Roads.{i:02}',v[used],tri.reshape(-1,3),rgb)
    new.materials.clear();new.materials.append(shader('Roads'))
    new.polygons.foreach_set('use_smooth',np.ones(len(tri)//3,bool))
    old.user_remap(new)
    print('ROAD',i,len(used),len(rgb),flush=True)
for i in ([8] if test else [8]+[j for j in range(16) if j!=8]):
    build_roads(i,network,lambda a,b:sample(grid,a,b),lambda k,v,t,c:replace(i,v,t,c))
s['Trunk road sections']=len(trunk)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(dest),compress=True)
