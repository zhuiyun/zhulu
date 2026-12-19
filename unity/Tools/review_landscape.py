"""Blender review of streamed meshes. Run from repository root.
pwsh -File unity/Tests/world-surface.ps1 -ExportDir path/to/existing/review
blender -b -P unity/Tools/review_landscape.py -- path/to/existing/review
Lighting, water and vegetation material are approximations. No game HUD or units.
"""
import sys,os,math,struct,gzip
from pathlib import Path
import bpy,numpy as np
from mathutils import Vector
R=Path("unity/Assets/Resources/ZhuluWorld/Stream")
def load(tile):
 b=gzip.decompress((R/f'Relief4_{tile}.bytes').read_bytes())
 g=np.frombuffer(b,'<i2',243*163,6).reshape(163,243)/512.
 off=6+243*163*2
 ls=[]
 for l in range(5):
  n,f=struct.unpack_from('<ii',b,off);off+=8
  pts=np.frombuffer(b,'<u2',n*3,off).reshape(n,3).astype(float)
  pts[:,:2]=(pts[:,:2]-2000)/100+[tile%4*600,tile//4*400]
  pts[:,2]=np.frombuffer(b,'<i2',n*3,off).reshape(n,3)[:,2]/512;off+=6*n
  faces=np.frombuffer(b,dtype=[('v','<3H'),('c','3B')],count=f,offset=off);off+=9*f
  ls.append((pts,faces['v'],faces['c']))
 return g,ls
def props(i):
 data=gzip.decompress((R/f'CampaignProps4_{i}.bytes').read_bytes())
 off=9
 for _ in range(struct.unpack_from('<H',data,5)[0]):
  names=[]
  for l in range(2):
   size=data[off];off+=1;names.append(data[off:off+size].decode());off+=size
  n=struct.unpack_from('<i',data,off)[0];off+=4
  tr=np.frombuffer(data,'<f4',n*7,off).reshape(-1,7);off+=n*28
  for v in tr:yield (*names,v)
out=Path(sys.argv[sys.argv.index('--')+1]).resolve()
bpy.ops.wm.read_factory_settings(use_empty=True)
s=bpy.context.scene
s.render.engine='CYCLES'
s.cycles.samples=20;s.cycles.max_bounces=1;s.cycles.use_denoising=False
s.render.resolution_x=1152;s.render.resolution_y=648;s.render.resolution_percentage=100
s.view_settings.view_transform='Standard'
s.world=bpy.data.worlds.new('Sky')
s.world.use_nodes=True
s.world.node_tree.nodes.get('Background').inputs[0].default_value=(.62,.73,.94,1)
s.world.node_tree.nodes.get('Background').inputs[1].default_value=1.05
bpy.ops.object.light_add(type='SUN',location=(-10,-12,15))
light=bpy.context.object;light.data.energy=2.4;light.data.angle=.12;light.data.color=(1,.89,.71)
light.rotation_euler=Vector((.55,.48,-1)).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add()
cam=bpy.context.object;s.camera=cam;cam.data.type='ORTHO'
def material(kind):
 m=bpy.data.materials.new(kind);m.use_nodes=True
 ns=m.node_tree.nodes;link=m.node_tree.links.new
 b=ns.get('Principled BSDF');b.inputs['Roughness'].default_value=.93
 b.inputs['Specular IOR Level'].default_value=.065
 node=ns.new('ShaderNodeVertexColor');node.layer_name='C'
 if kind in ['Ground','Road','Water']:
  co=ns.new('ShaderNodeTexCoord')
  noise=ns.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=3 if kind=='Water' else 1.8
  noise.inputs['Detail'].default_value=3;link(co.outputs['Object'],noise.inputs['Vector'])
  mix=ns.new('ShaderNodeMixRGB');mix.blend_type='MULTIPLY';mix.inputs[0].default_value=.32
  link(node.outputs[0],mix.inputs[1]);link(noise.outputs[0],mix.inputs[2]);link(mix.outputs[0],b.inputs[0])
 else:link(node.outputs[0],b.inputs[0])
 return m
mats={k:material(k)for k in ['Ground','Road','Water','Object']}
def mesh(key,p,f,c,kind='Object',smooth=False):
 if not len(f):return None
 d=bpy.data.meshes.new(key)
 d.from_pydata(p.tolist(),[],f.tolist());d.update()
 rgb=np.ones((len(p),4),'f')
 rgb[:,:3]=np.clip(c/255,0,1)
 attr=d.color_attributes.new('C','BYTE_COLOR','POINT')
 attr.data.foreach_set('color_srgb',rgb.ravel())
 d.materials.append(mats[kind])
 if smooth:d.polygons.foreach_set('use_smooth',np.ones(len(f),bool))
 return d
def place(d,pos=(0,0,0),yaw=0,scale=(1,1,1)):
 if d==None:return
 ob=bpy.data.objects.new(d.name,d);s.collection.objects.link(ob)
 ob.location=pos;ob.scale=scale;ob.rotation_euler.z=-math.radians(yaw)
 return ob
models={}
def model(pack,key):
 if key not in models:
  b=gzip.decompress((R/f'CampaignModel_{pack}.bytes').read_bytes())
  off=6
  for _ in range(b[4]):
   l=b[off];k=b[off+1:off+l+1].decode();off+=l+1
   n,m=struct.unpack_from('<ii',b,off);off+=8
   if not k.endswith(('Far','Mid')):
    v=np.frombuffer(b,'<f4',n*7,off).reshape(n,7)[:,:3]
    rgb=np.frombuffer(b,'u1',n*28,off).reshape(n,28)[:,24:27]
    f=np.frombuffer(b,'<u4',m,off+28*n).reshape(-1,3)
    models[k]=mesh(k,v[:,[0,2,1]],f[:,[0,2,1]],rgb)
   off+=n*28+m*4
 return models[key]
def frame(x,y,w):
 for ob in list(s.objects):
  if ob.type=='MESH':bpy.data.objects.remove(ob,do_unlink=True)
 i=x//600+4*(y//400)
 g,ls=load(i)
 X=i%4*600;Y=i//4*400
 z=g[1:-1,1:-1]
 at=z[round((y-Y)/2.5),round((x-X)/2.5)]
 slope=1.46 if (x,y) in ((1498,529),(1341,601)) else .82
 cam.location=(x,-y-100*slope,at+100);cam.rotation_euler=Vector((0,slope,-1)).to_track_quat('-Z','Y').to_euler()
 cam.data.ortho_scale=w
 def clip(p,f):
  good=(abs(p[:,0]-x)<w*.65+7)&(abs(-p[:,1]-y-slope*(p[:,2]-at))<w*.45+8)
  return good[f].any(axis=1)
 v,u=np.indices(z.shape);p=np.stack([X+2.5*u,-Y-2.5*v,z],axis=-1).reshape(-1,3)
 a=(v*241+u)[:-1,:-1].ravel();f=np.vstack([np.stack([a,a+241,a+1],1),np.stack([a+1,a+241,a+242],1)])
 c=np.fromfile(R/f'CampaignGround4_{i}.bytes','u1').reshape(-1,3)
 place(mesh('Terrain',p,f[clip(p,f)],c,'Ground',True))
 for k,(p,f,c) in enumerate(ls):
  p[:,1]*=-1;sel=clip(p,f);f=f[sel];c=c[sel]
  if not len(f):continue
  a=np.zeros_like(p);n=np.zeros(len(p))
  for j in range(3):np.add.at(a,f[:,j],c);np.add.at(n,f[:,j],1)
  a/=np.maximum(1,n[:,None])
  if k==0:
   d=-g[np.rint((-p[:,1]-Y)/2.5).astype(int)+1,np.rint((p[:,0]-X)/2.5).astype(int)+1]
   a=np.array([46,137,157])+np.clip(1-np.sqrt(np.maximum(0,d)),0,1)[:,None]*[91,79,31]
  place(mesh('Layer'+str(k),p,f,a,['Water','Object','Road','Object','Object'][k],k<3))
 for pack,key,v in props(i):
  u,h,t,r,sx,sy,sz=v
  if abs(u-x)<w*.60+4 and abs(-t-y-slope*(h-at))<w*.45+6:
   place(model(pack,key),(u,t,h),r,(sx,sz,sy))
 b=(out/f'{x}-{y}.mesh').read_bytes()
 n,m=struct.unpack_from('<ii',b)
 p=np.frombuffer(b,'<3f',n,8);c=np.frombuffer(b,'3B',n,8+12*n);f=np.frombuffer(b,'<i4',m,8+15*n).reshape(-1,3)
 place(mesh('Near',p,f[:,[0,2,1]],c))
 if x==2348:place(model('Village','Village'),(x,-y,1.90039),-12,(.5625,)*3)
 s.render.filepath=str(out/f'Zhulu-{x}.png')
 bpy.ops.render.render(write_still=True)
for view in [(1498,529,30),(1341,601,40),(2348,116,45),(2259,192,56),(833,491,78),(135,850,75)]:
 frame(*view)
