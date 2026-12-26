"""Validate the shipped 万里山河 packets without Blender, NumPy or Unity."""
import gzip
import math
from pathlib import Path
import struct
import unittest


ROOT = Path(__file__).resolve().parents[1] / "Assets/Resources/ZhuluWorld"
LAYERS = ("Water", "Banks", "Roads", "Rocks", "Meadow")
STRIDE = 243
GRID = struct.Struct(f"<{STRIDE * 163}h")
POINT = struct.Struct("<HHh")
FACE = struct.Struct("<HHHBBB")
SCALE = 512 * 250


def sample(grid, x, y):
    """Local centimetres in, exact height in 1/128000 units out.

    The streamed mesh has 2.5-unit spacing, a one-sample border and a
    northeast-to-southwest cell diagonal. Interpolate in integer arithmetic
    so the placement test does not depend on the Blender bake implementation.
    """
    i, u = divmod(x, 250)
    j, v = divmod(y, 250)
    p = (j + 1) * STRIDE + i + 1
    b, c = grid[p+1], grid[p+STRIDE]
    if u + v <= 250:
        return grid[p] * (250-u-v) + b*u + c*v
    return grid[p+STRIDE+1] * (u+v-250) + b*(250-v) + c*(250-u)


class EmpireTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tiles = []
        cls.grids = []
        for i in range(16):
            path = ROOT / "Stream" / f"Relief4_{i}.bytes"
            data = gzip.decompress(path.read_bytes())
            if struct.unpack_from("<4sBB", data) != (b"ZBL1", 4, i):
                raise ValueError(f"Unexpected relief header in {path.name}")
            cls.grids.append(GRID.unpack_from(data, 6))
            cls.tiles.append(memoryview(data)[6 + GRID.size:])

    def test_ground_and_normal_halos(self):
        # Include both neighbours of the shared edge. Equal positions alone
        # would still allow lighting to jump as adjacent chunks stream in.
        for i, g in enumerate(self.grids):
            if i % 4:
                left = self.grids[i-1]
                for row in range(163):
                    end = (row+1)*STRIDE
                    self.assertEqual(left[end-3:end], g[end-STRIDE:end-STRIDE+3],
                                     f"west seam of tile {i}, row {row}")
            if i >= 4:
                self.assertEqual(self.grids[i-4][-3*STRIDE:], g[:3*STRIDE],
                                 f"north seam of tile {i}")

    def test_meshes(self):
        borders = {}
        for tile, packet in enumerate(self.tiles):
            offset = 0
            for layer in LAYERS:
                with self.subTest(tile=tile, layer=layer):
                    points, faces = struct.unpack_from("<II", packet, offset)
                    offset += 8
                    self.assertTrue(0 < points <= 65535)
                    self.assertTrue(0 < faces < 120000)
                    end = offset + points*POINT.size
                    vertices = [(x-2000, y-2000, z)
                                for x, y, z in POINT.iter_unpack(packet[offset:end])]
                    offset = end + faces*FACE.size
                    self.assertLessEqual(offset, len(packet))
                    top = layer in ("Water", "Banks", "Roads")
                    if top:
                        self.check_surface(self.grids[tile], layer, vertices)
                    if layer in ("Water", "Banks"):
                        # Compare the full 3D contour at the shared edge, not
                        # just the number of intersections with the bed.
                        if tile % 4:
                            self.assertEqual(borders[layer, tile-1, "E"],
                                             {(y, z) for x, y, z in vertices if x == 0})
                        if tile >= 4:
                            self.assertEqual(borders[layer, tile-4, "S"],
                                             {(x, z) for x, y, z in vertices if y == 0})
                        borders[layer, tile, "E"] = {(y, z) for x, y, z in vertices if x == 60000}
                        borders[layer, tile, "S"] = {(x, z) for x, y, z in vertices if y == 40000}
                    used = bytearray(points)
                    for f, (a, b, c, _, _, _) in enumerate(FACE.iter_unpack(packet[end:offset])):
                        if max(a, b, c) >= points:
                            self.fail(f"face {f} references a vertex outside the layer")
                        used[a] = used[b] = used[c] = 1
                        x, y, z = vertices[a]
                        bx, by, bz = vertices[b]
                        cx, cy, cz = vertices[c]
                        # Blender +Z faces have negative XY winding after the
                        # map's second axis is flipped from north to south.
                        nz = (bx-x)*(cy-y) - (by-y)*(cx-x)
                        if top and nz >= 0:
                            self.fail(f"surface face {f} is inverted or vertical")
                        if nz == 0 and ((by-y)*(cz-z) == (bz-z)*(cy-y) and
                                        (bz-z)*(cx-x) == (bx-x)*(cz-z)):
                            self.fail(f"zero area after quantization at face {f}")
                    self.assertTrue(all(used), "unused vertices in streamed layer")
            self.assertEqual(offset, len(packet), f"trailing bytes on tile {tile}")

    def check_surface(self, grid, layer, vertices):
        zmin = min(p[2] for p in vertices)
        zmax = max(p[2] for p in vertices)
        self.assertLess(zmin, zmax, "flat surface")
        for x, y, z in vertices:
            if not (0 <= x <= 60000 and 0 <= y <= 40000):
                self.fail(f"outside tile at {x}, {y}")
            height = sample(grid, x, y) / SCALE
            if layer == "Water":
                if abs(z/512) > .12 or height > .04:
                    self.fail(f"water off its bed at {x}, {y}: {height}")
            elif abs(z/512 - height) > .12:
                self.fail(f"floating or buried surface at {x}, {y}: {z/512} vs {height}")

    def world_height(self, x, y):
        col, u = divmod(x, 60000)
        row, v = divmod(y, 40000)
        return sample(self.grids[row*4 + col], u, v)

    def check_plot(self, x, y, z, resources, rows):
        self.assertAlmostEqual(z, self.world_height(x*100, y*100) / SCALE, places=5)
        self.assertTrue(rows[14] & (1 << 14), "home centre is blocked")
        self.assertGreater(sum(bin(row).count('1') for row in rows), 160)
        for a, b in resources:
            self.assertTrue(0 <= a < 2400 and 0 <= b < 1600)
            self.assertGreater(self.world_height(a*100, b*100), 0)
        # Recompute both allowed and forbidden sites. A building's nine
        # support points can straddle any of the neighbouring tile borders.
        for v, row in enumerate(rows, -14):
            expect = 0
            for u in range(-14, 15):
                if u*u + v*v > 14*14:
                    continue
                a, b = x+u, y+v
                if any((a-i)**2 + (b-j)**2 < 4.3**2 for i, j in resources):
                    continue
                heights = [self.world_height(100*a+dx, 100*b+dy)
                           for dx in (-270, 0, 270) for dy in (-270, 0, 270)]
                if min(heights) > .13*SCALE and max(heights)-min(heights) < .48*SCALE:
                    expect |= 1 << (u+14)
            self.assertEqual(row, expect, f"incorrect placement bits at {x}, {y+v}")

    def test_layout_and_build_masks(self):
        data = (ROOT / "Map4.bytes").read_bytes()
        self.assertEqual(struct.unpack_from("<4sBBHHH", data), (b"ZLW1", 4, 14, 72, 504, 215))
        pos = 12
        graph = []
        for i in range(719):
            x, y, z, kind, size = struct.unpack_from("<HHfBB", data, pos)
            self.assertTrue(x < 2400 and y < 1600 and math.isfinite(z))
            self.assertEqual(kind == 12, i >= 504)
            pos += 10 + size
            count = data[pos]
            self.assertTrue(2 <= count <= 64)
            links = struct.unpack_from(f"<{count}H", data, pos+1)
            self.assertNotIn(i, links)
            self.assertLess(max(links), 719)
            graph.append(links)
            pos += 1 + count*2
            if i >= 504:
                resources = list(struct.iter_unpack("<HH", data[pos:pos+12]))
                rows = struct.unpack_from("<29I", data, pos+12)
                pos += 12 + 29*4
                with self.subTest(plot=i):
                    self.check_plot(x, y, z, resources, rows)
        for i, links in enumerate(graph):
            for j in links:
                self.assertIn(i, graph[j])
        for _ in range(12):
            seats = struct.unpack_from("<72H", data, pos)
            self.assertEqual(len(set(seats)), 72)
            self.assertTrue(min(seats) >= 504 and max(seats) < 719)
            pos += 144
        self.assertEqual(pos, len(data))


if __name__ == "__main__":
    unittest.main()
