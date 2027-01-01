"""Check shipped models without a Unity installation or NumPy."""
from pathlib import Path
from collections import Counter
import gzip
import importlib.util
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


def roof_samples(verts, indices, pixels=48):
    """Topmost colour per pixel, ignoring overlaid faces below the roof."""
    left = min(v[0] for v in verts)
    back = min(v[2] for v in verts)
    sx = pixels/(max(v[0] for v in verts)-left)
    sz = pixels/(max(v[2] for v in verts)-back)
    mid = (max(v[1] for v in verts)+min(v[1] for v in verts))/2
    points = [((v[0]-left)*sx-.5, (v[2]-back)*sz-.5, v[1], v[6:9]) for v in verts]
    image = {}
    for i in range(0,len(indices),3):
        (x,z,h,c),(u,v,k,d),(s,t,peak,e) = (points[j] for j in indices[i:i+3])
        if max(h,k,peak)<mid:
            continue
        u0,v0,s0,t0 = u-x,v-z,s-x,t-z
        area = v0*s0-u0*t0
        if area<=0:
            continue
        for px in range(math.ceil(min(x,u,s)),math.floor(max(x,u,s))+1):
            for pz in range(math.ceil(min(z,v,t)),math.floor(max(z,v,t))+1):
                beta = (s0*(pz-z)-t0*(px-x))/area
                gamma = (v0*(px-x)-u0*(pz-z))/area
                alpha = 1-beta-gamma
                if min(alpha,beta,gamma)<-1e-7:
                    continue
                top = alpha*h+beta*k+gamma*peak
                if top>=mid and ((px,pz) not in image or image[px,pz][0]<top):
                    rgb = tuple(a*alpha+b*beta+g*gamma for a,b,g in zip(c,d,e))
                    image[px,pz] = top,rgb
    return [rgb for _,rgb in image.values()]


class Buildings(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        models = list(packet('base'))
        cls.close = [row for row in models if row[0].endswith('Close')]
        cls.items = [row for row in models if not row[0].endswith('Close')] + list(packet('Village'))

    def test_close_models(self):
        ordinary = {key:(v,f) for key,v,f in self.items}
        expected = dict(base=20512, Barracks=4556, Village=5870, Market=5786,
                        Infirmary=6914, Farm=9922, Beacon=3538)
        self.assertCountEqual([k for k,_,_ in self.close], [k+'Close' for k in expected])
        self.assertLess(sum(len(f)//3 for _,_,f in self.close), 58000)
        for key,v,f in self.close:
            name = key.removesuffix('Close')
            plain,indices = ordinary[name]
            self.assertEqual(len(f)//3, expected[name], key)
            self.assertGreater(len(f), len(indices), key)
            self.assertLess(len(v), 65536)
            for a,b in zip(list(zip(*v))[:3], list(zip(*plain))[:3]):
                self.assertEqual((min(a),max(a)), (min(b),max(b)), key)
            self.assertTrue(all(.999 < math.hypot(*p[3:6]) < 1.001 and p[-1]==255 for p in v), key)

    def test_single_roof(self):
        spec = importlib.util.spec_from_file_location("compact", UNITY / "Tools/q_compact.py")
        compact = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(compact)
        for lod, count in enumerate((304, 56, 32)):
            m = compact.Model(lod)
            m.roof(0, 1, 0, 6, 3, 1, '168c7c')
            self.assertEqual(len(m.faces), count)
            # Only the brightness can change across the single painted surface.
            self.assertTrue(all(abs(r*140-g*22)<=81 and abs(b*140-g*124)<=132
                                for r,g,b in m.colours))
            self.assertEqual(len(set(m.points)), len(m.points))
            edges = Counter()
            neighbours = [set() for _ in m.points]
            for face in m.faces:
                for a,b in zip(face, face[1:]+face[:1]):
                    edges[a,b] += 1
                    neighbours[a].add(b)
            self.assertTrue(all(edges[a,b] == edges[b,a] == 1 for a,b in edges))
            seen, stack = set(), [0]
            while stack:
                cur = stack.pop()
                if cur not in seen:
                    seen.add(cur)
                    stack.extend(neighbours[cur]-seen)
            self.assertEqual(len(seen), len(m.points))
            for axis, half in [(0, 3), (2, 1.5)]:
                values = [v[axis] for v in m.points]
                self.assertEqual((min(values), max(values)), (-half, half))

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
        for key, verts, indices in self.items+self.close:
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
        # Sample the projected front silhouette at both levels of detail.
        for key, verts, indices in self.items:
            name = key.removesuffix('Far')
            if name not in ('base','Village','Infirmary','Market','Barracks'):
                continue
            profile = skyline(verts, indices, 0)
            with self.subTest(key=key):
                if name == 'base':
                    # A low outer plinth, two eaves and a central gilded deer.
                    self.assertGreater(min(profile[3:9]) - max(profile[0],profile[-1]), .50)
                    self.assertGreater(min(profile[5:7]) - max(profile[3],profile[8]), .05)
                    self.assertGreater(min(profile[3],profile[8]) - max(profile[1],profile[10]), .10)
                elif name == 'Village':
                    # The main tiled roof sits above the lower right-hand wing.
                    self.assertGreater(min(profile[1:7]), .90)
                    self.assertGreater(min(profile[1:7]) - profile[-1], .24)
                elif name == 'Infirmary':
                    # A gourd finial now rises above the curved jade canopy.
                    self.assertGreater(min(profile[5:7]) - max(profile[1],profile[-2]), .36)
                    self.assertGreater(min(profile[5:7]) - max(profile[4],profile[7]), .13)
                elif name == 'Market':
                    self.assertGreater(min(profile[1:10]), .88)
                    self.assertGreater(min(profile[1:10]) - profile[-1], .22)
                else:
                    # The drum platform on the right carries a high standard.
                    self.assertGreater(min(profile[9:11]) - max(profile[1:6]), .24)
                    self.assertLess(max(profile[1:6])-min(profile[1:6]), .10)

    def test_roof_colours(self):
        # Count the topmost surface only. Hidden rafters and lower storeys
        # otherwise bias the more detailed mesh in the two-level comparison.
        def teal(r, g, b):
            return g-r > 29 and b-r > 20 and abs(g-b) < 34

        def red(r, g, b):
            return r-g > 67 and r-b > 67

        palette = {
            'base': teal, 'Pass': red,  # vermilion tiled gatehouse
            'Village': red,                                     # terracotta
            'Infirmary': lambda r,g,b: g-b>23 and g-r>29,         # jade
            'Barracks': lambda r,g,b: (b-g>10 and b-r>9) or (r>198 and g>132 and b<64),
            'Market': lambda r,g,b: b-r>15 and b-g>6,             # slate
            'Farm': lambda r,g,b: g>b+54 and r>b+32,              # grain
        }
        coverage = {}
        for key, verts, indices in self.items:
            name = key.removesuffix('Far')
            if name not in palette:
                continue
            samples = roof_samples(verts, indices)
            self.assertGreater(len(samples), 200, key)
            coverage[key] = sum(palette[name](*rgb) for rgb in samples)/len(samples)
            self.assertGreater(coverage[key], .53, key)
            if name == 'Barracks':
                self.assertGreater(sum(r>198 and g>132 and b<64 for r,g,b in samples), .14*len(samples), key)
                self.assertGreater(sum(b-g>10 and b-r>9 for r,g,b in samples), .36*len(samples), key)
            if name == 'Market':
                self.assertGreater(sum(red(*rgb) for rgb in samples), .10*len(samples), key)
        for key in palette:
            self.assertAlmostEqual(coverage[key], coverage[key+'Far'], delta=.12, msg=key)

    def test_market_cloth(self):
        # At both playable scales the striped eave should be visible above
        # the produce. The paired street stalls also need their jade half.
        for key, verts, indices in self.items+self.close:
            if key not in ('Market','MarketClose','Bazaar'):
                continue
            samples=roof_samples(verts,indices)
            count=len(samples)
            ivory=sum(r>195 and g>168 and b>125 and r-g<55 for r,g,b in samples)
            red=sum(r-g>65 and r-b>65 for r,g,b in samples)
            self.assertGreater(ivory,count*.07,key)
            self.assertGreater(red,count*.10,key)
            if key=='Bazaar':
                self.assertGreater(sum(g-r>45 and g-b>5 for r,g,b in samples),count*.20,key)

    def test_gate_clearances(self):
        # Cast horizontal rays from the street. The keep has back doors,
        # while a free-standing pass must be open from bank to bank.
        def first_wall(verts,indices,x,y):
            depth=math.inf
            for i in range(0,len(indices),3):
                a,b,c=(verts[j] for j in indices[i:i+3])
                ax,ay=b[0]-a[0],b[1]-a[1]
                bx,by=c[0]-a[0],c[1]-a[1]
                d=ax*by-bx*ay
                if abs(d)<1e-8: continue
                u=((x-a[0])*by-(y-a[1])*bx)/d
                v=((y-a[1])*ax-(x-a[0])*ay)/d
                if min(u,v,1-u-v)>=-1e-6:
                    depth=min(depth,a[2]+u*(b[2]-a[2])+v*(c[2]-a[2]))
            return depth
        for key,v,ix in self.items+self.close+list(packet('Distant')):
            name=key.removesuffix('Far').removesuffix('Low').removesuffix('Close')
            if name not in ('City','base','Pass','Checkpoint'):continue
            with self.subTest(key=key):
                (x0,x1),(y0,y1),(z0,z1)=[(min(a),max(a)) for a in list(zip(*v))[:3]]
                x=(x1+x0)*.5
                for dx in (-.035,0,.035):
                    for height in (.038,.082,.126):
                        z=first_wall(v,ix,x+dx*(x1-x0),y0+height*(y1-y0))
                        if name in ('Pass','Checkpoint'):
                            self.assertEqual(z,math.inf,(dx,height))
                        else:
                            self.assertGreater(z,z0+.21*(z1-z0),(dx,height))
                            self.assertLess(z,z1,(dx,height))
                self.assertTrue(math.isfinite(first_wall(v,ix,x,y0+.56*(y1-y0))))

    def test_distant_structures(self):
        low={k:(v,f) for k,v,f in packet('Distant')}
        self.assertCountEqual(low,[k+'Low' for k in (PLOTS+' '+SITES).split()])
        for key,verts,faces in packet('Village'):
            v,f=low[key.removesuffix('Far')+'Low']
            self.assertLess(len(f),len(faces),key)
            for a,b in zip(list(zip(*verts))[:3],list(zip(*v))[:3]):
                self.assertEqual((min(a),max(a)),(min(b),max(b)),key)
            error=sum(abs(a-b) for d in (0,2)
                      for a,b in zip(skyline(verts,faces,d),skyline(v,f,d)))/24
            self.assertLess(error,.10,key)
        self.assertLess(sum(len(f)//3 for v,f in low.values()),16000)
        self.assertEqual(len(low['baseLow'][1]), 904*3)

    def test_closed_gate_solids(self):
        # An unclosed soffit can pass a front-view ray test but leave holes
        # when viewed from behind. Each directed edge needs one reverse edge.
        for key,_,indices in self.items+self.close+list(packet('Distant')):
            if key.removesuffix('Far').removesuffix('Low').removesuffix('Close') not in ('base','City','Pass','Checkpoint'):
                continue
            edges=Counter()
            for a,b,c in zip(*[iter(indices)]*3):
                edges.update(((a,b),(b,c),(c,a)))
            with self.subTest(key=key):
                self.assertTrue(all(n==1 and edges[b,a]==1 for (a,b),n in edges.items()))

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
        self.assertLess(sum(triangles.values()) - far_faces, 90000)
        self.assertEqual(sizes['Rampart'][0], (-3,3))
        for i in (0,2):
            self.assertEqual(sizes['Village'][i], sizes['Hamlet'][i])
        # Keep the close-up meshes within the Android preview probe budgets.
        for name, count in [('base',5960), ('baseFar',1016), ('Barracks',3868)]:
            self.assertEqual(triangles[name], count, name)
        for key, target in {'base':.959,'Village':.793,'Farm':.618,'Barracks':.907,
                            'Beacon':1.326,'Rampart':.618,'Pass':.753,'Market':.824,
                            'Infirmary':.884,'Arsenal':.922,'Pitfall':.436,'Chevaux':.603}.items():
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
