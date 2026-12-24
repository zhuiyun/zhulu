"""Check shipped models without a Unity installation or NumPy."""
from pathlib import Path
import gzip
import math
import re
import struct
import unittest

UNITY = Path(__file__).resolve().parents[1]
STREAM = UNITY / 'Assets/Resources/ZhuluWorld/Stream'
VIS = UNITY / 'Assets/Scripts/Presentation/Visuals'
PLOTS = 'base Barracks Village Farm Market Infirmary Arsenal Rampart Pass Beacon Chevaux Pitfall'
SITES = ('City Hamlet Granary Bazaar Checkpoint Stable Mine Lumber Ferry Harbor Ruins '
         'Mountain Bandits Stronghold Pirates Nomads Refugees Uprising Revolt Remnants')


def packet(name):
    with gzip.open(STREAM / f'CampaignModel_{name}.bytes') as f:
        magic, count = struct.unpack('<4sH', f.read(6))
        if magic != b'ZCM1' or not 0 < count <= 128:
            raise ValueError(name)
        for _ in range(count):
            key = f.read(f.read(1)[0]).decode()
            n, m = struct.unpack('<II', f.read(8))
            verts = list(struct.iter_unpack('<6f4B', f.read(n*28)))
            indices = struct.unpack(f'<{m}I', f.read(m*4))
            if len(verts) != n or m % 3 or max(indices) >= n:
                raise ValueError(key)
            yield key, verts, indices
        if f.read(1):
            raise ValueError('Trailing data')


def skyline(verts, indices, axis, columns=12):
    """Upper silhouette sampled across the front or side view, relative to height."""
    low = min(v[1] for v in verts)
    height = max(v[1] for v in verts) - low
    left = min(v[axis] for v in verts)
    scale = columns / (max(v[axis] for v in verts) - left)
    points = [((v[axis]-left)*scale, (v[1]-low)/height) for v in verts]
    tops = [0.0] * columns
    for i in range(0, len(indices), 3):
        a, b, c = indices[i:i+3]
        for start, end in ((a,b),(b,c),(c,a)):
            x, y = points[start]
            u, v = points[end]
            if x >= u:
                continue  # Every solid edge has two opposite incident triangles.
            for col in range(int(x + .5), int(u + .5)):
                h = y + (col + .5 - x) * (v - y) / (u - x)
                tops[col] = max(tops[col], h)
    return tops


class Buildings(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.items = list(packet('base')) + list(packet('Village'))

    def test_catalogue(self):
        keys = [k for k, _, _ in self.items]
        catalogue=(PLOTS + ' ' + SITES).split()
        self.assertCountEqual(keys, catalogue+[name+'Far' for name in catalogue])
        art = (VIS/'WorldArt.cs').read_text(encoding='utf-8')
        routing = art.split('public Mesh MeshFor', 1)[1].split('// Deposits', 1)[0]
        for key in catalogue:
            self.assertIn('"'+key+'"', routing)
        atlas = (VIS/'WorldAtlasView.cs').read_text(encoding='utf-8')
        for src, dst in zip('Village Farm Market Pass'.split(), 'Hamlet Granary Bazaar Checkpoint'.split()):
            self.assertIn(f'"{src}"=>"{dst}"', re.sub(r'\s+', '', atlas))

    def test_outward_winding(self):
        for key, verts, indices in self.items:
            # Group faces by connected solid. Checking the whole building together would
            # hide small inside-out components, such as the rear trim on the watchtower.
            adjacent = [[] for _ in verts]
            volume = [0.] * len(verts)
            for i in range(0, len(indices), 3):
                a, b, c = indices[i:i+3]
                adjacent[a].append(b)
                adjacent[b].append(c)
                adjacent[c].append(a)
                x, y, z = verts[a][:3]
                u, v, w = verts[b][:3]
                r, s, t = verts[c][:3]
                volume[a] += x*(v*t-w*s) + y*(w*r-u*t) + z*(u*s-v*r)
            for start, neighbors in enumerate(adjacent):
                if not neighbors:
                    continue
                stack = [start]
                total = 0.
                while stack:
                    a = stack.pop()
                    if adjacent[a]:
                        total += volume[a]
                        stack.extend(adjacent[a])
                        adjacent[a].clear()
                self.assertGreater(total, 0, (key, start))

    def test_silhouettes(self):
        profiles = {key: skyline(verts, indices, 0) + skyline(verts, indices, 2)
                    for key, verts, indices in self.items}
        # Even without colour, plot and site variants should remain distinct.
        catalogue = (PLOTS + ' ' + SITES).split()
        for suffix in ('', 'Far'):
            seen = {}
            for name in catalogue:
                key = name + suffix
                outline = tuple(round(h * 8) for h in profiles[key])
                self.assertNotIn(outline, seen, (key, seen.get(outline)))
                seen[outline] = key
        for key in catalogue:
            near, far = profiles[key], profiles[key + 'Far']
            # Small props can disappear, but the body should not jump on a LOD switch.
            delta = sum(abs(a - b) for a, b in zip(near, far)) / len(near)
            self.assertLess(delta, .10, key)

    def test_landmarks_from_a_distance(self):
        # Projected front and side contours, independent of colours and details.
        # The hall has low flanks, the gables dip between house and tree, and the
        # covered stall keeps its broad parasol on both levels of detail.
        for key, verts, indices in self.items:
            name = key.removesuffix('Far')
            if name not in ('base','Village','Infirmary','Market','Barracks'):
                continue
            profile = skyline(verts, indices, 0)
            with self.subTest(key=key):
                if name == 'base':
                    self.assertGreater(min(profile[3:9]) - max(profile[0],profile[-1]), .25)
                elif name == 'Village':
                    self.assertGreater(min(max(profile[:5]), max(profile[7:])) - profile[6], .24)
                elif name == 'Infirmary':
                    self.assertGreater(min(profile[3:8]) - max(profile[1],profile[-2]), .36)
                elif name == 'Market':
                    self.assertGreater(min(profile[1:10]), .79)
                else:
                    self.assertGreater(max(profile[3:8]) - max(profile[0],profile[-1]), .37)

    def test_roof_colours(self):
        # Compare the upper faces by projected area. A flag or a handle can
        # have many vertices yet occupy just a few pixels when zoomed out.
        palette = {
            'base': lambda r, g, b: r-g > 19 and g-b > 39,       # golden central hall
            'Village': lambda r, g, b: b-r > 16 and b-g > 8,    # blue-black gables
            'Infirmary': lambda r, g, b: g-b > 32 and r > g+5 and g > 117,
            'Barracks': lambda r, g, b: b-g > 38 and b-r > 42,
            'Market': lambda r, g, b: r-g > 77 and r-b > 80,    # red parasol
            'Farm': lambda r, g, b: g-b > 65 and r-b > 32,
        }
        coverage = {}
        for key, verts, indices in self.items:
            matches = palette.get(key.removesuffix('Far'))
            if not matches:
                continue
            heights = [v[1] for v in verts]
            mid = (max(heights) + min(heights)) / 2
            coloured = total = 0.
            for i in range(0, len(indices), 3):
                p, q, t = (verts[k] for k in indices[i:i+3])
                if p[1] + q[1] + t[1] < 3 * mid:
                    continue
                area = (q[2]-p[2])*(t[0]-p[0]) - (q[0]-p[0])*(t[2]-p[2])
                if area > 0:
                    total += area
                    if matches(*p[6:9]):
                        coloured += area
            self.assertGreater(coloured, .35 * total, key)
            coverage[key] = coloured / total
        for key in palette:
            self.assertAlmostEqual(coverage[key], coverage[key+'Far'], delta=.12, msg=key)

    def test_geometry(self):
        sizes = {}
        triangles = {}
        for key, verts, indices in self.items:
            with self.subTest(key=key):
                triangles[key] = len(indices)//3
                self.assertLess(len(verts), 65536)
                self.assertTrue(all(all(map(math.isfinite, v[:6])) and
                                    .999 < math.hypot(*v[3:6]) < 1.001 and v[-1] == 255
                                    for v in verts))
                sizes[key] = [(min(axis),max(axis)) for axis in list(zip(*verts))[:3]]
                self.assertTrue(all(a < b for a,b in sizes[key]))
        far_faces=0
        for key in (PLOTS + ' ' + SITES).split():
            far=key+'Far'
            self.assertEqual(sizes[far],sizes[key],key)
            self.assertLess(triangles[far]*3,triangles[key],key)
            self.assertLess(triangles[far],2600,key)
            far_faces+=triangles[far]
        self.assertLess(far_faces, 21000)
        self.assertLess(sum(triangles.values()) - far_faces, 145000)
        self.assertEqual(sizes['Rampart'][0], (-3,3))
        for i in (0,2):
            self.assertEqual(sizes['Village'][i], sizes['Hamlet'][i])
        # Keep the close-up meshes within the Android preview probe budgets.
        for name, lo, hi in [('base',18000,32000), ('baseFar',1000,2000),
                             ('Barracks',4000,8000)]:
            self.assertTrue(lo < triangles[name] < hi, (name, triangles[name]))
        for key, target in {'base':.715,'Village':.67,'Farm':.53,'Barracks':.915,
                            'Beacon':1.49,'Rampart':.56,'Pass':.63,'Market':.84,
                            'Infirmary':1.13,'Arsenal':.98,'Pitfall':.35,'Chevaux':.54}.items():
            x,y,_=sizes[key]
            self.assertAlmostEqual((y[1]-y[0])/(x[1]-x[0]),target,places=5)
        for key, bounds in sizes.items():
            if key.endswith('Far'):
                continue
            name = {'Granary':'Farm','Bazaar':'Market','Checkpoint':'Pass'}.get(key,key)
            if name in ('base','baseFar','Village','Hamlet'):
                continue
            with gzip.open(STREAM / f'Model_{name}.bytes') as f:
                magic, unit, n = struct.unpack('<4sHB', f.read(7))
                self.assertEqual(magic, b'ZWM2')
                self.assertEqual(f.read(n).decode(), name)
                count, _ = struct.unpack('<HH', f.read(4))
                xyz = list(struct.iter_unpack('<3h', f.read(count*6)))
                for dim, ((lo, hi), axis) in enumerate(zip(bounds, zip(*xyz))):
                    self.assertAlmostEqual(lo, min(axis)/unit, places=5)
                    if dim != 1:
                        self.assertAlmostEqual(hi, max(axis)/unit, places=5)


if __name__ == '__main__':
    unittest.main()
