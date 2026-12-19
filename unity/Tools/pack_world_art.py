"""Bake and verify the streamed atlas packets consumed by WorldArt.cs.

python3 unity/Tools/pack_world_art.py <folder containing GLB, Worlds, Layouts>
python3 unity/Tools/pack_world_art.py --check

Needs NumPy and Pillow. Only a chosen world's overview is read at entry.
Each little-endian, gzip-compressed tile and each model is an independent
Unity TextAsset. No path in this script loads a source GLB in the game.
"""
import gzip
import io
import json
import math
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from pack_world_rules import flatten

OUTPUT = Path(__file__).resolve().parents[1] / "Assets/Resources/ZhuluWorld/Stream"
MAPS = ("01_Peak", "02_Silk", "03_Heart", "04_Lake", "05_Empire")
SPACING = 2.5
POS_SCALE = 3600
HEIGHT_SCALE = 256
SIDE = 4
CELLS_X, CELLS_Y = 120, 80
BORDER = 16  # jpeg 4:2:0 MCU. Both the overlap and the tile must align.
COARSE_STEP = 8
GRID = (SIDE*CELLS_Y+1, SIDE*CELLS_X+1)


class Glb:
    """Read the interleaving-free, single-material primitives exported by Zhulu."""
    def __init__(self, path):
        blob = path.read_bytes()
        magic, version, total, size, typ = struct.unpack_from("<4sIII4s", blob)
        if (magic, version, total, typ) != (b"glTF", 2, len(blob), b"JSON"):
            raise ValueError(path)
        self.doc = json.loads(blob[20:20+size])
        self.buf = memoryview(blob)[28+size:]
        self.mesh = {item["name"]: item["primitives"][0] for item in self.doc["meshes"]}

    def view(self, index):
        record = self.doc["bufferViews"][index]
        start = record.get("byteOffset", 0)
        if "byteStride" in record:
            raise ValueError("Interleaved buffers are not supported")
        return self.buf[start:start+record["byteLength"]]

    def image(self, index):
        return bytes(self.view(self.doc["images"][index]["bufferView"]))

    def attribute(self, name, key):
        primitive = self.mesh[name]
        idx = primitive["indices"] if key == "indices" else primitive["attributes"][key]
        a = self.doc["accessors"][idx]
        dtype = {5126: "<f4", 5125: "<u4", 5123: "<u2"}[a["componentType"]]
        return np.frombuffer(self.view(a["bufferView"]), dtype,
                             offset=a.get("byteOffset", 0)).reshape(a["count"], -1)


class Packet(io.BytesIO):
    def put(self, typ, *values):
        self.write(struct.pack("<"+typ, *values))

    def image(self, data):
        self.put("I", len(data))
        self.write(data)

    def name(self, value):
        data = value.encode("ascii")
        self.put("B", len(data))
        self.write(data)

    def save(self, name):
        path = OUTPUT / (name + ".bytes")
        data = gzip.compress(self.getvalue(), compresslevel=9, mtime=0)
        if len(data) > 128 * 1024:
            raise ValueError(f"{name} too large: {len(data)}")
        if not path.exists() or path.read_bytes() != data:
            path.write_bytes(data)


def models(source):
    models = json.loads((source / "Models.json").read_text(encoding="utf8"))
    if len(set(row["id"] for row in models)) != 62:
        raise ValueError("Expected 62 unique world models")
    palette = None
    for row in sorted(models, key=lambda r: r["id"]):
        output = Packet()
        output.write(b"ZWM2")
        output.put("H", POS_SCALE)
        key = row["id"]
        src = Glb(source / row["file"])
        if palette is None:
            palette = src.image(0)
        if src.image(0) != palette:
            raise ValueError("Expected a single shared palette")
        verts = src.attribute(key, "POSITION")
        # Reverse handedness and winding together. Forward is now -Z.
        q = np.rint(verts * [POS_SCALE, POS_SCALE, -POS_SCALE])
        if np.max(np.abs(q)) > 32767:
            raise ValueError(key)
        points, remap = np.unique(q.astype("<i2"), axis=0, return_inverse=True)
        faces = src.attribute(key, "indices").reshape(-1, 3)[:, [0, 2, 1]]
        tiles = np.floor(src.attribute(key, "TEXCOORD_0")[faces]*64).astype(int)
        if np.any(tiles < 0) or np.any(tiles >= 64) or not np.all(tiles == tiles[:, :1]):
            raise ValueError(f"Non-uniform palette face in {key}")
        texels = tiles[:, 0, 0] + 64 * (63 - tiles[:, 0, 1])
        indices = remap.ravel()[faces]
        a, b, c = points[indices].astype(np.float64).transpose(1, 0, 2)
        invalid = np.linalg.norm(np.cross(b-a, c-a), axis=1) < 0.01
        if np.any(invalid) or max(len(points), len(indices)*3) > 65535:
            raise ValueError(f"Invalid triangles in {key}: {sum(invalid)}")
        output.name(key)
        output.put("HH", len(points), len(indices))
        output.write(points.tobytes())
        output.write(np.column_stack([indices, texels]).astype("<u2").tobytes())
        output.save("Model_"+key)
    return palette


def surfaces(src, design):
    ground = Image.open(io.BytesIO(src.image(1))).convert("RGB")
    water = Image.open(io.BytesIO(src.image(2))).convert("RGB")
    # Rasterize the GLB road ribbons onto the actual relief to avoid z-fighting
    # on passes. The opening-specific tails after these ordinary roads are
    # intentionally omitted: active clearings depend on the current save.
    first_spawn = 0
    for _, _, poly, _ in design["roads"]:
        path = np.asarray(poly, dtype=float)
        length = np.cumsum(np.linalg.norm(path[1:] - path[:-1], axis=1))[-1]
        first_spawn += 2 * (int(length / 1.42) + 2)
    indices = src.attribute("Roads", "indices").reshape(-1, 3)
    indices = indices[np.max(indices, axis=1) < first_spawn]
    coords = src.attribute("Roads", "POSITION")[:, [0, 2]]
    coords = (coords + [600, 400]) * [ground.width/1200, ground.height/800]
    stencil = Image.new("L", ground.size)
    brush = ImageDraw.Draw(stencil)
    for face in np.rint(coords[indices]).astype(int).reshape(-1, 6).tolist():
        brush.polygon(face, fill=212)
    ground.paste((166, 131, 85), mask=stencil)
    return ground.resize((1920, 1280), Image.Resampling.LANCZOS), water


def jpg(image, quality):
    buf = io.BytesIO()
    image.save(buf, "JPEG", quality=quality, subsampling=2, optimize=True)
    return buf.getvalue()


def overview(ground, water, grid):
    # Composite the two materials only for the far view. Each detailed tile
    # still has an independent sea level and the same road geometry in albedo.
    size = (600, 400)
    relief = Image.fromarray(grid.astype(np.float32)).resize(ground.size, Image.Resampling.BILINEAR)
    mask = Image.fromarray(np.where(np.asarray(relief)>0, 255, 0).astype(np.uint8))
    sea = water.resize(ground.size, Image.Resampling.BILINEAR)
    combined = Image.composite(ground, sea, mask)
    return combined.resize(size, Image.Resampling.LANCZOS)


def padded(image):
    return Image.fromarray(np.pad(np.asarray(image), ((BORDER, BORDER),
                            (BORDER, BORDER), (0, 0)), mode="edge"))


def tile_texture(image, tx, ty, quality):
    w, h = ((dim-2*BORDER)//SIDE for dim in image.size)
    if w % BORDER or h % BORDER:
        raise ValueError("Unaligned JPEG crop")
    crop = image.crop((w*tx, h*ty, w*(tx+1)+2*BORDER, h*(ty+1)+2*BORDER))
    return jpg(crop, quality)


def sample(grid, x, y):
    """Triangular interpolation in integer height units, as in WorldArt.Height."""
    s, t = x / SPACING, y / SPACING
    i, j = min(int(s), GRID[1]-2), min(int(t), GRID[0]-2)
    u, v = s-i, t-j
    if u+v <= 1:
        z = grid[j, i]*(1-u-v)+grid[j, i+1]*u+grid[j+1, i]*v
    else:
        z = grid[j+1, i+1]*(u+v-1)+grid[j, i+1]*(1-v)+grid[j+1, i]*(1-u)
    return round(z)


def tile_id(x, y):
    col = min(SIDE-1, int(x // (SPACING*CELLS_X)))
    row = min(SIDE-1, int(y // (SPACING*CELLS_Y)))
    return row*SIDE + col


def world(source, number, name, palette):
    src = Glb(source / "Worlds" / (name+".glb"))
    data = json.loads((source / "Layouts" / (name+".json")).read_text(encoding="utf8"))
    design = data["design"]
    ground, water = surfaces(src, design)
    heights = src.attribute("Terrain", "POSITION").reshape(321, 481, 3)
    if not (np.allclose(heights[:, :, 0], np.arange(481)*SPACING - 600) and
            np.allclose(heights[:, :, 2], np.arange(321)[:, None]*SPACING - 400)):
        raise ValueError("Unexpected height grid")
    h = np.rint(np.asarray(flatten(heights[:, :, 1].ravel().tolist(), design)) * HEIGHT_SCALE)
    if np.max(np.abs(h)) > 32767:
        raise ValueError(name)
    # Reserve every possible opening and all three gathering pads, including
    # the alternatives absent from the artist's example deployment.
    clearings = np.array([s["p"] for s in design["spots"]])
    resources = np.array([p for s in design["spots"] for p in s["r"]])
    nodes = src.doc["nodes"]
    scale = (design["unit"]/65)**.71
    sites = [None]*len(design["towns"])
    decor = [[] for _ in range(SIDE*SIDE)]
    for group in nodes:
        if group["name"] not in ("Sites", "Hostiles", "Wildlife", "Navigation"):
            continue
        for i in group.get("children", []):
            node = nodes[i]
            key = src.doc["meshes"][node["mesh"]]["name"]
            gx, gy, gz = node["translation"]
            x, y = gx + 600, gz + 400
            sx, sy, sz = node.get("scale", [1, 1, 1])
            _, sine, _, cosine = node.get("rotation", [0, 0, 0, 1])
            yaw = -math.degrees(2*math.atan2(sine, cosine))
            if group["name"] in ("Sites", "Hostiles"):
                sites[node["extras"]["index"]] = (key, yaw, sx)
                continue
            if group["name"] == "Wildlife":
                extent = src.mesh[key]["attributes"]["POSITION"]
                attrs = src.doc["accessors"][extent]
                radius = max(np.abs(attrs["min"])[[0, 2]].max(),
                             np.abs(attrs["max"])[[0, 2]].max())*sx
                if ((np.linalg.norm(clearings-[x, y], axis=1) < radius+.24*design["unit"]).any() or
                        (np.linalg.norm(resources-[x, y], axis=1) < radius+3.3*scale).any()):
                    continue
            decor[tile_id(x, y)].append((key, x, gy, -y, yaw, sx, sy, sz))
    grid = h.reshape(GRID).astype("<i2")
    out = Packet()
    out.put("4sBfH", b"ZWO2", number, scale, len(sites))
    for key, yaw, size in sites:
        out.name(key)
        out.put("ff", yaw, size)
    out.write(grid[::COARSE_STEP, ::COARSE_STEP].tobytes())
    out.image(jpg(overview(ground, water, grid), 74))
    out.image(palette)
    # Resource markers have no Province.Elevation of their own. Keep precise
    # samples available while the camera waits for its first terrain tiles.
    out.put("H", len(resources))
    for x, y in resources:
        out.put("HHh", x, y, sample(grid, x, y))
    out.save(f"Overview{number}")

    terrain = np.pad(grid, 1, mode="edge")
    ground, water = padded(ground), padded(water)
    for tile, props in enumerate(decor):
        ty, tx = divmod(tile, SIDE)
        x, y = tx*CELLS_X, ty*CELLS_Y
        # Shared vertices and a one-sample normal halo on each side prevent
        # changes in height or lighting as adjacent blocks arrive or unload.
        rows = terrain[y:y+CELLS_Y+3, x:x+CELLS_X+3]
        out = Packet()
        out.put("4sBBH", b"ZWT2", number, tile, len(props))
        out.write(rows.tobytes())
        for key, *transform in props:
            out.name(key)
            out.put("7f", *transform)
        out.image(tile_texture(ground, tx, ty, 83))
        out.image(tile_texture(water, tx, ty, 82))
        out.save(f"Tile{number}_{tile}")
    return grid, sum(map(len, decor))


class Reader(io.BytesIO):
    """Read already packed assets. This path also works without the source kit."""
    def __init__(self, path, magic):
        self.path = path
        data = path.read_bytes()
        if len(data) > 128*1024:
            raise ValueError(f"Packet budget exceeded: {path}")
        super().__init__(gzip.decompress(data))
        if self.read(4) != magic:
            raise ValueError(f"Bad signature: {path}")

    def get(self, fmt):
        return struct.unpack("<"+fmt, self.read(struct.calcsize("<"+fmt)))

    def name(self):
        return self.read(self.get("B")[0]).decode("ascii")

    def image(self, width, height):
        with Image.open(io.BytesIO(self.read(self.get("I")[0]))) as image:
            if image.size != (width, height):
                raise ValueError(f"Invalid image dimensions: {self.path}")
            return np.asarray(image)

    def finish(self):
        if self.read(1):
            raise ValueError(f"Unexpected packet suffix: {self.path}")


def check_models():
    names = set()
    triangles = 0
    for path in sorted(OUTPUT.glob("Model_*.bytes")):
        src = Reader(path, b"ZWM2")
        scale = src.get("H")[0]
        key = src.name()
        points, faces = src.get("HH")
        if (key in names or path.stem != "Model_"+key or scale != POS_SCALE
                or points < 3 or not 0 < faces*3 < 65536):
            raise ValueError(f"Invalid model metadata: {path}")
        src.read(6*points)
        mesh = np.frombuffer(src.read(8*faces), "<u2").reshape(faces, 4)
        if mesh[:, :3].max() >= points or mesh[:, 3].max() >= 64*64:
            raise ValueError(f"Invalid triangle or palette index: {path}")
        src.finish()
        names.add(key)
        triangles += faces
    if len(names) != 68 or not {"Barracks", "Arsenal", "Infirmary", "Rampart", "Chevaux", "Pitfall"} <= names:
        raise ValueError("Missing or unexpected model packets")
    print(f"Verified {len(names)} independent models, {triangles} triangles.")
    return names


def check_seam(a, b, axis, label):
    # Matching central derivatives need a three-sample overlap. JPEG decode
    # may differ at the outer pixel of a gutter due to chroma upsampling.
    for i, (left, right) in enumerate(zip(a, b)):
        left, right = [np.swapaxes(v, axis, 0) for v in (left, right)]
        if i == 0:
            same = np.array_equal(left[-3:], right[:3])
        else:
            same = np.array_equal(left[-2*BORDER+2:-2], right[2:2*BORDER-2])
        if not same:
            raise ValueError(f"{label} mismatch in {('height','land','water')[i]}")


def check_map(number, names, original=None):
    src = Reader(OUTPUT / f"Overview{number}.bytes", b"ZWO2")
    index, scale, count = src.get("BfH")
    if index != number or not .5 < scale < 2 or not count:
        raise ValueError("Incorrect overview metadata")
    for _ in range(count):
        key = src.name()
        yaw, size = src.get("ff")
        if key not in names or not math.isfinite(yaw) or not 0 < size < 10:
            raise ValueError(f"Invalid settlement: {key}")
    coarse = np.frombuffer(src.read(61*41*2), "<i2").reshape(41, 61)
    src.image(600, 400)
    src.image(512, 512)
    samples = [src.get("HHh") for _ in range(src.get("H")[0])]
    src.finish()
    grid = np.empty(GRID, dtype="<i2")
    previous = [None]*SIDE
    props = 0
    for tile in range(SIDE*SIDE):
        ty, tx = divmod(tile, SIDE)
        src = Reader(OUTPUT / f"Tile{number}_{tile}.bytes", b"ZWT2")
        world_id, tile_no, n = src.get("BBH")
        if (world_id, tile_no) != (number, tile):
            raise ValueError(f"Wrong tile coordinates: {src.path}")
        heights = np.frombuffer(src.read(123*83*2), "<i2").reshape(83, 123)
        for _ in range(n):
            key = src.name()
            x, h, z, angle, sx, sy, sz = src.get("7f")
            if (key not in names or not 0 <= x < 1200 or not 0 <= -z < 800 or
                    not math.isfinite(h+angle) or min(sx, sy, sz) <= 0 or tile_id(x, -z) != tile):
                raise ValueError(f"{src.path} incorrect prop placement: {key}")
        props += n
        block = (heights, src.image(512, 352), src.image(416, 288))
        src.finish()
        if tx:
            check_seam(previous[tx-1], block, 1, src.path.name)
        if ty:
            check_seam(previous[tx], block, 0, src.path.name)
        previous[tx] = block
        x, y = tx*CELLS_X, ty*CELLS_Y
        grid[y:y+CELLS_Y+1, x:x+CELLS_X+1] = heights[1:-1, 1:-1]
    if original is not None and (props != original[1] or not np.array_equal(grid, original[0])):
        raise ValueError("Tile partition changed terrain elevation or lost scenery")
    if not np.array_equal(grid[::COARSE_STEP, ::COARSE_STEP], coarse):
        raise ValueError("Low and high resolution grids are misaligned")
    for x, y, height in samples:
        if height <= 0 or sample(grid, x, y) != height:
            raise ValueError(f"Invalid resource height: {x}, {y}")
    print(f"{MAPS[number]}: 16 tiles, 24 seams, {count} sites, "
          f"{len(samples)} resource samples, {props} scenery instances.")
    return len(samples)


def check(references=None):
    names = check_models()
    total = sum(check_map(i, names, refs)
                for i, refs in enumerate(references or [None]*len(MAPS)))
    if total != 1509:
        raise ValueError(f"Unexpected resource point count: {total}")
    for prefix in ("Overview", "Tile", "Model_"):
        sizes = [p.stat().st_size for p in OUTPUT.glob(prefix+"*.bytes")]
        print(f"{prefix}: {len(sizes)} packets, {min(sizes)}–{max(sizes)} bytes each.")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    if sys.argv[1] == "--check":
        check()
    else:
        root = Path(sys.argv[1])
        OUTPUT.mkdir(parents=True, exist_ok=True)
        colors = models(root)
        check([world(root, i, name, colors) for i, name in enumerate(MAPS)])
