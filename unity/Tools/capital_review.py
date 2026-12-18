"""Set road-side props and frame the final cameras in the Blender review scene."""
import bpy,sys,math
from mathutils import Vector
from pathlib import Path
dest=Path(sys.argv[sys.argv.index('--')+1]).resolve()
s=bpy.context.scene
assert dest!=Path(bpy.data.filepath).resolve()
assert s['Trunk road sections']==309 and s.get('Added highway crossings',0)>=66
def locate(model,x,z):
    return next(o for o in s.objects if o.type=='MESH' and o.data.name==model and abs(o.location.x-x)<.1 and abs(o.location.y+z)<.1)
# The market and the tent camp were centered on the carriageways.
market=locate('Market',316,908)
market.location=(316.06,-903.26,3.885)
market.rotation_euler.z=.02
camp=locate('Bandits',408,884)
camp.location=(406.16,-889.47,3.292)
# Existing close-up shots of the former village must not remain inside the hall.
def camera(frame,name,x,z,h,span,yaw,pitch,lens):
    key=next((v for v in s.timeline_markers if v.frame==frame),None)
    if key is None:
        key=s.timeline_markers.new(name,frame=frame)
        key.camera=bpy.data.objects.new(name,bpy.data.cameras.new(name))
        s.collection.objects.link(key.camera)
    key.name=name
    o=key.camera
    o.name=name
    c=o.data;c.lens=lens;c.sensor_fit='HORIZONTAL';c.sensor_width=36;c.clip_start=.06;c.clip_end=12000
    a,b=map(math.radians,(yaw,pitch))
    ray=Vector((math.sin(a)*math.cos(b),-math.cos(a)*math.cos(b),math.sin(b)))
    o.location=Vector((x,-z,h))+ray*span*lens/36
    o.rotation_euler=(-ray).to_track_quat('-Z','Y').to_euler()
    c.dof.use_dof=False
for m in list(s.timeline_markers):
    if m.frame<7 and (m.camera.location-Vector((372,-900,5))).length<135:
        camera(m.frame,'王城西路',361.6,911,6.6,101,18,35,64)
camera(7,'王城 · 中轴',372,902.3,8.65,39,-23,24,64)
camera(8,'南门 · 石板大道',372,912,8.7,64,-16,32,58)
camera(9,'宫殿 · 重檐',372,900,11.1,20,12,21,65)
camera(10,'南门 · 逐鹿',372,908.8,9.3,29,-4,11,58)
camera(11,'官道 · 西桥',361.6,911,6.6,101,18,35,64)
s.frame_end=11;s.frame_set(8)
for k in s.timeline_markers:print(k.frame,k.name,k.camera.name)
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        space=area.spaces.active
        space.overlay.show_overlays=False
        space.region_3d.view_perspective='CAMERA'
        space.shading.type='SOLID';space.shading.color_type='VERTEX'
        space.clip_end=12000
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(dest),compress=True)
