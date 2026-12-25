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


class Buildings(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.items = list(packet('base')) + list(packet('Village'))

    def test_catalogue(self):
        keys = [k for k, _, _ in self.items]
        self.assertCountEqual(keys, (PLOTS + ' ' + SITES + ' baseFar').split())
        art = (VIS/'WorldArt.cs').read_text(encoding='utf-8')
        routing = art.split('public Mesh MeshFor', 1)[1].split('// Deposits', 1)[0]
        for key in keys:
            self.assertIn('"'+key+'"', routing)
        atlas = (VIS/'WorldAtlasView.cs').read_text(encoding='utf-8')
        for src, dst in zip('Village Farm Market Pass'.split(), 'Hamlet Granary Bazaar Checkpoint'.split()):
            self.assertIn(f'"{src}"=>"{dst}"', re.sub(r'\s+', '', atlas))

    def test_distant_structures(self):
        low = {k: (v, f) for k, v, f in packet('Distant')}
        self.assertCountEqual(low, [k+'Low' for k in (PLOTS+' '+SITES).split()])
        total = reduced = 0
        for name, verts, faces in self.items:
            if name=='baseFar':
                continue
            with self.subTest(model=name):
                v, f = low[name+'Low']
                self.assertTrue(0 < len(f)*2 < len(faces))
                self.assertTrue(all(.999 < math.hypot(*p[3:6]) < 1.001 and p[9]==255 for p in v))
                for dim in range(3):
                    self.assertEqual((min(p[dim] for p in verts), max(p[dim] for p in verts)),
                                     (min(p[dim] for p in v), max(p[dim] for p in v)))
                reduced += len(f)
                total += len(faces)
        self.assertLess(reduced*6,total)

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
        for key,v,ix in self.items+list(packet('Distant')):
            name=key.removesuffix('Low')
            if name not in ('City','base','baseFar','Pass','Checkpoint'):continue
            with self.subTest(key=key):
                (x0,x1),(y0,y1),(z0,z1)=[(min(a),max(a)) for a in list(zip(*v))[:3]]
                x=(x1+x0)*.5
                y=y0+.082*(y1-y0)
                z=first_wall(v,ix,x,y)
                if name in ('Pass','Checkpoint'):
                    self.assertEqual(z,math.inf)
                else:
                    self.assertGreater(z,z0+.21*(z1-z0))
                self.assertTrue(math.isfinite(first_wall(v,ix,x,y0+.56*(y1-y0))))

    def test_spring_silhouettes(self):
        models={key:(verts,len(faces)//3) for key,verts,faces in self.items}
        self.assertTrue(18000<models['base'][1]<32000)
        self.assertTrue(2900<models['baseFar'][1]<4000)
        self.assertTrue(6000<models['Barracks'][1]<10000)
        for key in ['base','Barracks','Village','Revolt','Farm','Hamlet']:
            v=models[key][0]
            colors=[p[6:9] for p in v]
            if key=='Barracks':
                self.assertGreater(sum(b>r*1.5 and b>g for r,g,b in colors),100)
                self.assertGreater(sum(r>g*1.6 and r>b*1.5 for r,g,b in colors),100)
            if key in ('Village','Hamlet'):
                self.assertGreater(sum(r>g*1.2 and b>g*.85 and r>150 for r,g,b in colors),100)
            if key=='Farm':
                self.assertGreater(sum(r>g and g>b*1.5 and g>130 for r,g,b in colors),400)
            if key=='Revolt':
                self.assertGreater(sum(r>g*1.8 and r>b*2 for r,g,b in colors),400)
            if key=='base':
                self.assertGreater(sum(g>r*1.4 and b>r*1.3 for r,g,b in colors),600)
        self.assertLess(sum(t for k,(_,t) in models.items() if k!='baseFar'),390000)
        self.assertLess(sum(len(f)//3 for _,_,f in packet('Distant')),41000)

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
        self.assertEqual(sizes['baseFar'], sizes['base'])
        self.assertLess(triangles['baseFar'] * 4, triangles['base'])
        self.assertEqual(sizes['Rampart'][0], (-3,3))
        for i in (0,2):
            self.assertEqual(sizes['Village'][i], sizes['Hamlet'][i])
        for key, target in {'base':.94,'Village':.86,'Farm':.62,'Barracks':.83,
                            'Beacon':1.28,'Rampart':.65,'Pass':.69}.items():
            x,y,_=sizes[key]
            self.assertAlmostEqual((y[1]-y[0])/(x[1]-x[0]),target,places=5)
        for key, bounds in sizes.items():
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
