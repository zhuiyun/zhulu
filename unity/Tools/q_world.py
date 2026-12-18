"""Bake rounded campaign models into the existing Unity vertex format.
Run with Python + NumPy after the Blender campaign export. Read only the old
bounds and keys, never modify the ZCP1 placement, road or deck packets.
"""
from pathlib import Path
import struct, gzip, math, random
import numpy as np

ROOT = Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld/Stream'
DT = np.dtype([('p','<f4',3), ('n','<f4',3), ('c','u1',4)])
GOLD, RED, TILE, STONE, WOOD = 'ffba36','ce4026','246080','edc9a1','97542e'


def read(group):
    with gzip.open(ROOT/f'CampaignModel_{group}.bytes','rb') as d:
        magic,n=struct.unpack('<4sH',d.read(6))
        assert magic==b'ZCM1'
        for _ in range(n):
            k=d.read(d.read(1)[0]).decode()
            v,f=struct.unpack('<II',d.read(8))
            yield k,np.frombuffer(d.read(v*28),DT),np.frombuffer(d.read(f*4),'<u4')


def write(group,items):
    data=bytearray(struct.pack('<4sH',b'ZCM1',len(items)))
    for k,(v,f) in sorted(items.items()):
        data+=bytes([len(k)])+k.encode()+struct.pack('<II',len(v),f.size)+v.tobytes()+f.tobytes()
    (ROOT/f'CampaignModel_{group}.bytes').write_bytes(gzip.compress(data,6,mtime=0))


class Shape:
    def __init__(self):
        self.p,self.f,self.c=[],[],[]

    def lathe(self,center,radii,color,profile,sides=8,power=1,axis=1,upturn=0):
        # Superelliptic rings give timber, masonry and roof corners soft bevels.
        start=len(self.p)
        def signed(x):
            return math.copysign(abs(x)**power,x)
        for row,(h,r) in enumerate(profile):
            for j in range(sides):
                a=math.tau*j/sides
                x,z=signed(math.cos(a)),signed(math.sin(a))
                y=h+upturn*(x*z)**2*r
                xyz=[x*r,y,z*r]
                if axis!=1:
                    xyz[axis],xyz[1]=xyz[1],-xyz[axis]
                self.p.append([u+t*s for u,t,s in zip(center,xyz,radii)])
                self.c.append(bytes.fromhex(color))
                if row:
                    b=start+(row-1)*sides+j
                    c=start+(row-1)*sides+(j+1)%sides
                    self.f.extend([(b,b+sides,c),(c,b+sides,c+sides)])
        for j in range(1,sides-1):
            end=len(self.p)-sides
            self.f.extend([(start,start+j,start+j+1),(end,end+j+1,end+j)])

    def puff(self,p,r,c,n=8,box=1):
        curve=[(-1,.21),(-.71,.76),(0,1),(.71,.76),(1,.21)] if n>=8 else [(-1,.32),(0,1),(1,.32)]
        self.lathe(p,r,c,curve,n,box)

    def beam(self,p,r,c,axis=1,roundness=.22):
        self.lathe(p,r,c,[(-1,.88),(-.88,1),(.88,1),(1,.88)],8,roundness,axis)

    def link(self,a,b,r,color):
        a,b=np.array(a),np.array(b)
        d=b-a
        size=np.linalg.norm(d)
        y=d/size
        x=np.cross(y,[0,0,1] if abs(y[2])<.9 else [1,0,0])
        x/=np.linalg.norm(x)
        start=len(self.p)
        self.lathe((0,0,0),(r,size/2,r),color,[(-1,1),(1,1)],6)
        self.p[start:]=(np.asarray(self.p[start:])@np.array([x,y,np.cross(x,y)])+(a+b)/2).tolist()

    def bake(self,lo=None,hi=None):
        v=np.zeros(len(self.p),DT)
        p=np.array(self.p)
        if lo is not None:
            lo,hi=lo.astype(float),hi.astype(float)
        v['p']=p if lo is None else lo+(p-p.min(0))/(p.max(0)-p.min(0))*(hi-lo)
        f=np.asarray(self.f,'<u4')
        a,b,c=v['p'][f.T]
        normals=np.cross(b-a,c-a)
        length=np.linalg.norm(normals,axis=1)
        assert length.min()>0
        for i in range(3):
            np.add.at(v['n'],f[:,i],normals/length[:,None])
        v['n']/=np.linalg.norm(v['n'],axis=1)[:,None]
        pigment=np.frombuffer(b''.join(self.c),'u1').reshape(-1,3)
        v['c'][:,:3]=np.clip(pigment*(.93+.085*v['n'][:,1:2]),0,255)
        v['c'][:,3]=255
        return v,f


def tree(m,k,lod):
    dark,light={
        'Maple':('c52c23','ff5838'),'Gold':('ef8719','ffcb32'),
        'Pine':('126251','42a95d'),'Evergreen':('175953','279274'),
        'Birch':('90ac28','d4de47'),'Willow':('519c38','9ed642'),
        'OldPine':('265e39','68a83b'),'Bamboo':('428839','95c942')
    }.get(k,('42852a','97c62c'))
    n=[5,7,10][lod]
    m.lathe((0,1.5,0),(.32,1.5,.32),'ece1ba' if k=='Birch' else WOOD,
            [(-1,1.4),(1,.6)],n)
    if k in ('Pine','Evergreen'):
        for j in range(3):
            r=2.18-j*.43
            m.lathe((0,2.5+j*1.38,0),(r,1.43,r),[dark,'268957',light][j],
                    [(-.78,.78),(-.57,1),(.65,.42),(1,.12)] if lod else [(-.72,1),(1,.12)],n)
        return
    if k=='Bamboo' and lod:
        for j in range(4):
            x,z=math.cos(j*1.57),math.sin(j*1.57)
            m.lathe((x,2,z),(.13,2,.13),'71962b',[(-1,1),(1,.8)],5)
            m.puff((x,4+.4*j,z),(.93,1.7,.93),light if j%2 else dark,n)
        return
    m.puff((0,3.85,0),(2.05,1.75,2.05),dark,n)
    if not lod:
        return
    for j in range(6):
        a=j*math.tau/6
        x,z=math.cos(a),math.sin(a)
        m.puff((1.4*x,3.62+.48*(j%2),1.4*z),(1.09,1.9 if k=='Willow' else 1,1.09),
               light if j%2 else dark,n)
        if lod==2:
            m.puff((x,4.97+.22*(j%2),z),(.91,.84,.93),light,8)
    m.puff((0,5.26,0),(1.3,1.02,1.31),light,n)
    if lod==2:
        for i in range(24):
            a=i*math.tau/12
            radius=1.93 if i<12 else 1.23
            y=4.03+.39*(i%2) if i<12 else 5.45+.12*(i%2)
            m.puff((radius*math.cos(a),y,radius*math.sin(a)),(.46,.46,.48),
                   light if i%3 else dark,7)



def ridge(m,k,lod,rng):
    snow=k.startswith('Snow')
    low=k.startswith(('Boulder','Shoal'))
    for j in range([1,4,9][lod]):
        a=j*2.4
        s=1 if not j else rng.uniform(.37,.69)
        h=s*(.83 if low else 1.72)
        x,z=(0,0) if not j else (.87*math.cos(a),.77*math.sin(a))
        color=['796870','96817a','b69980','746877'][j%4]
        n=[6,8,12][lod]
        profile=[(-1,.88),(-.34,1),(.68,.65),(1,.27)]
        m.lathe((x,h-1,z),(s,h,s*.91),color,profile,n,.69)
        if snow or (k.startswith('Peak') and j==0):
            m.lathe((x,1.79*h-1,z),(s,.32*h,s*.91),'f4f8ff',
                    [(-.77,.68),(-.38,.71),(.58,.42),(1,.25)],n,.68)
        elif not low and j%3==1:
            m.puff((x,2*h-1,z),(.44*s,.15,.5*s),'95bb38',7)


def garden(m,k,lod,rng):
    if k.startswith('Field') or k=='Food':
        crop={'FieldTea':'78ac2c','FieldRice':'cddd42'}.get(k,'ffbb1b')
        if not lod:
            m.lathe((0,0,0),(4,.6,2.5),crop,[(-1,1),(1,.91)],8,.3)
            return
        for row in range(3):
            y,z=.28*row,1.54*(row-1)
            m.beam((0,y,z),(3.9-.32*row,.42,.91),'b97b42')
            m.beam((0,y+.49,z),(3.74-.32*row,.18,.77),crop)
            for j in range(11-row):
                x=(j-5+.5*row)*.65
                m.puff((x,y+.72,z+.16*(j%2)),(.34,.37+.18*rng.random(),.51),
                       'ffe152' if j%3==0 and crop=='ffbb1b' else crop,5)
        if k=='Food':
            for row in range(3):
                for j in range(19):
                    x=(j-9)*.32
                    z=1.54*(row-1)-.45
                    y=.28*row+1
                    m.link((x,y-.39,z),(x+.07,y+.25,z),.031,'d58918')
                    m.puff((x+.07,y+.21,z),(.097,.21,.093),'fff093',6)
        if k in ('FieldFarm','Food'):
            hut(m,-1.3,1.12,1.54,'eb9928')
        return
    if k in ('Wood','Ore'):
        ore=k=='Ore'
        if ore:
            for i in range(10):
                x=math.cos(2.4*i)
                m.puff((x,.55+.4*(i%3),.45+.67*math.sin(2.4*i)),(.78,.92,.72),
                       ['687494','a6b9cc','8797b0'][i%3],7,.55)
            m.beam((0,.87,-.66),(.93,.94,.17),'332034')
            for x in [-.67,.67]:
                m.beam((x,.79,-.96),(.12,.84,.13),WOOD)
                m.beam((x*.51,.09,-1.39),(.048,.08,.66),'50556a')
            m.beam((0,1.62,-.96),(.98,.14,.22),WOOD)
            m.puff((.42,1.29,-1.14),(.11,.2,.13),'ffad18')
        else:
            for x in [-1,1]:
                for z in [-.45,.56]:
                    m.beam((x,.94,z),(.1,1,.1),WOOD)
            roof(m,0,1.92,0,1.41,1.1,.69,TILE)
            for i in range(3):
                for j in range(3-i):
                    p=(j*.52-.52+.26*i,.26+i*.44,0)
                    m.beam(p,(.26,.26,1.07),WOOD,2,1)
                    m.beam((p[0],p[1],-1.07),(.21,.21,.02),'efaf64',2,1)
        return
    if k in ('Shingle','Foreshore','MossBank'):
        for j in range(6):
            m.puff((rng.random(),.1*rng.random(),rng.random()),(.28,.17,.24),
                   '89af37' if k=='MossBank' else 'c6a88c',6,.72)
        return
    flowers=k in ('Flowers','Yarrow','Brush','Shrub')
    for j in range(2 if k=='Tuft' else 7):
        x,z=rng.uniform(-1,1),rng.uniform(-1,1)
        h=rng.uniform(.28,.83)
        m.lathe((x,h*.5,z),(.17,h*.5,.15),'91bc32' if j%2 else '659731',
                [(-1,.57),(0,1),(1,.17)],5)
        if flowers and j%2:
            for i in range(5):
                a=i*math.tau/5
                m.puff((x+.14*math.cos(a),h,z+.14*math.sin(a)),(.11,.09,.11),
                       'fff9dd' if j!=3 else 'ff7991',5)
            m.puff((x,h+.06,z),(.11,.1,.11),GOLD,5)
        elif k in ('Reedbed','Reeds','Cattail','WildOat'):
            m.puff((x,h,z),(.08,.15,.08),'e4a74a',5)


def roof(m,x,y,z,w,d,h,color):
    for offset,c in [(-.13,GOLD),(0,color)]:
        m.lathe((x,y+offset,z),(w,h,d),c,
                [(0,1),(.13,.99),(.34,.73),(.72,.43),(1,.19)],32,.23,upturn=.45)
    m.beam((x,y+h,z),(.57*w,.09,.13),GOLD,0)
    if w>3:
        for side in [-1,1]:
            for j in range(-7,8):
                u=j*.116
                rib=[(x+w*r*u,y+h*(a+.45*u*u*r)+.04,z+side*d*r)
                     for r,a in [(1,.13),(.73,.34),(.43,.72),(.19,1)]]
                for a,b in zip(rib,rib[1:]):
                    m.link(a,b,.068,'ffb52a' if color!=TILE else '41839b')
    for side in [-1,1]:
        for end in [-1,1]:
            m.puff((x+side*w*.92,y+.41*h,z+end*d*.92),(.14,.17,.14),GOLD)
        for i in range(-8,9):
            # Gold-capped ends of the individual roof tiles.
            m.puff((x+w*i*.102,y+.38*h*(i/9)**2,z+side*d*.99),(.052*w,.08,.11),color,6)


def hut(m,x,y,z,c):
    m.beam((x,y+.64,z),(1.34,.65,.98),'f5d194')
    for a in [-1,1]:
        m.beam((x+a*1.24,y+.64,z-.99),(.102,.64,.12),RED)
    m.beam((x,y+.49,z-1),(.46,.53,.08),WOOD)
    roof(m,x,y+1.31,z,1.71,1.32,.88,c)


def palace(m):
    m.beam((0,-.12,0),(8.65,.24,7.65),STONE)
    for x,z,w,d in [(0,7,8,.54),(-8,0,.54,7),(8,0,.54,7),(-5,-7,3,.54),(5,-7,3,.54)]:
        m.beam((x,1.49,z),(w,1.81,d),'bf9272')
        m.beam((x,3.28,z),(w+.09,.21,d+.09),STONE)
        for j in range(int(max(w,d)*2)):
            a=j+.5-max(w,d)
            m.beam((x+(a if w>d else 0),3.66,z+(a if d>w else 0)),(.35,.25,.35),STONE)
    for side in (-1,1):
        for row in range(4):
            for i in range(3):
                x=side*(3.29+i*1.18+.18*(row%2))
                m.beam((x,.41+.78*row,-7.54),(.59,.383,.09),
                       ['e7b788','f4d4ac','edc599'][(row+i)%3])
        for z in (-7,6.8):
            for row in range(4):
                for i in (-1,0,1):
                    m.beam((side*7.65+i,.43+.83*row,z-1.51),(.49,.41,.12),
                           'e6bd93' if (i+row)%2 else STONE)
    for x in [-7.65,7.65]:
        for z in [-7,6.8]:
            m.beam((x,1.6,z),(1.49,1.99,1.52),STONE)
            hut(m,x,3.55,z,TILE)
    for x in [-2.45,2.45]:
        m.beam((x,1.72,-7.75),(.59,2,1.33),STONE)
        m.beam((x,2,-9.18),(.24,2.2,.24),RED)
        m.puff((x,4.26,-9.18),(.28,.25,.28),GOLD)
        m.puff((x,3.21,-9.57),(.39,.51,.37),'ff5125')
    m.beam((0,3.81,-7.75),(3.02,.42,1.5),RED)
    roof(m,0,4.22,-7.75,3.41,1.99,1.58,TILE)
    m.beam((0,.62,1.6),(5.68,.73,4.52),STONE)
    for i in range(6):
        m.beam((0,i*.19,-5.04+.39*i),(2.53,.23,.31),STONE)
        m.beam((0,i*.19+.21,-5.04+.39*i),(.96,.035,.31),RED)
    m.beam((0,3.32,1.78),(4.55,2.12,3.36),'a52f20')
    for i in range(-4,5):
        x=i*1.13
        m.beam((x,3.28,-2.17),(.21,2.06,.21),RED,1,1)
        for y in [1.53,4.85]:
            m.beam((x,y,-2.17),(.26,.13,.26),GOLD)
        if i<4:
            for j in range(4):
                m.beam((x+.2+j*.23,3.54,-1.65),(.029,.81,.05),GOLD)
    roof(m,0,5.24,1.45,6.19,4.86,2.68,'f58a16')
    m.beam((0,7.05,1.45),(3.53,.61,2.61),RED)
    roof(m,0,7.69,1.45,5.13,3.85,3.37,'ffa417')


def crossings():
    from natural_bridges import _arch, _road
    items={}
    for k,v,f in read('Bridges'):
        if k not in ('Bridge','ArchBridge','BridgeCreek'):
            # Surveyed bent trestles and hulls keep their individual shapes.
            items[k]=(v,f)
            continue
        stone=k=='ArchBridge'
        height=_arch if stone else _road
        c=STONE if stone else WOOD
        m=Shape()
        # Warp a continuous slab and separate stone courses onto the surveyed profile.
        for i in range(40):
            x=-4.875+.25*i
            t=.17+(.26+.06*abs(x) if stone else 0)
            m.beam((x,-t/2,0),(.132,t/2,1.36),c if i%2 else ('ffe1bd' if stone else 'bc7540'))
        for side in (-1,1):
            z=1.32*side
            for j in range(11):
                x=j-5
                if j<10:
                    m.beam((x+.5,.56,z),(.54,.11,.11),c,0)
                    if stone:
                        m.beam((x+.5,.24,z),(.49,.26,.105),'cba584')
                if j%2==0:
                    x=max(-4.82,min(4.82,x))
                    m.beam((x,.37,z),(.14,.46,.135),c)
                    m.puff((x,.89,z),(.17,.16,.17),STONE if stone else GOLD)
        for xyz in m.p:
            xyz[1]+=height(xyz[0])
        for x in ([-4.3,4.3] if stone else [-4.45,-2.5,0,2.5,4.45]):
            low=-4.35 if k=='BridgeCreek' else -.56
            top=height(x)-.14
            for z in (-1,1):
                m.beam((x,(low+top)*.5,z),(.46 if stone else .14,(top-low)*.5,.25),c)
        items[k]=m.bake()
    write('Bridges',items)


def build(group):
    old={k:(v['p'].min(0),v['p'].max(0)) for k,v,f in read(group)}
    if group=='Village':
        _,keep,_=next(read('base'))
        old['baseFar']=(keep['p'].min(0),keep['p'].max(0))
    if group=='Herbs':
        for key,x,y,z in [('Food',1.44,1.74,1.27),('Wood',1.475,2.94,1.225),('Ore',1.455,2.5,1.325)]:
            old[key]=(np.array([-x,0,-z]),np.array([x,y,z]))
    out={}
    for key in old:
        m=Shape()
        k=key.removesuffix('Mid').removesuffix('Far')
        lod=0 if key.endswith('Far') else 1 if key.endswith('Mid') else 2
        rng=random.Random(k)
        if group=='Canopy':
            tree(m,k,lod)
        elif group=='Ridges' or k.startswith('Shoal'):
            ridge(m,k,lod,rng)
        elif key=='baseFar':
            palace(m)
        elif group=='Village':
            for x,z,c in [(-2,1,TILE),(2,1,RED),(0,-1.4,TILE)]:
                hut(m,x,0,z,c)
        else:
            garden(m,k,lod,rng)
        out[key]=m.bake(*old[key if key=='baseFar' else k])
    write(group,out)


if __name__=='__main__':
    crossings()
    for group in ('Canopy','Ridges','Herbs','Village'):
        build(group)
