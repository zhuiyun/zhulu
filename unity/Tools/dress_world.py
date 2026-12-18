"""Bake deterministic land cover into the existing ZWT2 tiles. Run after pack_world_art.py."""
import gzip
import math
import random
import struct
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld'
STREAM = ROOT / 'Stream'
BIOMES = [
    'Pine Pine Bamboo Maple Outcrop Crag Steppe',
    'Outcrop Dune Steppe Steppe Crag Pine',
    'Peach Maple Pine Willow Steppe Outcrop',
    'Willow Bamboo Reeds Peach Steppe Outcrop',
    'Steppe Steppe Pine Maple Outcrop Crag',
]
# Preserve the original authored prefix when re-baking the scenery.
AUTHORED = [[13, 17, 18, 22, 19, 23, 32, 20, 19, 21, 19, 20, 22, 31, 25, 23],
            [22, 24, 19, 22, 26, 17, 27, 21, 21, 29, 31, 20, 21, 20, 25, 26],
            [19, 35, 27, 35, 44, 22, 38, 18, 39, 32, 42, 23, 28, 37, 45, 12],
            [61, 33, 42, 45, 33, 26, 26, 36, 42, 22, 16, 42, 44, 46, 40, 47],
            [31, 29, 35, 30, 67, 52, 45, 15, 42, 40, 44, 29, 37, 46, 31, 17]]


def bounds(name):
    data = gzip.decompress((STREAM / f'Model_{name}.bytes').read_bytes())
    start = 7 + data[6]
    units = struct.unpack_from('<H', data, 4)[0]
    count = struct.unpack_from('<H', data, start)[0]
    pts = list(struct.iter_unpack('<hhh', data[start+4:start+4+6*count]))
    return max(math.hypot(x,z) for x,y,z in pts)/units, max(y for x,y,z in pts)/units


def read_map(w):
    data = (ROOT / f'Map{w}.bytes').read_bytes()
    radius, n, towns, places = struct.unpack_from('<BHHH',data,5)
    pos = 12
    cells = []
    for i in range(towns+places):
        x,y = struct.unpack_from('<HH',data,pos)
        pos += 10+data[pos+9]
        pos += 1+2*data[pos]
        deposits = []
        if i >= towns:
            deposits = list(struct.iter_unpack('<HH',data[pos:pos+12]))
            pos += 12+4*(2*radius+1)
        cells.append((x,y,deposits))
    starts = [struct.unpack_from('<H',data,pos+2*n*i)[0] for i in range(12)]
    return radius, cells, starts


def bake(w, check):
    r, cells, starts = read_map(w)
    # Decorative anchors are stored in the original atlas coordinate system.
    if w == 4 and r == 14:
        r = 5
        cells = [(x//2,y//2,[(a//2,b//2) for a,b in pts]) for x,y,pts in cells]
    rng = random.Random(93201+w)
    palette = BIOMES[w].split()
    models = {k:bounds(k) for k in set(palette+['Reeds','Willow'])}
    tiles, added, heights = [], [[] for i in range(16)], []
    blocks = defaultdict(list)
    def block(x,y,size):
        blocks[int(x//20),int(y//20)].append((x,y,size))
    for i in range(16):
        path = STREAM / f'Tile{w}_{i}.bytes'
        data = gzip.decompress(path.read_bytes())
        assert data[:6] == b'ZWT2'+bytes([w,i])
        count = AUTHORED[w][i]
        heights.append(struct.unpack_from('<10209h',data,8))
        pos = 8+10209*2
        for _ in range(count):
            pos += 1+data[pos]
            x,_,z,_,sx,_,sz = struct.unpack_from('<7f',data,pos)
            block(x,-z,min(12,3*max(sx,sz)))
            pos += 28
        end = 8+10209*2
        for _ in range(struct.unpack_from('<H',data,6)[0]):
            end += 29+data[end]
        tail = data[end:]
        tiles.append((path,count,data[8:pos],tail))
    for x,y,pts in cells:
        block(x,y,1.10*r if pts else .64*r)
        for a,b in pts:
            block(a,b,.54*r)
            length = math.hypot(a-x,b-y)
            for j in range(1,int(length)):
                block(x+(a-x)*j/length,y+(b-y)*j/length,.16*r)
    def ground(x,y):
        grid = heights[int(x//300)+4*int(y//200)]
        u,v = x%300/2.5,y%200/2.5
        return sum(grid[(int(v)+1+j)*123+int(u)+1+i]*(1-abs(u%1-i))*(1-abs(v%1-j))
                   for j in range(2) for i in range(2))/256
    def place(x,y,size):
        if not 4<x<1196 or not 4<y<796: return False
        h = ground(x,y)
        if h < .12: return False
        k = rng.choice(['Reeds','Willow'] if h<.8 else palette)
        radius,height = models[k]
        scale = size/radius
        reach = max(size,.62*height*scale)
        for i in range(int(x//20)-1,int(x//20)+2):
            for j in range(int(y//20)-1,int(y//20)+2):
                for a,b,d in blocks.get((i,j),()):
                    if (a-x)**2+(b-y)**2 < (reach+d)**2: return False
        delta = min(3,size*.72)
        samples = [ground(x+a,y+b) for a,b in [(delta,0),(-delta,0),(0,delta),(0,-delta)]]
        if min(samples)<.03 or max(samples)-min(samples)>size*.65: return False
        angle = rng.uniform(0,360)
        item = bytes([len(k)])+k.encode()+struct.pack('<7f',x,h-.055*size,-y,angle,scale,scale,scale)
        added[int(x//300)+4*int(y//200)].append(item)
        block(x,y,size*.74)
        return True
    counts = []
    for idx in starts+[i for i,(_,_,pts) in enumerate(cells) if pts and i not in starts]:
        x,y,_ = cells[idx]
        count = 0
        for j in range(240):
            angle = rng.random()*math.tau
            dist = r*rng.uniform(1.32,1.96)
            if place(x+math.cos(angle)*dist,y+math.sin(angle)*dist,r*rng.uniform(.13,.28)):
                count += 1
            if count >= (20 if idx in starts else 12): break
        if idx in starts: counts.append(count)
    # Broken groups on open terrain, with a separate shoreline pass.
    for _ in range(2600):
        x,y = rng.uniform(5,1195),rng.uniform(5,795)
        if ground(x,y)<.1: continue
        if ground(x,y)>1 and rng.random()<.66: continue
        for j in range(5):
            place(x+rng.uniform(-7,7),y+rng.uniform(-7,7),rng.uniform(.8,2.7))
    assert min(counts)>=8, (w,counts)
    for i,(path,count,base,tail) in enumerate(tiles):
        data = b'ZWT2'+struct.pack('<BBH',w,i,count+len(added[i]))+base+b''.join(added[i])+tail
        out = gzip.compress(data,compresslevel=9,mtime=0)
        assert len(out)<=131072 and added[i]
        if check: assert gzip.decompress(path.read_bytes())==data, path
        else: path.write_bytes(out)
    print(w, 'new objects',sum(map(len,added)), 'opening groups',counts)


if __name__=='__main__':
    import sys
    for world in range(5):
        bake(world,'--check' in sys.argv)
