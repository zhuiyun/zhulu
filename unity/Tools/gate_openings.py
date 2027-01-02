"""Finish ZCM1 gate openings and make the smallest silhouettes from closed solids."""
import gzip
import math
import struct

VERTEX = struct.Struct('<6f4B')


def solids(vertices,faces):
    groups = []
    adjacent = [[] for _ in vertices]
    triangles = [[] for _ in vertices]
    for a,b,c in struct.iter_unpack('<III',faces):
        adjacent[a].append(b)
        adjacent[b].append(c)
        adjacent[c].append(a)
        triangles[a].append((a,b,c))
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
        groups.append((start,group,box))
    return groups,triangles


def compact(name,vertices,faces):
    # Remove whole ornaments only. Preserve the extrema on every axis so
    # the shadow, nameplate and tap target do not jump as the camera moves.
    groups,triangles = solids(vertices,faces)
    bounds = [(min(a),max(a)) for a in list(zip(*vertices))[:3]]
    span = max(hi-lo for lo,hi in bounds)
    keep = []
    for _,group,box in groups:
        a,b,_ = sorted((hi-lo for lo,hi in box), reverse=True)
        if (a*b >= (.15*span)**2 or
            any(lo==start or hi==end for (lo,hi),(start,end) in zip(box,bounds)) or
            (name in ('base','Pass','City','Checkpoint') and
             box[1][0]<bounds[1][0]+.32*(bounds[1][1]-bounds[1][0]))):
            keep.extend(group)
    remap = {i:j for j,i in enumerate(keep)}
    indices = [remap[j] for i in keep for tri in triangles[i] for j in tri]
    return (struct.pack('<II',len(keep),len(indices))+
            b''.join(VERTEX.pack(*vertices[i]) for i in keep)+struct.pack(f'<{len(indices)}I',*indices))


def passage(name, vertices, faces, portals, *, recessed=False):
    # Each primitive is a separate closed mesh. Keep it closed when making the
    # two jambs, soffit and back wall. Transform normals by inverse transpose.
    axes = list(zip(*vertices))[:3]
    (left, right), (floor, top), (front, rear) = [(min(a), max(a)) for a in axes]
    # The drum of a city is off-centre under its flag. Derive the gate axis
    # from the actual portal, not from the bounds of the whole settlement.
    start,end = portals[0]
    xs = [v[0] for v in vertices[start:end]]
    middle = (max(xs)+min(xs))/2
    radius = (max(xs)-min(xs))*.31
    lintel = floor+(top-floor)*(.255 if name in ('Pass','Checkpoint') else .175)
    back = front+(rear-front)*(.33 if recessed else .29)
    entrance = min(v[2] for v in vertices[start:end])
    if recessed:
        # The close palace has full-sized rings and studs. Recess the complete
        # door behind the jambs so its hardware keeps the original proportions.
        lintel = floor+(top-floor)*.245
        shift = back-max(v[2] for v in vertices[start:end])
    # Raise each leaf together with its nails, handles and trim. Compressing
    # the fittings separately can leave a brass ring floating in the passage.
    raised = set()
    for begin,end in portals:
        ys = [v[1] for v in vertices[begin:end]]
        lo,hi = min(ys),max(ys)
        scale = (hi-lintel)/(hi-lo)
        assert 0 < scale < 1
        for i in range(begin,end):
            x,y,z,a,b,c,*color = vertices[i]
            if recessed:
                vertices[i] = (x,y,z+shift,a,b,c,*color)
                raised.add(i)
                continue
            b /= scale
            length = math.hypot(a,b,c)
            vertices[i] = (x,lintel+(y-lo)*scale,z,a/length,b/length,c/length,*color)
            raised.add(i)
    groups,triangles = solids(vertices,faces)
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

    for start,group,box in groups:
        (x0,x1),(y0,y1),(z0,z1) = box
        if start in raised or x1<=middle-radius or x0>=middle+radius or y0>=lintel:
            place(group)
            continue
        if name in ('City','base') and z1>back:
            # Leave a recessed door behind the street-facing arch.
            if z0<back:
                place(group,2,(back,z1))
            else:
                place(group)
            continue
        if x0<middle-radius:
            place(group,0,(x0,middle-radius))
        if x1>middle+radius:
            place(group,0,(middle+radius,x1))
        if y1>lintel:
            place(group,1,(lintel,y1))
    # Dark stone vault. Close each haunch with end caps and a curved
    # underside. The central opening extends through both gatehouses.
    depth = rear-front
    zlo = (entrance if recessed else min(vertices[i][2] for i in raised))+.026*depth
    zhi = back if name in ('City','base') else max(vertices[i][2] for i in raised)-.026*depth
    for side in (-1,1):
        steps=3 if len(vertices)<2000 else 6
        offset=len(result)
        for j in range(steps+1):
            t=j*math.pi/(2*steps)
            x=middle+side*radius*math.sin(t)
            y=lintel-radius*.48*(1-math.cos(t))
            for z in (zlo,zhi):
                result.append((x,y,z,-side*math.sin(t),-math.cos(t),0,65,49,57,255))
        for z in (zlo,zhi):
            result.append((middle+side*radius,lintel,z,0,-1,0,69,51,60,255))
        def face(a,b,c):
            indices.extend(offset+i for i in ((a,b,c) if side>0 else (a,c,b)))
        last=2*(steps+1)
        for j in range(0,last+2,2):
            nxt=(j+2)%(last+2)
            face(j,nxt,j+1)
            face(j+1,nxt,nxt+1)
            if j+2<last:
                face(last,j+2,j)
                face(last+1,j+1,j+3)
    return (struct.pack('<II',len(result),len(indices))+
            b''.join(VERTEX.pack(*v) for v in result)+struct.pack(f'<{len(indices)}I',*indices))


def open_gates(path, portals, distant=None):
    raw = gzip.decompress(path.read_bytes())
    magic,count = struct.unpack_from('<4sH',raw)
    assert magic==b'ZCM1'
    out = bytearray(raw[:6])
    low = bytearray(raw[:6])
    at = 6
    for _ in range(count):
        end = at+1+raw[at]
        key = raw[at+1:end].decode()
        out.extend(raw[at:end])
        n,m = struct.unpack_from('<II',raw,end)
        split = end+8+n*VERTEX.size
        at = split+4*m
        pos = len(out)
        if key in portals:
            out.extend(passage(key.removesuffix('Far'),list(VERTEX.iter_unpack(raw[end+8:split])),raw[split:at],portals[key]))
        else:
            out.extend(raw[end:at])
        if distant is not None:
            assert key.endswith('Far')
            low.extend(bytes([len(key)])+key[:-3].encode()+b'Low')
            n,m = struct.unpack_from('<II',out,pos)
            split = pos+8+n*VERTEX.size
            low.extend(compact(key[:-3],list(VERTEX.iter_unpack(out[pos+8:split])),out[split:]))
    assert at==len(raw)
    if distant is not None:
        distant.write_bytes(gzip.compress(low,compresslevel=9,mtime=0))
    path.write_bytes(gzip.compress(out,compresslevel=9,mtime=0))
