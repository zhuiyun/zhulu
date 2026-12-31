"""Check streamed campaign art on the Android runner without Unity or NumPy."""
import gzip
import math
import re
import struct
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld'
STREAM = ROOT/'Stream'


class Landscape(unittest.TestCase):
    def test_packets(self):
        for name,count in [('Canopy',33),('Ridges',30),('Herbs',49),('Avenue',1),('Bridges',8)]:
            meshes = {}
            triangles = {}
            with gzip.open(STREAM/f'CampaignModel_{name}.bytes') as f:
                self.assertEqual(struct.unpack('<4sH', f.read(6)), (b'ZCM1',count))
                for _ in range(count):
                    key = f.read(f.read(1)[0]).decode()
                    n,m = struct.unpack('<II', f.read(8))
                    self.assertNotIn(key,meshes)
                    self.assertLess(n,65536)
                    self.assertEqual(m%3,0)
                    self.assertGreater(m,0)
                    triangles[key] = m//3
                    if key=='Junk':
                        self.assertLess(triangles[key], 8_000)
                    if key.startswith('BridgeTrestle'):
                        self.assertLess(n, 14_000, key)
                    vertices = list(struct.iter_unpack('<6f4B',f.read(n*28)))
                    self.assertEqual(len(vertices),n)
                    if key.startswith(('Cliff','Snow','Peak')) and not key.endswith(('Far','Mid')):
                        self.assertTrue(1600 < triangles[key] <= 2200, key)
                        self.assertGreater(len({v[6:9] for v in vertices}), 300, key)
                    if key in ('ArchBridge','Bridge','BridgeCreek'):
                        self.assertLess(n, 11000, key)
                        # The underside of the superstructure has to be darker
                        # than the sunlit deck, even with a uniform ambient light.
                        up=[sum(v[6:9]) for v in vertices if v[4]>.75]
                        down=[sum(v[6:9]) for v in vertices if v[4]<-.75]
                        self.assertGreater(sum(up)/len(up),sum(down)/len(down),key)
                    if key.startswith(('Cliff','Snow','Peak')) and not key.endswith(('Far','Mid')):
                        self.assertTrue(1600 < triangles[key] <= 2200, key)
                        self.assertGreater(len({v[6:9] for v in vertices}), 300, key)
                    if key in ('ArchBridge','Bridge','BridgeCreek'):
                        self.assertLess(n, 11000, key)
                        # The underside of the superstructure has to be darker
                        # than the sunlit deck, even with a uniform ambient light.
                        up=[sum(v[6:9]) for v in vertices if v[4]>.75]
                        down=[sum(v[6:9]) for v in vertices if v[4]<-.75]
                        self.assertGreater(sum(up)/len(up),sum(down)/len(down),key)
                    if key=='Junk':
                        # The river junk carries an ivory sail and a blue flag.
                        self.assertTrue(any(y>4 and r>190 and g>173 and b>110
                                            for _,y,_,_,_,_,r,g,b,_ in vertices))
                        self.assertTrue(any(y>5 and b>r*1.65
                                            for _,y,_,_,_,_,r,g,b,_ in vertices))
                    if key.startswith('BridgeTrestle'):
                        # The surveyed timber, bronze rail caps and posts must
                        # not collapse to a single flat colour during export.
                        self.assertGreater(len({v[6:9] for v in vertices}), 12, key)
                    for v in vertices:
                        self.assertTrue(all(map(math.isfinite,v[:6])))
                        self.assertAlmostEqual(math.hypot(*v[3:6]),1,places=4)
                    self.assertLess(max(struct.unpack(f'<{m}I',f.read(m*4))),n)
                    meshes[key] = [(min(a),max(a)) for a in list(zip(*vertices))[:3]]
                self.assertFalse(f.read(1))
            if name=='Canopy':
                # One of each species, guarding the cost of dense stands. Keep
                # the far variants strictly lighter than their nearer versions.
                for suffix,budget in [('',22_000),('Mid',10_500),('Far',4_800)]:
                    total = sum(t for k,t in triangles.items()
                                if (k.endswith(suffix) if suffix else not k.endswith(('Mid','Far'))))
                    self.assertLessEqual(total,budget,suffix)
            for k,bounds in meshes.items():
                if k.endswith(('Mid','Far')):
                    for pair,orig in zip(bounds,meshes[k[:-3]]):
                        for actual,want in zip(pair,orig):
                            self.assertAlmostEqual(actual,want,places=4,msg=k)

    def test_overview(self):
        p = (STREAM/'CampaignOverview.bytes').read_bytes()
        self.assertEqual(p[:8],b'\x89PNG\r\n\x1a\n')
        size = struct.unpack_from('>II',p,16)
        self.assertEqual(size,(3840,2560))
        scripts = ROOT.parents[1] / 'Scripts'
        editor = (scripts / 'Editor/SaveRoundTrip.cs').read_text()
        layout = (scripts / 'Simulation/Realm/WorldLayout.cs').read_text()
        def dimensions(source, prefix):
            return tuple(int(re.search(rf'\b{prefix}{axis}\s*=\s*(\d+)',source)[1])
                         for axis in ('Width','Height'))
        self.assertEqual(dimensions(editor,'Overview'),size)
        width,height = dimensions(layout,'Campaign')
        self.assertEqual(size[0]*height,size[1]*width)

    def test_clearance_across_tiles(self):
        records=struct.iter_unpack('<if',(ROOT/'Clearance.bytes').read_bytes()[480004:])
        bins={}
        rocks=retained=0
        for k,size in records:
            if size>0:
                x,y=k%9600,k//9600
                bins.setdefault((x//32,y//32),[]).append((x,y))
            if size<0:
                rocks+=1
                retained+=((k*2654435761)&0xffffffff)<2**30
        keep=set()
        for (a,b),trees in bins.items():
            near=[p for i in range(a-1,a+2) for j in range(b-1,b+2) for p in bins.get((i,j),())]
            for x,y in trees:
                group=[(u,v) for u,v in near if (x-u)**2+(y-v)**2<=576]
                if len(group)>=3:
                    keep.update(group)
        self.assertTrue(.5<len(keep)/sum(map(len,bins.values()))<.75)
        self.assertTrue(.2<retained/rocks<.3)


if __name__=='__main__':
    unittest.main()
