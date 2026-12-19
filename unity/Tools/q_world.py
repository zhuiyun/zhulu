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


def crown(m,x,y,z,r,c,lod,shape=1):
    n=(6,8,12)[lod]
    rings=[(-1,.23),(-.28,.95),(.42,.87),(1,.2)] if not lod else [
        (-1,.14),(-.74,.69),(-.31,.955),(.22,.98),(.72,.72),(1,.18)]
    m.lathe((x,y,z),(r,r*shape,r),c,rings,n,.91)


def tree(m,k,lod):
    bark='94512b'
    if k=='Bamboo':
        for i in range(3+lod):
            u=i*2.4
            x,z=math.cos(u)*1.06,math.sin(u)*1.06
            h=[5.4,6.4,4.7,5.9,4.2][i]
            m.rod((x*.57,0,z*.57),(x,h,z),.145,'689432')
            if lod:
                for j in range(1,5):
                    a=.57+.086*j
                    m.tub(x*a,h*j/5,z*a,.173,.106,'d5c555')
            for j in range(3+lod):
                v=u+2.4*j
                m.leaf((x,h-.26,z),(x+1.25*math.cos(v),h+.57*(j%3),z+1.25*math.sin(v)),.31,'92c536' if j%2 else '62a740')
        return
    m.tub(0,-.14,0,.48,3.92,bark,.61)
    if k in ('Evergreen','Pine','OldPine'):
        colors=('217968','2c9a71','69b747') if k!='OldPine' else ('30674b','4d934a','88b942')
        for i in range(3):
            r=2.33-.39*i
            m.lathe((0,1.32+i*1.55,0),(r,3.08,r),colors[i],
                    [(0,.81),(.068,.99),(.18,1),(.68,.45),(1,.095)],(7,10,14)[lod],.94)
        if lod==2:
            for i in range(4): m.ball(1.02*math.cos(i*1.57),3.02,1.06*math.sin(i*1.57),.21,'c68843')
        return
    palette={'Birch':('73a030','99c83b','bade55'),'Elm':('488f33','7ab735','abd743'),
             'Maple':('bf4621','eb6022','ff9830'),'Gold':('d58b14','ffa918','ffd13b'),
             'Willow':('579a34','91c943','b0d84c'),'Green':('398837','68ac31','94ca33'),
             'Sapling':('489733','7bbd38','b3d44b')}
    colors=palette[k]
    lobes=3 if not lod else 5
    for i in range(lobes):
        a=i*math.tau/lobes+.42
        x,z=math.cos(a)*1.22,math.sin(a)*1.22
        y=3.61+.43*math.cos(a*2)
        if lod: m.rod((0,1.39,0),(x,y,z),.235,bark,.59)
        crown(m,x,y,z,1.37,colors[i%2],lod,1.16 if k=='Birch' else .98)
        if k=='Willow' and lod:
            for j in (-1,1):
                m.leaf((x,y+.38,z),(x*1.71+j*.23,1.35,z*1.71+j*.23),.43,colors[1])
    crown(m,.04,4.98,-.05,1.72,colors[2],lod,1.17 if k=='Birch' else .93)
    if lod==2:
        for i in range(4):
            u=i*1.57
            m.rod((0,.56,0),(.86*math.cos(u),.08,.86*math.sin(u)),.207,bark,.47)
        for j in range(3):
            a=j*2.09
            m.leaf((0,6.26,0),(.82*math.cos(a),6.69,.82*math.sin(a)),.21,colors[1])


def ridge(m,k,lod,rng):
    snow=k.startswith('Snow')
    small=k.startswith(('Boulder','Shoal'))
    wall=k.startswith('Cliff')
    n=(6,9,12)[lod]
    parts=[(0,0,1)] if small else [(0,.18,1),(-.92,-.24,.64),(.91,-.18,.72)]
    for j,(x,z,scale) in enumerate(parts):
        h=(1.23 if small else 1.83 if wall else 3.45)*scale
        r=scale*(1.21 if small else 1)
        col=('87978a','879285','a59885') if not snow else ('71889b','657688','8b9bab')
        tint=col[(j+ord(k[-1]))%3]
        start=len(m.p)
        m.lathe((x,-.32,z),(r,h,r),tint,
                [(0,.88),(.19,1),(.51,.94),(.83,.72),(.97,.51),(1,.34)],n,.67)
        if not small:
            cap='fff8e6' if snow else ('7db435' if wall else '629747')
            m.lathe((x,-.32,z),(r,h,r),cap,
                    [(.80,.72),(.85,.764),(.977,.59),(1.031,.36)],n,.73)
        elif k.startswith('Boulder'):
            m.lathe((x,-.32,z),(r,h,r),'92b950',[(.88,.665),(.95,.62),(1.02,.39)],n,.76)
        lean=rng.uniform(-.17,.17)
        for p in m.p[start:]:
            p[0]+=lean*(p[1]+.32)
            p[1]+=.043*math.sin(p[0]*4+p[2]*3)
        if lod and not small and not snow:
            crown(m,x+.19,h*.99-.32,z,.23,'90c53b',lod)
            if lod==2: crown(m,x-.17,h*.97-.32,z-.13,.18,'b0d447',1)


def garden(m,k,lod,rng):
    if k in ('Ore','Wood'):
        if k=='Ore':
            for i,(x,z,h) in enumerate(((0,.39,2.23),(-.78,-.17,1.44),(.66,-.47,1.11))):
                m.lathe((x,0,z),(.84,h,.79),('52667a','748198','8c9ca8')[i],
                        [(0,1),(.56,.92),(.93,.58),(1,.41)],9,.65)
            for i in range(3): m.ball(-.45+i*.31,.94,-.48,.219,GOLD)
        else:
            for x,y in ((-.53,.52),(.53,.52),(0,1.39)):
                m.rod((x,y,-1.24),(x,y,1.24),.546,WOOD)
                for sign in (-1,1):
                    m.rod((x,y,1.22*sign),(x,y,1.27*sign),.412,'f1b260')
                    m.rod((x,y,1.26*sign),(x,y,1.28*sign),.214,'c57539')
            m.greens(.9,.58,0,.85)
        return
    if k.startswith('Field') or k=='Food':
        tea=k=='FieldTea'
        m.box(0,.03,0,7.98,.39,4.92,'a75d2d')
        for s in (-1,1):
            m.box(0,.24,s*2.34,8,.46,.35,'d79046')
            m.box(s*3.81,.24,0,.38,.46,4.72,'d79046')
        for j in range(3):
            z=(j-1)*1.36
            color='79ad36' if tea else 'bbc83e' if k=='FieldRice' else 'faba28'
            if lod==0:
                m.box(0,.71,z,7.14,1,1.15,color)
                continue
            m.box(0,.47,z,7.14,.52,1.15,'96b72e' if not tea else '397f3e')
            for i in range(7):
                x=i-3
                if k=='FieldFarm' and i<2 and j==2:continue
                if tea:
                    crown(m,x,.96,z,.62,'67b436' if i%2 else '95cc3c',lod-1,.79)
                else:
                    h=1.06+rng.random()*.24
                    m.leaf((x,.42,z),(x+.35,h,z+.24),.21,'63912c')
                    m.leaf((x,.42,z),(x-.28,h,z-.23),.22,'a4bc2d')
                    for a in range(3 if lod==2 else 1):
                        m.puff((x+.183*a,h+.094*a,z),(.244,.245,.21),color,6)
        if k=='FieldFarm':
            m.tub(-2.52,.45,1.43,.86,1.16,'fbd89c')
            m.tub(-2.52,1.58,1.43,1.15,.78,'d88c25',.17)
        return
    if k in ('Shingle','Foreshore','MossBank'):
        crown(m,0,0,0,1,'92b54b' if k=='MossBank' else 'ddae76',lod,.36)
        return
    if k in ('Brush','Shrub'):
        for j in range(3): crown(m,.48*math.cos(j*2.1),.4,.49*math.sin(j*2.1),.68,
                                ['579f37','8bbd33','aad941'][j],lod)
        return
    for i in range((3,5,8)[lod]):
        a=i*2.4
        x,z=math.cos(a),math.sin(a)
        m.leaf((0,0,0),(x*.83,.61+.59*(i%2),z*.83),.187,'9bc346' if i%2 else '679d34')
        if k in ('Cattail','Reeds','Reedbed','WildOat') and i%2==0:
            m.rod((0,0,0),(x*.36,1.44,z*.36),.042,'93af33',.78,5)
            m.rod((x*.36,1.36,z*.36),(x*.41,1.78,z*.41),.094,'b77931',.67,6)
    if k in ('Flowers','Yarrow'):
        for i in range(3):
            x,z=.43*math.sin(i*2.1),.43*math.cos(i*2.1)
            m.ball(x,1,z,.19,'fff2b4' if i else 'ff8362')
            m.ball(x,1.16,z,.085,GOLD)


def boat(m,junk):
    for y,r,c in ((.23,1,'874027'),(.65,1.07,'cf712a'),(.89,1.09,'ffc047')):
        start=len(m.p)
        m.box(0,y,0,8.96*r,.35,2.31*r,c)
        for p in m.p[start:]:
            p[1]+=.76*(p[0]/5)**4
            p[2]*=1-.62*(p[0]/5)**4
    if junk:
        m.tub(0,.88,0,.157,4.91,WOOD)
        for j in range(5):
            m.box(.11,1.66+j*.823,math.sin(.72*j)*.62,5.66-.24*j,.92,.41,
                  'd8422c' if j in (0,4) else 'ffdfa2')
            m.box(.11,2.08+j*.823,math.sin(.72*j)*.62,5.8-.24*j,.133,.53,WOOD)
    else:
        for j in range(8):
            m.lathe((-.94+j*.48,.92,0),(.246,1.52,1.05),'e49a38',
                    [(-1,.8),(-.75,1),(.75,1),(1,.8)],12,axis=0)


def avenue(m):
    for i in range(28):
        z=-9.82-i*.743
        for j in range(3):
            m.box((j-1)*1.33,.016,z,1.318,.146,.73,'e7c499' if (i+j)%3 else 'dab386')
        for side in (-1,1):
            m.box(side*2.13,.046,z,.26,.228,.743,'b67d52')
    for j in range(4):
        for side in (-1,1):
            x,z=side*2.49,-11.1-j*5.88
            m.box(x,.29,z,.73,.58,.72,'c6b7a4')
            m.tub(x,.57,z,.103,1.44,RED)
            m.ball(x,1.89,z,.39,'ef4826')
            m.tub(x,2.2,z,.33,.13,GOLD)
            m.tub(x,1.33,z,.14,.26,GOLD)


def build(group):
    from q_buildings import Kit
    items={}
    for key,v,f in read(group):
        m=Kit()
        m.coarse=False
        k=key.removesuffix('Mid').removesuffix('Far')
        lod=0 if key.endswith('Far') else 1 if key.endswith('Mid') else 2
        rng=random.Random(k)
        if group=='Canopy': tree(m,k,lod)
        elif group=='Ridges' or k.startswith('Shoal'): ridge(m,k,lod,rng)
        elif group=='Avenue': avenue(m)
        else: garden(m,k,lod,rng)
        items[key]=m.bake(v['p'].min(0),v['p'].max(0))
    write(group,items)


def crossings():
    from q_buildings import Kit
    from natural_bridges import _arch, _road
    items={}
    for k,v,f in read('Bridges'):
        if k in ('Sampan','Junk'):
            m=Kit()
            m.coarse=False
            boat(m,k=='Junk')
            items[k]=m.bake(v['p'].min(0),v['p'].max(0))
            continue
        if k.startswith('BridgeTrestle'):
            # Keep the surveyed bends, foundations and rail heights.
            a=v.copy()
            norms=np.linalg.norm(a['n'],axis=1)
            if np.any(abs(norms-1)>1e-5):
                a['n']/=norms[:,None]
            rgb=a['c'][:,:3].astype(float)
            rgb[:]=np.where((rgb[:,0]>rgb[:,2]*1.12)[:,None],
                            np.array([189,102,45]),np.array([178,167,145]))
            a['c'][:,:3]=rgb
            items[k]=(a,f)
            continue
        stone=k=='ArchBridge'
        height=_arch if stone else _road
        c='b8aca1' if stone else 'a04e23'
        m=Shape()
        # Warp a continuous slab and separate stone courses onto the surveyed profile.
        for i in range(40):
            x=-4.875+.25*i
            t=.17+(.26+.06*abs(x) if stone else 0)
            m.beam((x,-t/2,0),(.132,t/2,1.36),
                   (c if i%3 else 'd9cbb6') if stone else (c if i%2 else 'bc7540'))
        for side in (-1,1):
            z=1.32*side
            for j in range(11):
                x=j-5
                if j<10:
                    m.beam((x+.5,.56,z),(.54,.134,.12),RED if stone else WOOD,0)
                    if not stone:
                        m.link((x,.06,z),(x+1,.51,z),.055,'884225')
                        m.link((x,.51,z),(x+1,.06,z),.055,'884225')
                    if stone:
                        m.beam((x+.5,.24,z),(.49,.26,.105),
                               ('c28c60','ddb17f','efca99')[j%3])
                if j%2==0:
                    x=max(-4.82,min(4.82,x))
                    m.beam((x,.37,z),(.14,.46,.135),c)
                    m.puff((x,.89,z),(.193,.19,.193),GOLD)
        if stone:
            # Radial voussoirs on each face follow the measured deck.
            for side in (-1,1):
                for j in range(25):
                    x=(j-12)*.36
                    start=len(m.p)
                    m.beam((x,-.42-.028*x*x,side*1.33),(.177,.27,.105),
                           ('d8cabc','cabbac','b8a699')[j%3])
                    for v in m.p[start:]:
                        v[1]-=.056*x*(v[0]-x)
            # A recessed shadow under the arch separates the warm stone ring
            # from the bright deck at the actual strategic camera angle.
            for side in (-1,1):
                for j in range(19):
                    x=(j-9)*.43
                    m.beam((x,-.78-.035*x*x,side*1.345),(.211,.115,.055),
                           '8f654b' if j%2 else 'a97853')
        for xyz in m.p:
            xyz[1]+=height(xyz[0])
        for x in ([-4.3,4.3] if stone else [-4.45,-2.5,0,2.5,4.45]):
            low=-4.35 if k=='BridgeCreek' else -.56
            top=height(x)-.14
            for z in (-1,1):
                m.beam((x,(low+top)*.5,z),(.46 if stone else .14,(top-low)*.5,.25),c)
        items[k]=m.bake()
    write('Bridges',items)



if __name__=='__main__':
    crossings()
    for group in ('Ridges','Canopy','Herbs','Avenue'):
        build(group)
    from q_buildings import bake_all
    bake_all()
