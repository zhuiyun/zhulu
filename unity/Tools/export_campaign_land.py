"""Bake the approved Blender scene into the campaign's streamed Unity resources.

blender -b Zhulu-Capital.blend -t 6 --python-exit-code 1 \
    -P unity/Tools/export_campaign_land.py

The blend file is never saved. -- --tiles-only omits the orthographic bake.
The shared terrain apron is rebuilt from the 16 live meshes. No original
paint packs, placement rules or archived maps are rewritten.
"""
import gzip
import hashlib
import math
from pathlib import Path
import struct
import sys
import tempfile

import bpy
from mathutils import Vector
import numpy as np

STREAM = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld/Stream'
LAYERS = ('Water', 'Banks', 'Roads', 'Rocks', 'Meadow')
FACE = np.dtype([('indices', '<u2', (3,)), ('rgb', 'u1', (3,))])


def write(name, data):
    path = STREAM / (name + '.bytes')
    path.write_bytes(data)
    meta = path.with_suffix('.bytes.meta')
    if not meta.exists():
        guid = hashlib.md5(('zhulu/' + path.name).encode()).hexdigest()
        meta.write_text('fileFormatVersion: 2\nguid: ' + guid + '\n'
                        'TextScriptImporter:\n  externalObjects: {}\n  userData:\n'
                        '  assetBundleName:\n  assetBundleVariant:\n')
    print(name, len(data), flush=True)


def positions(mesh):
    result = np.empty((len(mesh.vertices), 3), np.float32)
    mesh.vertices.foreach_get('co', result.ravel())
    return result


def albedo(mesh, domain):
    attr = mesh.color_attributes['Albedo']
    assert attr.domain == domain, mesh.name
    rgba = np.empty((len(attr.data), 4), np.float32)
    attr.data.foreach_get('color_srgb', rgba.ravel())
    return np.rint(255 * rgba[:, :3]).astype('u1')


def build_sheet():
    heights = np.full((641, 961), np.nan)
    tint = np.zeros((641, 961, 3), 'u1')
    for i in range(16):
        mesh = bpy.data.meshes[f'Terrain.{i:02}']
        x, y = (i % 4)*240, (i // 4)*160
        xyz = positions(mesh).reshape(161, 241, 3)
        pixels = albedo(mesh, 'POINT').reshape(161, 241, 3)
        rect = np.s_[y:y+161, x:x+241]
        old = np.isfinite(heights[rect])
        assert np.all(xyz[:, :, 0] == 2.5 * (x + np.arange(241)))
        assert np.all(xyz[:, :, 1] == -2.5 * (y + np.arange(161))[:, None])
        assert np.array_equal(heights[rect][old], xyz[:, :, 2][old]), mesh.name
        assert np.array_equal(tint[rect][old], pixels[old]), mesh.name
        heights[rect] = xyz[:, :, 2]
        tint[rect] = pixels
    assert np.all(np.isfinite(heights)) and np.max(np.abs(heights)) < 64
    return np.pad(np.rint(heights*512).astype('<i2'), 1, mode='edge'), tint


def bake_tiles():
    halo, tint = build_sheet()
    for i in range(16):
        x, y = (i % 4)*240, (i // 4)*160
        packet = bytearray(struct.pack('<4sBB', b'ZBL1', 4, i))
        packet.extend(halo[y:y+163, x:x+243].tobytes())
        for name in LAYERS:
            mesh = bpy.data.meshes[f'{name}.{i:02}']
            nv, nf = len(mesh.vertices), len(mesh.polygons)
            assert 0 < nv < 65536 and 0 < nf <= 120000 and len(mesh.loops) == 3*nf
            xyh = np.rint(positions(mesh)*[100, -100, 512] + [2000-250*x, 2000-250*y, 0])
            assert xyh[:, :2].min() >= 0 and xyh[:, :2].max() < 65536
            assert np.max(np.abs(xyh[:, 2])) < 32768
            indices = np.empty(3*nf, np.int32)
            mesh.loops.foreach_get('vertex_index', indices)
            faces = np.empty(nf, FACE)
            faces['indices'] = indices.reshape(-1, 3)
            faces['rgb'] = albedo(mesh, 'CORNER')[::3]
            packet.extend(struct.pack('<II', nv, nf))
            packet.extend(xyh.astype('<u2').tobytes())
            packet.extend(faces.tobytes())
        write(f'Relief4_{i}', gzip.compress(packet, compresslevel=6, mtime=0))
        write(f'CampaignGround4_{i}', tint[y:y+161, x:x+241].tobytes())


def runtime_png(data):
    # Blender attaches text chunks with the host's absolute .blend path,
    # the date and wall-clock render duration. Omit these from the build,
    # copying every actual image chunk and its CRC verbatim.
    packed = bytearray(data[:8])
    offset = 8
    while offset < len(data):
        end = offset + 12 + struct.unpack_from('>I', data, offset)[0]
        if data[offset+4:offset+8] not in (b'tEXt', b'iTXt', b'zTXt'):
            packed.extend(data[offset:end])
        offset = end
    assert offset == len(data)
    return packed


def overview():
    # Orthographic north-up bake. Roads, banks, bridge decks, tree canopies,
    # strata, peak caps and crop rows are the same objects as in the close view.
    # Mutable sites, resources and moving characters are drawn live in Unity.
    scene = bpy.context.scene
    scene.timeline_markers.clear()
    for obj in scene.objects:
        if obj.type == 'LIGHT':
            obj.hide_render = True
        if obj.type == 'MESH' and not obj.data.name.startswith(
                LAYERS + ('Terrain.', 'Patch.', 'Rockdetail_', 'Bridge', 'ArchBridge')):
            obj.hide_render = True

    def link(data):
        obj = bpy.data.objects.new(data.name, data)
        scene.collection.objects.link(obj)
        return obj

    camera = link(bpy.data.cameras.new('Campaign bake'))
    camera.data.type = 'ORTHO'
    camera.data.sensor_fit = 'HORIZONTAL'
    camera.data.ortho_scale = 2400
    camera.data.clip_end = 2000
    camera.location = (1200, -800, 500)
    scene.camera = camera
    sun = link(bpy.data.lights.new('Northwest sun', 'SUN'))
    sun.data.energy = 3.8
    sun.data.angle = math.radians(6)
    sun.data.color = (1, .955, .84)
    sun.rotation_euler = Vector((.75, -.46, -.84)).to_track_quat('-Z', 'Y').to_euler()

    # A diffuse sun pass over the unlit Albedo provides a fixed distant light
    # without any moving fog, sky reflections or baked UI indicators.
    scene.world = bpy.data.worlds.new('Atlas')
    scene.world.color = (0, 0, 0)
    material = bpy.data.materials.new('Campaign bake')
    material.use_nodes = True
    nodes = material.node_tree.nodes
    nodes.clear()
    ink = nodes.new('ShaderNodeVertexColor')
    ink.layer_name = 'Albedo'
    fill = nodes.new('ShaderNodeEmission')
    fill.inputs['Strength'].default_value = .39
    diffuse = nodes.new('ShaderNodeBsdfDiffuse')
    add = nodes.new('ShaderNodeAddShader')
    out = nodes.new('ShaderNodeOutputMaterial')
    connect = material.node_tree.links.new
    connect(ink.outputs['Color'], fill.inputs['Color'])
    connect(ink.outputs['Color'], diffuse.inputs['Color'])
    connect(fill.outputs[0], add.inputs[0])
    connect(diffuse.outputs[0], add.inputs[1])
    connect(add.outputs[0], out.inputs['Surface'])
    material.cycles.emission_sampling = 'NONE'
    bpy.context.view_layer.material_override = material

    render = scene.render
    render.engine = 'CYCLES'
    render.resolution_x, render.resolution_y = 2400, 1600
    render.resolution_percentage = 100
    render.use_compositing = False
    render.use_sequencer = False
    render.image_settings.file_format = 'PNG'
    render.image_settings.color_depth = '8'
    render.image_settings.color_mode = 'RGB'
    render.image_settings.compression = 65
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.look = 'None'
    scene.view_settings.exposure = 0
    scene.cycles.samples = 6
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.seed = 72
    with tempfile.TemporaryDirectory() as d:
        render.filepath = str(Path(d)/'overview.png')
        bpy.ops.render.render(write_still=True)
        write('CampaignOverview', runtime_png(Path(render.filepath).read_bytes()))


if __name__ == '__main__':
    if '--overview-only' not in sys.argv:
        bake_tiles()
    if '--tiles-only' not in sys.argv:
        overview()
