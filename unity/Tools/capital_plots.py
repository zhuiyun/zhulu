"""Bake the legal capital and town plots from the actual Blender terrain and roads.

blender -b Zhulu-Capital.blend --python-exit-code 1 -P Tools/capital_plots.py
The original ZLW1 packet remains untouched. Only the player's chosen layout is
copied into the save, where it can also be used by headless simulation/replay.
"""
import struct
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from empire_land import layout, ROOT

OUT = ROOT / 'CampaignPlots.bytes'
FOUND, TOWN = 14, 28


def positions(mesh):
    xyz = np.empty((len(mesh.vertices), 3), 'f')
    mesh.vertices.foreach_get('co', xyz.ravel())
    return xyz


def read_scene():
    terrain = np.empty((641, 961))
    roads = []
    for tile in range(16):
        u, v = tile % 4 * 240, tile // 4 * 160
        mesh = bpy.data.meshes[f'Terrain.{tile:02}']
        terrain[v:v+161, u:u+241] = positions(mesh)[:, 2].reshape(161, 241)
        mesh = bpy.data.meshes[f'Roads.{tile:02}']
        indices = np.empty((len(mesh.polygons), 3), 'i')
        mesh.loops.foreach_get('vertex_index', indices.ravel())
        roads.append(positions(mesh)[indices, :2] * [1, -1])
    obstacles = []
    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH':
            continue
        if obj.name.startswith('Patch.'):
            name = obj['species']
            if not any(word in name for word in ('Pine', 'Bamboo', 'Evergreen', 'Birch',
                       'Maple', 'Elm', 'Gold', 'Green', 'Willow', 'Boulder', 'Rock', 'Peak',
                       'Cliff', 'Field')):
                continue
            v = positions(obj.data)
            scale = np.empty_like(v)
            obj.data.attributes['Scale'].data.foreach_get('vector', scale.ravel())
            r = np.maximum(scale[:, 0], scale[:, 1]) * (2. if 'Boulder' in name else 1.42)
            obstacles.append(np.column_stack([v[:, 0], -v[:, 1], r]))
        elif obj.data.name.startswith(('Rockdetail', 'Bridge', 'ArchBridge', 'City', 'Pass', 'Market')):
            x, y, _ = obj.location
            obstacles.append(np.array([[x, -y, 3.3]]))
    roads = np.concatenate(roads)
    return terrain, roads, roads.min(1), roads.max(1), np.concatenate(obstacles)


def height(grid, x, y):
    # Same diagonal and 2.5 cell vertex spacing as the playable terrain.
    u, v = np.clip(x / 2.5, 0, 959.9999), np.clip(y / 2.5, 0, 639.9999)
    i, j = u.astype(int), v.astype(int)
    u, v = u-i, v-j
    a, b, c, d = grid[j, i], grid[j, i+1], grid[j+1, i], grid[j+1, i+1]
    return np.where(u+v <= 1, a*(1-u-v)+b*u+c*v, d*(u+v-1)+b*(1-v)+c*(1-u))


def road_free(points, faces):
    # Test exact triangle containment and distance to each paved edge. Skip all
    # triangles in other parts of the map before doing per-plot calculations.
    result = np.ones(len(points), bool)
    if len(faces):
        lo, hi = faces.min(1)-1., faces.max(1)+1.
        for i, p in enumerate(points):
            near = faces[np.all((lo <= p) & (hi >= p), axis=1)] - p
            if len(near) == 0:
                continue
            e = np.roll(near, -1, axis=1)-near
            cross = near[:, :, 0]*e[:, :, 1] - near[:, :, 1]*e[:, :, 0]
            inside = np.all(cross >= 0, axis=1) | np.all(cross <= 0, axis=1)
            t = np.clip(-(near*e).sum(2)/np.maximum(1e-8, (e*e).sum(2)), 0, 1)
            if inside.any() or ((near+e*t[:, :, None])**2).sum(2).min() < 1.:
                result[i] = False
    return result


def masks(record, terrain, roads, low, high, obstacles):
    a, b, _, _, resources = record
    x, y = a*2, b*2
    deposits = [(2*u-x, 2*v-y) for u, v in resources]
    local = obstacles[(abs(obstacles[:, 0]-x) < 37) & (abs(obstacles[:, 1]-y) < 37)]
    v, u = np.mgrid[-TOWN:TOWN+1, -TOWN:TOWN+1]
    valid = u*u+v*v <= TOWN*TOWN
    samples = np.array([height(terrain, x+u+dx, y+v+dy)
                        for dx in (-1.25, 0, 1.25) for dy in (-1.25, 0, 1.25)])
    valid &= (samples.min(0) > .45) & (np.ptp(samples, axis=0) <= .45)
    for dx, dy in deposits:
        valid &= (u-dx)**2+(v-dy)**2 >= 4.3**2
    for ox, oy, r in local:
        valid &= (u+x-ox)**2+(v+y-oy)**2 >= (r+1.)**2
    near = roads[np.all((low <= [x+30, y+30]) & (high >= [x-30, y-30]), axis=1)]
    valid[valid] = road_free(np.column_stack([x+u[valid], y+v[valid]]), near)

    # The central plaza is graded. Check the full 19x19 wall envelope and
    # guard assembly strip, not only a single height at the intended origin.
    v, u = np.mgrid[-FOUND:FOUND+1, -FOUND:FOUND+1]
    castle = u*u+v*v <= FOUND*FOUND
    h = height(terrain, x+u, y+v)
    for dx in range(-9, 10):
        for dy in range(-8, 11):
            z = height(terrain, x+u+dx, y+v+dy)
            castle &= (z > .13) & (abs(z-h) < .17)
    for dx in (-3, 0, 3):
        for dy in (11, 12, 13, 14):
            z = height(terrain, x+u+dx, y+v+dy)
            castle &= (z > .13) & (abs(z-h) < .48)
    for dx, dy in deposits:
        castle &= (abs(dx-u) >= 13) | (dy-v < -11) | (dy-v >= 14)
        castle &= (abs(dx-u) >= 6) | (dy-v < -11) | (dy-v >= 17)
    for ox, oy, r in local:
        castle &= (abs(ox-x-u) >= 9+r) | (oy-y-v <= -8-r) | (oy-y-v >= 10+r)
    print('Plots', x, y, 'origin', castle[FOUND, FOUND], 'capital', castle.sum(),
          'ordinary', valid.sum(), flush=True)
    assert castle[FOUND, FOUND] and castle.sum() > 1 and valid.sum() > 200
    return castle, valid


def write_rules():
    records, seeds = layout()
    scene = read_scene()
    out = bytearray(struct.pack('<4sBBB', b'ZCP1', 12, FOUND, TOWN))
    for index in range(12):
        site, = struct.unpack_from('<H', seeds, index*72*2)
        record = records[site]
        out += struct.pack('<HHH', site, 2*record[0], 2*record[1])
        for grid in masks(record, *scene):
            for row in grid:
                bits = sum(1 << i for i, allowed in enumerate(row) if allowed)
                out += bits.to_bytes(4 if len(row) <= 32 else 8, 'little')
    OUT.write_bytes(out)
    print('Baked campaign plot packet', OUT, len(out))


if __name__ == '__main__':
    write_rules()
