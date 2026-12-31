"""Widen the visible campaign crossings. Keep all ZCP1 surveys and routes intact.

Run after q_world.crossings() on a fresh bridge export. No dependencies.
"""
from pathlib import Path
import gzip
import math
import struct

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld/Stream'
# Leave room for the turning ram including its animated offset from the pivot.
BEND_HALF = 5.62


def surveys():
    for path in sorted(ROOT.glob("CampaignProps4_*.bytes")):
        raw = gzip.decompress(path.read_bytes())
        _, _, groups, count = struct.unpack_from('<4sBHH', raw)
        pos, items = 9, []
        for j in range(groups):
            pos += 1 + raw[pos]
            name = raw[pos+1:pos+1+raw[pos]].decode()
            pos += 1 + raw[pos]
            n, = struct.unpack_from('<I',raw,pos)
            pos += 4
            for i in range(n):
                if name.startswith(('Bridge','ArchBridge')):
                    items.append((name,*struct.unpack_from('<7f',raw,pos)))
                pos += 28
        for j in range(count):
            n, = struct.unpack_from('<H',raw,pos)
            pos += 2
            pts = list(struct.iter_unpack('<4f',raw[pos:pos+16*n]))
            pos += 16*n
            a,b,_,w = pts[n//2]
            span = min(items,key=lambda t:math.hypot(a-t[1],b+t[3]))
            items.remove(span)
            yield span,pts
        assert not items and pos==len(raw)


def section(x):
    t = max(0,min(1,(5-abs(x))/1.6))
    blend = t*t*(3-2*t)
    return 2.3+.21*blend,1.12+.58*blend


def normals(path,n):
    for i in range(len(path)):
        a,b=path[max(0,i-n)],path[min(i+n,len(path)-1)]
        x,z=b[0]-a[0],b[1]-a[1]
        d=math.hypot(x,z)
        yield z/d,-x/d


def edges(path):
    # Average over 12 stations on either side, so the widened inside edge
    # still advances at every joint of the tightest surveyed hairpin.
    return [(x+sign*BEND_HALF*u,z+sign*BEND_HALF*v)
            for (x,z),(u,v) in zip(path,normals(path,12)) for sign in (-1,1)]


def bend(span,points):
    _,x,_,z,yaw,sx,sy,sz=span
    assert yaw==0 and sx==sz==1
    path=[(a-x,-b-z) for a,b,_,_ in points]
    old=list(normals(path,6))
    new=list(normals(path,12))
    # Fit each existing vertex to the ruled surface of the old deck by
    # solving along its cross-section. Identical vertices stay identical.
    ends=edges(path)
    for i in range(2,len(ends)):
        a,b=ends[i-2],ends[i]
        u,v=new[i//2]
        assert (b[1]-a[1])*u-(b[0]-a[0])*v>0
    def translate(x,z):
        closest=min(range(len(path)),key=lambda i:(path[i][0]-x)**2+(path[i][1]-z)**2)
        def error(i):
            a,b=path[i]
            u,v=old[i]
            return (z-b)*u-(x-a)*v
        i=closest
        while i and error(i)<0:i-=1
        while i<len(path)-2 and error(i+1)>0:i+=1
        i=min(i,len(path)-2)
        a,b=error(i),error(i+1)
        t=max(0,min(1,a/(a-b))) if a>b else 0
        def lerp(arr):
            return tuple(p+(q-p)*t for p,q in zip(arr[i],arr[i+1]))
        cx,cz=lerp(path)
        u,v=lerp(old)
        p,q=lerp(new)
        w=((x-cx)*u+(z-cz)*v)/(u*u+v*v)
        # Extend crossbeams and move posts as a unit, retaining rail gauge.
        extra=(BEND_HALF-2.30)*max(-1,min(1,w/1.96))
        return x+(w+extra)*p-w*u,z+(w+extra)*q-w*v
    return translate


def widen(raw):
    magic,count=struct.unpack_from('<4sH',raw)
    assert magic==b'ZCM1' and count==8
    bent={s[0]:bend(s,pts) for s,pts in surveys() if s[0].startswith('BridgeTrestle')}
    data=bytearray(raw)
    pieces=[data[:6]]
    pos=6
    for _ in range(count):
        begin=pos
        key=raw[pos+1:pos+1+raw[pos]].decode()
        pos+=1+raw[pos]
        n,m=struct.unpack_from('<II',raw,pos)
        pos+=8
        if key.startswith(('Bridge','ArchBridge')):
            curved=key in bent
            if curved:
                move=bent[key]
            else:
                # The first row of the continuous deck bed uses z=1.33.
                # A pre-widened packet must not be stretched twice.
                first=abs(struct.unpack_from('<f',raw,pos+8)[0])
                if not math.isclose(first,1.33*1.12,abs_tol=.001):
                    raise ValueError('expected a fresh bridge export')
            for i in range(pos,pos+28*n,28):
                x,y,z,u,v,w=struct.unpack_from('<6f',raw,i)
                if curved:
                    x,z=move(x,z)
                else:
                    wide,original=section(x)
                    factor=wide/original
                    z*=factor
                    w/=factor
                d=math.hypot(u,v,w)
                struct.pack_into('<6f',data,i,x,y,z,u/d,v/d,w/d)
        end=pos+28*n+4*m
        if key in bent:
            # Retain the original crossfall and elevations over the whole
            # surveyed channel. Only the side extensions use wider tangents.
            # Reuse the old top vertices as the outer edges of the new deck.
            points=next(pts for s,pts in surveys() if s[0]==key)
            verts=data[pos:pos+28*n]
            faces=list(struct.unpack_from('<%dI'%m,raw,pos+28*n))
            rows=len(points)
            for j in range(rows):
                base=0 if j==0 else (j-1)*16+(4 if j>1 else 0)
                for k in ((0,3) if j==0 else (1,2)):
                    off=pos+(base+k)*28
                    verts+=raw[off:off+28]
            cuts=[]
            for j in range(rows-1):
                q=16*j+(4 if j else 0)
                f=24*j+(6 if j else 0)
                a=n+2*j
                faces[f:f+6]=[a,a+2,a+3,a,a+3,a+1]
                cuts.extend((q,q+1,a+2,q,a+2,a, a+1,a+3,q+2,a+1,q+2,q+3))
            faces.extend(cuts)
            assert len(verts)//28<14000
            pieces.extend((data[begin:pos-8],struct.pack('<II',len(verts)//28,len(faces)),verts,
                           struct.pack('<%dI'%len(faces),*faces)))
        else:
            pieces.append(data[begin:end])
        pos=end
    assert pos==len(raw)
    return b''.join(pieces)


def bake():
    target=ROOT/'CampaignModel_Bridges.bytes'
    payload=widen(gzip.decompress(target.read_bytes()))
    target.write_bytes(gzip.compress(payload,6,mtime=0))


if __name__=='__main__':
    bake()
