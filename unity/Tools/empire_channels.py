"""Carve the continuous stream beds before splitting the Empire Blender grid."""
from heapq import heappop, heappush
from math import cos, sin, radians

import numpy as np

from empire_land import PITCH, sample


def _join_valleys(g, protected):
    """Join fragmented shoals through low saddles, without draining adjacent lakes.

    Start a least-cost flood at every wet boundary. When two fronts meet, keep
    just the cheapest connection between those pools, never a second shortcut.
    Use only the six edges actually present in the terrain triangulation.
    """
    width = g.shape[1]
    wet = g < 0
    passable = (g >= 0) & (g < .62) & ~protected
    passable[[0, -1], :] = False
    passable[:, [0, -1]] = False
    wet_cells = wet.ravel()
    dry = passable.ravel()
    cost = 1 + 6 * g.ravel() ** 2
    parent = list(range(g.size))

    def root(q):
        while parent[q] != q:
            parent[q] = parent[parent[q]]
            q = parent[q]
        return q

    seeds = []
    for dy, dx in ((0, 1), (1, 0), (1, -1)):
        a = np.s_[:g.shape[0]-dy, max(0,-dx):g.shape[1]-max(0,dx)]
        b = np.s_[dy:, max(0,dx):g.shape[1]+min(0,dx)]
        step = dy*width + dx
        def cells(mask):
            rows, cols = np.nonzero(mask)
            return (rows * width + cols + max(0,-dx)).tolist()

        for k in cells(wet[a] & wet[b]):
            parent[root(k)] = root(k+step)
        seeds.extend(cells(wet[a] & passable[b]))
        seeds.extend(k+step for k in cells(passable[a] & wet[b]))

    heap = []
    distance = {}
    previous = {}
    basin = {}
    for k in set(seeds):
        distance[k] = 0.
        basin[k] = root(k)
        heappush(heap, (0., k))
    connections = {}
    while heap:
        d, k = heappop(heap)
        if d != distance[k]:
            continue
        for step in (1, -1, width, -width, width-1, 1-width):
            j = k + step
            if j < 0 or j >= g.size or not dry[j]:
                continue
            if k % width in (0, width-1) and abs(k % width - j % width) > 1:
                continue
            nd = d + cost[j]*(1.4142 if abs(step) == width-1 else 1.)
            if nd < distance.get(j, 14.):
                distance[j] = nd
                previous[j] = k
                basin[j] = basin[k]
                heappush(heap, (nd, j))
            elif j in basin and basin[k] != basin[j]:
                pair = tuple(sorted((basin[k], basin[j])))
                edge = (d + distance[j], k, j)
                if edge < connections.get(pair, (24.,)):
                    connections[pair] = edge

    bed = np.zeros_like(wet)
    for _, k, j in sorted(connections.values()):
        a, b = root(basin[k]), root(basin[j])
        if a == b:
            continue
        parent[a] = b
        for p in (k, j):
            while not wet_cells[p]:
                bed.flat[p] = True
                p = previous[p]
    return bed


def carve(grid, props, records):
    """Return a new height grid. Keep the exact samples under building pads."""
    g = grid.copy()
    protected = np.zeros_like(g, dtype=bool)

    def region(x, y, reach):
        i, j = round(x/PITCH), round(y/PITCH)
        n = int(reach/PITCH)+2
        x0, y0 = max(0,i-n), max(0,j-n)
        x1, y1 = min(g.shape[1],i+n+1), min(g.shape[0],j+n+1)
        return (np.s_[y0:y1, x0:x1], np.arange(x0,x1)*PITCH-x,
                np.arange(y0,y1)[:,None]*PITCH-y)

    def reserve(x, y, r):
        area, dx, dy = region(x, y, r)
        protected[area] |= dx*dx + dy*dy <= r*r

    for x, y, _, _, deposits in records:
        # 7-unit legal radius, 1.35-unit footprint, one interpolation cell.
        reserve(x, y, 10.8 if deposits else 2.65)
        for a, b in deposits:
            reserve(a, b, 2.1)

    crossings = [p for tile in props for p in tile if p[0] in ('Bridge', 'ArchBridge')]
    lanes = []
    for _, x, _, z, yaw, sx, _, sz in crossings:
        area, dx, dy = region(x, -z, 5*sx+3)
        u, v = cos(radians(yaw)), sin(radians(yaw))
        # Both bridge models span local X = -5..5. The flow crosses local Z.
        span = np.abs(dx*u + dy*v) / (5*sx)
        flow = np.abs(dy*u - dx*v)
        head = (span > .74) & (span < 1.23) & (flow < 1.55*sz+.48)
        protected[area] |= head
        g[area][head] = np.maximum(.19, g[area][head])
        lanes.append((area, span, flow, sx))

    for area, span, flow, sx in lanes:
        d = (span/.50)**2 + (flow/(3.75+.55*sx))**4
        bed = -.82 + .84*d
        patch = g[area]
        weight = np.clip((1.65-d)/.8, 0, 1)
        patch -= (~protected[area]) * weight * np.maximum(0, patch-bed)

    thalweg = _join_valleys(g, protected)
    # Round the connecting cuts into shallow runs, including the small gaps
    # between successive deep points that sample a diagonal reach.
    y, x = np.nonzero(thalweg)
    g[y, x] = -.53 + .09*np.sin(x*.83 + y*.67)
    for i,j in ((1,0),(-1,0),(0,1),(0,-1)):
        a, b = y+i, x+j
        keep = ~protected[a,b] & (g[a,b] < 1.15)
        a, b = a[keep], b[keep]
        g[a,b] = np.minimum(g[a,b], .09 + .06*np.cos(a*.86 - b*.35))

    # A nearly dry vertex between two wet neighbours can leave a hairline of
    # water narrower than the raised mud lip. Widen those necks at the bed.
    wet = np.pad((g < 0).astype(np.uint8), 1)
    near = (wet[1:-1, :-2] + wet[1:-1, 2:] + wet[:-2, 1:-1]
            + wet[2:, 1:-1] + wet[:-2, 2:] + wet[2:, :-2])
    y, x = np.nonzero((g < 0) & (g > -.18) & ~protected & (near >= 2))
    g[y, x] = -.23 + .04*np.cos(x*.46 - y*.61)

    result = np.rint(g*512)/512
    for _, x, _, z, yaw, sx, _, _ in crossings:
        u, v = cos(radians(yaw)), sin(radians(yaw))
        if (any(sample(result, x-v*k, -z+u*k) >= 0 for k in range(-3, 4))
                or any(sample(result, x+u*k*sx, -z+v*k*sx) <= 0 for k in (-5, 5))):
            raise ValueError(f"Broken channel or landing at bridge ({x:.2f}, {-z:.2f})")
    return result
