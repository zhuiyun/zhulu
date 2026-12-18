"""Model the Empire shoreline and water for the Blender tile exporter.

Coordinates use Blender Z-up. The incoming bed is the final terrain grid, so
cuts, beach profiles, and crests follow the same diagonals as the land mesh.
"""
from math import sin
import numpy as np


def _clip(poly, level, side):
    """Clip a convex polygon to one side of a bed elevation."""
    out = []
    a = poly[-1]
    for b in poly:
        if (a[2] < level < b[2]) or (b[2] < level < a[2]):
            # Compute the same crossing from either side of a shared edge.
            p, q = (a, b) if a[2] < b[2] else (b, a)
            t = (level - p[2]) / (q[2] - p[2])
            out.append((p[0] + t * (q[0] - p[0]), p[1] + t * (q[1] - p[1]), level))
        if side * (b[2] - level) >= 0:
            out.append(b)
        a = b
    return out


def _mix(a, b, t):
    t = max(0., min(1., t))
    return tuple(round(p + (q - p) * t) for p, q in zip(a, b))


def _swell(x, y, bed):
    # Short, interrupted standing crests modelled along the inner shoal.
    # Fade every wave component to zero at the bank.
    d = -bed
    wave = .044 * sin(.66*x + .33*y + .75*sin(.42*y))
    wave += .021 * sin(1.26*y - .28*x) + .016 * sin(.53*x - .77*y)
    lap = max(0., 1 - abs(d - .16) / .16)
    wind = .5 + .25*sin(1.1*x + .6*y) + .25*sin(.53*y - .68*x)
    return wave * min(1., d * 1.5) + .065 * lap * wind*wind


def _beach(x, y, bed):
    # Wet toe, coarse sand ridge, and a backslope tucked into the grass.
    if bed < .055:
        lift = -.014 + .038 * (bed + .055) / .11
    elif bed < .165:
        lift = .024 + .042 * (bed - .055) / .11
    else:
        lift = .066 - .079 * (bed - .165) / .135
    return bed + lift * (.87 + .16*sin(.84*x - .38*y) + .18*sin(.45*x + 1.11*y))


class _Sheet:
    def __init__(self, height):
        self.height = height
        self.index = {}
        self.vertices = []
        self.faces = []
        self.colors = []

    def vertex(self, p):
        # Weld in Blender's actual coordinate precision. Two shoal cuts
        # near a grid corner can collapse to one point at float32 precision.
        key = (float(np.float32(p[0])), float(np.float32(p[1])))
        if key not in self.index:
            self.index[key] = len(self.vertices)
            self.vertices.append((*key, self.height(*p)))
        return self.index[key]

    def add(self, polygon, color):
        a = self.vertex(polygon[0])
        b = self.vertex(polygon[1])
        for p in polygon[2:]:
            c = self.vertex(p)
            u, v, w = self.vertices[a], self.vertices[b], self.vertices[c]
            area = (v[0] - u[0])*(w[1] - u[1]) - (v[1] - u[1])*(w[0] - u[0])
            if area > 1e-7:
                self.faces.append((a, b, c))
                self.colors.append(color)
            b = c


def build_water(tile_id, grid, emit):
    """Send two indexed meshes to Blender via emit(name, verts, tris, face_rgb)."""
    grid = np.asarray(grid, dtype=np.float64)
    if grid.shape != (161, 241) or not np.isfinite(grid).all():
        raise ValueError("Empire bed must contain 161 x 241 finite heights")
    x0, y0 = tile_id % 4 * 300, tile_id // 4 * 200
    sea, coast = _Sheet(_swell), _Sheet(_beach)

    def node(i, j):
        return x0 + i*1.25, -y0 - j*1.25, float(grid[j, i])

    def ocean(poly):
        d = -sum(v[2] for v in poly) / len(poly)
        tint = _mix((114, 204, 181), (30, 118, 144), d*.68)
        if d < .16:
            x, y, _ = poly[0]
            tint = _mix(tint, (221, 241, 218), .34 + .24*sin(1.1*x + .6*y))
        sea.add(poly, tint)

    def profile(tri):
        lo, hi = min(p[2] for p in tri), max(p[2] for p in tri)
        if lo < 0:
            wet = _clip(tri, 0., -1) if hi > 0 else tri
            if lo < -.16 < hi:
                ocean(_clip(wet, -.16, -1))
                ocean(_clip(wet, -.16, 1))
            else:
                ocean(wet)
        if lo >= .30 or hi <= -.055:
            return
        # Rockier banks keep a darker, thinner-looking edge than sandbars.
        x, y, _ = tri[0]
        sand = _mix((219, 189, 131), (120, 119, 100),
                    .38*(hi-lo) + .11 + .10*sin(.63*x + .37*y))
        for a, b, color in ((-.055, .055, (126, 120, 95)), (.055, .165, sand),
                            (.165, .30, _mix(sand, (128, 115, 73), .37))):
            if lo >= b or hi < a:
                continue
            poly = _clip(tri, a, 1) if lo < a else tri
            if len(poly) >= 3 and hi > b:
                poly = _clip(poly, b, -1)
            if len(poly) >= 3:
                coast.add(poly, color)

    # Trim open water to a 2.5-unit grid. A transition fan preserves every
    # 1.25-unit shoreline or tile-boundary vertex; no T junctions across tiles.
    g = grid
    deep = np.maximum.reduce([g[j:j+160:2, i:i+240:2] for j in range(3) for i in range(3)]) < -1.05
    active = np.minimum.reduce([g[j:j+160:2, i:i+240:2] for j in range(3) for i in range(3)]) < .30
    for r, c in zip(*np.nonzero(active)):
        x, y = int(c)*2, int(r)*2
        if deep[r, c]:
            sides = (c == 0 or not deep[r, c-1], r == 79 or not deep[r+1, c],
                     c == 119 or not deep[r, c+1], r == 0 or not deep[r-1, c])
            ring = [node(x, y), node(x, y+2), node(x+2, y+2), node(x+2, y)]
            if not any(sides):
                ocean(ring)
                continue
            middle = node(x+1, y+1)
            for j, split in enumerate(sides):
                a, b = ring[j], ring[(j+1) % 4]
                if split:
                    m = node(x+(0, 1, 2, 1)[j], y+(1, 2, 1, 0)[j])
                    ocean((a, m, middle))
                    ocean((m, b, middle))
                else:
                    ocean((a, b, middle))
            continue
        for j in (y, y+1):
            for i in (x, x+1):
                a, b = node(i, j), node(i+1, j)
                c0, d = node(i, j+1), node(i+1, j+1)
                profile((a, c0, b))
                profile((d, b, c0))

    for name, mesh in (("Water", sea), ("Banks", coast)):
        if mesh.faces:
            emit(name, mesh.vertices, mesh.faces, mesh.colors)
