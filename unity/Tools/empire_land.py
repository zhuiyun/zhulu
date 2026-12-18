"""Shared terrain, road and placement data for the Blender campaign bake.

The art atlas is in 1200 x 800 source units. The new gameplay grid uses two
cells per source unit on both axes. Keep indices, graph edges and seed tables.
"""
from pathlib import Path
import gzip, struct, math
from collections import defaultdict
import numpy as np

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld'
STREAM = ROOT / 'Stream'
MAP = ROOT / 'Map4.bytes'
RADIUS = 14
PITCH = 1.25


def layout():
    data = MAP.read_bytes()
    magic, idx, radius, n, towns, places = struct.unpack_from('<4sBBHHH',data)
    assert (magic,idx,n,towns,places)==(b'ZLW1',4,72,504,215) and radius in (5,14)
    scale = 2 if radius==14 else 1
    pos = 12
    records = []
    for i in range(towns+places):
        start = pos
        x,y,h = struct.unpack_from('<HHf',data,pos)
        pos += 10+data[pos+9]
        pos += 1+2*data[pos]
        record = data[start+8:pos]
        deposits = []
        if i>=towns:
            deposits = [(a//scale,b//scale) for a,b in struct.iter_unpack('<HH',data[pos:pos+12])]
            pos += 12+4*(2*radius+1)
        records.append((x//scale,y//scale,h,record,deposits))
    assert len(data)-pos==12*n*2
    return records, data[pos:]


def read_roads(records):
    data = gzip.decompress((STREAM/'Roads4.bytes').read_bytes())
    assert data[:5] == b'ZWR1\x04'
    lanes = []
    pos=7
    for _ in range(struct.unpack_from('<H',data,5)[0]):
        x,y,n=struct.unpack_from('<3H',data,pos)
        pos+=6
        lanes.append(list(struct.iter_unpack('<HH',data[pos:pos+n*4])))
        pos+=n*4
    assert pos==len(data)
    return lanes


def read_tiles():
    atlas = np.zeros((321,481))
    props = []
    for i in range(16):
        data = gzip.decompress((STREAM/f'Tile4_{i}.bytes').read_bytes())
        x,y=i%4*120,i//4*80
        atlas[y:y+81,x:x+121]=np.frombuffer(data,'<i2',10209,8).reshape(83,123)[1:-1,1:-1]/256
        pos=8+2*10209
        items=[]
        for _ in range(struct.unpack_from('<H',data,6)[0]):
            n=data[pos]
            name=data[pos+1:pos+1+n].decode()
            pos+=n+1
            items.append((name,*struct.unpack_from('<7f',data,pos)))
            pos+=28
        props.append(items)
    return atlas,props


def smooth(t):
    v=np.clip(t,0,1)
    return v*v*(3-2*v)


def sample(grid,x,y):
    u=min(960.,max(0.,x/PITCH)); v=min(640.,max(0.,y/PITCH))
    i=min(959,int(u)); j=min(639,int(v))
    u-=i;v-=j
    b,c=grid[j,i+1],grid[j+1,i]
    if u+v<=1:
        return float(grid[j,i]*(1-u-v)+b*u+c*v)
    return float(grid[j+1,i+1]*(u+v-1)+b*(1-v)+c*(1-u))


def sculpt(atlas, records, lanes):
    # A continuous grid is sculpted before cutting the sixteen Blender meshes.
    g=np.empty((641,961))
    g[::2,::2]=atlas
    g[1::2,::2]=(atlas[:-1]+atlas[1:])*.5
    g[:,1::2]=(g[:,2::2]+g[:,:-2:2])*.5
    y,x=np.indices(g.shape)*PITCH
    wave=(np.sin(x*.71+y*.31)+np.sin(x*.32-y*.63)+.47*np.sin(x*1.46-y*.83))
    crags=smooth((g-4)/14)
    step=g/3.45 % 1
    relief=crags*((smooth(step)-step)*3.45+.34*wave)
    relief+=smooth(g)*(.057*wave+.085*np.sin(x*.31+y*.21))
    g+=relief
    g[g<0]*=1.52
    road=np.zeros_like(g)
    for path in lanes:
        for (u,v),(a,b) in zip(path,path[1:]):
            k=math.ceil(math.hypot(a-u,b-v)*2)+1
            i=np.rint(np.linspace(u,a,k)/PITCH).astype(int)
            j=np.rint(np.linspace(v,b,k)/PITCH).astype(int)
            road[j,i]=1
    def blur(field):
        p=np.pad(field,1,mode='edge')
        return (field*4+p[:-2,1:-1]+p[2:,1:-1]+p[1:-1,:-2]+p[1:-1,2:])*.125
    grade=blur(blur(g))
    g+=(grade-g)*np.clip(blur(road)*2.1,0,1)*smooth((g-.3)/.9)
    # Grade expansion land, but do not turn a river or a ford into dry ground.
    for u,v,h,_,deposits in records:
        if not deposits: continue
        patch=np.s_[max(0,int(v/PITCH)-10):int(v/PITCH)+11,max(0,int(u/PITCH)-10):int(u/PITCH)+11]
        r=np.hypot(x[patch]-u,y[patch]-v)
        local=g[patch]
        w=(1-smooth((r-7.9)/3.3))*smooth((local-.09)/.29)
        local+=(max(.52,h)-local)*w
    return np.rint(g*512).astype('<i2').astype(float)/512


def write_rules(grid,records,seeds,output=MAP):
    """Use the Blender grid, not a painted circle, to grant build permissions."""
    buf=bytearray(struct.pack('<4sBBHHH',b'ZLW1',4,RADIUS,72,504,215))
    counts=[]
    for x,y,h,record,deposits in records:
        z=sample(grid,x,y) if deposits else h
        buf.extend(struct.pack('<HHf',2*x,2*y,z)+record)
        if not deposits: continue
        for a,b in deposits:
            buf.extend(struct.pack('<2H',2*a,2*b))
        count=0
        for v in range(-RADIUS,RADIUS+1):
            mask=0
            for u in range(-RADIUS,RADIUS+1):
                if u*u+v*v>RADIUS**2: continue
                xx=x+.5*u; yy=y+.5*v
                if any((xx-a)**2+(yy-b)**2<2.15**2 for a,b in deposits): continue
                heights=[sample(grid,xx+du,yy+dv) for du in (-1.35,0,1.35) for dv in (-1.35,0,1.35)]
                if min(heights)>.13 and max(heights)-min(heights)<.48:
                    mask|=1<<(u+RADIUS)
                    count+=1
            if v==0 and not mask&(1<<RADIUS): raise ValueError((x,y,'blocked camp'))
            buf.extend(struct.pack('<I',mask))
        counts.append(count)
    assert min(counts)>160
    output.write_bytes(bytes(buf)+seeds)
    print('Campaign build centres per plot (min, mean, max)',min(counts),round(np.mean(counts),2),max(counts))


def exclusion(records,paths,props):
    # Spatial buckets bound intersection work even for very dense road junctions.
    cells=defaultdict(list)
    def mark(x,y,r):
        for i in range(int((x-r-7)//12),int((x+r+7)//12)+1):
            for j in range(int((y-r-7)//12),int((y+r+7)//12)+1):
                cells[i,j].append((x,y,r))
    def segment(x,y,a,b,r):
        n=max(1,math.ceil(math.hypot(a-x,b-y)/1.5))
        for i in range(n+1):
            mark(x+(a-x)*i/n,y+(b-y)*i/n,r)
    for x,y,h,record,spots in records:
        mark(x,y,8.6 if spots else 2.2)
        for a,b in spots:
            mark(a,b,2.0)
            segment(x,y,a,b,1.2)
    for path in paths:
        for a,b in zip(path,path[1:]): segment(*a,*b,1.2)
    for tile in props:
        for name,x,h,z,yaw,sx,sy,sz in tile:
            if name in ('Bridge','ArchBridge'): mark(x,-z,5.2*sx)
    def clear(x,y,r):
        return all((x-a)**2+(y-b)**2>(r+d)**2 for a,b,d in cells[int(x//12),int(y//12)])
    return clear


if __name__=='__main__':
    records, seeds=layout()
    write_rules(sculpt(read_tiles()[0], records, read_roads(records)), records, seeds)
