"""Form a recessed city entrance or a through passage from closed gate solids."""
import gzip
import math
import struct

VERTEX = struct.Struct('<6f4B')


def passage(name, vertices, faces):
    # Each primitive is a separate closed mesh. Keep it closed when making the
    # two jambs, soffit and back wall. Transform normals by inverse transpose.
    axes = list(zip(*vertices))[:3]
    (left, right), (floor, top), (front, rear) = [(min(a), max(a)) for a in axes]
    middle = (left+right)/2
    radius = (right-left)*(.092 if name in ('Pass','Checkpoint') else .065)
    lintel = floor+(top-floor)*(.23 if name in ('Pass','Checkpoint') else .15)
    back = front+(rear-front)*.29
    adjacent = [[] for _ in vertices]
    triangles = [[] for _ in vertices]
    for a,b,c in struct.iter_unpack('<III',faces):
        adjacent[a].append(b)
        adjacent[b].append(c)
        adjacent[c].append(a)
        triangles[a].append((a,b,c))
    result, indices = [], []

    def place(group, axis=None, limits=None):
        mapping = {}
        if axis is not None:
            lo,hi = box[axis]
            scale = (limits[1]-limits[0])/(hi-lo)
            if scale < .001:
                return
        for i in group:
            v = list(vertices[i])
            if axis is not None:
                v[axis] = limits[0]+(v[axis]-lo)*scale
                v[axis+3] /= scale
                length = math.hypot(*v[3:6])
                v[3:6] = [n/length for n in v[3:6]]
            mapping[i] = len(result)
            result.append(v)
        for i in group:
            for tri in triangles[i]:
                indices.extend(mapping[j] for j in tri)

    for start, links in enumerate(adjacent):
        if not links:
            continue
        stack, group = [start], set()
        while stack:
            i = stack.pop()
            if i not in group:
                group.add(i)
                stack.extend(adjacent[i])
                adjacent[i] = []
        group = sorted(group)
        box = [(min(a),max(a)) for a in list(zip(*(vertices[i] for i in group)))[:3]]
        (x0,x1),(y0,y1),(z0,z1) = box
        if x1<=middle-radius or x0>=middle+radius or y0>=lintel:
            place(group)
            continue
        if name in ('City','base') and z1>back:
            # Leave a recessed door behind the street-facing arch.
            if z0<back:
                place(group,2,(back,z1))
            else:
                place(group)
            continue
        # Raise the decorative front and rear leaves as a single portcullis.
        # Only the structural wall needs a pair of full-height side pieces.
        if z1-z0 < .20*(rear-front) and y1>lintel:
            place(group,1,(lintel,y1))
            continue
        if x0<middle-radius:
            place(group,0,(x0,middle-radius))
        if x1>middle+radius:
            place(group,0,(middle+radius,x1))
        if y1>lintel:
            place(group,1,(lintel,y1))
        elif x0>=middle-radius and x1<=middle+radius:
            # Preserve metal fittings on the raised door.
            place(group,1,(lintel+.25*(y0-floor),lintel+.25*(y1-floor)))
    return (struct.pack('<II',len(result),len(indices))+
            b''.join(VERTEX.pack(*v) for v in result)+struct.pack(f'<{len(indices)}I',*indices))


def open_gates(path):
    raw = gzip.decompress(path.read_bytes())
    magic,count = struct.unpack_from('<4sH',raw)
    assert magic==b'ZCM1'
    out = bytearray(raw[:6])
    at = 6
    for _ in range(count):
        end = at+1+raw[at]
        key = raw[at+1:end].decode().removesuffix('Far')
        out.extend(raw[at:end])
        n,m = struct.unpack_from('<II',raw,end)
        split = end+8+n*VERTEX.size
        at = split+4*m
        if key in ('Pass','Checkpoint','base','City'):
            out.extend(passage(key,list(VERTEX.iter_unpack(raw[end+8:split])),raw[split:at]))
        else:
            out.extend(raw[end:at])
    assert at==len(raw)
    path.write_bytes(gzip.compress(out,compresslevel=9,mtime=0))
