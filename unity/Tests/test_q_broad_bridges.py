"""Guard the six tight ram poses independently of routing success."""
import gzip
import math
from pathlib import Path
import struct
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'Tools'))
import q_broad_bridges as bridges

# Rendered Metal player, 30 poses/s, actual skinned mesh and yaw. Map
# coordinates, projected right vector, body width and depth. Two banks each.
POSES = [
    ('BridgeTrestle_059', 1889.54443, 1473.41882, 0.7071067, -0.7071068, 1.85658085, 3.46840835),
    ('BridgeTrestle_059', 1901.524, 1485.64966, -0.707106948, 0.7071068, 1.85658133, 3.469166),
    ('BridgeTrestle_130', 2185.37671, 584.4112, -1.1920929e-07, -1.00000012, 1.85650563, 3.4765873),
    ('BridgeTrestle_130', 2185.777, 584.588867, -1.1920929e-07, 1.00000012, 1.85650563, 3.491884),
    ('BridgeTrestle_557', 2227.6604, 1064.46582, 0.7058717, 0.708339751, 1.85650539, 3.47961569),
    ('BridgeTrestle_557', 2223.34131, 1059.53284, -0.706488, -0.707725167, 1.85650551, 3.486734),
]


def trestles():
    with gzip.open(bridges.ROOT / 'CampaignModel_Bridges.bytes', 'rb') as src:
        magic, count = struct.unpack('<4sH', src.read(6))
        if magic != b'ZCM1':
            raise ValueError('bridge group')
        for _ in range(count):
            name = src.read(src.read(1)[0]).decode()
            n, m = struct.unpack('<II', src.read(8))
            buf = src.read(n * 28)
            src.read(m * 4)
            if name.startswith('BridgeTrestle'):
                yield name, list(struct.iter_unpack('<6f4B', buf))


class BroadDeck(unittest.TestCase):
    def test_turns_and_approaches(self):
        profiles = list(bridges.surveys())
        self.assertEqual(len(profiles), 204)
        models = dict(trestles())
        self.assertEqual(set(models), {p[0] for p in POSES})
        for span, path in profiles:
            key, x, _, z, yaw, sx, sy, sz = span
            if key not in models:
                continue
            self.assertEqual((yaw, sx, sy, sz), (0, 1, 1, 1))
            centers = [(a-x, -b-z) for a,b,_,_ in path]
            normals = list(bridges.normals(centers, 12))
            mesh = models[key]
            for i in range(len(path)-1):
                base = 16*i + (4 if i else 0)
                u,v = normals[i+1]
                for j,k in ((0,1),(3,2)):
                    a,b = mesh[base+j], mesh[base+k]
                    self.assertGreater((b[2]-a[2])*u-(b[0]-a[0])*v, 0, (key,i))
                a,b = mesh[base],mesh[base+3]
                self.assertAlmostEqual(math.hypot(b[2]-a[2], b[0]-a[0]), 2*bridges.BEND_HALF, places=3)
            # q_world.trestle emits hexagonal links and 18-vertex blue finials
            # between the deck and the preserved center strip. Test entire
            # convex pieces (not just a few isolated vertices) in body space.
            pos, end = 16*(len(path)-1)+8, len(mesh)-2*len(path)
            tested = 0
            while pos < end:
                r,g,b = mesh[pos][6:9]
                n = 18 if b>g>r else 12
                part = mesh[pos:pos+n]
                pos += n
                # Skip only the timber underneath the deck. Scalar lighting
                # changes brightness, not the red / green pigment ratio.
                if min(abs(r/g-121/72), abs(r/g-132/83)) < .06:
                    continue
                tested += 1
                for name,cx,cy,u,v,w,d in POSES:
                    if key != name:
                        continue
                    points = [(p[0]+x-cx, -p[2]-z-cy) for p in part]
                    margins = [min((a*i+b*j)*sign for i,j in points)-size*.5
                               for a,b,size in ((u,v,w),(-v,u,d)) for sign in (-1,1)]
                    if max(margins) <= .30:
                        # Near an oblique beam the separating axis can be a
                        # rail face normal rather than either body axis.
                        for h,(a,b) in enumerate(points):
                            for i,j in points[h+1:]:
                                length = math.hypot(a-i,b-j)
                                if length < 1.e-7:
                                    continue
                                p,q = (b-j)/length,(i-a)/length
                                reach = (w*abs(p*u+q*v)+d*abs(q*u-p*v))*.5
                                for sign in (-1,1):
                                    margins.append(min(sign*(p*l+q*m) for l,m in points)-reach)
                    self.assertGreater(max(margins), .30, (name,cx,pos))
            self.assertEqual(pos, end)
            self.assertGreater(tested, 280)
