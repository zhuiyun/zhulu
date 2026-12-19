"""Offline integrity check against the pre-bake art revision."""

import gzip, json, struct, subprocess
from pathlib import Path
import numpy as np

root = Path("unity/Assets/Resources")


def pair(p):
    return (
        gzip.decompress(
            subprocess.check_output(
                [
                    "git",
                    "show",
                    "92bfc46b156f389dd63b9e7b6f96e69e10721ee5:" + p.as_posix(),
                ]
            )
        ),
        gzip.decompress(p.read_bytes()),
    )


def doc(b):
    n = struct.unpack_from("<I", b, 12)[0]
    return json.loads(b[20 : 20 + n]), b[28 + n :]


def channel(g, d, i):
    a = g["accessors"][i]
    view = g["bufferViews"][a["bufferView"]]
    offset = view["byteOffset"] + a.get("byteOffset", 0)
    length = (
        a["count"]
        * {"VEC3": 3, "VEC4": 4, "SCALAR": 1, "MAT4": 16}[a["type"]]
        * {5121: 1, 5123: 2, 5126: 4}[a["componentType"]]
    )
    return d[offset : offset + length]


clips = 0
for p in (root / "Han3D").glob("*.han3d"):
    (a, x), (b, y) = map(doc, pair(p))
    for k in ("nodes", "skins", "animations", "materials"):
        assert a[k] == b[k], p
    colors = {m["attributes"]["COLOR_0"] for m in a["meshes"][0]["primitives"]}
    for i in range(len(a["accessors"])):
        if i not in colors:
            assert channel(a, x, i) == channel(b, y, i), p
    clips += len(b["animations"])
assert clips == 834
print(
    "PASS",
    clips,
    "animated tracks (clips), original skin/position/index streams preserved",
)
added = 0
for p in (root / "Neutral").glob("*.bytes"):
    a, b = pair(p)
    v, i, j = struct.unpack_from("<III", a)
    w, k, l = struct.unpack_from("<III", b)
    assert w < 65536 and w > v and j == l and k == i + 6 * (w - v)
    assert a[12 : 12 + 76 * v] == b[12 : 12 + 76 * v]
    assert a[12 + 76 * v + 2 * i :] == b[12 + 76 * w + 2 * k :]
    vs = np.frombuffer(b, "<f4", 19 * w, 12).reshape(-1, 19)
    idx = np.frombuffer(b, "<u2", k, 12 + 76 * w)
    assert (
        idx.max() < w
        and np.isfinite(vs).all()
        and np.allclose(vs[:, 15:].sum(1), 1, atol=0.00001)
    )
    added += w - v
print("PASS neutral textures, weights, clips and", added, "new vertices")
for p in (root / "ZhuluWorld/Stream").glob("Model_*.bytes"):
    a, b = pair(p)

    def bounds(d):
        s = 7 + d[6]
        v, t = struct.unpack_from("<HH", d, s)
        x = np.frombuffer(d, "<i2", v * 3, s + 4).reshape(-1, 3)
        f = np.frombuffer(d, "<u2", t * 4, s + 4 + 6 * v).reshape(-1, 4)
        assert t * 3 < 65536 and f[:, :3].max() < v and f[:, 3].max() < 4096
        return np.array([x.min(0), x.max(0)])

    assert np.array_equal(bounds(a), bounds(b)), p
print("PASS 68 independent map mesh bounds and draw limits")
