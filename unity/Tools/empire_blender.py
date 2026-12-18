"""Build the 2400 x 1600 campaign in Blender 4.3+.

blender -b -t 6 --python-exit-code 1 -P unity/Tools/empire_blender.py -- /tmp/Zhulu-Empire.blend
The working meshes use Blender's Z axis for height. The exported stream uses
little-endian numbers, north-west origin and the same heights as build masks.
"""
import bpy
import sys, io, gzip, struct, math, tempfile, hashlib
from pathlib import Path
from functools import lru_cache
import numpy as np
sys.path.insert(0,str(Path(__file__).resolve().parent))
from empire_land import STREAM, layout, read_tiles, read_roads, sample, sculpt, exclusion, write_rules
from empire_water import build_water
from empire_roads import build_roads, filter_paths
from empire_biomes import scatter, tuft
from empire_channels import carve
from empire_crags import make_crags
from empire_forest import make_forest
from empire_fields import make_fields
from empire_plants import build_plants
from empire_rocks import build_rocks

LAYERS = ('Water','Banks','Roads','Rocks','Meadow')
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
scene.name='逐鹿 · 万里山河'
scene.unit_settings.system='METRIC'
scene.render.engine='CYCLES'
scene.cycles.samples=16
scene.render.resolution_x=1600
scene.render.resolution_y=1000
scene.render.resolution_percentage=100
scene.view_settings.view_transform='Khronos PBR Neutral'
scene.world=bpy.data.worlds.new('Sky')
scene.world.color=(.53,.68,.84)


def group(name, parent):
    c=bpy.data.collections.new(name)
    parent.children.link(c)
    return c


@lru_cache(None)
def material(name):
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    n=m.node_tree.nodes
    bsdf=n.get('Principled BSDF')
    bsdf.inputs['Roughness'].default_value=.31 if name=='Water' else .85
    if name=='Water':
        bsdf.inputs['IOR'].default_value=1.34
    paint=n.new('ShaderNodeVertexColor')
    paint.layer_name='Albedo'
    paint.location=(-520,180)
    m.node_tree.links.new(paint.outputs['Color'],bsdf.inputs['Base Color'])
    return m


def mesh(name, verts, faces, rgb, vertex=False, smooth=False):
    m=bpy.data.meshes.new(name)
    m.from_pydata(verts.tolist(),[],faces.tolist())
    m.update()
    m.materials.append(material(name.split('.')[0] if name.split('.')[0] in LAYERS+('Terrain',) else 'Landmarks'))
    if smooth: m.polygons.foreach_set('use_smooth',np.ones(len(faces),dtype=bool))
    color=m.color_attributes.new(name='Albedo',type='BYTE_COLOR',domain='POINT' if vertex else 'CORNER')
    pixels=np.ones((len(rgb),4),np.float32)
    pixels[:,:3]=np.clip(rgb,0,255)/255
    if not vertex: pixels=np.repeat(pixels,3,axis=0)
    color.data.foreach_set('color_srgb',pixels.ravel())
    m.color_attributes.active_color=color
    return m


def link(collection,name,geometry):
    obj=bpy.data.objects.new(name,geometry)
    collection.objects.link(obj)
    return obj


def palette():
    src=io.BytesIO(gzip.decompress((STREAM/'Overview4.bytes').read_bytes()))
    src.seek(9)
    sites=[]
    for _ in range(struct.unpack('<H',src.read(2))[0]):
        sites.append((src.read(src.read(1)[0]).decode(),*struct.unpack('<2f',src.read(8))))
    src.seek(61*41*2,1)
    src.read(struct.unpack('<I',src.read(4))[0])
    with tempfile.TemporaryDirectory() as temp:
        image=Path(temp)/'color.png'
        image.write_bytes(src.read(struct.unpack('<I',src.read(4))[0]))
        im=bpy.data.images.load(str(image))
        im.colorspace_settings.name='Non-Color'
        px=np.empty(512*512*4,dtype=np.float32)
        im.pixels.foreach_get(px)
        bpy.data.images.remove(im)
    return sites,np.rint(px.reshape(512,512,4)[4::8,4::8,:3].reshape(-1,3)*255)


@lru_cache(None)
def model(key):
    data=gzip.decompress((STREAM/f'Model_{key}.bytes').read_bytes())
    q=struct.unpack_from('<H',data,4)[0]
    offset=7+data[6]
    n,t=struct.unpack_from('<HH',data,offset)
    v=np.frombuffer(data,'<i2',n*3,offset+4).reshape(-1,3)[:,[0,2,1]]/q
    f=np.frombuffer(data,'<u2',t*4,offset+4+n*6).reshape(-1,4)
    assert len(data)==offset+4+n*6+t*8
    return mesh(key,v,f[:,[0,2,1]],swatches[f[:,3]])


def instance(c,key,x,y,h,rot,sx,sy,sz):
    obj=link(c,key,model(key))
    obj.location=(2*x,-2*y,h)
    obj.rotation_euler.z=-math.radians(rot)
    obj.scale=(sx,sz,sy)


def terrain_colors(grid):
    y,x=np.indices(grid.shape)*1.25
    dy,dx=np.gradient(grid,2.5)
    slopes=np.hypot(dx,dy)
    rng=np.random.default_rng(765)
    d=rng.normal(0,1,grid.shape)
    variation=(np.sin(x*.115+y*.24)+np.sin(x*.173-y*.092)+np.sin(x*.048+y*.086)
               +.67*np.cos(x*.46-y*.27)+.35*np.sin(y*.88+x*.5)+d*.34)
    green=np.clip(.45+variation*.24+grid*.022,0,1)
    land=np.array([201,184,102])+(np.array([100,148,73])-[201,184,102])*green[:,:,None]
    moisture=np.clip(1-grid/2.5,0,1)[:,:,None]
    land=land*(1-.57*moisture)+[71,144,94]*(.57*moisture)
    wood=np.clip((np.sin(.09*x+.038*y+1.61*np.sin(y*.12))+.81*np.sin(y*.154-x*.071)
               +.84*np.cos(.32*x+.23*y)+.47*np.cos(.51*x-.45*y)+.62*np.sin(.025*x+.028*y))*.45,0,.85)[:,:,None]
    land=land*(1-wood)+wood*[82,128,68]
    rock=np.clip((slopes-.19)*2+np.clip((grid-16)/23,0,.75),0,1)[:,:,None]
    shade=np.clip(1+.044*d+.043*variation,.77,1.19)
    layer=np.sin(grid*1.49+.35*variation)*5
    base=land*(1-rock)+rock*([137,135,123]+layer[:,:,None])
    snow=np.clip((grid-31.5+variation*1.25)/8,0,1)[:,:,None]
    base=base*(1-snow)+snow*[219,232,231]
    base[grid<=.22]=[170,149,112]
    return np.rint(base*shade[:,:,None])


def terrain(c,i,h,colors):
    y,x=np.indices(h.shape)
    pos=np.column_stack(((x.ravel()+240*(i%4))*2.5,-(y.ravel()+160*(i//4))*2.5,h.ravel()))
    a=(y[:-1,:-1]*241+x[:-1,:-1]).ravel()
    faces=np.vstack((np.column_stack((a,a+241,a+1)),np.column_stack((a+242,a+1,a+241))))
    key=f'Terrain.{i:02}'
    m=mesh(key,pos,faces,colors.reshape(-1,3),True,True)
    link(c,key,m)
    return m


def build_tile(i,collection,grid,halo,colors,paths,props,clear):
    xx,yy=i%4*240,i//4*160
    box=np.s_[yy:yy+161,xx:xx+241]
    tm=terrain(collection,i,grid[box],colors[box])
    query=lambda x,y:sample(grid,x,y)
    layers={}
    def emit(name,vertices,triangles,colors):
        # Quantize the working geometry itself so the delivered Blender model
        # and Unity stream share the exact same welds and triangle order.
        v=np.asarray(vertices,dtype=float)*[2,-2,1]
        v=np.rint(v*[100,100,512]).astype(np.int64)
        tri=np.asarray(triangles,dtype=np.int32)
        rgb=np.asarray(colors,dtype=np.uint8)
        assert len(tri)==len(rgb) and tri.min()>=0 and tri.max()<len(v)
        u,w,t=v[tri[:,0]],v[tri[:,1]],v[tri[:,2]]
        cross=np.cross(w-u,t-u)
        valid=(cross[:,2]<0) if name in ('Water','Roads','Banks') else np.any(cross!=0,axis=1)
        tri=tri[valid]
        rgb=rgb[valid]
        used,remap=np.unique(tri.ravel(),return_inverse=True)
        tri=remap.reshape(-1,3)
        xyz=v[used]/[100,-100,512]
        key=f'{name}.{i:02}'
        m=mesh(key,xyz,tri,rgb,smooth=name=='Water')
        link(collection,key,m)
        layers[name]=m
    build_water(i,grid[box],emit)
    build_roads(i,paths,query,emit,set(clearings))
    build_rocks(i,query,clear,emit)
    build_plants(i,[(k,x,-z,s) for k,x,h,z,rot,s,sy,sz in props],query,clear,emit)
    export_tile(i,tm,layers,halo[yy:yy+163,xx:xx+243])
    grove=group(f'Scenery.{i:02}',collection)
    for name,x,h,z,rot,sx,sy,sz in props:
        if name in ('Bridge','ArchBridge'):
            sx*=2; sz*=2
        elif name not in ('Junk','Sampan'):
            if not prop_allowed(x,-z): continue
            h=query(x,-z)-.045*max(sx,sz)
        instance(grove,name,x,-z,h,rot,sx,sy,sz)


def export_tile(i,tm,layers,halo):
    # Read back the actual Blender objects. Terrain has fixed topology, so
    # only elevation and the one-sample apron need to travel to the player.
    packet=bytearray(struct.pack('<4sBB',b'ZBL1',4,i))
    grid=halo.copy()
    v=np.empty(len(tm.vertices)*3,np.float32)
    tm.vertices.foreach_get('co',v)
    grid[1:-1,1:-1]=v[2::3].reshape(161,241)
    packet.extend(np.rint(grid*512).astype('<i2').tobytes())
    sizes={}
    for name in LAYERS:
        m=layers[name]
        nv,nf=len(m.vertices),len(m.polygons)
        assert 0<nv<65536 and 0<nf<120000,(name,nv,nf)
        sizes[name]=nf
        verts=np.empty(3*nv,np.float32)
        m.vertices.foreach_get('co',verts)
        coords=np.rint(verts.reshape(-1,3)*[100,-100,512]+[2000-60000*(i%4),2000-40000*(i//4),0])
        assert coords[:,:2].min()>=0 and coords[:,:2].max()<65536 and abs(coords[:,2]).max()<32768
        packet.extend(struct.pack('<II',nv,nf))
        packet.extend(coords.astype('<u2').tobytes())
        faces=np.empty(3*nf,np.int32)
        m.loops.foreach_get('vertex_index',faces)
        color=np.empty(12*nf,np.float32)
        m.color_attributes['Albedo'].data.foreach_get('color_srgb',color)
        encoded=np.empty(nf,dtype=[('indices','<u2',(3,)),('rgb','u1',(3,))])
        encoded['indices']=faces.reshape(-1,3)
        encoded['rgb']=np.rint(color.reshape(-1,3,4)[:,0,:3]*255)
        packet.extend(encoded.tobytes())
    path=STREAM/f'Relief4_{i}.bytes'
    path.write_bytes(gzip.compress(packet,compresslevel=6,mtime=0))
    path.with_suffix('.bytes.meta').write_text('fileFormatVersion: 2\nguid: '+hashlib.md5(('zhulu/'+path.name).encode()).hexdigest()+'\n')
    print('BAKED',i,sizes,len(packet),path.stat().st_size,flush=True)


def prop_allowed(x,y):
    return all((x-u)**2+(y-v)**2>9**2 for u,v in clearings)


def forecourt():
    vs,fs,cs=[],[],[]
    rng=np.random.default_rng(345)
    def stone(xy,z,paint):
        start=len(vs)
        vs.extend((x,y,h) for h in (-.21,z) for x,y in xy)
        n=len(xy)
        for i in range(1,n-1):
            fs.extend([(start+n,start+n+i,start+n+i+1),(start,start+i+1,start+i)])
            cs.extend((paint,paint*.58))
        for i in range(n):
            j=(i+1)%n
            fs.extend([(start+i,start+j,start+n+j),(start+i,start+n+j,start+n+i)])
            cs.extend([paint*.69]*2)
    def pt(i,r):return (math.cos(i*math.tau/36)*r,math.sin(i*math.tau/36)*r)
    stone([pt(i,4.12) for i in range(36)],.074,np.array([131,111,83]))
    for i in range(36):
        stone([pt(i+.012,4.22),pt(i+.99,4.22),pt(i+.99,3.74),pt(i+.012,3.74)],.109,np.array([165,151,124])*rng.uniform(.84,1.1))
    for j in range(-7,8):
        for i in range(-4,5):
            u,v=i*.91+.44*(j%2),j*.51
            if abs(u)+.456>math.sqrt(max(0,3.77**2-(abs(v)+.253)**2)):continue
            stone([(u-.446,v-.247),(u+.446,v-.247),(u+.446,v+.247),(u-.446,v+.247)],.101,np.array([181,165,132])*rng.uniform(.90,1.06))
    return mesh('Court',np.array(vs),np.array(fs),np.array(cs))


def scene_setup():
    collection=group('Lighting',scene.collection)
    data=bpy.data.lights.new('Autumn','SUN')
    data.energy=3.2
    data.color=(1,.87,.72)
    data.angle=math.radians(9)
    sun=link(collection,'Light',data)
    sun.rotation_euler=(.54,-.62,-.46)
    camera=bpy.data.cameras.new('Empire')
    cam=link(collection,'Empire',camera)
    camera.type='ORTHO'
    camera.ortho_scale=2640
    camera.clip_end=8000
    cam.location=(1200,-1950,2800)
    cam.rotation_euler=(.389,0,0)
    scene.camera=cam
    scene.cycles.use_denoising=False
    scene.frame_start=1
    views=group('游览镜头 · 时间轴 1–8',scene.collection)
    scene.timeline_markers.new('全图',frame=1).camera=cam
    from mathutils import Vector
    for frame,(name,x,y,z,span,yaw,rise) in enumerate([
            ('河流',672.4,300.6,1.67,45,-81,13),
            ('树林',392,144,6.5,46,27,19),
            ('雪岭',67,411,12,133,-114,29),
            ('城镇',749.7,271.9,4.55,57,-19,17),
            ('竹林',824,696,7.8,41,152,19),
            ('主城',186,450,5.6,18,-20,24),
            ('建造用地',186,450,5.6,63,-25,37)],2):
        lens=bpy.data.cameras.new(name)
        lens.lens=66
        lens.clip_end=10000
        view=link(views,name,lens)
        a,b=math.radians(yaw),math.radians(rise)
        offset=Vector((math.sin(a)*math.cos(b),-math.cos(a)*math.cos(b),math.sin(b)))
        view.location=Vector((x*2,-y*2,z))+offset*span*lens.lens/36
        view.rotation_euler=(-offset).to_track_quat('-Z','Y').to_euler()
        scene.timeline_markers.new(name,frame=frame).camera=view
    scene.frame_end=8
    scene.frame_set(1)
    for area in bpy.context.screen.areas:
        if area.type!='VIEW_3D': continue
        view=area.spaces.active
        view.clip_end=10000
        view.shading.color_type='VERTEX'
        view.shading.show_cavity=True
        view.region_3d.view_distance=2100
        view.region_3d.view_location=(1200,-800,3)
        view.region_3d.view_rotation=cam.rotation_euler.to_quaternion()
        view.region_3d.view_perspective='ORTHO'


if __name__=='__main__':
    dest=Path(sys.argv[sys.argv.index('--')+1]).resolve()
    records,seeds=layout()
    clearings=[(x,y) for x,y,h,r,res in records if res]
    paths=read_roads(records)
    old,props=read_tiles()
    grid=carve(sculpt(old,records,paths),props,records)
    write_rules(grid,records,seeds)
    colors=terrain_colors(grid)
    sites,swatches=palette()

    halo=np.pad(grid,1,mode='edge')
    # The cart tracks leading to food, timber and iron are part of the bake.
    for x,y,h,record,spots in records:
        for u,v in spots:
            paths.append([(x,y),((x+u)*.5-(v-y)*.058,(y+v)*.5+(u-x)*.058),(u,v)])
    paths=filter_paths(paths,records)
    clear=exclusion(records,paths,props)
    for i in range(16):
        build_tile(i,group(f'{i+1:02} · 区块',scene.collection),grid,halo,colors,paths,props[i],clear)
    landmarks=group('战略据点',scene.collection)
    for (key,rot,scale),(x,y,h,record,_) in zip(sites,records):
        actual=h if key in ('Ferry','Harbor') else sample(grid,x,y)-.045
        instance(landmarks,key,x,y,actual,rot,*([scale*.57]*3))
    camp=group('开局参考 · 2718',scene.collection)
    start=struct.unpack_from('<H',seeds,6*72*2)[0]
    x,y,_,_,deposits=records[start]
    plaza=forecourt()
    for a,b in clearings:
        pad=link(camp,'Courtyard',plaza)
        pad.location=(a*2,-b*2,sample(grid,a,b))
    z0=sample(grid,x,y)+.105
    instance(camp,'Village',x,y,z0,-12,*([.67]*3))
    for key,a,b,rz,k in [('Banners',2.98,.8,-19,.63),('Caravan',-3.14,.65,-15,.54),
                         ('Farmer',-1.8,2.47,33,.56),('Guard',1.6,2.44,-31,.53)]:
        instance(camp,key,x+a*.5,y+b*.5,z0,rz,k,k,k)
    for (u,v),key,s,rot in zip(deposits,('Food','Wood','Ore'),(1.93,1.78,1.93),(-13,16,-10)):
        instance(camp,key,u,v,sample(grid,u,v),rot,*([s*5/8]*3))
    masters={**make_crags(mesh),**make_forest(mesh),**make_fields(mesh),'Tuft':tuft(mesh)}
    scatter(grid,records,sites,clear,group('山林 · 田园',scene.collection),masters)
    scene_setup()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(dest),compress=True)
    print('COMPLETE',dest,len(bpy.data.meshes),'meshes',len(bpy.data.objects),'objects',flush=True)
