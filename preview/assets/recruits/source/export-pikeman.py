"""Run from the project root using Blender 4.3.0's Python module (bpy).

Export only the artist's rigged character and accessory. Preserve the author's
five action clips and rename them for the game's existing animation states.
The source .blend is opened with embedded scripts disabled and never saved.
"""
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile
import bpy

base = Path(__file__).resolve().parent
project = base.parents[3]
archive = base.parents[1] / 'units' / 'medieval-soldier.zip'
assert sha256(archive.read_bytes()).hexdigest() == '706b926defd2d3165a9b30e1e8260caf84888d634848d7e4e92573ad99388c72'
source = project / 'tmp' / 'recruits'
with ZipFile(archive) as package:
    package.extract('medieval-soldier/soldier-20.blend', source)
bpy.ops.wm.open_mainfile(
    filepath=str(source / 'medieval-soldier/soldier-20.blend'),
    load_ui=False, use_scripts=False)

# The source has a world-space Copy Transforms constraint on an independent
# costume object. Express the exact same rigid movement in the bind pose so
# it is portable to glTF players with no support for Blender constraints.
rig=bpy.data.objects['armature']
body=bpy.data.objects['guard']
piece=bpy.data.objects['spear']
copy=piece.constraints['Copy Transforms']
assert copy.target==rig and copy.subtarget=='hand.R' and copy.influence==1 and copy.mix_mode=='REPLACE'
assert copy.target_space=='WORLD' and copy.owner_space=='WORLD' and copy.head_tail==0
bone=rig.data.bones[copy.subtarget]
piece.constraints.remove(copy)
piece.animation_data_clear()
piece.parent=rig
piece.data.transform(bone.matrix_local)
piece.matrix_basis.identity()
group=piece.vertex_groups.new(name=bone.name)
group.add([v.index for v in piece.data.vertices],1.0,'REPLACE')
piece.modifiers.new('Armature','ARMATURE').object=rig
piece.data.materials.append(bpy.data.materials.new('Main'))
for old,new in {'armor_clothe':'Armor','shoes':'Boots','belt':'Main_Dark','skin':'Skin','helmet':'Grey'}.items():
 bpy.data.materials[old].name=new
for old,new in {'idle_stand':'Idle','idle_walk':'Walking','alerted_walk':'Run','alerted_stand':'Alert','hit_spear':'Run_swordAttack'}.items():
 bpy.data.actions[old].name=new
for obj in bpy.context.scene.objects: obj.select_set(obj in [rig,body,piece])
bpy.context.view_layer.objects.active=rig
bpy.context.view_layer.update()
bpy.ops.export_scene.gltf(filepath=str(base.parent / 'pikeman.glb'),export_format='GLB',use_selection=True,export_animations=True,export_force_sampling=True,export_animation_mode='ACTIONS',export_anim_slide_to_zero=True,export_try_sparse_sk=False,export_copyright='mujtaba-io, CC0 1.0')
