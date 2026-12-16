"""Export three original System G6 outfits and rigs with Blender 4.3.

Only select existing meshes, preserve the artist's weights and animation
keys, and remap names to the game's action states. No modelling operations.
"""
from hashlib import sha256
from subprocess import run
from pathlib import Path
import bpy
def export(role,source):
    bpy.ops.wm.open_mainfile(filepath=str(source / 'modular_rpg_characters/human_male.blend'),load_ui=False,use_scripts=False)
    rig=bpy.data.objects['human_male']
    for col in bpy.data.collections:
        col.hide_viewport=False
    bpy.context.view_layer.update()
    fighter=role=='bowman'
    outfit=(['medium_armor','head_2','hair_3','light_boots_2','light_gloves'] if fighter else
            ['light_armor_2','head_default','hair_1','light_boots_2','hands_default'])
    if role=='guard':
        outfit=['heavy_armor','head_3','heavy_helmet','heavy_boots','heavy_gloves']
    parts=[bpy.data.objects['human_male_'+p] for p in outfit]
    for obj in parts:
        if not obj.parent:
            obj.parent=rig
            obj.modifiers.new('Armature','ARMATURE').object=rig
    if role!='worker':
        # The companion file has the original accessory, already parented to
        # the same socket on the same humanoid. Keep the bind-space geometry.
        library=source / 'modular_rpg_characters_IK_rig_for_animating/animations_bake_human_male.blend'
        with bpy.data.libraries.load(str(library),link=False) as (_,target):
            target.objects=['bow'] if fighter else ['main_hand_sword_old','shield_old']
        for index,prop in enumerate(target.objects):
            bpy.context.collection.objects.link(prop)
            socket=prop.parent_bone
            prop.parent.data.pose_position='REST'
            bpy.context.view_layer.update()
            original=prop.matrix_world.copy()
            prop.parent=rig
            prop.parent_type='OBJECT'
            prop.matrix_parent_inverse.identity()
            prop.matrix_basis.identity()
            prop.data.transform(original)
            group=prop.vertex_groups.new(name=socket)
            group.add([v.index for v in prop.data.vertices],1.0,'REPLACE')
            prop.modifiers.new('Armature','ARMATURE').object=rig
            prop.data.materials[0].name='Main' if index==0 else 'Badge'
            parts.append(prop)
    for obj in bpy.context.scene.objects:
        obj.select_set(obj==rig or obj in parts)
    bpy.context.view_layer.objects.active=rig
    clips={'idle':'Idle','run':'Run','death':'Death'}
    clips.update({'cast_two_handed_bow':'Run_swordAttack','idle_combat_two_handed_bow':'Alert'} if fighter else
                 {'gathering':'Gather','cast_main_hand_melee':'Run_swordAttack'})
    if role=='guard':
        clips={'idle':'Idle','run':'Run','death':'Death','cast_main_hand_melee':'Run_swordAttack',
               'idle_combat_main_hand_melee':'Alert','cast_off_hand_shield':'Block'}
    for a in list(bpy.data.actions):
        if a.name.startswith('human_male_') and a.name[11:] in clips:
            a.name=clips[a.name[11:]]
        else:
            bpy.data.actions.remove(a)
    bpy.context.view_layer.update()
    bpy.ops.export_scene.gltf(filepath=str(source / ('raw-'+role+'.glb')),export_format='GLB',use_selection=True,
                             export_animations=True,export_force_sampling=True,export_animation_mode='ACTIONS',
                             export_anim_slide_to_zero=True,export_try_sparse_sk=False,
                             export_copyright='System G6, CC0 1.0')

if __name__ == '__main__':
    base=Path(__file__).resolve().parent
    source=base.parents[3]/'tmp'/'recruits'
    source.mkdir(parents=True, exist_ok=True)
    for filename, digest in [
        ('modular_rpg_characters.7z','ef53003c6b29798a634fb27a3f9fc3181a2c02b217689744f2944fc5fcc0fd99'),
        ('modular_rpg_characters_ik_rig_for_animating.7z','5e97fcbb17c23c6d84e085a54ea32c8a4fe0ee471a1d9b41bff9dead40e75aaf')]:
        archive=base/filename
        if sha256(archive.read_bytes()).hexdigest()!=digest:
            raise ValueError('Unexpected source archive: '+filename)
        run(['tar','-xf',str(archive),'-C',str(source)],check=True)
    for role in ['worker','bowman','guard']:
        export(role,source)

