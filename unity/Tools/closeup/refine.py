"""Run from repo root with Blender 4.3 -b --python-exit-code 1 -P .../refine.py.
All bakes read original packets from the specified baseline, never their own output.
"""

from pathlib import Path
import sys, struct, gzip, json, subprocess, math
from math import sin, cos, pi
import bpy, bmesh, numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

root = Path("unity/Assets/Resources")
base = "92bfc46b156f389dd63b9e7b6f96e69e10721ee5"


def source(path):
    return gzip.decompress(
        subprocess.check_output(["git", "show", base + ":" + path.as_posix()])
    )


def save(path, b):
    path.write_bytes(gzip.compress(b, 6, mtime=0))


def unit(x):
    return x / np.maximum(np.linalg.norm(x, axis=-1, keepdims=True), 1.0e-8)


def shade(x, n, tri, reach):
    # Short contact rays, restricted to the mesh being baked. No directional light baked in.
    tree = BVHTree.FromPolygons(x.tolist(), tri.tolist(), all_triangles=True)
    result = np.zeros(len(x), "f")
    for i, (point, normal) in enumerate(zip(x.tolist(), n.tolist())):
        w = Vector(normal).normalized()
        if w.length < 0.5:
            continue
        u = w.orthogonal().normalized() * 0.83
        v = w.cross(u)
        p = Vector(point) + w * (reach * 0.035)
        t = w * 0.56
        for d in (w, t + u, t - u, t + v, t - v):
            hit = tree.ray_cast(p, d, reach)[3]
            if hit is not None:
                result[i] += 1 - hit / reach
    return result / 5


gold = (0.92, 0.485, 0.113)
bronze = (0.37, 0.131, 0.038)
jade = (0.026, 0.39, 0.31)
ivory = (0.95, 0.78, 0.46)


class Trim:
    def __init__(self, g, parts):
        self.parts = parts
        self.bones = [g["nodes"][i]["name"] for i in g["skins"][0]["joints"]]
        self.V = []
        self.N = []
        self.C = []
        self.J = []
        self.T = []
        self.trees = {}

    def surface(self, bone, u, v, axis=2, sign=1):
        if bone not in self.bones:
            return
        j = self.bones.index(bone)
        if j not in self.trees:
            pts = []
            faces = []
            for a, t in self.parts:
                ok = (a["JOINTS_0"][:, 0][t] == j).all(1)
                if ok.any():
                    faces.extend((t[ok] + len(pts)).tolist())
                    pts.extend(a["POSITION"].tolist())
            if not faces:
                return
            self.trees[j] = BVHTree.FromPolygons(pts, faces, all_triangles=True)
        origin = [u, v]
        origin.insert(axis, sign * 10)
        d = Vector((0, 0, 0))
        d[axis] = -sign
        return self.trees[j].ray_cast(origin, d)[0]

    def gem(self, bone, p, size, c, angle=0, segments=8):
        if p is None:
            return
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=4, radius=1)
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
        bm.verts.index_update()
        M = Matrix.Rotation(angle, 3, "Z") @ Matrix.Diagonal(Vector(size))
        normal = M.inverted().transposed()
        start = len(self.V)
        for v in bm.verts:
            self.V.append(tuple(Vector(p) + M @ v.co))
            self.N.append(tuple((normal @ v.co).normalized()))
            self.J.append([self.bones.index(bone), 0, 0, 0])
            self.C.append([*c, 1])
        for f in bm.faces:
            self.T.append([start + v.index for v in f.verts])
        bm.free()

    def decorate(self, key):
        if key in ["K_ram", "K_breaker", "F_ram", "F_breaker"]:
            for b in ("Axle0", "Axle1"):
                if b not in self.bones:
                    continue
                for side in (-1, 1):
                    for i in range(10):
                        a = i * pi / 5
                        p = self.surface(
                            b,
                            0.543 + 0.435 * cos(a),
                            (1 if b == "Axle0" else -1) * 1.443 + 0.435 * sin(a),
                            0,
                            side,
                        )
                        if p and abs(p.x) > 1.12:
                            self.gem(b, p, (0.022, 0.027, 0.027), gold, segments=6)
            for side in (-1, 1):
                for x in (-0.71, -0.48, -0.25, 0, 0.25, 0.48, 0.71):
                    p = self.surface("Root", x, 0.68, 2, side)
                    if p and abs(p.z) > 2:
                        self.gem("Root", p, (0.035, 0.035, 0.022), gold)
            return
        if key == "C_farmer":
            for i in range(36):
                a = i * pi / 18
                p = self.surface("Head", 0.448 * cos(a), 0.448 * sin(a), 1)
                if p:
                    self.gem("Head", p, (0.009, 0.005, 0.009), ivory, segments=5)
        if key not in [
            "K_pike",
            "K_bow",
            "K_guard",
            "K_scout",
            "K_cavalry",
            "C_farmer",
            "K_medic",
        ]:
            return
        # Short jacket fasteners on the garment itself, never attached to the hands.
        off = 0.51 if key == "K_cavalry" else 0
        for y in (0.91, 0.984, 1.058):
            p = self.surface("Spine", 0, y + off)
            if p and p.z > 0.10:
                self.gem("Spine", p, (0.047, 0.008, 0.009), bronze)
                self.gem(
                    "Spine", p + Vector((0, 0, 0.006)), (0.013, 0.013, 0.012), gold
                )
        if key in ["K_guard", "K_pike", "K_bow", "K_cavalry"]:
            y = {"K_guard": 1.706, "K_pike": 1.639, "K_bow": 1.608, "K_cavalry": 2.226}[
                key
            ]
            if key == "K_pike":
                # A chased leaf above the rosette covers the front overlap of the head wrap.
                tip = self.surface("Head", 0, 1.682)
                if tip is not None:
                    self.gem("Head", tip, (0.045, 0.057, 0.013), bronze, segments=12)
                    self.gem(
                        "Head",
                        tip + Vector((0, 0, 0.007)),
                        (0.034, 0.053, 0.012),
                        gold,
                        segments=12,
                    )
                    self.gem(
                        "Head", tip + Vector((0, 0, 0.016)), (0.013, 0.041, 0.008), jade
                    )
            self.rosette("Head", 0, y, 0.042)
        if key == "K_guard":
            for side in (-1, 1):
                for y in (0.42, 0.575, 0.725, 0.88, 1.035, 1.19):
                    p = self.surface("Shield", 0.51 + side * 0.276, y)
                    if p:
                        self.gem("Shield", p, (0.013, 0.013, 0.012), ivory)
        if key == "K_cavalry":
            self.rosette("HorseHead", 0, 1.267, 0.046)
        if key in ("K_medic", "K_scout"):
            self.rosette("Head", -0.147, 1.742, 0.032)

    def rosette(self, b, x, y, r):
        p = self.surface(b, x, y)
        if p is None or p.z < 0.12:
            return
        for i in range(6):
            a = i * pi / 3
            q = self.surface(b, x + r * 0.72 * cos(a), y + r * 0.72 * sin(a))
            if q and abs(q.z - p.z) < 0.04:
                self.gem(b, q, (r * 0.57, r * 0.25, r * 0.26), gold, a)
        self.gem(b, p, (r * 0.57, r * 0.57, r * 0.37), bronze)
        self.gem(b, p + Vector((0, 0, r * 0.28)), (r * 0.39, r * 0.39, r * 0.28), jade)


def bake(path):
    buf = source(path)
    length = struct.unpack_from("<I", buf, 12)[0]
    g = json.loads(buf[20 : 20 + length])
    data = bytearray(buf[28 + length :])

    def arr(i):
        a = g["accessors"][i]
        view = g["bufferViews"][a["bufferView"]]
        d = {5126: "<f4", 5123: "<u2", 5121: "u1"}[a["componentType"]]
        return np.ndarray(
            (a["count"], {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[a["type"]]),
            d,
            data,
            view.get("byteOffset", 0) + a.get("byteOffset", 0),
        )

    parts = []
    prims = g["meshes"][0]["primitives"]
    key = path.stem
    for p in prims:
        a = {k: arr(v) for k, v in p["attributes"].items()}
        parts.append((a, arr(p["indices"]).astype(int).reshape(-1, 3)))
    trim = Trim(g, parts)
    trim.decorate(key)
    pos = np.concatenate([a["POSITION"] for a, t in parts])
    norm = np.concatenate([a["NORMAL"] for a, t in parts])
    starts = np.cumsum([0] + [len(a["POSITION"]) for a, t in parts])
    tri = np.concatenate([t + s for (a, t), s in zip(parts, starts)])
    occ = shade(pos, norm, tri, np.ptp(pos, axis=0).max() * 0.042)
    for p, (a, t), s in zip(prims, parts, starts):
        color = a["COLOR_0"]
        x, y, z = a["POSITION"].T
        label = g["materials"][p["material"]]["name"]
        if "Eyes" in label:
            continue
        factor = 1.027 - 0.37 * occ[s : s + len(x)]
        if "silk" in label:
            factor += 0.029 * np.sin(x * 56 + 4 * np.sin(y * 10) + z * 37)
        if "timber" in label:
            factor += 0.055 * np.sin(y * 53 + 2 * np.sin(x * 9 + z * 4))
        if "steel" in label or "gold" in label:
            factor += 0.058 * np.maximum(0, a["NORMAL"][:, 1])
        if "skin" in label:
            factor = 1 + 0.45 * (factor - 1)
        color[:, :3] = np.clip(np.rint(color[:, :3] * factor[:, None]), 0, 65535)
    if trim.T:
        data = bytearray(bytes(data)[: g["buffers"][0]["byteLength"]])

        def put(a, ct, kind, norm=False):
            while len(data) % 4:
                data.append(0)
            v = np.array(a, {5121: "B", 5123: "<u2", 5126: "<f4"}[ct])
            g["bufferViews"].append(
                dict(buffer=0, byteOffset=len(data), byteLength=v.nbytes)
            )
            data.extend(v.tobytes())
            rec = dict(
                bufferView=len(g["bufferViews"]) - 1,
                componentType=ct,
                count=len(v),
                type=kind,
            )
            if norm:
                rec["normalized"] = True
            if a is trim.V:
                rec.update(min=v.min(0).tolist(), max=v.max(0).tolist())
            g["accessors"].append(rec)
            return len(g["accessors"]) - 1

        attr = dict(
            POSITION=put(trim.V, 5126, "VEC3"),
            NORMAL=put(trim.N, 5126, "VEC3"),
            COLOR_0=put(np.array(trim.C) * 65535, 5123, "VEC4", True),
            JOINTS_0=put(trim.J, 5121, "VEC4"),
            WEIGHTS_0=put([[255, 0, 0, 0]] * len(trim.V), 5121, "VEC4", True),
        )
        mid = next(
            i
            for i, m in enumerate(g["materials"])
            if m["name"] in ("Antique gold", "Gilt brass")
        )
        prims.append(
            dict(
                attributes=attr,
                indices=put(np.array(trim.T).flatten(), 5123, "SCALAR"),
                material=mid,
            )
        )
        g["buffers"][0]["byteLength"] = len(data)
        while len(data) % 4:
            data.append(0)
    doc = json.dumps(g, ensure_ascii=False, separators=(",", ":")).encode()
    doc += b" " * (-len(doc) % 4)
    out = (
        struct.pack(
            "<4sIII4s", b"glTF", 2, 28 + len(doc) + len(data), len(doc), b"JSON"
        )
        + doc
        + struct.pack("<I4s", len(data), b"BIN\0")
        + data
    )
    save(path, out)
    print(key, len(tri), "+", len(trim.T), flush=True)


if __name__ == "__main__":
    selected = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    for p in sorted((root / "Han3D").glob("*.han3d")):
        if not selected or p.stem in selected:
            bake(p)
