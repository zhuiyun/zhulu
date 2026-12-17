"""Regenerate Map0..4.bytes from an unpacked Zhulu-3D-Kit (Python 3)."""
import io
import json
import math
import struct
import sys
from pathlib import Path

SITES = "城池 村落 田庄 铁矿 马场 林场 商埠 关隘 渡口 遗迹 土匪营 山贼寨".split()
OUT = Path(__file__).resolve().parents[1] / "Assets/Resources/ZhuluWorld"


def flatten(heights, design):
    """Use identical foundations in simulation site checks and the live mesh."""
    unit = design["unit"]
    for spot in design["spots"]:
        x, y = spot["p"]
        center = max(.52, heights[round(y/2.5)*481 + round(x/2.5)])
        span = math.ceil(unit*.33/2.5) + 1
        for row in range(max(0,int(y/2.5)-span),min(321,int(y/2.5)+span+1)):
            for col in range(max(0,int(x/2.5)-span),min(481,int(x/2.5)+span+1)):
                i = row*481 + col
                dist = math.hypot(x-col*2.5,y-row*2.5)/unit
                if heights[i] <= 0 or dist >= .33:
                    continue
                blend = max(0,(dist-.24)/.09)
                heights[i] = center + (heights[i]-center)*blend*blend*(3-2*blend)
    return heights


def surface(path, design):
    with path.open("rb") as f:
        f.seek(12)
        size = int.from_bytes(f.read(4), "little")
        f.read(4)
        doc = json.loads(f.read(size))
        terrain = next(m for m in doc["meshes"] if m["name"] == "Terrain")
        acc = doc["accessors"][terrain["primitives"][0]["attributes"]["POSITION"]]
        assert acc["count"] == 481 * 321 and acc["componentType"] == 5126
        offset = doc["bufferViews"][acc["bufferView"]]["byteOffset"]
        f.seek(28 + size + offset + acc.get("byteOffset", 0))
        heights = [y for x, y, z in struct.iter_unpack("<fff", f.read(12 * acc["count"]))]

    flatten(heights, design)
    def height(x, y):
        i, u = divmod(x / 2.5, 1)
        j, v = divmod(y / 2.5, 1)
        a = int(j) * 481 + int(i)
        if u + v <= 1:
            return heights[a] * (1-u-v) + heights[a+1]*u + heights[a+481]*v
        return heights[a+482]*(u+v-1) + heights[a+1]*(1-v) + heights[a+481]*(1-u)
    return height


def build_rows(spot, height, unit, radius):
    # Restrict the entire city footprint, including corners. Coordinates are map units.
    x, y = spot["p"]
    size = unit * .08
    offsets = [(a*size, b*size) for a in (-1, 0, 1) for b in (-1, 0, 1)]
    rows = []
    for v in range(-radius, radius + 1):
        row = 0
        for u in range(-radius, radius + 1):
            px, py = x + u, y + v
            if u*u + v*v > radius*radius:
                continue
            if any(math.dist((px, py), p) < unit*.123 for p in spot["r"]):
                continue
            patch = [height(px+a, py+b) for a,b in offsets]
            if min(patch) > .03 and max(patch) - min(patch) <= max(.9, unit*.039):
                row |= 1 << (u + radius)
        rows.append(row)
    return rows


def pack(root, path, index):
    layout = json.loads(path.read_text(encoding="utf-8"))
    height = surface(root / layout["info"]["file"], layout["design"])
    d = layout["design"]
    assert d["kinds"] == SITES
    n, sites, spots = d["n"], d["towns"], d["spots"]
    radius = [14,11,8,6,5][index]
    p = io.BytesIO()

    def put(fmt, *args):
        p.write(struct.pack("<" + fmt, *args))

    put("4sBBHHH", b"ZLW1", index, radius, n, len(sites), len(spots))
    coords = {int(name.split("_")[1]): (round(x), round(y), z)
              for name, model, x, y, z in layout["placements"]
              if model in ("Ferry", "Harbor")}
    links = [set() for _ in range(len(sites)+len(spots))]
    for a,b,*_ in d["roads"]:
        links[a].add(b)
        links[b].add(a)
    for j,spot in enumerate(spots, len(sites)):
        for k,*_ in spot["a"]:
            links[j].add(k)
            links[k].add(j)
    th = []
    for i, t in enumerate(sites+spots):
        x,y = t["p"]
        z = height(x,y)
        if i in coords:
            x,y,z = coords[i]
        key = SITES.index(t["t"]) if i < len(sites) else 12
        name = t.get("name",t.get("env","林间")+"空地").encode("utf8")
        put("HHfBB", x,y,z,key,len(name))
        p.write(name)
        put("B",len(links[i]))
        for k in sorted(links[i]):
            put("H",k)
        if key == 12:
            for a,b in t["r"]:
                put("HH",a,b)
            rows = build_rows(t, height, d["unit"], radius)
            th.append(sum(v.bit_count() for v in rows))
            if not any(rows):
                raise ValueError((path,i,x,y))
            for b in rows:
                put("I",b)

    assert len(d["roll"]) == 12
    for opening in d["roll"]:
        assert len(set(opening["ids"])) == n
        for i in opening["ids"]:
            put("H",len(sites)+i)
    (OUT / ("Map%d.bytes" % index)).write_bytes(p.getvalue())
    print(path.stem, len(spots), "clearings, legal city centers", min(th), round(sum(th)/len(th),1), max(th))


if __name__ == "__main__":
    OUT.mkdir(parents=True,exist_ok=True)
    root = Path(sys.argv[1])
    for i,p in enumerate(sorted((root / "Layouts").glob("*.json"))):
        pack(root,p,i)
