"""Bake the 12 Zhulu GLBs. Pass the extracted Anim directory as argv[1].
Requires scipy, numpy, Pillow and meshoptimizer==0.2.30a0.
The importer targets the exported rig schema, not arbitrary glTF files.
"""

import numpy as np, struct, json, sys
from scipy.spatial.transform import Rotation
from pathlib import Path


class GLB:
    def __init__(self, f):
        raw = Path(f).read_bytes()
        size = struct.unpack_from("<I", raw, 12)[0]
        d = self.d = json.loads(raw[20 : 20 + size])
        self.bin = raw[size + 28 :]
        self.f = Path(f).stem
        self.joint = d["skins"][0]["joints"]
        self.rest = (
            self.read(d["skins"][0]["inverseBindMatrices"])
            .reshape(-1, 4, 4)
            .transpose(0, 2, 1)
        )
        self.clips = {}
        for a in d["animations"]:
            tracks = {}
            for c in a["channels"]:
                s = a["samplers"][c["sampler"]]
                v = self.read(s["output"])
                t = self.read(s["input"]).ravel()
                assert np.all(np.diff(t) > 0) and np.isfinite(v).all()
                tar = c["target"]
                tracks[tar["node"], tar["path"]] = (t, v)
            self.clips[a["name"]] = max(t[-1] for t, v in tracks.values()), tracks
        self.ns = {n["name"]: k for k, n in enumerate(d["nodes"])}
        self.mesh = []
        for n in d["nodes"]:
            if "mesh" not in n:
                continue
            assert n.get("skin") == 0
            for p in d["meshes"][n["mesh"]]["primitives"]:
                att = {k: self.read(v) for k, v in p["attributes"].items()}
                self.mesh.append(
                    (
                        n["name"].split("_", 1)[-1],
                        att,
                        self.read(p["indices"]).ravel(),
                        p["material"],
                    )
                )
                assert np.max(np.abs(att["WEIGHTS_0"].sum(axis=1) - 1)) < 1e-4 and att[
                    "JOINTS_0"
                ].max() < len(self.joint)

    def view(self, k):
        v = self.d["bufferViews"][k]
        x = v.get("byteOffset", 0)
        return self.bin[x : x + v["byteLength"]]

    def read(self, k):
        a = self.d["accessors"][k]
        return np.frombuffer(
            self.view(a["bufferView"]),
            {5121: "B", 5123: "H", 5125: "I", 5126: "f"}[a["componentType"]],
            offset=a.get("byteOffset", 0),
        ).reshape(a["count"], -1)

    def mats(self, clip, t):
        dur, tracks = self.clips[clip]
        ls = self.d["nodes"]
        tr = np.array([n.get("translation", [0.0, 0.0, 0.0]) for n in ls], dtype=float)
        r = np.array([n.get("rotation", [0.0, 0.0, 0.0, 1.0]) for n in ls], dtype=float)
        sc = np.array([n.get("scale", [1.0, 1.0, 1.0]) for n in ls], dtype=float)
        for (k, ch), (T, V) in tracks.items():
            j = min(len(T) - 1, np.searchsorted(T, t))
            val = V[j]
            if j > 0:
                f = min(1, (t - T[j - 1]) / (T[j] - T[j - 1]))
                v = V[j - 1]
                if ch == "rotation" and v @ val < 0:
                    val = -val
                val = v * (1 - f) + val * f
            {"rotation": r, "translation": tr, "scale": sc}[ch][k] = val
        m = np.tile(np.eye(4), (len(ls), 1, 1))
        m[:, :3, :3] = Rotation.from_quat(r).as_matrix() * sc[:, None, :]
        m[:, :3, 3] = tr

        def visit(k):
            for c in ls[k].get("children", []):
                m[c] = m[k] @ m[c]
                visit(c)

        for k in self.d["scenes"][0]["nodes"]:
            visit(k)
        self.world = m
        return (m[self.joint] @ self.rest).astype("f")


import meshoptimizer as mo, io, gzip
from PIL import Image

source = Path(sys.argv[1])
dst = Path(__file__).resolve().parents[1] / "Assets/Resources/Neutral"
dst.mkdir(parents=True, exist_ok=True)
for c in json.load(open(source / "motion.json", encoding="utf-8"))["characters"]:
    g = GLB(source / c["file"])
    role = g.f.split("_")[1]
    verts = []
    indices = []
    base = 0
    assert len(g.d["materials"]) <= 36
    assert [t["name"] for t in c["clips"][:5]] == [
        "Idle",
        "Walk",
        "Run",
        "Hit",
        "Fall",
    ] and len(c["clips"]) == 6
    for n, a, i, k in g.mesh:
        pos = a["POSITION"]
        i = i.astype("I")
        new = np.empty_like(i)
        num = mo.simplify(
            new,
            i,
            pos,
            target_index_count=max(48, int(len(i) * 0.21)),
            target_error=0.019,
        )
        u, remap = np.unique(new[:num], return_inverse=True)
        indices.append(remap.reshape(-1, 3)[:, ::-1] + base)
        base += len(u)
        p = g.d["materials"][k]["pbrMetallicRoughness"]
        verts.append(
            np.column_stack(
                (
                    pos[u],
                    a["NORMAL"][u],
                    a["TEXCOORD_0"][u],
                    np.tile(
                        [k, p.get("metallicFactor", 1), p.get("roughnessFactor", 1)],
                        (len(u), 1),
                    ),
                    a["JOINTS_0"][u],
                    a["WEIGHTS_0"][u],
                )
            )
        )
    V = np.vstack(verts).astype("f")
    I = np.vstack(indices).astype("<u2")
    assert len(V) < 65536
    V[:, [0, 3]] *= -1
    nb = len(g.joint)
    out = io.BytesIO()
    w = out.write
    w(struct.pack("<iii", len(V), I.size, nb))
    w(V.tobytes())
    w(I.tobytes())
    for normal in [False, True]:
        atlas = Image.new("RGB", (816, 816))
        for k, m in enumerate(g.d["materials"]):
            p = m["pbrMetallicRoughness"]
            src = m.get("normalTexture") if normal else p.get("baseColorTexture")
            if src:
                im = (
                    Image.open(
                        io.BytesIO(
                            g.view(
                                g.d["images"][g.d["textures"][src["index"]]["source"]][
                                    "bufferView"
                                ]
                            )
                        )
                    )
                    .convert("RGB")
                    .resize((128, 128), Image.Resampling.LANCZOS)
                )
            else:
                color = (
                    (128, 128, 255)
                    if normal
                    else tuple(
                        np.round(
                            255
                            * np.array(p.get("baseColorFactor", [1] * 4)[:3])
                            ** (1 / 2.2)
                        ).astype(int)
                    )
                )
                im = Image.new("RGB", (128, 128), color)
            atlas.paste(
                Image.fromarray(
                    np.pad(np.asarray(im), ((4, 4), (4, 4), (0, 0)), mode="wrap")
                ),
                (136 * (k % 6), 136 * (k // 6)),
            )
        b = io.BytesIO()
        atlas.save(b, "JPEG", quality=94, subsampling=0)
        w(struct.pack("<i", b.tell()))
        w(b.getvalue())
    X = V[:, :3].copy()
    X[:, 0] *= -1
    X = np.column_stack([X, np.ones(len(X), "f")])
    J = V[:, 11:15].astype(int)
    W = V[:, 15:]
    for clip in c["clips"]:
        name = clip["name"]
        D = g.clips[name][0]
        N = round(D * 30)
        w(struct.pack("<iff", N, D, clip.get("speed", 0) * D))
        lows = []
        slip = [[], []]
        for fr in range(N + 1):
            M = g.mats(name, D * fr / N)
            y = sum(np.einsum("ij,ij->i", X, M[J[:, j], 1]) * W[:, j] for j in range(4))
            low = y.min()
            lows.append(low)
            lift = -low if name != "Run" else -min(0.004, low)
            if name in ("Walk", "Run"):
                for side, suffix in enumerate(["R", "L"]):
                    local = (fr - side * (N // 2)) % N
                    if local > int(N * (0.54 if name == "Walk" else 0.38)):
                        continue
                    foot = g.joint.index(g.ns["Foot." + suffix])
                    mask = J[:, 0] == foot
                    z = (X[mask] @ M[foot, 2]).mean() + local / N * clip["speed"] * D
                    slip[side].append(z)
            supports = []
            for suffix in ["R", "L"]:
                foot = g.joint.index(g.ns["Foot." + suffix])
                idx = np.flatnonzero(J[:, 0] == foot)
                sole = y[idx].min()
                ids = idx[y[idx] <= sole + 0.012]
                pt = sum(
                    (
                        np.einsum("ij,ikj->ik", X[ids], M[J[ids, j], :3])
                        * W[ids, j, None]
                    )
                    for j in range(4)
                ).mean(0)
                supports.extend([-pt[0], sole + lift, pt[2]])
            w(struct.pack("<6f", *supports))
            M[:, 0, :] *= -1
            M[:, :, 0] *= -1
            assert (
                np.max(
                    np.abs(M[:, :3, :3].transpose(0, 2, 1) @ M[:, :3, :3] - np.eye(3))
                )
                < 0.0002
            )
            w(struct.pack("<f", lift))
            w(
                np.column_stack(
                    [M[:, :3, 3], Rotation.from_matrix(M[:, :3, :3]).as_quat()]
                )
                .astype("f")
                .tobytes()
            )
        if slip[0]:
            error = max(np.ptp(track) for track in slip)
            assert error < 0.0001, (role, name, error)
            print(name, float(error), end=" ")
    (dst / (role + ".bytes")).write_bytes(
        gzip.compress(out.getvalue(), compresslevel=4, mtime=0)
    )
    print(role, len(V), len(I), flush=True)
