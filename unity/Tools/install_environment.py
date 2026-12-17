"""Install the authored Environment v2 kit; keep runtime resource IDs stable.

python unity/Tools/install_environment.py /path/to/working-kit
The kit contains buildings-v2, vegetation-v2 and asset-work GLB LOD folders.
Only offline packing occurs here. Runtime never parses these source GLBs.
"""
import gzip
import hashlib
import io
import json
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
RES = ROOT / 'Assets/Resources'
BUILDINGS = 'base base2 base3 house market clinic relayPost mine workshop smith stable'.split()
ACTORS = 'K_guard K_bow K_cavalry C_farmer K_breaker K_ram K_wagon gate'.split()
FAMILIES = 'Pine Willow Bamboo Broadleaf GrassShort GrassTall Shrub Fern Reed Meadow'.split()


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists() or path.read_bytes() != data:
        path.write_bytes(data)


class Glb:
    def __init__(self, path):
        blob = path if isinstance(path, bytes) else path.read_bytes()
        size = struct.unpack_from('<I', blob, 12)[0]
        self.doc = json.loads(blob[20:20+size])
        self.buf = blob[28+size:]

    def array(self, index):
        a = self.doc['accessors'][index]
        v = self.doc['bufferViews'][a['bufferView']]
        assert not v.get('byteStride')
        width = {'SCALAR': 1, 'VEC3': 3, 'VEC4': 4}[a['type']]
        dtype = {5121: 'u1', 5123: '<u2', 5125: '<u4', 5126: '<f4'}[a['componentType']]
        return np.frombuffer(self.buf, dtype, count=a['count']*width,
                             offset=v.get('byteOffset', 0)+a.get('byteOffset', 0)).reshape(-1, width)

    def faces(self):
        positions, colors = [], []
        for p in self.doc['meshes'][0]['primitives']:
            indices = self.array(p['indices']).reshape(-1, 3)
            positions.append(self.array(p['attributes']['POSITION'])[indices])
            linear = self.array(p['attributes']['COLOR_0'])[:, :3].astype(float)/65535
            srgb = np.where(linear <= .0031308, linear*12.92, 1.055*linear**(1/2.4)-.055)
            colors.append((srgb[indices].mean(axis=1)*255).round())
        return np.concatenate(positions)*[1, 1, -1], np.concatenate(colors)


def leaf_coverage(g, lod):
    """Keep leaf coverage at tactical distances without adding triangles.

    Only small detached leaf surfaces grow around their attachment point. Trunks, branches,
    joint indices, animation tracks and the authored close-range mesh are intact.
    """
    data=bytearray(g.buf)
    for primitive in g.doc['meshes'][0]['primitives']:
        attrs=primitive['attributes']
        original=g.array(attrs['POSITION'])
        points=original.copy()
        colors=g.array(attrs['COLOR_0'])[:, :3].astype(float)
        faces=g.array(primitive['indices']).reshape(-1,3)
        # Authored leaves are consecutive double-sided 4/8-triangle surfaces.
        # Keep adjacent leaves separate even when they share an attachment point.
        i=0
        while i<len(faces):
            matched=False
            for count,vertices in ((8,5),(4,4)):
                block=faces[i:i+count]
                ids=np.unique(block)
                unique=np.unique(original[ids],axis=0)
                rgb=colors[ids].mean(0)
                if len(block)!=count or len(unique)!=vertices or rgb[1]<rgb[0]*1.1 or rgb[1]<rgb[2]*1.1:continue
                # Both sides must describe the same leaf, not a green twig.
                triangles=np.sort(np.round(original[block],6),axis=1).reshape(count,-1)
                if len(np.unique(triangles,axis=0))!=count//2:continue
                _,_,axes=np.linalg.svd(unique-unique.mean(0),full_matrices=False)
                root=original[block[0,0]]
                delta=original[ids]-root
                points[ids]+=np.outer(delta@axes[0],axes[0])*(.3 if lod==1 else 1.5)
                points[ids]+=np.outer(delta@axes[1],axes[1])*(2.0 if lod==1 else 5.0)
                i+=count;matched=True;break
            if not matched:i+=1
        a,b,c=points[faces].transpose(1,0,2)
        normals=np.zeros_like(points)
        cross=np.cross(b-a,c-a)
        for corner in range(3):np.add.at(normals,faces[:,corner],cross)
        lengths=np.linalg.norm(normals,axis=1)
        assert lengths.min()>1e-10
        normals/=lengths[:,None]
        for key,array in [('POSITION',points),('NORMAL',normals)]:
            accessor=g.doc['accessors'][attrs[key]];view=g.doc['bufferViews'][accessor['bufferView']]
            start=view.get('byteOffset',0)+accessor.get('byteOffset',0)
            encoded=array.astype('<f4').tobytes();data[start:start+len(encoded)]=encoded
            if key=='POSITION':accessor.update(min=array.min(0).tolist(),max=array.max(0).tolist())
    g.doc['asset']['extras']['tacticalLeafCoverage']=3
    doc=json.dumps(g.doc,separators=(',',':'),ensure_ascii=False).encode();doc+=b' '*(-len(doc)%4)
    return struct.pack('<4sIII4s',b'glTF',2,28+len(doc)+len(data),len(doc),b'JSON')+doc+struct.pack('<I4s',len(data),b'BIN\0')+data


def old_model(key):
    # Baseline envelopes are versioned so repeated installs never shrink a model.
    bounds = json.loads((ROOT/'Tools/environment-world-bounds.json').read_text())
    return np.asarray(bounds[key])


def palette():
    src = io.BytesIO(gzip.decompress((RES/'ZhuluWorld/Stream/Overview0.bytes').read_bytes()))
    src.seek(4)
    _, _, n = struct.unpack('<BfH', src.read(7))
    for _ in range(n):
        src.read(src.read(1)[0]); src.read(8)
    src.read(61*41*2)
    src.read(struct.unpack('<I', src.read(4))[0])
    image = Image.open(io.BytesIO(src.read(struct.unpack('<I', src.read(4))[0]))).convert('RGB')
    # Shader samples the center of an 8 x 8 pixel palette cell, vertically flipped.
    return np.asarray(image)[4::8, 4::8][::-1].reshape(-1, 3).astype(float)


def world_model(key, parts, colors, previous, palette_rgb):
    faces = np.concatenate(parts)
    paint = np.concatenate(colors)
    if len(faces)>15000:
        # Far atlas markers do not need sub-centimetre roof ribs. Cluster only
        # this offline copy; animation and the full battle mesh stay untouched.
        original=faces.copy()
        for step in np.linspace(.015,.18,112):
            clustered=np.round(original/step)*step
            a,b,c=clustered.transpose(1,0,2)
            valid=np.linalg.norm(np.cross(b-a,c-a),axis=1)>1e-9
            if valid.sum()<=15000:
                faces,paint=clustered[valid],paint[valid]
                break
        else:
            raise ValueError(f'Cannot meet atlas triangle budget: {key}')
    low, high = faces.min((0, 1)), faces.max((0, 1))
    extent = high-low
    old_extent = np.ptp(previous, axis=0)
    ratio = min(old_extent[0]/extent[0], old_extent[2]/extent[2], old_extent[1]*1.25/extent[1])
    origin = (low+high)/2
    origin[1] = low[1]
    faces = (faces-origin)*ratio
    # Keep the occupied ground envelope centered on the existing world marker.
    old_center = (previous.min(0)+previous.max(0))/2
    old_center[1] = 0
    q = np.rint((faces+old_center)*3600)
    assert abs(q).max() < 32768
    points, indices = np.unique(q.astype('<i2').reshape(-1, 3), axis=0, return_inverse=True)
    indices = indices.reshape(-1, 3)[:, [0, 2, 1]]
    a, b, c = points[indices].astype(float).transpose(1, 0, 2)
    good = np.linalg.norm(np.cross(b-a, c-a), axis=1) > .01
    indices, paint = indices[good], paint[good]
    # A fixed palette keeps the existing single material, packet reader and cache.
    texels = np.concatenate([np.argmin(((chunk[:, None]-palette_rgb)**2).sum(axis=2), axis=1)
                            for chunk in np.array_split(paint, max(1, len(paint)//128))])
    assert len(indices)*3 <= 65535 and len(points) <= 65535
    raw = b'ZWM2'+struct.pack('<HB', 3600, len(key))+key.encode()+struct.pack('<HH', len(points), len(indices))
    raw += points.tobytes()+np.column_stack([indices, texels]).astype('<u2').tobytes()
    packed = gzip.compress(raw, compresslevel=9, mtime=0)
    assert len(packed) <= 128*1024, (key, len(packed))
    write(RES/f'ZhuluWorld/Stream/Model_{key}.bytes', packed)
    return len(indices)


def install(source):
    records = []
    def model(src, dest):
        g = Glb(src)
        expected = dest.stem.split('_L')[0]
        assert g.doc['asset']['extras'].get('id', g.doc['asset']['extras'].get('unitId')) == expected
        for p in g.doc['meshes'][0]['primitives']:
            assert g.doc['accessors'][p['indices']]['componentType'] == 5123
        blob=src.read_bytes()
        if dest.parent.name=='HanVegetation' and expected.split('_')[0] in FAMILIES[:4]:
            lod=g.doc['asset']['extras']['lod']
            if lod>0:blob=leaf_coverage(g,lod)
        packed = gzip.compress(blob, compresslevel=6, mtime=0)
        write(dest, packed)
        records.append({'path': str(dest.relative_to(ROOT)), 'sha256': hashlib.sha256(packed).hexdigest(),
                        'triangles': sum(g.doc['accessors'][p['indices']]['count']//3
                                         for p in g.doc['meshes'][0]['primitives'])})
    for key in BUILDINGS:
        model(source/f'buildings-v2/LOD0/{key}.glb', RES/f'Han3D/{key}.han3d')
    for key in ACTORS:
        model(source/f'asset-work/LOD0/{key}.glb', RES/f'Han3D/{key}.han3d')
    for family in FAMILIES:
        for variant in ('', '_2', '_3'):
            key = family+variant
            for lod in range(3):
                model(source/f'vegetation-v2/LOD{lod}/{key}.glb', RES/f'HanVegetation/{key}_L{lod}.han3d')

    paint = palette()
    pairs = {'City': 'base3', 'Stronghold': 'base2', 'Village': 'house',
             'Market': 'market', 'Mine': 'mine', 'Stable': 'stable'}
    world = {}
    for key, asset in pairs.items():
        faces, colors = Glb(source/f'buildings-v2/LOD1/{asset}.glb').faces()
        world[key] = world_model(key, [faces], [colors], old_model(key), paint)
    for key, family, count in [('Pine','Pine',1), ('Willow','Willow',1), ('Bamboo','Bamboo',2),
                                ('Forest','Broadleaf',3), ('Wood','Broadleaf',3), ('PineGrove','Pine',3),
                                ('Maple','Broadleaf',1), ('Peach','Broadleaf',1), ('Reeds','Reed',3)]:
        parts, colors = [], []
        for i in range(count):
            suffix = '' if i == 0 else f'_{i+1}'
            vertices, rgb = (Glb(source/f'vegetation-v2/LOD1/{family}{suffix}.glb') if key=='Wood' else
                             Glb(gzip.decompress((RES/f'HanVegetation/{family}{suffix}_L2.han3d').read_bytes()))).faces()
            vertices = vertices*(1-.14*i)+[(-1 if i == 1 else 1 if i == 2 else 0)*1.7, 0, i*.65]
            if key in ('Maple','Peach'):
                leaf = (rgb[:, 1] > rgb[:, 0]*1.12) & (rgb[:, 1] > rgb[:, 2]*1.1)
                tint = [1.7,.82,.55] if key == 'Maple' else [2.0,1.05,1.65]
                rgb[leaf] = np.clip(rgb[leaf]*tint, 0, 255)
            parts.append(vertices); colors.append(rgb)
        for i, grass in enumerate(('GrassShort','Fern','Meadow')):
            vertices, rgb = Glb(source/f'vegetation-v2/LOD2/{grass}.glb').faces()
            parts.append(vertices+[i*.7-1, 0, -.9]); colors.append(rgb)
        world[key] = world_model(key, parts, colors, old_model(key), paint)
    report = {'version': 2, 'battle': records, 'worldTriangles': world,
              'worldSha256': {key: hashlib.sha256((RES/f'ZhuluWorld/Stream/Model_{key}.bytes').read_bytes()).hexdigest()
                              for key in world}}
    write(ROOT/'Tools/environment-v2.json', (json.dumps(report, indent=2)+'\n').encode())
    print(f'Installed {len(records)} battle LOD resources and {len(world)} streamed world models')


if __name__ == '__main__':
    install(Path(sys.argv[1]))
