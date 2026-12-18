"""Blender rock forms for 万里山河. Coordinates use (map_x, -map_y, altitude)."""
from functools import lru_cache
from math import copysign, cos, sin, tau
from random import Random

import bmesh
from mathutils import Vector


@lru_cache(maxsize=2)
def _pebble_template(detail):
    """Blender's geodesic cage, subsequently weathered per individual stone."""
    bm = bmesh.new()
    try:
        bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1.0)
        bm.verts.index_update()
        return ([tuple(v.co) for v in bm.verts],
                [tuple(v.index for v in f.verts) for f in bm.faces])
    finally:
        bm.free()


def _sites(x0, y0, height, rng):
    """Find actual water crossings, talus slopes and exposed ridges on this tile."""
    step = 2.5
    grid = [[height(x0 + i*step, y0 + j*step) for i in range(121)] for j in range(81)]
    cliffs, shoals, scree = [], [], []
    for j in range(80):
        for i in range(120):
            a, b = grid[j][i:i+2]
            c, d = grid[j+1][i:i+2]
            hi, lo = max(a, b, c, d), min(a, b, c, d)
            rise = hi - lo
            if lo <= .11 and hi >= .04 and rise > .04:
                pool = shoals
            elif hi > 3 and rise > 1.85:
                pool = cliffs
            elif hi > 1.1 and .72 < rise <= 1.85:
                pool = scree
            else:
                continue
            down = Vector((a + c - b - d, c + d - a - b, 0))
            if down.length_squared < 1e-6:
                continue
            down.normalize()
            p = Vector((x0 + (i+.5)*step, -y0 - (j+.5)*step, 0))
            if pool is shoals:
                # Shift toward the wet/dry line using the local gradient.
                p += down * max(-1.22, min(1.22, ((a+b+c+d)*.25-.06)*step/rise))
            else:
                p += Vector((rng.uniform(-.83,.83), rng.uniform(-.83,.83), 0))
            pool.append((p, down))
    for pool in (cliffs, shoals, scree):
        rng.shuffle(pool)
    return cliffs, shoals, scree


def build_rocks(tile_id, height, clear, emit):
    """Loft fractured shelves and build water-worn cobbles in one tile batch."""
    rng = Random(821079 + tile_id*421)
    rand = rng.uniform
    x0, y0 = tile_id % 4 * 300, tile_id // 4 * 200
    cliffs, shoals, scree = _sites(x0, y0, height, rng)
    bm = bmesh.new()
    pigment = bm.faces.layers.int.new('stone_rgb')
    up = Vector((0, 0, 1))

    def face(vertices, color, gain):
        red, green, blue = (int(max(0, min(255, v*gain))) for v in color)
        bm.faces.new(vertices)[pigment] = red << 16 | green << 8 | blue

    def allowed(p, radius):
        # All stone centres belong to the current tile. Cross-border rock toes
        # are permitted; their full footprint is checked against exclusion zones.
        return (x0 <= p.x < x0+300 and y0 <= -p.y < y0+200
                and radius <= p.x <= 1200-radius and radius <= -p.y <= 800-radius
                and clear(p.x, -p.y, radius))

    def block(p, down, r, h, rock, large):
        if not allowed(p, 1.4*r):
            return False
        base = height(p.x, -p.y)
        if base < .86:
            return False
        along = Vector((down.y, -down.x, 0))
        n = rng.randint(7, 9) if large else rng.randint(5, 7)
        phase, depth, dip = rand(0, tau), rand(.38,.68), rand(-.31,.31)
        drift = along*rand(-.18,.18) - down*rand(.05,.23)
        # A broken superellipse gives anisotropic slab outlines without
        # regular hexagonal columns. Reuse the fracture lines up the wall.
        profile = []
        exponent = rand(.54,1.05)
        for j in range(n):
            angle = phase + tau*(j+rand(-.15,.15))/n
            u, v = (copysign(abs(t)**exponent, t) for t in (cos(angle), sin(angle)))
            offset = (along*u + down*(v*depth)) * (r*rand(.69,1.04))
            foot = p + offset
            toe = min(base, height(foot.x, -foot.y)) - r*.15
            profile.append((offset, toe, dip*u-.23*v+rand(-.09,.09)))
        # A recessed bedding plane runs through the larger exposures. Two
        # shallow lips catch light above the darker joint. Smaller broken
        # blocks only need a heel, a side wall and a chipped top bevel.
        split = rand(.24,.51)
        rings = [(0, 1, .67)]
        if large and rng.random() < .71:
            lip = rand(.81,.96)
            rings.extend([(split-.07,lip,.84), (split,lip-.12,.70), (split+.065,lip,.76)])
        elif large:
            rings.append((.31,.92,.79))
        shoulder = rand(.59,.88)
        rings.extend([(rand(.63,.81),shoulder,.92), (1,shoulder*rand(.34,.83),1.05)])
        prev = None
        for level, scale, shade in rings:
            row = []
            for delta, toe, tilt in profile:
                pos = p + delta * (scale*rand(.89,1.04) if level else 1)
                pos += drift * (r*level)
                pos.z = base + level*h*(1+tilt) if level else toe
                row.append(bm.verts.new(pos))
            if prev is None:
                bottom = bm.verts.new((p.x, p.y, min(t for _, t, _ in profile)))
                for j in range(n):
                    face((bottom, row[j], row[j-1]), rock, .63)
            else:
                for j in range(n):
                    face((prev[j-1], prev[j], row[j], row[j-1]), rock, shade*rand(.93,1.07))
            prev = row
        cap = bm.verts.new(p + drift*r + up*(base + h*rand(.99,1.16)))
        patina = (117,135,87) if base < 22 and rng.random() < .23 else rock
        for j in range(n):
            face((row[j-1], row[j], cap), patina, rand(1.03,1.17))
        return True

    def cobble(p, axis, r, rock, bank):
        if not allowed(p, 1.15*r):
            return False
        z = height(p.x, -p.y)
        if (bank and not -.35*r < z < .8) or (not bank and z < .1):
            return False
        verts, facets = _pebble_template(2 if r > .71 else 1)
        across = Vector((axis.y, -axis.x, 0))
        width, thickness = rand(.59,.92), rand(.34,.62) if bank else rand(.54,.91)
        center = p + up*(z+.13*r)
        row = []
        for x,y,w in verts:
            delta = across*(x+.09*w) + axis*(width*y) + up*(thickness*w)
            row.append(bm.verts.new(center + delta*(r*rand(.91,1.06))))
        for i,j,k in facets:
            a,b,c = row[i], row[j], row[k]
            wet = bank and a.co.z + b.co.z + c.co.z < .31
            face((a,b,c), rock, rand(.69,.81) if wet else rand(.92,1.06))
        return True

    def deposit(pool, limit, separation, kind):
        accepted = []
        for p, down in pool:
            if len(accepted) >= limit:
                break
            if any((p-q).length_squared < separation**2 for q in accepted):
                continue
            along = Vector((down.y, -down.x, 0))
            if rng.random() < .5:
                along.negate()
            rock = rng.choice([(128,134,130), (109,122,126), (139,137,122),
                               (127,124,110), (145,148,136)])
            if kind == 'cliff':
                r = rand(1.72,3.92)
                h = r*rand(.52,1.05)
                if not block(p, down, r, h, rock, True):
                    continue
                # Strata overlap along strike. Each broken step is grounded
                # independently, even where it falls on a different triangle.
                for sign in (1,-1):
                    q = p + along*(sign*r*rand(.36,1.14)) + down*(r*rand(.13,.59))
                    axis = (down + along*rand(-.43,.43)).normalized()
                    block(q, axis, r*rand(.36,.85), h*rand(.34,.93), rock, False)
                for _ in range(rng.randint(1,3)):
                    q = p + down*(r*rand(.37,.85)) + along*(r*rand(-1.08,1.08))
                    cobble(q, down, r*rand(.1,.28), rock, False)
            else:
                bank = kind == 'bank'
                r = rand(.39,.92) if bank else rand(.51,1.24)
                if not cobble(p, down, r, rock, bank):
                    continue
                for sign in (1,-1,1):
                    q = p + along*(sign*r*rand(.67,1.72)) + down*(r*rand(-.56,.82))
                    cobble(q, down, r*rand(.23,.58), rock, bank)
            accepted.append(p)

    try:
        deposit(cliffs, 49, 8.5, 'cliff')
        deposit(shoals, 49, 4.2, 'bank')
        deposit(scree, 22, 5, 'scree')
        if not bm.faces:
            return
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
        bm.verts.index_update()
        triangles, colors = [], []
        for f in bm.faces:
            triangles.append(tuple(v.index for v in f.verts))
            rgb = f[pigment]
            colors.append((rgb >> 16, rgb >> 8 & 255, rgb & 255))
        emit('Rocks', [tuple(v.co) for v in bm.verts], triangles, colors)
    finally:
        bm.free()
