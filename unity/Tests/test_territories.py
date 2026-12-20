import gzip
from pathlib import Path
import struct
import unittest

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld'


class TerritoryTests(unittest.TestCase):
    def test_sites_water_and_inner_edges(self):
        data = (ROOT / 'Map4.bytes').read_bytes()
        magic, world, radius, _, towns, places = struct.unpack_from('<4sBBHHH', data)
        self.assertEqual((magic, world), (b'ZLW1', 4))
        packed = gzip.decompress((ROOT / 'Territories.bytes').read_bytes())
        self.assertEqual(struct.unpack_from('<4sHHH', packed), (b'ZTR1', 1200, 800, towns + places))
        self.assertEqual(len(packed), 10 + 1200 * 800 * 4)
        pixels = list(struct.iter_unpack('<HH', packed[10:]))
        seeds = set()
        offset = 12
        for k in range(towns + places):
            x, y = struct.unpack_from('<HH', data, offset)
            key = y // 2 * 1200 + x // 2
            self.assertEqual(pixels[key][0], k + 1)
            seeds.add(key)
            offset += 10 + data[offset + 9]
            offset += 1 + 2 * data[offset]
            if k >= towns:
                offset += 12 + 4 * (radius * 2 + 1)
        water = gzip.decompress((ROOT / 'LivingPlains.bytes').read_bytes())[-480000:]
        for i, (a, b) in enumerate(pixels):
            y, x = divmod(i, 1200)
            bit = (2*y+1)*2400 + 2*x+1
            if i not in seeds and bool(water[bit//8] & (1 << (bit%8))) != (a == 0):
                self.fail(f'water mismatch at {x},{y}')
            if max(a, b) > towns + places:
                self.fail(f'unknown site at {x},{y}')
            if a != b:
                self.assertIn(b, [pixels[j][0] for j in (i-1200,i+1200,i-1,i+1)
                                  if 0 <= j < len(pixels) and abs(j%1200-x) <= 1])
