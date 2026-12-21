"""Crowned earth roads for the Empire Blender bake. Coordinates are in map units."""
from collections import defaultdict
from math import acos, atan2, ceil, cos, dist, floor, hypot, pi, sin
from random import Random

# The cross section is shared with the strategic walking surface. Raised
# shoulders, two compressed wheel tracks, a convex spine and buried margins.
_OFFSETS = (-1., -.77, -.48, -.32, 0., .32, .48, .77, 1.)
_RISE = (-.023, .063, .081, .054, .094, .054, .081, .063, -.023)
_SWATCHES = ((130, 106, 67), (184, 145, 93), (155, 114, 76), (207, 164, 108),
             (202, 159, 103), (159, 119, 78), (183, 145, 93), (138, 113, 68))
_PITCH = 1.25
_MAIN = (.58+.28*.667059, _OFFSETS, _RISE, _SWATCHES)
# Narrow settlement approaches use a lighter, worn-earth section.
_SPUR = (.36, (-1., -.54, 0., .54, 1.),
         (-.015, .039, .067, .041, -.015),
         ((151, 122, 75), (201, 159, 99), (194, 154, 97), (158, 125, 76)))
_TRAIL = (.28, *_SPUR[1:])


class _Lane(list):
    """Carry the road section even after trimming away both building centres."""
    def __init__(self, points, section):
        super().__init__(points)
        self.section = section


def _mix(a, b, t):
    return a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t


def _nearest(a, b, p):
    x, y = b[0]-a[0], b[1]-a[1]
    t = ((p[0]-a[0])*x+(p[1]-a[1])*y)/max(x*x+y*y, 1e-10)
    return _mix(a, b, min(1., max(0., t)))


def _bypass(path, p, radius):
    """Join the inbound and outbound roads with a tangent arc around a site."""
    hits = [i for i, (a, b) in enumerate(zip(path, path[1:]))
            if dist(_nearest(a, b, p), p) < radius]
    if not hits:
        return path
    i, j = hits[0], hits[-1]+1
    while i and dist(path[i], p) < 1.12*radius:
        i -= 1
    while j+1 < len(path) and dist(path[j], p) < 1.12*radius:
        j += 1
    a, b = path[i], path[j]
    if min(dist(a, p), dist(b, p)) < radius:
        return path
    # Limit displacement to a local bend. A very long tangent would move
    # nearby junctions or drag the rest of the road through another building.
    prefix, suffix = path[:i+1], path[j:]
    x, y = (_nearest(path[k],path[k+1],p) for k in (hits[0], hits[-1]))
    if dist(a,x) > 2.8*radius:
        a = _mix(x,a,1.82*radius/dist(a,x))
        prefix.append(a)
    if dist(b,y) > 2.8*radius:
        b = _mix(y,b,1.82*radius/dist(b,y))
        suffix.insert(0,b)
    u, v = (atan2(y-p[1], x-p[0]) for x, y in (a, b))
    turn = (v-u+pi) % (2*pi)-pi
    side = 1 if turn >= 0 else -1
    left, right = (acos(radius/dist(z, p)) for z in (a, b))
    span = abs(turn)-left-right
    arc = []
    if span > 0:
        n = ceil(span/.65)
        for k in range(n+1):
            angle = u+side*(left+span*k/n)
            arc.append((p[0]+radius*cos(angle), p[1]+radius*sin(angle)))
    return prefix+arc+suffix


def _trails(camp, resources):
    """Fork the two closest cart paths outside the market square."""
    def bearing(p):
        return atan2(p[1]-camp[1], p[0]-camp[0])
    gap, a, b = min((abs((bearing(a)-bearing(b)+pi)%(2*pi)-pi), a, b)
                    for a in resources for b in resources if a < b)
    fork = None
    if gap < 1.85:
        mid = _mix(a, b, .5)
        fork = _mix(camp, mid, (4.7-gap*.93)/dist(camp, mid))
    paths = []
    for i, end in enumerate(resources):
        shared = fork and end in (a, b)
        points = []
        if not shared or end == a:
            target = fork if shared else end
            points.append(_mix(camp, target, 1.93/dist(camp, target)))
        if shared:
            points.append(fork)
        start = points[-1]
        dx, dy = end[0]-start[0], end[1]-start[1]
        bow = .072 if i%2 else -.068
        mid = _mix(start, end, .51)
        points.append((mid[0]-dy*bow, mid[1]+dx*bow))
        points.append(_mix(end, points[-1], 1.12/dist(end, points[-1])))
        paths.append(_Lane(points, _TRAIL))
    return paths


def _approach(camp, resources, trails, nearby, links):
    """Use an existing cart path for the last stretch into town. Stop at the
    nearest highway, or use one surveyed approach when outside the network.
    """
    anchors = []
    for path in trails:
        for a, b in zip(path, path[1:]):
            for i in range(5):
                q = _mix(a, b, i/4)
                if dist(q, camp) > 2.85 and min(dist(q, d) for d in resources) > 2.05:
                    anchors.append(q)
    if not anchors:
        return
    candidates = []
    for c, d in nearby:
        for path in trails:
            for a, b in zip(path, path[1:]):
                if _cross(c,d,a)*_cross(c,d,b) < 0 and _cross(a,b,c)*_cross(a,b,d) < 0:
                    return
        for a in anchors:
            b = _nearest(c, d, a)
            if dist(a,b) < .86:
                return
            candidates.append((dist(a,b), a, [b]))
    for path in links:
        # Follow the source path outside the already levelled camp clearing.
        for i, p in enumerate(path):
            if dist(camp, p) >= 10.5:
                # Keep a surveyed bend when it sits just outside the clearing.
                start = _mix(p, path[i-1], (dist(camp,p)-10.5)/dist(p,path[i-1]))
                tail = [start]+path[i:]
                length = sum(dist(a,b) for a,b in zip(tail, tail[1:]))
                candidates.extend((dist(a,start)+length, a, tail) for a in anchors)
                break
    if candidates:
        _, start, tail = min(candidates)
        path = _bypass([start]+tail, camp, 2.68)
        for p in resources:
            path = _bypass(path, p, 1.95)
        return _Lane(path, _SPUR)


def filter_paths(paths, records):
    """Bake the visible network without touching the campaign travel graph."""
    camps = {(x,y): spots for x,y,_,_,spots in records if spots}
    links = defaultdict(list)
    highways = []
    local = defaultdict(list)
    for path in paths:
        if path[0] in camps:
            if path[-1] not in camps[path[0]]:
                links[path[0]].append(path)
            continue
        # Setbacks use the original 1200 x 800 coordinates. Limit the search
        # to nearby camps so the full set of roads can be baked in Blender.
        xs, ys = zip(*path)
        x0, x1, y0, y1 = min(xs)-22, max(xs)+22, min(ys)-22, max(ys)+22
        near = [c for c in camps if x0 < c[0] < x1 and y0 < c[1] < y1]
        for c in near:
            path = _bypass(path, c, 5.35)
            for p in camps[c]:
                path = _bypass(path, p, 2.5)
        highways.append(path)
        for c in near:
            local[c].extend((a,b) for a,b in zip(path,path[1:]) if dist(c,_nearest(a,b,c)) <= 15)
    for c, spots in camps.items():
        trails = _trails(c, spots)
        spur = _approach(c, spots, trails, local[c], links[c])
        if spur:
            highways.append(spur)
        highways.extend(trails)
    return highways


def _cross(a, b, c):
    return (b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0])


def _clip(poly, distances):
    """Cut a convex polygon, interpolating bed elevation and pavement thickness."""
    out = []
    a, d = poly[-1], distances[-1]
    for b, e in zip(poly, distances):
        if d < 0 < e or e < 0 < d:
            t = d/(d-e)
            out.append(tuple(x + t*(y-x) for x, y in zip(a, b)))
        if e >= 0:
            out.append(b)
        a, d = b, e
    return out


def _subtract(poly, quad):
    """At forks and intersections the first road owns the shared footprint."""
    inside = poly
    outside = []
    for i, b in enumerate(quad):
        a = quad[i-1]
        distances = [_cross(a, b, p) for p in inside]
        if max(distances) <= 1e-8:
            return [poly]
        if min(distances) < -1e-8:
            outside.append(_clip(inside, [-v for v in distances]))
            inside = _clip(inside, distances)
    return outside


def _sections(path, half_width, offsets):
    """Round bends with a tangent cut, then miter the variable-width profile."""
    points = []
    for p in path:
        x, y = map(float, p)
        if not points or hypot(x-points[-1][0], y-points[-1][1]) > 1e-5:
            points.append((x, y))
    if len(points) < 2:
        return

    def direction(a, b):
        x, y = b[0]-a[0], b[1]-a[1]
        size = hypot(x, y)
        return x/size, y/size, size

    curve = [points[0]]
    for a, b, c in zip(points, points[1:], points[2:]):
        dx, dy, u = direction(a, b)
        ex, ey, v = direction(b, c)
        cut = min(.26*u, .26*v, 1.6)
        if cut >= .9 and dx*ex + dy*ey < .91:
            curve.extend(((b[0]-dx*cut, b[1]-dy*cut), (b[0]+ex*cut, b[1]+ey*cut)))
        else:
            curve.append(b)
    curve.append(points[-1])
    stops = []
    for a, b in zip(curve, curve[1:]):
        _, _, size = direction(a, b)
        count = ceil(size/4.3)
        for j in range(count):
            x,y = _mix(a, b, j/count)
            # Soft deviations at intermediate samples keep junctions pinned.
            bend = (sin(.44*x+.23*y)+sin(.17*x-.52*y))*.11/size if j else 0.
            if a > b:
                bend = -bend
            stops.append((x-(b[1]-a[1])*bend, y+(b[0]-a[0])*bend))
    stops.append(curve[-1])
    for i, (x, y) in enumerate(stops):
        a = direction(stops[max(0, i-1)], stops[max(1, i)])
        b = direction(stops[min(i, len(stops)-2)], stops[min(i+1, len(stops)-1)])
        dx, dy = a[0]+b[0], a[1]+b[1]
        width = half_width*(1+.074*sin(x*.81+y*.39)+.051*sin(x*.27-y*.51))
        factor = width/max(1., dx*a[0]+dy*a[1])
        yield [(x-dy*factor*u, y+dx*factor*u) for u in offsets]


def _profile(a, b, rise, height):
    """Trace every terrain grid and diagonal break. Retain only changes in
    grade that would visibly bury or suspend a track, even on a steep pass.
    """
    x, y = a
    dx, dy = b[0]-x, b[1]-y
    cuts = {0., 1.}
    for start, span in ((x, dx), (y, dy), (x+y, dx+dy)):
        if abs(span) < 1e-8:
            continue
        lo, hi = sorted((start, start+span))
        for i in range(floor(lo/_PITCH)+1, ceil(hi/_PITCH)):
            t = (i*_PITCH-start)/span
            if 1e-6 < t < .999999:
                cuts.add(round(t, 7))
    points = []
    for t in sorted(cuts):
        u, v = x+t*dx, y+t*dy
        bed = float(height(u, v))
        points.append((t, (u, v, bed, rise)))

    def simplify(i, j):
        t0, p = points[i]
        t1, q = points[j]
        peak, split = 1., None
        for k in range(i+1, j):
            t, r = points[k]
            delta = p[2] + (q[2]-p[2])*(t-t0)/(t1-t0) - r[2]
            # Buried shoulders are intentional. Keep the ruts above grade.
            value = max(-delta/(.036 if rise > 0 else .057), delta/.058)
            if value > peak:
                peak, split = value, k
        if split is None:
            return [points[i]]
        return simplify(i, split) + simplify(split, j)
    return simplify(0, len(points)-1) + [points[-1]]


def _strip(p, q):
    """Zipper independently simplified profiles without hanging vertices."""
    i = j = 0
    while i+1 < len(p) or j+1 < len(q):
        a, b = p[i][1], q[j][1]
        if j+1 == len(q) or i+1 < len(p) and p[i+1][0] <= q[j+1][0]:
            i += 1
            yield [a, b, p[i][1]]
        else:
            j += 1
            yield [a, b, q[j][1]]


def build_roads(tile_id, lanes, height, emit, camps=()):
    """Emit one indexed, Z-up Blender mesh, trimmed to this 300 x 200 tile."""
    x0, y0 = tile_id % 4 * 300, tile_id // 4 * 200
    borders = ((0, x0, 1), (0, x0+300, -1), (1, y0, 1), (1, y0+200, -1))
    vertices, triangles, colors = [], [], []
    indices = {}
    occupied = defaultdict(list)
    supports, rises = [], []
    edges = {}

    def vertex(x, y, rise):
        # Snap before sampling and testing winding. A thin clipped tip can
        # otherwise invert when the Unity packet quantizes its coordinates.
        key = (round(x*200), round(y*200), round(rise*512))
        if key not in indices:
            u, v = key[0]/200, key[1]/200
            bed = float(height(u, v))
            indices[key] = len(vertices)
            vertices.append((u, -v, round((bed+rise)*512)/512))
            supports.append(bed)
            rises.append(rise)
        return indices[key]

    def split(i, j):
        key = (i, j) if i < j else (j, i)
        if key not in edges:
            a, b = vertices[i], vertices[j]
            mid = None
            if max(abs(a[0]-b[0]), abs(a[1]-b[1])) > .14:
                x, y = (a[0]+b[0])*.5, -(a[1]+b[1])*.5
                gap = (supports[i]+supports[j])*.5 - height(x, y)
                if gap < -.044 or gap > .06:
                    mid = vertex(x, y, (rises[i]+rises[j])*.5)
            edges[key] = mid
        return edges[key]

    def pave(a, b, c, rgb, depth=0):
        # Recheck the diagonals between the wheel tracks. A diagonal can span
        # a ridge that neither of the two longitudinal profiles encounters.
        area = _cross(vertices[a], vertices[b], vertices[c])
        if abs(area) < 7e-5:
            return
        if depth < 6:
            best, cut = 0., None
            for i, j, k in ((a,b,c), (b,c,a), (c,a,b)):
                mid = split(i, j)
                if mid is None:
                    continue
                v, w = vertices[i], vertices[j]
                length = (v[0]-w[0])**2+(v[1]-w[1])**2
                if length > best and .1 < _cross(v, vertices[mid], vertices[k])/area < .9:
                    best, cut = length, (i, mid, j, k)
            if cut is not None:
                i, mid, j, k = cut
                pave(i, mid, k, rgb, depth+1)
                pave(mid, j, k, rgb, depth+1)
                return
        va, vb, vc = vertices[a], vertices[b], vertices[c]
        ux, uy, uz = vb[0]-va[0], vb[1]-va[1], vb[2]-va[2]
        vx, vy, vz = vc[0]-va[0], vc[1]-va[1], vc[2]-va[2]
        nx, ny, nz = uy*vz-uz*vy, uz*vx-ux*vz, ux*vy-uy*vx
        nlen = (nx*nx + ny*ny + nz*nz) ** .5
        if nlen <= 1e-9 or abs(nz) / nlen < .906:
            return
        triangles.append((a, b, c) if area > 0 else (a, c, b))
        colors.append(rgb)

    def add(poly, rgb):
        if len(poly) < 3:
            return
        a, b, *rest = [vertex(x, y, rise) for x, y, _, rise in poly]
        for c in rest:
            pave(a, b, c, rgb)
            b = c

    def gravel(start, end, width, rng):
        # Small angular pieces of packed stone emerge from the shoulders.
        # Keep each complete stone on a single tile and off the wet banks.
        length = dist(start[len(start)//2], end[len(end)//2])
        if length < .7 or rng.random() > length*.22:
            return
        side = rng.choice((0, -1))
        t = rng.uniform(.25, .75)
        for _ in range(rng.choice((1, 1, 2, 3))):
            u = t+rng.uniform(-.15, .15)
            p = _mix(start[side],end[side],u)
            q = _mix(start[len(start)//2],end[len(end)//2],u)
            x,y = _mix(p,q,rng.uniform(-.08,.46))
            radius = rng.uniform(.055,.145) * min(1., width*2)
            if not (x0+radius < x < x0+300-radius and y0+radius < y < y0+200-radius):
                continue
            if height(x,y) < .24:
                continue
            angle = rng.random()*pi
            top = vertex(x, y, .068+radius*.34)
            rim = []
            for i in range(4):
                a = angle+i*pi*.5+rng.uniform(-.26,.26)
                r = radius if i%2 else radius*.69
                rim.append(vertex(x+r*cos(a),y+r*sin(a),-.01))
            light = rng.uniform(.83,1.18)
            for i, j in enumerate(rim):
                tone = light*(.94+.08*sin(i+angle))
                pave(rim[i-1], j, top, tuple(round(c*tone) for c in (173,150,113)))

    for lane, path in enumerate(lanes):
        if not path or any(all((p[axis]-wall)*side < -2 for p in path)
                           for axis, wall, side in borders):
            continue
        section = getattr(path, 'section', _SPUR if tuple(path[0]) in camps else _MAIN)
        width, offsets, rise_profile, swatches = section
        stops = list(_sections(path, width, offsets))
        for start, end in zip(stops, stops[1:]):
            quad = (start[0], end[0], end[-1], start[-1])
            bounds = [(min(q[i] for q in quad), max(q[i] for q in quad)) for i in (0, 1)]
            if bounds[0][1] <= x0 or bounds[0][0] >= x0+300 or bounds[1][1] <= y0 or bounds[1][0] >= y0+200:
                continue
            trim = [(axis, wall, side) for axis, wall, side in borders
                    if any((p[axis]-wall)*side < 0 for p in quad)]
            # Only inspect nearby ribbon sections. Handle duplicate and partly
            # coincident segments in the source network without z-fighting.
            keys = [range(floor(lo/8), floor(hi/8)+1) for lo, hi in bounds]
            blockers = {}
            for u in keys[0]:
                for v in keys[1]:
                    bucket = occupied[u, v]
                    for other, ring, box in bucket:
                        if other != lane and all(lo < b and hi > a for (lo, hi), (a, b) in zip(bounds, box)):
                            blockers[ring] = None
                    bucket.append((lane, quad, bounds))
            rails = [_profile(a, b, rise, height) for a, b, rise in zip(start, end, rise_profile)]
            # Vary compacted soil in broad patches and individual facets.
            # A segment-local seed is stable across independently baked tiles.
            rng = Random((round(start[0][0]*200)<<20)+round(start[0][1]*200))
            x,y = start[0]
            tone = 1 + .046*sin(x*.59+y*.37) + .031*sin(x*.17-y*.63)
            for left, right, color in zip(rails, rails[1:], swatches):
                for face in _strip(left, right):
                    shade = tone*rng.uniform(.951,1.049)
                    rgb = tuple(round(c*shade) for c in color)
                    if any(p[2] < .075 for p in face):
                        face = _clip(face, [p[2]-.075 for p in face])
                    for axis, wall, side in trim:
                        if face:
                            face = _clip(face, [(p[axis]-wall)*side for p in face])
                    if len(face) < 3:
                        continue
                    pieces = [face]
                    for ring in blockers:
                        pieces = [part for f in pieces for part in _subtract(f, ring)]
                    for part in pieces:
                        add(part, rgb)
            if not blockers:
                gravel(start, end, width, rng)
    if triangles:
        emit("Roads", vertices, triangles, colors)


def _test():
    from math import isfinite

    def bake(tile, roads, height):
        meshes = []
        build_roads(tile, roads, height, lambda *args: meshes.append(args))
        if not meshes:
            return [], []
        tag, v, faces, colors = meshes[0]
        assert tag == 'Roads' and len(faces) == len(colors)
        assert all(isfinite(k) for p in v for k in p)
        assert all(_cross(v[a], v[b], v[c]) > 0 for a, b, c in faces)
        assert all(300*(tile%4) <= x <= 300*(tile%4+1) and
                   200*(tile//4) <= -y <= 200*(tile//4+1) for x, y, _ in v)
        return v, faces

    def flat(x, y):
        return 1.

    route = [(273, 80), (324, 80)]
    a, t = bake(0, [route], flat)
    b, _ = bake(1, [route], flat)
    assert {p for p in a if p[0] == 300} == {p for p in b if p[0] == 300}
    assert min(p[2] for p in a) < 1 < max(p[2] for p in a)
    assert bake(0, [route, route[::-1]], flat)[1] == t
    crossing = [(280, 60), (280, 115)]
    def area(routes):
        v, f = bake(0, routes, flat)
        return sum(_cross(v[i], v[j], v[k])*.5 for i, j, k in f)
    overlap = area([route])+area([crossing])-area([route, crossing])
    assert 2 < overlap < 2.8
    assert not bake(0, [route], lambda x, y: -1.)[0]
    v, f = bake(0, [route], lambda x, y: (x-285)*.16)
    assert min(x for x, y, z in v) > 285
    camp = (186, 150)
    spots = [(194, 144), (194, 154), (176, 150)]
    paths = [[(152, 150), (216, 150)]]
    paths.extend([camp, p] for p in spots+[(212, 142), (162, 158), (186, 170)])
    network = filter_paths(paths, [(*camp, 1., None, spots)])
    assert sum(dist(path[0],camp) < 2. for path in network) == 2
    for p in spots:
        assert min(dist(path[-1],p) for path in network) < 1.2
    v, _ = bake(0, network, flat)
    for x,y,_ in v:
        assert dist((x,-y),camp) > 1.75
        assert min(dist((x,-y),p) for p in spots) > 1.
    print('Roads PASS: crown, wheel tracks, tile seam, overlap clipping, dry bank, winding, camp access')


if __name__ == '__main__':
    _test()
