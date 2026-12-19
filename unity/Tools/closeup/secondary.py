"""Curvature refinement of skinned neutral meshes and local light on campaign models."""

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from refine import *


def neutral(p):
    b = source(p)
    v, i, j = struct.unpack_from("<III", b)
    a = np.frombuffer(b, "<f4", v * 19, 12).reshape(v, 19)
    tri = np.frombuffer(b, "<u2", i, 12 + 76 * v).reshape(-1, 3).astype(int)
    # Split a curved edge only if the complete one-ring is shared. Never
    # cross a UV seam, a hard edge, a material, a joint or a support plane.
    edges = np.stack([tri, tri[:, [1, 2, 0]]], axis=2).reshape(-1, 2)
    keys, inv, count = np.unique(
        np.sort(edges, axis=1), axis=0, return_inverse=True, return_counts=True
    )
    inv = inv.reshape(-1, 3)
    u, w = a[keys[:, 0]], a[keys[:, 1]]
    e = w[:, :3] - u[:, :3]
    l = np.linalg.norm(e, axis=1)
    dot = np.sum(u[:, 3:6] * w[:, 3:6], axis=1)
    ok = (
        (count == 2)
        & (dot > 0.53)
        & (dot < 0.988)
        & (l > 0.036)
        & (l < 0.29)
        & (np.minimum(u[:, 1], w[:, 1]) > 0.16)
    )
    ok &= np.all(u[:, 8:] == w[:, 8:], axis=1)
    cand = np.flatnonzero(ok)
    cand = cand[np.argsort(-l[cand] * (1 - dot[cand]))]
    mid = (u + w) * 0.5
    # Project to the average endpoint tangent planes, gently limiting overshoot.
    for sign, vert in ((-1, u), (1, w)):
        n = vert[:, 3:6]
        mid[:, :3] += sign * 0.14 * n * np.sum(e * n, axis=1)[:, None]
    mid[:, 3:6] = unit(mid[:, 3:6])
    links = {}
    for f, ids in enumerate(inv.tolist()):
        for k, t in enumerate(ids):
            links.setdefault(t, []).append((f, k))
    busy = set()
    result = tri.tolist()
    added = []
    for t in cand:
        if len(added) >= min(i // 48, 65535 - v):
            break
        if any(f in busy for f, k in links[t]):
            continue
        if np.linalg.norm(mid[t, :3] - (u[t, :3] + w[t, :3]) * 0.5) > 0.009:
            continue
        if any(
            mid[t, h] < a[:, h].min() or mid[t, h] > a[:, h].max() for h in range(3)
        ):
            continue
        split = []
        for f, k in links[t]:
            ia, ib, ic = np.roll(tri[f], -k)
            x, y, z = a[[ia, ib, ic], :3]
            d = mid[t, :3]
            norm = np.cross(y - x, z - x)
            if min(
                norm @ np.cross(d - x, z - x), norm @ np.cross(y - d, z - d)
            ) <= 0.32 * (norm @ norm):
                break
            split.append((f, ia, ib, ic))
        if len(split) != 2:
            continue
        m = v + len(added)
        added.append(mid[t])
        for f, ia, ib, ic in split:
            result[f] = [ia, m, ic]
            result.append([m, ib, ic])
            busy.add(f)
    assert added
    pts = np.vstack((a, added))
    faces = np.array(result, "<u2")
    mesh = bpy.data.meshes.new(p.stem)
    mesh.from_pydata(pts[:, :3].tolist(), [], faces.tolist())
    mesh.update()
    assert len(mesh.polygons) == len(result)
    bpy.data.meshes.remove(mesh)
    save(
        p,
        struct.pack("<III", len(pts), faces.size, j)
        + pts.astype("<f4").tobytes()
        + faces.tobytes()
        + b[12 + 76 * v + 2 * i :],
    )
    print(p.stem, v, len(added), flush=True)


def campaign(p):
    b = bytearray(source(p))
    s = 6
    for _ in range(b[4] + 256 * b[5]):
        k = b[s + 1 : s + 1 + b[s]].decode()
        s += b[s] + 1
        v, i = struct.unpack_from("<II", b, s)
        s += 8
        a = np.frombuffer(b, [("p", "<f4", 3), ("n", "<f4", 3), ("c", "u1", 4)], v, s)
        s += 28 * v
        t = np.frombuffer(b, "<u4", i, s).reshape(-1, 3)
        s += 4 * i
        if k.endswith(("Mid", "Far")):
            continue
        reach = min(0.36, max(0.028, np.ptp(a["p"], axis=0).max() * 0.054))
        occ = shade(a["p"], a["n"], t, reach)
        c = a["c"][:, :3]
        gain = 1.025 - 0.29 * occ
        if k in ("Avenue", "base", "Village", "ArchBridge"):
            x, y, z = a["p"].T
            gain += 0.018 * np.cos(34 * x + 9 * z) * np.sin(24 * z + 3 * y)
        c[:] = np.clip(np.rint(c * gain[:, None]), 0, 255)
    assert s == len(b)
    save(p, b)
    print(p.stem, flush=True)


if __name__ == "__main__":
    for p in sorted((root / "Neutral").glob("*.bytes")):
        neutral(p)
    for p in sorted((root / "ZhuluWorld/Stream").glob("CampaignModel_*.bytes")):
        campaign(p)
