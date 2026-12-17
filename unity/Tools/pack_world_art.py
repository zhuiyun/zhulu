"""Bake the authored GLB atlas for WorldArt.cs.

python3 unity/Tools/pack_world_art.py <folder containing GLB, Worlds, Layouts>
Uses NumPy and Pillow. No Blender or glTF runtime dependency.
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

OUTPUT = Path(__file__).resolve().parents[1] / "Assets/Resources/ZhuluWorld"
MAPS = ("01_Peak", "02_Silk", "03_Heart", "04_Lake", "05_Empire")
SPACING = 2.5
POS_SCALE = 3600
HEIGHT_SCALE = 256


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
        if len(data) >= 1_000_000:
            raise ValueError(f"{name} too large: {len(data)}")
        if not path.exists() or path.read_bytes() != data:
            path.write_bytes(data)
        print(name, len(data), flush=True)


def models(source):
    models = json.loads((source / "Models.json").read_text(encoding="utf8"))
    if len(set(row["id"] for row in models)) != 62:
        raise ValueError("Expected 62 unique world models")
    palette = None
    # Balance the two packs while keeping deterministic order.
    for part in range(2):
        rows = sorted(models, key=lambda row: (-row["uniqueTriangles"], row["id"]))[part::2]
        output = Packet()
        output.write(b"ZWM1")
        output.put("HH", POS_SCALE, len(rows))
        for row in rows:
            key = row["id"]
            src = Glb(source / row["file"])
            if palette is None:
                palette = src.image(0)
                output.image(palette)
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
        output.save(f"Models{part}")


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
    image.save(buf, "JPEG", quality=quality, optimize=True)
    return buf.getvalue()


def world(source, number, name):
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
    decor = []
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
            decor.append((key, x, gy, -y, yaw, sx, sy, sz))
    out = Packet()
    out.write(b"ZWT1")
    out.put("BfHH", number, scale, len(sites), len(decor))
    out.write(h.astype("<i2").tobytes())
    for key, yaw, size in sites:
        out.name(key)
        out.put("ff", yaw, size)
    for key, *transform in decor:
        out.name(key)
        out.put("7f", *transform)
    out.image(jpg(ground, 83))
    out.image(jpg(water, 82))
    out.save(f"Terrain{number}")


if __name__ == "__main__":
    src = Path(sys.argv[1])
    OUTPUT.mkdir(parents=True, exist_ok=True)
    models(src)
    for index, filename in enumerate(MAPS):
        world(src, index, filename)
