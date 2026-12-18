"""Riparian belts, eroded gravel and understorey for the Blender landscape.

Only the source geometry is materialised here. The parent scene links one copy
of each mesh to a named point collection, per terrain tile.
"""
from collections import defaultdict
from math import atan2, cos, floor, hypot, pi, sin, sqrt, tau
from random import Random

import numpy as np

from empire_land import sample, PITCH

_STONES = ('Foreshore', 'Shingle', 'MossBank')
_WATER = ('Reedbed', 'Cattail', 'Sedge')
_DRY = ('Fescue', 'WildOat', 'Yarrow', 'Bracken')
_KEYS = _STONES + _WATER + _DRY


def _shade(c, value):
    return tuple(min(255, round(k*value)) for k in c)


class _Patch:
    def __init__(self, seed):
        self.v, self.f, self.c = [], [], []
        self.rng = Random(seed)
        self.r = self.rng.uniform

    def pt(self, x, y, z):
        self.v.append((x, y, z))
        return len(self.v)-1

    def face(self, a, b, c, paint):
        self.f.append((a, b, c))
        self.c.append(paint)

    def cobble(self, x, y, z, size, paint, n, moss=False):
        # Stones have wide low bellies submerged in soil, an offset shoulder,
        # a rounded windward face and one abraded, flatter side.
        r = self.r
        b = r(0, tau)
        v, w = cos(b), sin(b)
        h, d = size*r(.45, .94), size*r(.49, .92)
        bottom = self.pt(x, y, z-.90*h)
        top = self.pt(x+size*r(-.18,.18), y+d*r(-.21,.21), z+h)
        count = 3 if n>=7 else 2 if n>=5 else 1
        prev = None
        wobble = [r(.84,1.12) for _ in range(n)]
        rings = ((.82,-.41), (1,.21), (.68,.74)) if count==3 else (
                ((1,-.12), (.74,.55)) if count==2 else ((.94,.12),))
        slope = r(-.21,.23)
        for j, (rad, height) in enumerate(rings):
            ring = []
            for i in range(n):
                a = (i+r(-.096,.096)+.12*j)*tau/n
                u = cos(a)*wobble[i]*rad
                t = sin(a)*wobble[i]*rad
                ring.append(self.pt(x+size*u*v-d*t*w, y+size*u*w+d*t*v,
                                    z+h*(height+u*slope+r(-.074,.074))))
            for i, cur in enumerate(ring):
                if prev:
                    tone = _shade(paint, r(.83,1.07)*(.88+.08*j))
                    if moss and j==2 and (i in (2,3,4) or r(0,1)<.17):
                        tone = self.rng.choice(((79,84,50),(99,101,62),(85,84,55)))
                    self.face(prev[i-1],prev[i],cur,tone)
                    self.face(prev[i-1],cur,ring[i-1],_shade(tone,1.04))
                else:
                    self.face(bottom,cur,ring[i-1],_shade(paint,.58))
            prev = ring
        for i, cur in enumerate(prev):
            tone = _shade(paint,r(1,1.11))
            if moss and i in (1,2,3):
                tone = _shade((112,115,74),r(.81,1.06))
            self.face(prev[i-1],cur,top,tone)

    def strand(self, x, y, z, a, reach, rise, width, color, sag=.13, steps=3):
        # A ribbon leaf, with a changing local normal and a tapered tip.
        ca, sa = cos(a), sin(a)
        tilt = self.r(-.32,.37)
        prev = None
        for i in range(steps+1):
            t = i/steps
            u = reach*t*(.44+.56*t)
            px, py = x+ca*u, y+sa*u
            pz = z+rise*t+sag*t*(1-t)*3.6
            q = a+t*tilt
            tone = _shade(color, .68+.42*t)
            if i==steps:
                self.face(prev[0],self.pt(px,py,pz),prev[1],tone)
            else:
                s = width*(1-.53*t)*(.66 if i==0 else 1)
                pair = (self.pt(px+s*sin(q),py-s*cos(q),pz-.16*s),
                        self.pt(px-s*sin(q),py+s*cos(q),pz+.16*s))
                if prev:
                    self.face(prev[0],pair[0],pair[1],tone)
                    self.face(prev[0],pair[1],prev[1],tone)
                prev = pair

    def stem(self, x, y, z, dx, dy, h, rad, tone, n=3):
        # Closed at the upper end. The open basal end sits inside the earth
        # or inside the stalk carrying the seed head.
        rings = []
        for j in (0,1):
            rings.append([self.pt(x+j*dx+cos(tau*i/n)*rad*(1-.36*j),
                                  y+j*dy+sin(tau*i/n)*rad*(1-.36*j),z+j*h)
                          for i in range(n)])
        lo, hi = rings
        for i in range(n):
            self.face(lo[i-1],lo[i],hi[i],tone)
            self.face(lo[i-1],hi[i],hi[i-1],tone)
            if i>1:
                self.face(hi[0],hi[i-1],hi[i],tone)

    def bank(self, key):
        r = self.r
        moss = key=='MossBank'
        color = ((114,106,90),(102,101,91),(88,86,77),(128,116,99),
                 (139,133,118),(97,91,82),(96,91,74),(148,136,115))
        if key=='Shingle':
            for i in range(31):
                a, d = i*2.4, sqrt(i+.6)*.18
                self.cobble(cos(a)*d, sin(a)*d*.48, -.013, r(.059,.147),
                            self.rng.choice(color), 5 if i<13 else 4)
            return
        for i in range(5):
            a, d = i*2.4+.8, sqrt(i)*.38
            s = r(.25,.52) if i==0 else r(.21,.365)
            self.cobble(cos(a)*d,sin(a)*d*.49,-.023,s,
                        self.rng.choice(color[:5]),8 if i<3 else 7, moss)
        for i in range(13):
            a, d = i*2.4, r(.62,1.15)
            self.cobble(cos(a)*d,sin(a)*d*.5,-.023,r(.065,.167),
                        self.rng.choice(color),5)
        if moss:
            for j in range(19):
                a = j*2.4
                self.strand(-.47+.19*sin(a), .11+.12*cos(a), -.11, a,
                            r(.1,.28), r(.32,.52), r(.014,.031), (93,111,53),.09)

    def rushes(self, key):
        r = self.r
        reed = key=='Reedbed'
        shades = ((97,108,62),(107,125,65),(119,128,70),(83,98,55),(135,134,83))
        for i in range(8 if reed else 6):
            a = i*2.4+r(-.19,.19)
            d = r(.13,.59)
            x, y = d*cos(a),.55*d*sin(a)
            h = r(.84,1.48) if reed else r(.68,1.05)
            dx,dy = .096+cos(a)*.13, sin(a)*.11
            c = self.rng.choice(shades)
            self.stem(x,y,-.22,dx,dy,h+.22,.017,c)
            if reed:
                for w in range(7):
                    self.strand(x+dx,y+dy,h+.015*w,w*2.4,.099-.006*w,
                                r(.125,.26),.018,(184,167,121),.021,2)
            else:
                self.stem(x+dx,y+dy,h-.048,.016,.01,.22,.042,(98,65,41),6)
                self.stem(x+dx+.016,y+dy+.01,h+.168,.002,.005,.083,.012,
                          (171,148,107))
            for j in range(6 if reed else 9):
                t = j*.119 if reed else .014
                self.strand(x+dx*t,y+dy*t, -.22+(h+.22)*t,a+j*2.4,
                            r(.26,.54),r(.17,.38) if reed and j else r(.61,.98),
                            r(.022,.044),self.rng.choice(shades),r(.093,.2),
                            3 if reed else 4)

    def grass(self, key):
        r = self.r
        sedge = key=='Sedge'
        oats = key=='WildOat'
        colors = ((113,120,67),(123,129,74),(110,123,68),(157,147,93),
                  (127,137,78),(131,132,73),(91,105,56))
        if sedge:
            colors = ((72,90,47),(95,106,58),(109,120,65),(128,130,66))
        if oats:
            colors = ((158,135,88),(151,140,82),(140,137,87),(129,123,68))
        for i in range(8):
            a = i*2.4
            d = .32*sqrt(i)
            x,y = d*cos(a),d*sin(a)*.62
            size = r(.75,1.45) if sedge else r(.59,1.05)
            for j in range(11):
                b = j*2.4+a
                c = self.rng.choice(colors)
                self.strand(x+r(-.096,.096),y+r(-.1,.115),-.151,b,
                            r(.1,.36)*size,r(.29,.61)*size+.117,r(.018,.038),
                            c,r(.03,.138),3 if sedge else 2)
            if oats or (i%3==0 and not sedge):
                h = r(.4,.83)*size
                dx,dy = .152+cos(a)*.085,sin(a)*.119
                self.stem(x,y,-.14,dx,dy,h+.14,.009,colors[0])
                for j in range(5):
                    self.strand(x+dx,y+dy,h+j*.019,j*2.4,r(.053,.095),
                                r(.064,.118),.013,(191,171,118),.014,2)

    def flower(self):
        r = self.r
        for i in range(8):
            a = 2.4*i
            x, y = cos(a)*r(.32,.83), sin(a)*r(.14,.44)
            h = r(.28,.59)
            dx,dy = cos(a)*.1,sin(a)*.16
            self.stem(x,y,-.17,dx,dy,h+.17,.011,(85,103,50))
            for j in range(4):
                self.strand(x,y,-.11,j*2.4+a,r(.16,.3),r(.19,.32),.034,
                            (100,113,65),.085,3)
            for j in range(5):
                b = j*2.4+a
                px,py = x+dx+cos(b)*.07,y+dy+sin(b)*.07
                self.strand(x+dx,y+dy,h-.04,b,.07,.041,.013,(109,106,60),.008,1)
                self.cobble(px,py,h,.049,(216,194,139) if i%3==0 else
                            (213,210,184),4)
    def fern(self):
        r = self.r
        for i in range(10):
            a, h, length = i*2.4,r(.28,.56),r(.4,.92)
            vx, vy = cos(a),sin(a)
            prev = None
            for j in range(9):
                t = j/8
                z = -.163+t*h+.27*4*t*(1-t)
                w = .014-.010*t
                x,y = length*t*vx,length*t*vy
                edge = (self.pt(x+vy*w,y-vx*w,z),self.pt(x-vy*w,y+vx*w,z))
                if prev:
                    self.face(prev[0],edge[0],edge[1],(85,99,50))
                    self.face(prev[0],edge[1],prev[1],(108,118,62))
                prev = edge
                if j==0 or j==8:continue
                scale = sin(pi*t)**.68
                for k in (-1,1):
                    self.strand(x,y,z,a+k*(1.3-.55*t),
                                r(.14,.27)*scale,.037-.096*t,.044*scale,
                                _shade((71,100,56),.83+.34*t),.044,2)


def _shape(name):
    patch = _Patch(53819+_KEYS.index(name))
    if name in _STONES:
        patch.bank(name)
    elif name in _WATER[:2]:
        patch.rushes(name)
    elif name=='Bracken':
        patch.fern()
    elif name=='Yarrow':
        patch.flower()
    else:
        patch.grass(name)
    return patch


def make_cover(mesh):
    """Create ten native Blender meshes, all in final scene metres."""
    result = {}
    for name in _KEYS:
        patch = _shape(name)
        m = mesh('Cover.'+name,np.asarray(patch.v,dtype='f'),
                 np.asarray(patch.f,dtype='i'),np.asarray(patch.c,dtype='u1'))
        if name in _STONES:
            m.polygons.foreach_set('use_smooth',np.ones(len(patch.f),dtype=bool))
        result[name]=m
    return result


def _barriers(records,paths,props,fields):
    """Spatial index for the real road widths and oriented bridge footprints."""
    blocks=defaultdict(list)
    def mark(x,y,a,b,w):
        dx, dy = a-x, b-y
        inv = 1/max(.0000001,dx*dx+dy*dy)
        r=w+1.2
        for i in range(floor((min(x,a)-r)/5),floor((max(x,a)+r)/5)+1):
            for j in range(floor((min(y,b)-r)/5),floor((max(y,b)+r)/5)+1):
                blocks[i,j].append((x,y,dx,dy,inv,w))
    for path in paths:
        width = getattr(path,'section',(.767,))[0]
        for a,b in zip(path,path[1:]):
            mark(*a,*b,width+.092)
    for x,y,h,_,spots in records:
        mark(x,y,x,y,2.17 if spots else 2.54)
        for u,v in spots:
            mark(u,v,u,v,1.56)
    for block in props:
        for name,x,h,z,rot,sx,sy,sz in block:
            if name not in ('Bridge','ArchBridge'): continue
            a = rot*pi/180
            dx,dy = 5.1*sx*cos(a),5.1*sx*sin(a)
            mark(x-dx,-z-dy,x+dx,-z+dy,1.18*sz+.12)
    for k,rows in (fields or {}).items():
        if not k.startswith('Field'):continue
        for x,y,z,ang,sx,sy,sz in rows:
            dx,dy=1.6*sx*cos(ang),-1.6*sx*sin(ang)
            mark(x*.5-dx,-y*.5-dy,x*.5+dx,-y*.5+dy,1.33*sy)

    def free(x,y,r):
        for u,v,dx,dy,inv,width in blocks.get((int(x/5),int(y/5)),()):
            a,b = x-u,y-v
            t=min(1,max(0,(a*dx+b*dy)*inv))
            if (a-dx*t)**2+(b-dy*t)**2<(r+width)**2:return False
        return True
    return free


def _anchor(grid,key,rows):
    """Fit each isolated cobble or root exactly across a triangulation seam.

    Vertices on the lower half of the curved gravel shells need not all be
    buried, only the deepest point. Each blade has one or more root vertices.
    """
    if not rows:return []
    patch = _shape(key)
    nodes = np.asarray(patch.v)
    indices = [{i} for i in range(len(nodes))]
    for face in patch.f:
        merged = set.union(*(indices[i] for i in face))
        for k in merged:indices[k]=merged
    starts = []
    for i,group in enumerate(indices):
        if i!=min(group):continue
        root = min(group,key=lambda j:nodes[j,2])
        if nodes[root,2]<0:starts.append(root)
    roots = nodes[starts]
    out = []
    for j in range(0,len(rows),750):
        a = np.asarray(rows[j:j+750])
        u,v,z,angle,sx,sy,sz = a.T[:,:,None]
        x,y,h = roots.T
        co,si = np.cos(angle),np.sin(angle)
        X = (u+sx*x*co-sy*y*si)*(.5/PITCH)
        Y = -(v+sx*x*si+sy*y*co)*(.5/PITCH)
        i,k = X.astype(np.int32),Y.astype(np.int32)
        p,q = X-i,Y-k
        b,c = grid[k,i+1],grid[k+1,i]
        bed = np.where(p+q<=1,grid[k,i]*(1-p-q)+b*p+c*q,
                       grid[k+1,i+1]*(p+q-1)+b*(1-q)+c*(1-p))
        dz = np.max(z+sz*h-bed,axis=1)
        a[:,2] -= np.maximum(0,dz+.004)
        out.extend(map(tuple,a[dz<.11*a[:,4]].tolist()))
    return out


def spread(grid,records,paths,props,fields=None):
    """Place the micro-habitats in Blender coordinates.

    A riparian transect follows each zero-height triangle-edge crossing.
    Higher areas use sporadic rhizome colonies. The sparse layer is global,
    with additional detail in the camera neighbourhoods and around the keep.
    """
    rng=Random(2347803)
    r,roll,pick = rng.uniform,rng.random,rng.choice
    free = _barriers(records,paths,props,fields)
    stands={k:[] for k in _KEYS}
    used=set()
    def plant(x,y,z,key,s,angle=None):
        if not (.88<x<1199.12 and .88<y<799.12):return
        # Skip near-duplicates but allow interleaving species.
        cell=(int(x*5),int(y*5),key in _STONES)
        if cell in used or not free(x,y,s*.54):return
        if angle is None:angle=r(0,tau)
        rx = r(.91,1.07)*s
        ry = r(.78,1.03)*s
        rz = r(.83,1.29)*s
        # Estimate the low edge on the very same terrain triangles used by
        # the game. This also follows narrow runs cut between water nodes.
        a,b=cos(angle),sin(angle)
        ux,uy=rx*.476*a,-rx*.476*b
        vx,vy=ry*.26*b,ry*.26*a
        base = min(z,sample(grid,x+ux,y+uy),sample(grid,x-ux,y-uy),
                   sample(grid,x+vx,y+vy),sample(grid,x-vx,y-vy))
        if key in _STONES:
            if z-base > .19*s:return
            floor_z = base-.012*s
            if key=='Shingle' and z-base>.063*s:return
        else:
            if z-base>.285*s:return
            floor_z = min(z-.008*s,base+.06*s)
        used.add(cell)
        stands[key].append((2*x,-2*y,floor_z,angle,rx,ry,rz))

    def shore(x,y,extra=False):
        dx=sample(grid,x+.24,y)-sample(grid,x-.24,y)
        dy=sample(grid,x,y+.24)-sample(grid,x,y-.24)
        length = hypot(dx,dy)
        if length<1e-5:return
        ex,ey = dx/length,dy/length
        a = atan2(ex,ey)
        zone = sin(.108*x+.142*y)+.72*cos(.241*x-.157*y)+.49*sin(.55*x+.264*y)
        # The different bands overlap in projection, but the roots are sunk
        # separately into the stream bed, beach and drier upper bank.
        for k in range(3 if extra else 2):
            if not extra and roll()<.15:continue
            off,along = r(-.2,.23),r(-.54,.54)
            u,v=x+ex*off-ey*along,y+ey*off+ex*along
            h=sample(grid,u,v)
            if h<-.17 or h>.57:continue
            if zone+roll()>.91 and h<.19:
                key = pick(('Reedbed','Cattail','Sedge','Sedge'))
            elif h<.021:
                key = pick(('Foreshore','Foreshore','MossBank'))
            else:
                key = pick(('Foreshore','Shingle','MossBank','Shingle'))
            plant(u,v,h,key,r(.53,1.22),a+r(-.28,.28))
        if extra or roll()<.74:
            d=r(.33,1.49)
            u,v=x+d*ex,y+d*ey
            h=sample(grid,u,v)
            if .03<h<1.9:
                key=pick(('Sedge','Sedge','Bracken','Cattail')) if zone>0 else pick(
                    ('Fescue','MossBank','Shingle','WildOat','Foreshore'))
                plant(u,v,h,key,r(.61,1.24),a+r(-.45,.45))

    foci=((672.4,300.6),(392,144),(186,450),(749.7,271.9),
          (824,696),(928,126),(67,411),(776,440))
    # Intersect horizontal and vertical grid edges. Interpolation is exact
    # because the shoreline crossing on each triangle edge is linear.
    for i,j in ((0,1),(1,0)):
        m,n = grid.shape[0]-i,grid.shape[1]-j
        a,b=grid[:m,:n],grid[i:,j:]
        yy,xx=np.nonzero((a<0)!=(b<0))
        t=a[yy,xx]/(a[yy,xx]-b[yy,xx])
        for x,y in zip(((xx+j*t)*PITCH).tolist(),((yy+i*t)*PITCH).tolist()):
            extra = any((x-u)**2+(y-v)**2<26**2 for u,v in foci)
            shore(x,y,extra)
            if extra:
                for _ in range(2):shore(x+r(-.58,.58),y+r(-.58,.58),True)

    def colony(x,y,detail):
        z=sample(grid,x,y)
        if not .14<z<21.7:return
        a = sin(.151*x+.102*y)+cos(.06*x-.186*y)+.47*sin(.89*x+.21*y)
        if not detail and a+r(-.61,1)<-.37:return
        if z<1.28:
            key=pick(('Sedge','Bracken','Fescue','Yarrow'))
        elif z>12.4:
            key=pick(('WildOat','Fescue','MossBank','Fescue'))
        elif a>.71:
            key=pick(('Bracken','Bracken','Sedge','Fescue','Yarrow'))
        elif a<-.08:
            key=pick(('WildOat','WildOat','Yarrow','Fescue'))
        else:key='Fescue'
        size=r(.34,.99) if detail else r(.67,1.42)
        if (x-186)**2+(y-450)**2<8**2:
            size*=.56
            if key=='Bracken':key='Fescue'
        for k in range(rng.randint(2,4) if detail else rng.randint(2,5)):
            angle = k*2.4+r(-.34,.34)
            d = sqrt(k)*.44*size
            u,v=x+cos(angle)*d,y+sin(angle)*d
            h=sample(grid,u,v)
            if h>.045:
                species = key if k==0 or roll()<.63 else pick(('Fescue','WildOat','Yarrow'))
                plant(u,v,h,species,size*r(.72,1.04))

    for _ in range(21200):
        colony(r(1,1199),r(1,799),False)
    for x,y in foci:
        for _ in range(2140 if (x,y) in foci[:4] else 970):
            b = r(0,tau)
            # Continuous falloff with a dense inner patch.
            d = 32*roll()**.76
            colony(x+d*cos(b),y+d*sin(b),True)
    return {name:_anchor(grid,name,rows) for name,rows in stands.items()}
