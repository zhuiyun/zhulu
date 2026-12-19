"""Restore bevels on broad planar faces of the quantized, flat-shaded map models."""

from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).parent))
from refine import *
from collections import defaultdict


def sculpt(p):
    b = source(p)
    s = 7 + b[6]
    v, t = struct.unpack_from("<HH", b, s)
    points = np.frombuffer(b, "<i2", v * 3, s + 4).reshape(-1, 3).astype(float)
    rows = np.frombuffer(b, "<u2", t * 4, s + 4 + 6 * v).reshape(-1, 4)
    assert len(b) == s + 4 + 6 * v + 8 * t
    # Preserve opposite windings and palette variants. They can represent foliage.
    used = set()
    clean = []
    for a, c, d, col in rows.tolist():
        key = min((a, c, d), (c, d, a), (d, a, c)) + (col,)
        if key not in used:
            clean.append((a, c, d, col))
            used.add(key)
    k = p.stem[6:]
    active = (
        k
        in """Arsenal Barracks Farm Market Infirmary Rampart Pass Beacon Chevaux Pitfall Village City ArchBridge Bridge Granary Harbor Lumber Mine Palisade Ruins Stable Stronghold Wall Watermill Sign StoneRoad""".split()
    )
    added = []
    verts = points.tolist()
    removed = set()
    if active:
        # Find paired right triangles across a shared hypotenuse. Keep the outer
        # perimeter exact, including tile corners and walkable deck boundaries.
        faces = np.array(clean)
        tri = faces[:, :3]
        coords = points[tri]
        edge = np.roll(coords, -1, axis=1) - coords
        lengths = np.linalg.norm(edge, axis=2)
        axis = lengths.argmax(1)
        ids = np.arange(len(faces))
        groups = defaultdict(list)
        for i in ids[lengths.min(1) > 95]:
            a, c, d = np.roll(tri[i], -axis[i]).tolist()
            groups[(min(a, c), max(a, c), clean[i][3])].append((i, a, c, d))
        lo = points.min(0)
        hi = points.max(0)
        for pair in sorted(
            groups.values(), key=lambda pair: -lengths[pair[0][0]].min()
        ):
            if len(pair) != 2:
                continue
            if (
                len(added) >= min(3200, max(600, t * 0.32))
                or len(clean) + len(added) + 10 > 21845
            ):
                break
            (i, a, c, d), (j, e, f, h) = pair
            if e != c or f != a or d == h:
                continue
            ring = [a, h, c, d]
            q = points[ring]
            x = q[1] - q[0]
            y = q[3] - q[0]
            if np.linalg.norm(q[2] - q[0] - x - y) > 2.6:
                continue
            w = np.linalg.norm(x)
            l = np.linalg.norm(y)
            if abs(x @ y) > 0.02 * w * l:
                continue
            n = unit(np.cross(x, y))
            if (
                n[1] < -0.55
                or abs(n[1]) > 0.96
                and k in ("Bridge", "ArchBridge", "StoneRoad")
            ):
                continue
            # Stay inside original bounds. At a silhouette cut inward to give
            # the panel a shallow recessed border, never grow the footprint.
            depth = min(24, min(w, l) * 0.046)
            inset = depth * 1.36
            rim = (
                q
                + np.array([[1, 1], [-1, 1], [-1, -1], [1, -1]])
                @ np.array([x / w, y / l])
                * inset
            )
            face = np.rint(rim + depth * n)
            if np.any(face > hi) or np.any(face < lo):
                face = np.rint(rim - depth * n)
            if np.any(face > hi) or np.any(face < lo):
                continue
            start = len(verts)
            verts.extend(face.tolist())
            color = clean[i][3]
            removed.update((i, j))
            for r in range(4):
                z = (r + 1) % 4
                added.extend(
                    [
                        (ring[r], ring[z], start + z, color),
                        (ring[r], start + z, start + r, color),
                    ]
                )
            added.extend(
                [
                    (start, start + 1, start + 2, color),
                    (start, start + 2, start + 3, color),
                ]
            )
    if not added and len(clean) == t:
        return
    final = np.array(
        [f for i, f in enumerate(clean) if i not in removed] + added, "<u2"
    )
    assert len(verts) <= 65535 and len(final) <= 21845
    vtx = np.array(verts, "<i2")
    if added:
        xyz = vtx.astype(float)[final[-len(added) :, :3]]
        assert np.all(
            np.linalg.norm(
                np.cross(xyz[:, 1] - xyz[:, 0], xyz[:, 2] - xyz[:, 0]), axis=1
            )
            > 0
        )
        mesh = bpy.data.meshes.new(k)
        mesh.from_pydata(verts, [], final[:, :3].tolist())
        mesh.update()
        assert len(mesh.polygons) == len(final)
        bpy.data.meshes.remove(mesh)
    save(
        p,
        b[:s]
        + struct.pack("<HH", len(verts), len(final))
        + vtx.tobytes()
        + final.tobytes(),
    )
    print(
        k,
        "removed",
        t - len(clean),
        "panels",
        len(added) // 10,
        "faces",
        len(final),
        flush=True,
    )


for p in sorted((root / "ZhuluWorld/Stream").glob("Model_*.bytes")):
    sculpt(p)
