"""Install mobile GLBs as lossless, gzip-compressed Unity .han3d sources.
Usage: python3 unity/Tools/pack_han.py <characters/Mobile> <city/Mobile>
The second folder contains Buildings, Vehicles, WithCrew. No third-party modules.
"""
import gzip
import json
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TARGET = ROOT / 'Assets/Resources/Han3D'


def source_files(actors, city):
    roster = json.loads((ROOT.parent/'preview/han2d/roster.json').read_text(encoding='utf-8-sig'))
    for unit in roster:
        key = unit['id']
        if unit['group'] == '操作手' or key == 'F_crossbow':
            yield city/'WithCrew'/(key + '.glb')
        else:
            yield actors/(key + '.glb')
    yield from sorted((city/'Vehicles').glob('I_*.glb'))
    yield from sorted((city/'Buildings').glob('*.glb'))


def pack(actors, city):
    files = list(source_files(actors, city))
    if len(files) != 94 or len(set(p.stem for p in files)) != 94:
        raise ValueError('Expected 57 roster entries, 9 vehicle alternatives and 28 buildings')
    for p in files:
        if not p.is_file():
            raise FileNotFoundError(p)
    TARGET.mkdir(parents=True, exist_ok=True)
    for p in files:
        raw = p.read_bytes()
        magic, version, length, size, tag = struct.unpack_from('<4sIII4s', raw)
        if (magic, version, length, tag) != (b'glTF', 2, len(raw), b'JSON'):
            raise ValueError(p)
        g = json.loads(raw[20:20+size])
        meta = g['asset']['extras']
        if meta.get('id', meta.get('unitId')) != p.stem:
            raise ValueError('Wrong source for '+p.name)
        if p.parent.name == 'WithCrew' and not meta.get('operatorIncluded'):
            raise ValueError('Missing operator on '+p.name)
        dst = TARGET/(p.stem + '.han3d')
        if not dst.exists() or gzip.decompress(dst.read_bytes()) != raw:
            dst.write_bytes(gzip.compress(raw, compresslevel=6, mtime=0))
    print('Installed',len(files),'models in',TARGET)


if __name__ == '__main__':
    pack(*map(Path,sys.argv[1:]))
