import importlib.util
import gzip
import json
import math
from pathlib import Path
import struct
import unittest

script = Path(__file__).resolve().parents[1] / 'Tools/field_actions.py'
spec = importlib.util.spec_from_file_location('field_actions', script)
action = importlib.util.module_from_spec(spec)
spec.loader.exec_module(action)


def load_model(role):
    raw = gzip.decompress((action.ROOT / f'K_{role}.han3d').read_bytes())
    size, = struct.unpack_from('<I', raw, 12)
    doc = json.loads(raw[20:20+size])
    body = memoryview(raw)[28+size:]

    def frames(index):
        acc = doc['accessors'][index]
        view = doc['bufferViews'][acc['bufferView']]
        start = view.get('byteOffset', 0) + acc.get('byteOffset', 0)
        width = {'VEC3': 3, 'VEC4': 4, 'SCALAR': 1}[acc['type']]
        return list(struct.iter_unpack('<'+'f'*width, body[start:start+acc['count']*width*4]))

    clip = next(a for a in doc['animations'] if a['name']=='FieldStrike')
    tracks = {}
    for channel in clip['channels']:
        target = channel['target']
        name = doc['nodes'][target['node']]['name']
        sampler = clip['samplers'][channel['sampler']]
        tracks[name, target['path']] = frames(sampler['output'])
    return raw, doc, action.Skeleton(doc), tracks


def pose(rig, tracks, i):
    rig.keys = {key: channel[i] for key, channel in tracks.items()}


class FieldActions(unittest.TestCase):
    def test_repeat_bake_preserves_rigs_and_motion(self):
        self.assertEqual(set(action.SOURCE), {'guard', 'pike', 'bow', 'cavalry', 'breaker', 'medic'})
        for role, source in action.SOURCE.items():
            with self.subTest(role=role):
                raw, doc, _, tracks = load_model(role)
                names = [clip['name'] for clip in doc['animations']]
                self.assertIn(source, names)
                self.assertEqual(names.count('FieldStrike'), 1)
                self.assertTrue(all(len(t) == 61 for t in tracks.values()))
                # The host's trig library can round differently from the baking machine.
                rebuilt = action.authored(role, raw)
                self.assertEqual(action.authored(role, rebuilt), rebuilt)
                n, = struct.unpack_from('<I', rebuilt, 12)
                metadata = json.loads(rebuilt[20:20+n])
                for key in ('nodes', 'skins', 'meshes'):
                    self.assertEqual(metadata[key], doc[key])
                self.assertEqual(metadata['animations'][:-1], doc['animations'][:-1])

    def test_string_ends_follow_the_right_hand_and_release_once(self):
        _, _, rig, tracks = load_model('bow')
        for i in range(61):
            pose(rig, tracks, i)
            nock, rotation = rig.pose('Nock')
            for j, name in enumerate(('StringHigh', 'StringLow')):
                end, angle = rig.pose(name)
                # The string's bind direction follows the two tips on the
                # asymmetrical bow, including its lateral offset from the grip.
                segment = action.sub(rig.ends[1-j], rig.ends[j])
                vector = action.scale(segment, .5 * rig.keys[name, 'scale'][1])
                tip = action.add(end, action.turn(angle, vector))
                grip, orientation = rig.pose('Shield')
                offset = action.sub(rig.ends[j], rig.grips['Shield'])
                expected = action.add(grip, action.turn(orientation, offset))
                self.assertLess(math.dist(end, expected), .0001)
                self.assertLess(math.dist(tip, nock), .0001)
            if 14 <= i <= 30:
                self.assertLess(math.dist(rig.pose('Hand_R')[0], nock), .001)
            if i == 33:
                center = action.add(nock, action.turn(rotation, (0, .445, 0)))
                self.assertLess(math.dist(center, (.029, 1.16, .86)), .01)
            if i >= 33:
                self.assertLess(max(rig.keys['Nock', 'scale']), .002)
        self.assertGreater(min(tracks['Nock', 'scale'][32]), .99)

    def test_pike_forward_hand_on_shaft(self):
        _, _, rig, tracks = load_model('pike')
        for i in range(18, 46):
            pose(rig, tracks, i)
            rear, rotation = rig.pose('Hand_R')
            shaft = action.unit(action.turn(rotation, (-.04, 1.48, .06)))
            hands = action.sub(rig.pose('Hand_L')[0], rear)
            self.assertGreater(action.dot(hands, shaft), .23)
            self.assertLess(action.mag(action.cross(shaft, hands)), .015)
            if i == 33:
                self.assertGreater(shaft[2], .98)

    def test_contact_and_recovery(self):
        for role, weapon in [('guard', (.50, -.39, .36)), ('cavalry', (-.18, 1.55, .55))]:
            _, _, rig, tracks = load_model(role)
            tips = []
            for i in (0, 22, 33, 60):
                pose(rig, tracks, i)
                palm, rotation = rig.pose('Hand_R')
                tips.append(action.add(palm, action.turn(rotation, weapon)))
            self.assertLess(math.dist(tips[0], tips[-1]), .001)
            self.assertGreater(tips[1][1] - tips[2][1], .60)
            self.assertGreater(tips[2][2] - tips[1][2], .30)
        _, _, _, tracks = load_model('medic')
        hips = tracks['Hips', 'translation']
        self.assertGreater(hips[0][1]-hips[33][1], .075)
        self.assertLess(math.dist(hips[0], hips[-1]), .001)

    def test_engine_release_sockets(self):
        _, _, rig, tracks = load_model('breaker')
        pose(rig, tracks, 33)
        self.assertLess(math.dist(rig.pose('Shot')[0], (0, 4.95, .48)), .01)
        sizes = tracks['Shot', 'scale']
        self.assertGreater(min(sizes[32]), .99)
        self.assertTrue(all(max(v) < .002 for v in sizes[33:54]))
        self.assertGreater(min(sizes[60]), .99)


if __name__ == '__main__':
    unittest.main()
