"""Blender understorey for the Empire atlas. All dimensions are in atlas units."""

from math import cos, sin, tau
from random import Random

import bmesh
from mathutils import Vector

# Crown radius in the model's native units. Grow the lower layer along the drip
# line, leaving the trees themselves to the shared instance bank.
_CROWN = {
    'Pine': 2.3, 'PineGrove': 2.8, 'Maple': 2.5, 'Peach': 2.5,
    'Bamboo': 3.0, 'Willow': 2.8, 'Forest': 4.2, 'Steppe': 4.2, 'Reeds': 2.3,
}
_UP = Vector((0, 0, 1))
_LEAVES = (
    ((45, 88, 58), (78, 134, 72), (123, 165, 72), (162, 191, 84)),
    ((67, 101, 46), (106, 145, 55), (146, 172, 65), (185, 198, 88)),
    ((113, 105, 49), (157, 140, 61), (189, 170, 76), (220, 193, 99)),
    ((42, 98, 77), (63, 131, 81), (103, 161, 86), (161, 188, 92)),
)


def _horizontal(angle):
    return Vector((cos(angle), sin(angle), 0))


def build_plants(tile_id, props, height, clear, emit):
    """Model a single, deterministic, per-face coloured BMesh per terrain chunk."""
    rng = Random(0x502430 + tile_id)
    x0, y0 = tile_id % 4 * 300, tile_id // 4 * 200
    bm = bmesh.new()
    shades = {}

    def face(a, b, c, rgb):
        bm.faces.new((a, b, c)).material_index = shades.setdefault(rgb, len(shades))

    def blades(root, size, tones, wet):
        # Two folds and a tapered tip give each leaf a different silhouette
        # from the side and from the near-vertical tactical camera.
        count = rng.randint(5, 8)
        phase = rng.random() * tau
        for i in range(count):
            angle = phase + i * tau / count + rng.uniform(-.24, .24)
            out = _horizontal(angle)
            side = _horizontal(angle + tau / 4)
            length = size * rng.uniform(.65, 1.18)
            foot = root + out * (.08 * size)
            reach = length * rng.uniform(.33, .67)
            knee = foot + out * (.29 * reach) + _UP * (.6 * length)
            tip = foot + out * reach + _UP * (length - .4 * reach)
            if wet:
                knee.z += .17 * length
                tip.z += .36 * length
            half = side * (length * (.078 if wet else .125))
            a, b, m, c, d = [bm.verts.new(p) for p in
                             (foot, knee - half, knee + _UP * (.066 * length),
                              knee + half, tip + side * rng.uniform(-.08, .08) * length)]
            face(a, b, m, tones[0])
            face(a, m, c, tones[1])
            face(m, b, d, tones[2])
            face(m, d, c, tones[3])

    def flower(root, size, wet):
        # Closed triangular stalks end in either a copper cattail or small
        # cupped five-petal flowers. Both cast a silhouette at steep angles.
        phase = rng.random() * tau
        axis = (_UP + _horizontal(phase) * .18) * size
        tip = root + axis
        ring = [_horizontal(phase + j * tau / 3) * (.037 * size) for j in range(3)]
        foot = [bm.verts.new(root + v) for v in ring]
        neck = [bm.verts.new(tip + v) for v in ring]
        for j in range(3):
            face(foot[j-1], foot[j], neck[j], (78, 117, 54))
            face(foot[j-1], neck[j], neck[j-1], (101, 141, 66))
        if wet:
            end = bm.verts.new(tip + axis * .36)
            seed = [bm.verts.new(tip + axis * .11 + v * 2.5) for v in ring]
            for j in range(3):
                face(neck[j-1], neck[j], seed[j], (111, 68, 37))
                face(neck[j-1], seed[j], seed[j-1], (154, 88, 44))
                face(seed[j-1], seed[j], end, (208, 143, 68))
        else:
            face(*neck, (244, 150, 34))
            colour = rng.choice(((252, 218, 99), (253, 239, 192), (255, 182, 83)))
            centre = bm.verts.new(tip - _UP * (.03 * size))
            for j in range(5):
                out = _horizontal(phase + j * tau / 5) * size
                side = _UP.cross(out) * .084
                rim = tip + out * .175 + _UP * (.064 * size)
                left, point, right = [bm.verts.new(p) for p in
                                      (rim - side, rim + out * .075, rim + side)]
                face(centre, left, point, colour)
                face(centre, point, right, colour)

    def shrub(root, size, tones):
        # Overlapping, skewed crowns extend below the soil on sloped banks.
        phase = rng.uniform(0, tau)
        for j in range(3):
            offset = _horizontal(phase + j * tau / 3) * (.33 * size)
            radius = size * (.64 - j * .076)
            bulb = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=radius)
            for v in bulb['verts']:
                v.co *= rng.uniform(.88, 1.12)
                v.co.y *= .84
                v.co.z *= 1.13
                v.co += root + offset + _UP * (.52 * radius)
            for v in bulb['verts']:
                for f in v.link_faces:
                    if f.verts[0] != v:
                        continue
                    relative = (f.calc_center_median().z - root.z) / radius
                    tone = tones[max(0, min(3, int(relative * 2)))]
                    f.material_index = shades.setdefault(tone, len(shades))

    # Keep a margin so unloading a tile does not remove the edge of a patch
    # from its neighbour. Filter each offshoot against the layout as well.
    occupied = set()

    def patch(x, y, species):
        scale = rng.uniform(.49, .92)
        spacing = rng.uniform(.66, 1.32)
        bearing = rng.uniform(0, tau)
        for j in range(rng.randint(2, 4)):
            angle = bearing + j * 2.4
            distance = j ** .5 * spacing
            u, v = x + cos(angle) * distance, y + sin(angle) * distance
            if not (x0 + 1 < u < x0 + 299 and y0 + 1 < v < y0 + 199):
                continue
            cell = (int(u * 1.55), int(v * 1.55))
            if cell in occupied:
                continue
            z = height(u, v)
            if z < -.055 or z > 16 or (species == 'Shore' and z > .52):
                continue
            wet = z < .37
            radius = scale * rng.uniform(.67, 1) * (.85 if wet else 1)
            if not clear(u, v, radius):
                continue
            if max(abs(height(u + dx, v + dy) - z) for dx, dy in
                   ((-.4, 0), (.4, 0), (0, -.4), (0, .4))) > .23:
                continue
            occupied.add(cell)
            root = Vector((u, -v, z - .083 * radius))
            tones = _LEAVES[3 if wet else 2 if species == 'Steppe' else
                            0 if species in ('Pine', 'PineGrove', 'Forest') else 1]
            if not wet and j == 0 and species != 'Steppe' and rng.random() < .65:
                shrub(root, radius, tones)
            else:
                blades(root, radius, tones, wet)
                if rng.random() < (.78 if wet else .23):
                    flower(root, radius * (1.39 if wet else 1.08), wet)

    try:
        # Locate water edges directly from the sculpted surface, including
        # stretches without any pre-existing reeds. Bias toward broken groups.
        shore = []
        for i in range(1, 120):
            for j in range(1, 80):
                x, y = x0 + 2.5 * i, y0 + 2.5 * j
                if -.055 < height(x, y) < .34:
                    shore.append((x, y))
        rng.shuffle(shore)
        for x, y in shore:
            if len(bm.faces) >= 1650:
                break
            patch(x, y, 'Shore')

        woods = [p for p in props if p[0] in _CROWN]
        rng.shuffle(woods)
        for name, x, y, scale in woods:
            if len(bm.faces) >= 5550:
                break
            angle = rng.uniform(0, tau)
            rim = _CROWN[name] * scale * rng.uniform(.84, 1.34)
            patch(x + cos(angle) * rim, y + sin(angle) * rim, name)

        # A small number of free-growing wildflower patches break up the open
        # plain. Sparse or mostly submerged tiles can keep a lighter batch.
        for _ in range(260):
            if len(bm.faces) >= 7460:
                break
            x, y = x0 + rng.uniform(2, 298), y0 + rng.uniform(2, 198)
            if .4 < height(x, y) < 8:
                patch(x, y, rng.choice(('Wild', 'Wild', 'Steppe')))

        if not bm.faces:
            return
        bm.verts.index_update()
        palette = list(shades)
        emit('Meadow', [tuple(v.co) for v in bm.verts],
             [tuple(v.index for v in f.verts) for f in bm.faces],
             [palette[f.material_index] for f in bm.faces])
    finally:
        bm.free()
