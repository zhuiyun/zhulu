"""Produce the higher detail Blender review master from the baked campaign .blend.
blender -b Zhulu-Empire.blend -t 4 --python-exit-code 1 -P unity/Tools/natural_master.py -- Natural.blend
"""
import bpy,sys,math,random
import numpy as np
from collections import defaultdict
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from empire_land import layout, read_tiles, read_roads, sample
from empire_biomes import _stand
from empire_roads import filter_paths
from natural_materials import shader
from natural_crags import make_crags
from natural_forest import make_forest,make_extra
from natural_bridges import make_bridges
from natural_groundcover import make_cover,spread
from natural_hall import make_hall

scene=bpy.context.scene
scene.name='万里山河 · 秋岚'
scene.render.engine='CYCLES'
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.view_settings.exposure=.12
scene.cycles.samples=24
scene.cycles.transmission_bounces=3
scene.cycles.max_bounces=5
scene.cycles.diffuse_bounces=2
scene.cycles.glossy_bounces=2
scene.cycles.use_denoising=False
scene.world.use_nodes=True
sky=scene.world.node_tree.nodes.get('Background')
sky.inputs['Color'].default_value=(.55,.71,.90,1)
sky.inputs['Strength'].default_value=.5
for light in bpy.data.lights:
    if light.type=='SUN':
        light.energy=4.25;light.angle=.093;light.color=(1,.862,.706)
scene.render.resolution_x=1920
scene.render.resolution_y=1080
dest=Path(sys.argv[sys.argv.index('--')+1]).resolve()
rng=random.Random(7761)

def assign(m,kind):
    m.materials.clear()
    m.materials.append(shader(kind))

def mesh(name,v,f,c,*args,**kw):
    v,f,c=np.array(v),np.array(f),np.array(c)
    assert v.shape[1]==3 and f.shape[1]==3 and c.shape==f.shape
    assert len(v)<65536 and f.max()<len(v) and f.min()>=0 and np.isfinite(v).all()
    geo=bpy.data.meshes.new('New.'+name)
    geo.from_pydata(v.tolist(),[],f.tolist())
    geo.update()
    a=geo.color_attributes.new(name='Albedo',type='BYTE_COLOR',domain='CORNER')
    rgb=np.ones((len(f),4),np.float32)
    rgb[:,:3]=np.clip(c,0,255)/255
    a.data.foreach_set('color_srgb',np.repeat(rgb,3,axis=0).ravel())
    geo.color_attributes.active_color=a
    return geo

def read(m):
    a=m.color_attributes['Albedo']
    v=np.empty(len(a.data)*4,'f')
    a.data.foreach_get('color_srgb',v)
    return v.reshape(-1,4)[:,:3]*255

def paint(m,rgb):
    a=m.color_attributes['Albedo']
    pix=np.ones((len(a.data),4),'f')
    pix[:,:3]=np.clip(rgb,0,255)/255
    a.data.foreach_set('color_srgb',pix.ravel())

def coords(m):
    v=np.empty(len(m.vertices)*3,'f')
    m.vertices.foreach_get('co',v)
    return v.reshape(-1,3)

def mute(m,level=.42,light=.86):
    v=read(m)
    col=v*(1-level)+(v@[.30,.61,.09])[:,None]*level
    paint(m,col*light*[.986,.989,1.012])

def terrain(grid,shade):
    # Elevation, drainage and slope drive material transitions. Use a
    # consistent palette across all tiles, including the one-ring edges.
    y,x=np.indices(grid.shape)*2.5
    dz,dx=np.gradient(grid,2.5)
    h=np.hypot(dx,dz)
    patch=.18*np.sin(.25*x+.19*y)+.12*np.sin(.79*x-.51*y)+.22*np.sin(.11*y-.042*x+1.3*np.sin(.14*x))
    grain=np.random.default_rng(746).standard_normal(x.shape)
    vig=np.clip(.41+.39*patch+np.sin(.021*x+.098*y)*.095+.15*np.sin(.073*x-.27*y)+.081*grain,.08,.96)
    def mix(a,b,w):
        w=np.clip(w,0,1)[:,:,None];return a*(1-w)+b*w
    base=mix(np.array([159,146,95]),np.array([69,94,58]),vig)
    base=mix(base,np.array([108,125,76]),(.95-grid)*.87)
    base=mix(base,np.array([110,99,82]),1.2-2.1*grid+patch*.31)
    base=mix(base,np.array([74,83,65]),(grid-6)/19)
    rock=mix(np.array([115,109,93]),np.array([79,84,84]),.39+patch+.26*np.sin(grid*2.6-.0023*y))
    base=mix(base,rock,(h-.22)*3.8+(grid-14)*.024+.4*patch)
    snow=((grid-29)+patch*3.14+dz*5.-np.maximum(0,h-.23)*10+grain*.63)/5
    base=mix(base,np.array([212,220,222]),snow)
    return base*(np.clip(1+grain*.036+.075*patch,.8,1.1)*shade)[:,:,None]

def patch_scales(o):
    v=np.empty(len(o.data.vertices)*3,'f')
    o.data.attributes['Scale'].data.foreach_get('vector',v)
    return v.reshape(-1,3)

def write_scales(o,v):
    o.data.attributes['Scale'].data.foreach_set('vector',np.ascontiguousarray(v.ravel(),dtype='f'))
    o.data.update()

def stone_smooth(m):
    # Unify only the quiet parts of a rock, keeping fractured silhouette edges.
    m.polygons.foreach_set('use_smooth',np.ones(len(m.polygons),dtype=bool))
    m.set_sharp_from_angle(angle=math.radians(42))

def flat_grading():
    grid=np.zeros((641,961))
    for i in range(16):
        t=bpy.data.meshes[f'Terrain.{i:02}']
        x,y=i%4*240,i//4*160
        grid[y:y+161,x:x+241]=coords(t)[:,2].reshape(161,241)
    return grid

def road_data(m):
    # Reduce the graphic contrast between the shoulder and compacted earth.
    rgb=read(m)
    ratio=np.clip((rgb[:,1]-99)/80,0,1)
    c=np.array([126,108,83])+np.outer(ratio,[41,42,32])
    chips=rgb[:,2]>.63*rgb[:,1]
    c[chips]=rgb[chips]*[.85,.88,.93]
    paint(m,c)
    m.polygons.foreach_set('use_smooth',np.ones(len(m.polygons),bool))
    assign(m,'Roads')

def water_data(m):
    v=coords(m)
    idx=np.empty(len(m.loops),'i')
    m.loops.foreach_get('vertex_index',idx)
    # Calculate depth at individual vertices for a continuous silt gradient.
    a=np.clip(v[:,0]/2.5,0,959.99999).astype('d')
    b=np.clip(-v[:,1]/2.5,0,639.99999).astype('d')
    x=np.minimum(a.astype(int),959);y=np.minimum(b.astype(int),639)
    a-=x;b-=y
    d=np.where(a+b<1,grid[y,x]*(1-a-b)+grid[y,x+1]*a+grid[y+1,x]*b,
               grid[y+1,x+1]*(a+b-1)+grid[y,x+1]*(1-b)+grid[y+1,x]*(1-a))
    t=np.clip(-d*.91,0,1)**.56
    c=np.array([95,129,114])+np.outer(t,[-67,-61,-42])
    paint(m,c[idx])
    assign(m,'River')

grid=flat_grading()
trees=make_forest(mesh)
extra=make_extra(mesh)
rocks=make_crags(mesh)
cover=make_cover(mesh)
structures={**make_bridges(mesh),**make_hall(mesh)}
for library,mode in [(trees,'Leaves'),(extra,'Leaves'),(rocks,'Rock'),(cover,'Leaves'),(structures,'Masonry')]:
    for k,g in library.items():
        if k in ('Foreshore','Shingle','MossBank'):assign(g,'Rock')
        elif k in ('Village','Bridge'):assign(g,'Timber')
        else:assign(g,mode)
        if k in rocks:stone_smooth(g)
        if k in trees or k in rocks:
            ob=bpy.data.objects['Source.'+k]
            ob.data=g
        if k in structures:
            old=bpy.data.meshes[k]
            old.name='Obsolete.'+k
            g.name=k
            old.user_remap(g)
print('Model families',len(trees),len(rocks),len(cover),list(structures),flush=True)

extras=defaultdict(list)
fields=defaultdict(list)
seeds=defaultdict(list)
shade=np.zeros_like(grid)
seen=set()
for o in list(scene.objects):
    if o.type!='MESH':continue
    m=o.data
    k=m.name.split('.')[0]
    if k=='Patch':
        species=o['species']
        v=coords(m)
        if species.startswith('Field'):
            vv=np.empty(v.size,'f')
            m.attributes['Rotation'].data.foreach_get('vector',vv)
            fields[species].extend(np.column_stack([v,vv[2::3],patch_scales(o)]))
        if species in ('SnowA','SnowB','PeakA','PeakB'):
            dims=patch_scales(o)
            dims[:,:2]*=1.24;dims[:,2]*=.775
            write_scales(o,dims)
        if species in trees or species in rocks:
            rr=.46 if species in ('Shrub','Flowers','Brush','Reeds','ShoalA','ShoalB') else 1.0
            np.add.at(shade,(np.clip(np.rint(-v[:,1]/2.5).astype(int),0,640),np.clip(np.rint(v[:,0]/2.5).astype(int),0,960)),rr)
        if species.startswith('Field') or species=='Tuft':
            base=bpy.data.objects['Source.'+species].data
            if base not in seen:
                mute(base,.41,.87);assign(base,'Leaves' if species=='Tuft' else 'Timber');seen.add(base)
        continue
    if k in ('Pine','PineGrove','Forest','Maple','Peach','Bamboo','Willow','Steppe','Reeds','Outcrop','Crag','Peak'):
        # Replace all low-poly legacy props with actual specimen meshes.
        x,y,z=o.location
        if k in ('Pine','PineGrove','Forest','Maple','Peach','Bamboo','Willow'):
            kind=rng.choice(('Evergreen','Evergreen','Birch','Sapling'))
            sz=rng.uniform(.68,1.13)
            extras[kind].append((x,y,sample(grid,x/2,-y/2)-.11,rng.random()*6.28,sz,sz,sz*rng.uniform(.85,1.17)))
        elif k in ('Outcrop','Crag','Peak'):
            g=rocks[{'Outcrop':'BoulderB','Crag':'BoulderC','Peak':'PeakB'}[k]]
            q=rng.uniform(.68,1.38) if k!='Peak' else rng.uniform(.48,.79)
            o.data=g;o.scale=(q,q,q*.83);o.location.z-=.2
            continue
        bpy.data.objects.remove(o,do_unlink=True)
        continue
    if m in seen or k in structures:continue
    seen.add(m)
    if k=='Terrain':assign(m,'Terrain')
    elif k=='Water':water_data(m)
    elif k=='Roads':road_data(m)
    elif k=='Banks':mute(m,.53,.76);assign(m,'Bank')
    elif k=='Rocks':mute(m,.45,.85);assign(m,'Rock');stone_smooth(m)
    elif k=='Meadow':mute(m,.46,.80);assign(m,'Leaves')
    else:mute(m,.43,.80);assign(m,'Timber')
print('Updated game props',sum(map(len,extras.values())),flush=True)
# Link form variants in the existing instance graph; do not duplicate the
# base mesh as a second high-detail object in the export catalogue.
for o in list(scene.objects):
    if o.type=='MESH' and o.data in rocks.values():
        o.data.name='Rockdetail_'+o.data.name.replace('.','_') if not o.data.name.startswith('Rockdetail_') else o.data.name
for i in range(2):
    g=np.pad(shade,1)
    shade=(g[1:-1,1:-1]*5+g[1:-1,:-2]+g[1:-1,2:]+g[:-2,1:-1]+g[2:,1:-1])/9
colors=terrain(grid,1-np.clip(shade*.51,0,.36))
for i in range(16):
    m=bpy.data.meshes[f'Terrain.{i:02}']
    x,y=i%4*240,i//4*160
    paint(m,colors[y:y+161,x:x+241].reshape(-1,3))

records,_=layout()
_,props=read_tiles()
paths=read_roads(records)
for x,y,h,record,spots in records:
    for u,v in spots:paths.append([(x,y),((x+u)*.5-(v-y)*.058,(y+v)*.5+(u-x)*.058),(u,v)])
paths=filter_paths(paths,records)
# Stone ribs grow out of the flanks of the main peak instead of standing
# on their own. These points remain editable in the same geometry groups.
from empire_land import exclusion
clear=exclusion(records,paths,props)
aprons=defaultdict(list)
def stonepoint(key,x,y,z,rot,scale,stretch):
    i=int(x//300)+int(y//200)*4
    aprons[key,i].append((2*x,-2*y,z,rot,scale,scale,scale*stretch))
for ob in list(scene.objects):
    if not ob.name.startswith(('Patch.Snow','Patch.Peak')):continue
    for px,py,pz in coords(ob.data):
        u,v=px*.5,-py*.5
        yaw=rng.uniform(0,math.tau)
        for j in range(7):
            angle=yaw+j*math.tau/7+rng.uniform(-.45,.45)
            radius=rng.uniform(2.5,6.7)
            a=u+math.cos(angle)*radius;b=v+math.sin(angle)*radius
            if not (4<a<1196 and 4<b<796) or not clear(a,b,2.35):continue
            h=sample(grid,a,b)
            if h<14:continue
            sz=rng.uniform(.44,.85)
            k=rng.choice(('PeakA','PeakB') if h<31 else ('SnowA','SnowB','PeakA'))
            stonepoint(k,a,b,h-.77,angle+.17,sz,rng.uniform(.34,.70))
# Stagger exposed shelves on steep slopes. Sample the actual terrain normal.
for j in range(16700):
    a=rng.uniform(4,1196); b=rng.uniform(4,796)
    h=sample(grid,a,b)
    if h<7 or h>33:continue
    dx=sample(grid,a+1,b)-sample(grid,a-1,b)
    dy=sample(grid,a,b+1)-sample(grid,a,b-1)
    if math.hypot(dx,dy)<1.71 or not clear(a,b,1.9):continue
    yaw=math.atan2(-dx,-dy)
    stonepoint(rng.choice(('CliffA','CliffB','CliffC')),a,b,h-.68,yaw,rng.uniform(.65,1.29),rng.uniform(.52,.89))
for (kind,tile),points in aprons.items():
    ob=bpy.data.objects.get(f'Patch.{kind}.{tile:02}')
    if not ob:continue
    m=ob.data
    v=coords(m)
    rot=np.empty(v.size,'f')
    m.attributes['Rotation'].data.foreach_get('vector',rot)
    data=np.vstack((np.column_stack([v,rot[2::3],patch_scales(ob)]),points)).astype('f')
    m.clear_geometry()
    m.vertices.add(len(data))
    m.vertices.foreach_set('co',data[:,:3].ravel())
    for key,a in [('Scale',data[:,4:]),('Rotation',data[:,[3]]*[0,0,1])]:
        attr=m.attributes.get(key) or m.attributes.new(key,'FLOAT_VECTOR','POINT')
        attr.data.foreach_set('vector',a.ravel().astype('f'))
    m.update()
print('Ridge clusters',sum(map(len,aprons.values())),flush=True)

rows=spread(grid,records,paths,props,fields)
detail=bpy.data.collections.new('汀洲 · 草木与浅滩')
scene.collection.children.link(detail)
for name,points in {**extras,**rows}.items():
    if len(points):_stand(name,(extra|cover)[name],detail,points)
print('Near-ground details',sum(map(len,rows.values())),list(rows),flush=True)
scene['Landcover count']=sum(map(len,rows.values()))
scene['Map extent']='2400 x 1600'
for a in bpy.context.screen.areas:
    if a.type=='VIEW_3D':
        a.spaces.active.shading.show_cavity=False
        a.spaces.active.shading.light='STUDIO'
        a.spaces.active.shading.color_type='VERTEX'
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(dest),compress=True)
print('Saved',dest,len(scene.objects),flush=True)
