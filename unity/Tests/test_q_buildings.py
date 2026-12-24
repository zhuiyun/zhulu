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
