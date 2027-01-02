"""Check the actual sixteen campaign models before Unity imports them."""

import gzip
import json
import math
from pathlib import Path
import struct
import unittest

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources'
ARMY = 'K_guard K_pike K_bow K_cavalry K_medic K_scout K_palace K_builder K_breaker C_farmer'.split()
TOWNS = 'Guard BanditArcher Raider TigerChief Merchant Scholar'.split()


def han(name):
    raw = gzip.decompress((ROOT / 'Han3D' / (name + '.han3d')).read_bytes())
    size, = struct.unpack_from('<I', raw, 12)
    doc = json.loads(raw[20:20+size])
    body = memoryview(raw)[28+size:]

    def values(index, fmt):
        accessor = doc['accessors'][index]
        view = doc['bufferViews'][accessor['bufferView']]
        start = view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
        end = start + struct.calcsize(fmt) * accessor['count']
        return struct.iter_unpack(fmt, body[start:end])

    return doc, values


def neutral(name):
    raw = gzip.decompress((ROOT / 'Neutral' / (name + '.bytes')).read_bytes())
    n, count, joints = struct.unpack_from('<3i', raw)
    p = 12 + n * 76
    vertices = list(struct.iter_unpack('<19f', memoryview(raw)[12:p]))
    faces = list(struct.iter_unpack('<3H', memoryview(raw)[p:p+2*count]))
    p += 2 * count
    for _ in range(2):
        p += 4 + struct.unpack_from('<i', raw, p)[0]
    clips = []
    for _ in range(6):
        frames, seconds, stride = struct.unpack_from('<iff', raw, p)
        p += 12
        keys = []
        for _ in range(frames+1):
            end = p + (joints+1) * 28
            keys.append(list(struct.iter_unpack('<7f', raw[p:end])))
            p = end
        clips.append((seconds, stride, keys))
    if p != len(raw):
        raise ValueError(name)
    return vertices, faces, joints, clips


def transform(key, point):
    tx, ty, tz, x, y, z, w = key
    a, b, c = point
    dx, dy, dz = 2*(y*c-z*b), 2*(z*a-x*c), 2*(x*b-y*a)
    return (tx+a+w*dx+y*dz-z*dy, ty+b+w*dy+z*dx-x*dz, tz+c+w*dz+x*dy-y*dx)


class CharacterRigs(unittest.TestCase):
    def test_army_skins_and_equipment(self):
        for name in ARMY:
            with self.subTest(actor=name):
                doc, values = han(name)
                names = [doc['nodes'][k]['name'] for k in doc['skins'][0]['joints']]
                head = names.index('Crew_Head' if name == 'K_breaker' else 'Head')
                mixed, portrait = 0, 0
                for part in doc['meshes'][0]['primitives']:
                    attr = part['attributes']
                    joints = list(values(attr['JOINTS_0'], '<4B'))
                    weights = list(values(attr['WEIGHTS_0'], '<4B'))
                    self.assertEqual(len(joints), len(weights))
                    self.assertEqual(len(joints), doc['accessors'][attr['POSITION']]['count'])
                    for (j, k, _, _), (a, b, c, d) in zip(joints, weights):
                        if not (a >= b and a+b == 255 and c == d == 0 and j < len(names)):
                            self.fail(f'{name} invalid skin at joint {j}')
                        if b:
                            mixed += 1
                            if k >= len(names) or k == j or head in (j, k):
                                self.fail(f'{name} invalid blended joint {j}, {k}')
                        if j == head:
                            portrait += 1
                    # No triangles may tether the head to a hand, a weapon or
                    # the back of the coat, even at extreme animation poses.
                    self.assertEqual(doc['accessors'][part['indices']]['count'] % 3, 0)
                    indices = (q for q, in values(part['indices'], '<H'))
                    for a, b, c in zip(indices, indices, indices):
                        x, y, z = joints[a][0], joints[b][0], joints[c][0]
                        if head in (x, y, z) and not x == y == z:
                            self.fail(f'{name} head spans joints {x}, {y}, {z}')
                        if name == 'C_farmer':
                            # Scaling away a harvest bundle may not take the hand with it.
                            for prop in (names.index('Shield'), names.index('Blade')):
                                if prop in (x, y, z) and not x == y == z:
                                    self.fail('Farmer grip split')
                self.assertGreater(mixed, 500)
                self.assertGreater(portrait, 1000)
                if name == 'K_breaker':
                    continue
                for side in ('L', 'R'):
                    for prefix in ('Sleeve_', 'Cuff_'):
                        joint = names.index(prefix + side)
                        for clip in doc['animations']:
                            channels = {c['target']['path'] for c in clip['channels']
                                        if c['target']['node'] == joint}
                            self.assertTrue({'rotation', 'translation'} <= channels, (name, clip['name']))

    def test_neutral_motion_and_contact(self):
        for name in TOWNS:
            with self.subTest(actor=name):
                vertices, faces, joints, clips = neutral(name)
                for vertex in vertices:
                    ids, weights = vertex[11:15], vertex[15:19]
                    if (not all(0 <= j < joints and j.is_integer() for j in ids) or
                            min(weights) < 0 or abs(sum(weights)-1) > 1e-5 or
                            not all(math.isfinite(q) for q in vertex)):
                        self.fail(f'{name} malformed vertex')
                    # Unused slots can retain a joint number at zero weight.
                    if any(j == 5 and w > 0 for j, w in zip(ids, weights)):
                        self.assertEqual(ids[0], 5)
                        self.assertEqual(weights[0], 1)
                self.assertGreater(sum(v[11] == 5 for v in vertices), 1000)
                for a, b, c in faces:
                    ids = vertices[a][11], vertices[b][11], vertices[c][11]
                    if 5 in ids and ids != (5, 5, 5):
                        self.fail(f'{name} torn portrait')
                for i, (time, stride, frames) in enumerate(clips):
                    self.assertGreater(time, 0)
                    if i in (1, 2):
                        self.assertGreater(stride, 0)
                    for frame in frames:
                        for joint in frame[1:]:
                            self.assertAlmostEqual(math.hypot(*joint[3:]), 1, places=5)
                action = clips[-1][2]
                for start, end in zip(action[0], action[-1]):
                    self.assertLess(math.dist(start, end), 1e-5)
                if name in ('Guard', 'TigerChief'):
                    # A long weapon must reach forward at the shared combat
                    # beat without digging the spear or blade into the ground.
                    blade = [v[:3] for v in vertices if v[11] == 10 and v[15] > .999]
                    attack = round(.55*(len(action)-1))
                    for k, frame in enumerate(action):
                        points = [transform(frame[11], p) for p in blade]
                        lift = frame[0][6]
                        self.assertGreater(min(p[1] for p in points)+lift, -.005)
                        if k == attack:
                            x, y, z = max(points, key=lambda p: p[2])
                            self.assertLess(abs(x), .2)
                            self.assertTrue(.75 < y+lift < 1.2 and z > 2)
                if name == 'BanditArcher':
                    def tension(phase):
                        frame = action[round(phase*(len(action)-1))]
                        return math.dist(frame[12][:3], frame[16][:3])
                    self.assertLess(tension(0), .001)
                    self.assertGreater(tension(.49), .25)
                    self.assertLess(tension(.57), .001)


if __name__ == '__main__':
    unittest.main()
