"""Offline contract checks for the Blender campaign. Python standard library only."""
from collections import Counter
import gzip
import math
import re
from pathlib import Path
import struct
import unittest
import zlib

STREAM = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld/Stream'
VERTEX = struct.Struct('<6f4B')       # Unity position, normal, sRGB + alpha
TRANSFORM = struct.Struct('<7f')      # east, height, north, degrees, XYZ scale
PROFILE = struct.Struct('<4f')        # east, south, deck height, usable half-width
GROUPS = ('Canopy', 'Ridges', 'Herbs', 'Bridges')
UNIQUE = ('base', 'Avenue', 'Village', 'Distant')
DECK_MARGIN = 14  # Extra cells loaded around a tile for neighbouring bridge decks.


def unpack(path, limit):
    with gzip.open(path, 'rb') as stream:
        data = stream.read(limit + 1)
    if len(data) > limit:
        raise ValueError(f'Oversize packet {path.name}')
    return Packet(data)


class Packet:
    def __init__(self, data):
        self.data = memoryview(data)
        self.at = 0

    def take(self, count):
        start = self.at
        self.at += count
        if self.at > len(self.data):
            raise ValueError(f'Truncated packet at {start} (wanted {count} bytes)')
        return self.data[start:self.at]

    def fields(self, fmt):
        return struct.unpack(fmt, self.take(struct.calcsize(fmt)))

    def name(self):
        raw = self.take(self.fields('<B')[0])
        if not raw:
            raise ValueError('Empty asset name')
        return bytes(raw).decode('ascii')


def deck_meshes():
    """Index upward-facing triangles in bridge-local space, including rail caps."""
    packet = unpack(STREAM / 'CampaignModel_Bridges.bytes', 40 << 20)
    for _ in range(packet.fields('<4sH')[1]):
        name = packet.name()
        n, m = packet.fields('<II')
        vertices = [v[:3] for v in VERTEX.iter_unpack(packet.take(n*VERTEX.size))]
        faces = packet.take(m*4)
        if not name.startswith(('Bridge', 'ArchBridge')):
            continue
        grid = {}
        for a,b,c in struct.iter_unpack('<III', faces):
            x,y,z = vertices[a]
            bx,by,bz = vertices[b]
            cx,cy,cz = vertices[c]
            u,v,r,s = bx-x,bz-z,cx-x,cz-z
            det = v*r-u*s
            if det < 1e-7:
                continue
            tri = (x,y,z,u,v,r,s,by-y,cy-y,det)
            for i in range(math.floor(min(x,bx,cx)), math.floor(max(x,bx,cx))+1):
                for j in range(math.floor(min(z,bz,cz)), math.floor(max(z,bz,cz))+1):
                    grid.setdefault((i,j), []).append(tri)
        yield name,grid


def deck_hit(grid, east, north):
    top = -math.inf
    for x,y,z,u,v,r,s,b,c,det in grid.get((math.floor(east),math.floor(north)),()):
        dx,dz = east-x,north-z
        f,g = (dz*r-dx*s)/det,(dx*v-dz*u)/det
        if f>=-.0001 and g>=-.0001 and f+g<=1.0001:
            top = max(top,y+b*f+c*g)
    return top


class CampaignPackets(unittest.TestCase):
    def test_mac_packet_manifest(self):
        tests=Path(__file__).resolve().parent
        probe=(tests/'MacPlayerProbe.cs').read_text(encoding='utf-8')
        manifest=probe.split('foreach(var (group,expected)',1)[1].split('var packet=',1)[0]
        counts={key:int(n) for key,n in re.findall(r'\("([A-Za-z]+)",(\d+)\)',manifest)}
        self.assertCountEqual(counts,GROUPS+UNIQUE)
        for group,n in counts.items():
            with gzip.open(STREAM/f'CampaignModel_{group}.bytes') as f:
                self.assertEqual(struct.unpack('<4sH',f.read(6)),(b'ZCM1',n),group)
        smoke=(tests/'mac-smoke.py').read_text(encoding='utf-8')
        self.assertIn(f'MAC_PACKETS meshes={sum(counts.values())} ground=16 props=16',smoke)

    def test_mesh_upload_layout(self):
        # CampaignArt addresses uploaded meshes by name across all bundles.
        names = set()
        for group in GROUPS + UNIQUE:
            with self.subTest(group=group):
                pack = unpack(STREAM / f'CampaignModel_{group}.bytes', 40 << 20)
                magic, size = pack.fields('<4sH')
                self.assertEqual(magic, b'ZCM1')
                self.assertTrue(1 <= size <= 128)
                meshes = {}
                for _ in range(size):
                    key = pack.name()
                    self.assertNotIn(key, names)
                    names.add(key)
                    vertices, indices = pack.fields('<II')
                    self.assertTrue(3 <= vertices <= 1_000_000)
                    self.assertTrue(3 <= indices <= 1_100_000 and indices % 3 == 0)
                    raw = pack.take(vertices * VERTEX.size)
                    lo, hi = [math.inf]*3, [-math.inf]*3
                    for x, y, z, u, v, w, r, g, b, a in VERTEX.iter_unpack(raw):
                        if not (abs(x) < 64 and abs(y) < 64 and abs(z) < 64 and
                                .998 < u*u+v*v+w*w < 1.002 and a == 255):
                            self.fail(f'Invalid vertex in {key}')
                        if x < lo[0]: lo[0] = x
                        if y < lo[1]: lo[1] = y
                        if z < lo[2]: lo[2] = z
                        if x > hi[0]: hi[0] = x
                        if y > hi[1]: hi[1] = y
                        if z > hi[2]: hi[2] = z
                    # A warped summit contour can flip cap triangles and leave
                    # black wedges on the snow even when the indices are valid.
                    summit = {}
                    if group=='Ridges' and not key.endswith(('Mid','Far')):
                        summit = {i:(v[0],v[2]) for i,v in enumerate(VERTEX.iter_unpack(raw)) if v[1]==hi[1]}
                    used = bytearray(vertices)
                    for a, b, c in struct.iter_unpack('<III', pack.take(indices*4)):
                        if max(a, b, c) >= vertices or a == b or b == c or a == c:
                            self.fail(f'Invalid triangle in {key}')
                        if a in summit and b in summit and c in summit:
                            x,z = summit[a]
                            u,v = summit[b]
                            r,s = summit[c]
                            self.assertGreater((v-z)*(r-x)-(u-x)*(s-z), 0, key)
                        used[a] = used[b] = used[c] = 1
                    self.assertTrue(all(used), key)
                    meshes[key] = (indices//3, lo, hi)
                self.assertEqual(pack.at, len(pack.data))
                if group in UNIQUE:
                    if group in ('base','Village','Distant'):
                        expected = ('base Barracks Village Farm Market Infirmary Arsenal Rampart Pass '
                                    'Beacon Chevaux Pitfall City Hamlet Granary Bazaar Checkpoint '
                                    'Stable Mine Lumber Ferry Harbor Ruins Mountain Bandits Stronghold '
                                    'Pirates Nomads Refugees Uprising Revolt Remnants').split()
                        suffix={'base':'','Village':'Far','Distant':'Low'}[group]
                        if group=='base':
                            expected.extend(k+'Close' for k in 'base Village Farm Market Infirmary Barracks Beacon'.split())
                        self.assertCountEqual(meshes.keys(),[k+suffix for k in expected])
                    else:
                        self.assertEqual(set(meshes),{group})
                if group == 'base':
                    triangles, lo, hi = meshes[group]
                    self.assertEqual(triangles, 5960)  # continuous palace eaves
                    near_bounds = lo + hi
                    self.assertTrue(-9.5 < lo[0] < -9 and 9 < hi[0] < 9.5)
                    self.assertAlmostEqual(hi[1], 17.45402, places=3)
                    self.assertTrue(-11 < lo[2] < -10)
                elif group == 'Avenue':
                    triangles, lo, hi = meshes[group]
                    self.assertTrue(18_000 < triangles < 32_000)
                    self.assertTrue(-3 < lo[0] < -2.8 and 2.8 < hi[0] < 3)
                    self.assertTrue(-31 < lo[2] < -30 and -10 < hi[2] < -9)
                elif group == 'Village':
                    self.assertAlmostEqual(meshes['VillageFar'][2][1], 6.42674, places=3)
                    faces, lo, hi = meshes['baseFar']
                    self.assertEqual(faces, 1016)
                    self.assertEqual(lo + hi, near_bounds)
                elif group in ('Canopy', 'Ridges'):
                    for key, (tris, lo, hi) in meshes.items():
                        if key.endswith(('Far', 'Mid')):
                            continue
                        far, start, end = meshes[key+'Far']
                        self.assertTrue(far < meshes[key+'Mid'][0] < tris, key)
                        # Zooming out must not shift the canopy or sink a ridge.
                        for a, b in zip(lo + hi, start + end):
                            self.assertAlmostEqual(a, b, places=3, msg=key)

                elif group == 'Herbs':
                    for key, (faces, lo, hi) in meshes.items():
                        if not key.endswith('Mid'):
                            continue
                        near, low, high = meshes[key[:-3]]
                        self.assertLess(faces, near, key)
                        if key.startswith("Field"):
                            self.assertLess(meshes[key[:-3]+"Far"][0], faces, key)
                            self.assertGreater(near, 6000 if key=="FieldTeaMid" else 10000, key)
                        for a, b in zip(low + high, lo + hi):
                            self.assertAlmostEqual(a, b, places=3, msg=key)

    def check_deck_mesh(self,name,instance,points):
        # Check one instance of each distinct mesh. The rest of the test
        # checks the transform and recorded widths on every individual bridge.
        x,h,z,yaw,sx,sy,sz = instance
        grid = self.unchecked_decks.pop(name)
        angle = math.radians(yaw)
        c,s = math.cos(angle),math.sin(angle)
        line = [(((u-x)*c+(v+z)*s)/sx, ((u-x)*s-(v+z)*c)/sz,
                 (height-h)/sy, width/sz) for u,v,height,width in points]
        curved = name.startswith('BridgeTrestle')
        for i,(u,v,y,w) in enumerate(line):
            if curved:
                # Cross sections use the bearing averaged over the nearest
                # 2.2 units to avoid folded boards on the tightest bends.
                p,q = line[max(0,i-6)],line[min(len(line)-1,i+6)]
                dx,dz = q[0]-p[0],q[1]-p[1]
                length = math.hypot(dx,dz)
                rx,rz = w*dz/length,-w*dx/length
            else:
                rx,rz = 0.,w
            for offset in (-1.,-.75,-.4,0.,.4,.75,1.):
                surface = deck_hit(grid,u+rx*offset,v+rz*offset)
                self.assertAlmostEqual(surface,y,delta=.024,msg=f'{name} row {i} offset {offset}')
        if not curved:
            # Rays half-way between plank centres also catch holes under bevels.
            for p,q in zip(line,line[1:]):
                for side in (-.9,0.,.9):
                    y = deck_hit(grid,(p[0]+q[0])*.5,side*(p[3]+q[3])*.5)
                    self.assertAlmostEqual(y,(p[2]+q[2])*.5,delta=.026,msg=name)

    def check_decks(self, pack, bridges, count, tile):
        land=gzip.decompress((STREAM.parent / 'LivingPlains.bytes').read_bytes())
        self.assertEqual(land[:4],b'ZLP2')
        off=4+641*961*2
        self.assertEqual(len(land),off+1921*1281+2400*1600+960000)
        lanes=memoryview(land)[off:off+1921*1281]
        self.assertEqual(len(bridges), count)
        x0, y0 = tile%4*600, tile//4*400
        crossings = []
        strip_vertices = 0
        for _ in range(count):
            size, = pack.fields('<H')
            self.assertTrue(2 <= size <= 512)
            strip_vertices += 2*size
            self.assertLessEqual(strip_vertices, 65535)
            pts = list(PROFILE.iter_unpack(pack.take(size * PROFILE.size)))
            # A single rounded texel can be inside the road while the visible
            # cut triangle at the same abutment has a hole. Require all three
            # supporting samples at the centre and both sides of the joint.
            for a,b in ((0,1),(-1,-2)):
                x,y,_,radius=pts[a]
                dx,dy=x-pts[b][0],y-pts[b][1]
                length=math.hypot(dx,dy)
                for fraction in (-.6,0,.6):
                    u=(x-radius*fraction*dy/length)*.8
                    v=(y+radius*fraction*dx/length)*.8
                    i,j=int(u),int(v)
                    first=j*1921+i
                    opposite=first+(1922 if u-i+v-j>1 else 0)
                    for at in (opposite,first+1,first+1921):
                        self.assertGreaterEqual(lanes[at],128,f'Unconnected approach {x}, {y}')
            overhang = 0
            for j, (x, y, h, width) in enumerate(pts):
                self.assertTrue(0 <= x <= 2400 and 0 <= y <= 1600)
                self.assertTrue(0 < h < 8 and 1 < width < 3)
                # As in ReadDecks, project the half-width perpendicular to the
                # local tangent. Both strip edges must fit within the margin.
                p, q = pts[max(0, j-1)], pts[min(size-1, j+1)]
                dx, dy = q[0]-p[0], q[1]-p[1]
                scale = width / max(.0001, math.hypot(dx, dy))
                rx, ry = abs(dy)*scale, abs(dx)*scale
                overhang = max(overhang, x0-x+rx, x-x0-600+rx, y0-y+ry, y-y0-400+ry)
            self.assertLessEqual(overhang, DECK_MARGIN, f'Tile {tile}, deck at {pts[0]}')
            if overhang > 0:
                crossings.append(tile)
            for p, q in zip(pts, pts[1:]):
                self.assertTrue(0 < math.dist(p[:2], q[:2]) < 2)
                self.assertLess(abs(p[2]-q[2]), .4)
                self.assertLessEqual(abs(p[2]-q[2])/math.dist(p[:2],q[:2]),math.tan(math.radians(20)))
            # The model records are grouped by species. The independent deck
            # lists are in Blender scene order; match each geometric centre once.
            mid = pts[size//2]
            distances = [math.hypot(mid[0]-v[0], mid[1]+v[2]) for _, v in bridges]
            self.assertLess(min(distances), .7)
            name, (x, h, z, yaw, sx, sy, sz) = bridges.pop(distances.index(min(distances)))
            if name in self.unchecked_decks:
                self.check_deck_mesh(name,(x,h,z,yaw,sx,sy,sz),pts)
            if name.startswith('BridgeTrestle'):
                self.assertGreater(size, 140)
                length = sum(math.dist(p[:2], q[:2]) for p, q in zip(pts, pts[1:]))
                self.assertGreater(length, math.dist(pts[0][:2], pts[-1][:2]) + 1)
            else:
                # First and last plank samples are 4.99 local units from origin.
                angle = math.radians(yaw)
                for p, end in [(pts[0], -4.99), (pts[-1], 4.99)]:
                    self.assertAlmostEqual(p[0], x+end*sx*math.cos(angle), places=3)
                    self.assertAlmostEqual(p[1], -z+end*sx*math.sin(angle), places=3)
                self.assertAlmostEqual(mid[2], h+sy*(2.254 if name == 'ArchBridge' else .882),
                                       delta=.03)
                for px, py, _, width in pts:
                    local = math.hypot(px-x, py+z)/sx
                    t = min(1, max(0, (5-local)/1.6))
                    expected = sz*(1.14 if name=='ArchBridge' else 1.09)*(1.12+.58*t*t*(3-2*t))
                    self.assertAlmostEqual(width,expected,places=4)
                self.assertAlmostEqual(mid[3], 1.7*sz*(1.14 if name == 'ArchBridge' else 1.09),
                                       places=4)
        return crossings

    def test_dry_detours_at_severed_roads(self):
        # A single global component also passes when both roads stop at the
        # water and connect kilometres away. Require a short, *local* dry
        # walk around the headwater and through the spur beside the ridge.
        land = gzip.decompress((STREAM.parent/'LivingPlains.bytes').read_bytes())
        self.assertEqual(land[:4], b'ZLP2')
        start = 4+641*961*2+1921*1281
        cost = memoryview(land)[start:start+2400*1600]
        wet = memoryview(land)[-480000:]
        for a,b,limit in [((1286,609),(1274,632),42),
                          ((1828,32),(1833,38),56),
                          ((1597,1008),(1605,1004),54),
                          ((520,1267),(516,1258),52)]:
            with self.subTest(origin=a, destination=b):
                source,goal = (y*2400+x for x,y in (a,b))
                self.assertEqual(cost[source],1)
                reached, frontier = {source}, {source}
                for _ in range(limit):
                    new = set()
                    for i in frontier:
                        for n in (i-1,i+1,i-2400,i+2400):
                            if n in reached or not 0 <= n < len(cost) or cost[n]!=1:
                                continue
                            self.assertFalse(wet[n//8] & (1 << (n%8)))
                            new.add(n)
                    reached.update(new)
                    frontier = new
                    if goal in reached:break
                self.assertTrue(goal in reached,'Road stops before a dry connection')

    def test_scatter_and_bridges(self):
        expected = set()
        for group in GROUPS:
            pack = unpack(STREAM / f'CampaignModel_{group}.bytes', 40 << 20)
            for _ in range(pack.fields('<4sH')[1]):
                key = pack.name()
                expected.add((group, key))
                vertices, indices = pack.fields('<II')
                pack.take(vertices*VERTEX.size + indices*4)
        counts = Counter()
        self.unchecked_decks = dict(deck_meshes())
        self.assertEqual(len(self.unchecked_decks),6)
        deck_count, crossings = 0, []
        landmarks = {
            'BridgeCreek': (331.41, 908, 1), 'ArchBridge': (1344.8, 601.2, 10),
            'Bamboo': (1648, 1392, 24), 'Green': (784, 288, 24),
            'SnowA': (135, 812, 64), 'FieldRice': (1499.4, 543.8, 24),
        }
        for tile in range(16):
            pack = unpack(STREAM / f'CampaignProps4_{tile}.bytes', 2 << 20)
            magic, index, size, decks = pack.fields('<4sBHH')
            self.assertEqual((magic, index), (b'ZCP1', tile))
            self.assertTrue(1 <= size <= 128 and decks <= 256)
            seen, bridges = set(), []
            for _ in range(size):
                group, key = pack.name(), pack.name()
                self.assertIn(group, GROUPS)
                self.assertNotIn((group, key), seen)
                self.assertFalse(key.endswith(('Mid', 'Far')))
                seen.add((group, key))
                n, = pack.fields('<I')
                self.assertTrue(0 < n <= 50_000)
                counts[group, key] += n
                for tr in TRANSFORM.iter_unpack(pack.take(n*TRANSFORM.size)):
                    x, h, z, yaw, sx, sy, sz = tr
                    self.assertTrue(0 <= x < 2400 and -1600 < z <= 0 and -4 < h < 64)
                    self.assertEqual(int(x//600) + 4*int(-z//400), tile)
                    self.assertTrue(math.isfinite(yaw) and all(0 < s < 8 for s in (sx, sy, sz)))
                    self.assertFalse(abs(x-372) < 9.28 and 892 < -z < 910.56,
                                     f'{key} intersects the reviewed keep')
                    if key in landmarks:
                        u, v, radius = landmarks[key]
                        if math.hypot(x-u, z+v) < radius:
                            del landmarks[key]
                    if group == 'Bridges' and key.startswith(('Bridge', 'ArchBridge')):
                        bridges.append((key, tr))
            crossings.extend(self.check_decks(pack, bridges, decks, tile))
            deck_count += decks
            self.assertEqual(pack.at, len(pack.data))
        self.assertFalse(self.unchecked_decks)
        self.assertEqual(deck_count, 204)
        self.assertEqual(crossings, [2, 4, 5, 6, 7, 8, 9, 10, 13])
        self.assertFalse(landmarks, f'Missing landmarks: {landmarks}')
        references = set(counts)
        for group, key in counts:
            if group in ('Canopy', 'Ridges', 'Herbs'):
                references.add((group, key+'Mid'))
            if group in ('Canopy', 'Ridges') or key.startswith('Field'):
                references.add((group, key+'Far'))
        for key in ('Food', 'Wood', 'Ore'):
            self.assertNotIn(('Herbs', key), counts)
            references.add(('Herbs', key))
        self.assertEqual(references, expected)
        self.assertGreater(sum(counts.values()), 160_000)
        self.assertEqual({k:n for (g,k),n in counts.items() if g == 'Bridges'
                          and k not in ('Junk', 'Sampan')},
                         {'ArchBridge':45, 'Bridge':91, 'BridgeCreek':65,
                          'BridgeTrestle_059':1, 'BridgeTrestle_130':1, 'BridgeTrestle_557':1})

    def test_ground_colours(self):
        blocks = []
        row = 241 * 3
        for tile in range(16):
            data = (STREAM / f'CampaignGround4_{tile}.bytes').read_bytes()
            self.assertEqual(len(data), row*161)
            self.assertGreater(len(set(data)), 60)
            if tile % 4:
                for i in range(0, len(data), row):
                    self.assertEqual(blocks[-1][i+row-3:i+row], data[i:i+3])
            if tile >= 4:
                self.assertEqual(blocks[-4][-row:], data[:row])
            blocks.append(data)

    def test_overview_png(self):
        data = (STREAM / 'CampaignOverview.bytes').read_bytes()
        self.assertLess(len(data), 8 << 20)
        png = Packet(data)
        self.assertEqual(bytes(png.take(8)), b'\x89PNG\r\n\x1a\n')
        self.assertEqual(data[12:16], b'IHDR')
        compressed = bytearray()
        while True:
            length, kind = png.fields('>I4s')
            payload = png.take(length)
            self.assertEqual(png.fields('>I')[0], zlib.crc32(payload, zlib.crc32(kind)))
            self.assertNotIn(kind, (b'tEXt', b'iTXt', b'zTXt'))
            if kind == b'IHDR':
                self.assertEqual(struct.unpack('>IIBBBBB', payload), (3840,2560,8,3,0,0,0))
            elif kind == b'PLTE':
                self.assertEqual(length%3,0)
                self.assertTrue(1 <= length//3 <= 256)
            elif kind == b'IDAT':
                compressed.extend(payload)
            elif kind == b'IEND':
                self.assertEqual(length, 0)
                break
        self.assertEqual(png.at, len(data))
        pixels = zlib.decompress(compressed)
        row = 3840 + 1
        self.assertEqual(len(pixels), 2560*row)
        self.assertTrue(all(f <= 4 for f in pixels[::row]))


if __name__ == '__main__':
    unittest.main()
