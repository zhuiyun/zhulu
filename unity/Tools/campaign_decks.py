"""Extract walkable bridge profiles from the finished Blender scene.

deck(obj) returns ordered (east, south, elevation, walkable half-width)
in campaign units, from one landing to the other. No Unity dependencies.
"""
from functools import lru_cache
from math import hypot, isfinite

from mathutils import Vector
from mathutils.bvhtree import BVHTree


@lru_cache(maxsize=8)
def _straight(mesh):
    # Only three straight bridge meshes exist. Cast at the middle of each
    # slab/plank to avoid narrow joints. The centre line is clear of parapets,
    # and the downward ray stops at the first surface, never the substructure.
    stone = mesh.name == 'ArchBridge'
    count, width = (40, 1.14) if stone else (54, 1.09)
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices],
                               [f.vertices[:] for f in mesh.polygons],
                               all_triangles=True)
    xs = [-4.99] + [-5 + 10*(i+.5)/count for i in range(count)] + [4.99]
    points = []
    for x in xs:
        hit = tree.ray_cast((x, 0, 4), (0, 0, -1))[0]
        if hit is None or hit.z < .04:
            raise ValueError((mesh.name, 'missing deck', x))
        points.append((hit, Vector((0, width, 0))))
    return points


def _trestle(mesh):
    # capital_crossings.long_crossing() writes each bent plank as two
    # transverse rings of four vertices, in route order, before any supports.
    # The final two corners on each ring are the actual upper deck edges.
    v = mesh.vertices
    points = []
    for i in range(0, len(v)-7, 8):
        if not all(abs((v[j+3].co - v[j+2].co).length - 4.32) < .001
                   and abs(v[j+3].co.z - v[j].co.z - .142) < .001
                   for j in (i, i+4)):
            break
        for j in (i, i+4):
            a, b = v[j+2].co, v[j+3].co
            p = (a+b)*.5
            side = (b-a).normalized()*1.9
            if j == i and points:
                # Meet the last plank in the middle of the 8 mm board gap.
                if (p-points[-1][0]).length > .02:
                    raise ValueError((mesh.name, 'broken deck', i))
                points[-1] = ((points[-1][0]+p)*.5, side)
            else:
                points.append((p, side))
    return points


def deck(obj):
    mesh = obj.data
    if mesh.name.startswith('BridgeTrestle_'):
        local = _trestle(mesh)
    elif mesh.name in ('Bridge', 'BridgeCreek', 'ArchBridge'):
        local = _straight(mesh)
    else:
        raise ValueError('Unknown bridge ' + mesh.name)
    if not 2 <= len(local) <= 512:
        raise ValueError((mesh.name, 'sample count', len(local)))
    result = []
    transform = obj.matrix_world
    linear = transform.to_3x3()
    for p, side in local:
        p = transform @ p
        side = linear @ side
        sample = (p.x, -p.y, p.z, hypot(side.x, side.y))
        if not all(map(isfinite, sample)) or sample[3] <= 0:
            raise ValueError((obj.name, 'invalid sample', sample))
        result.append(sample)
    return result
