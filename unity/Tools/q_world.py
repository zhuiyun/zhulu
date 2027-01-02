"""Bake rounded campaign models into the existing Unity vertex format.
Run with Python + NumPy after the Blender campaign export. Read only the old
bounds and keys, update only walkable widths in ZCP1 packets.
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


def cloud_pine(m,lod,old):
    # Bent trunk, offset branches and horizontal fans, all tiers sharing anchors.
    trunk=[(0,-.16,0),(-.38,1.54,.08),(.51,2.52,-.16),(.13,3.64,0),(.81,4.51,.08)]
    for i,(a,b) in enumerate(zip(trunk,trunk[1:])):
        m.rod(a,b,.42-.067*i,'795037',.71,5+lod)
    for i,(x,y,z,r) in enumerate([(-1.56,2.73,-.17,1.42),(1.59,3.45,-.61,1.26),
                                 (-.76,3.78,1.06,1.32),(.68,4.53,.13,1.56)]):
        m.rod(trunk[min(i+1,3)],(x,y,z),.18,'855435',.5,5)
        for j in range((1,3,5)[lod]):
            a=2.4*j
            size=r*(1 if j==0 else .55)
            cx=x+(0 if not j else .59*r*math.cos(a))
            cz=z+(0 if not j else .59*r*math.sin(a))
            cy=y+(.08 if not j else -.01*j)
            start=len(m.p)
            m.puff((cx,cy,cz),(size,size*.46,size*.93),'34725c',6+lod)
            for t,(_,h,_) in enumerate(m.p[start:],start):
                if h>cy+.15*size:
                    m.c[t]=bytes.fromhex(('709e54' if old else '95b952') if i==3 or j%2 else '4b9365')
                elif h<cy:
                    m.c[t]=bytes.fromhex('265947')


def blade(m,base,angle,length,rise,arch,width,shade,tip):
    # Four-sided, folded leaf with a curved spine. Give the back a real surface
    # so that the blades stay visible when orbiting above a willow or reed bed.
    x,y,z=base
    u,w=math.cos(angle),math.sin(angle)
    start=len(m.p)
    for i,(t,size) in enumerate(((0,.13),(.28,.91),(.6,1.),(1,.038))):
        dy=rise+4*arch*(1-2*t)
        inv=.26/math.hypot(length,dy)
        h=y+rise*t+arch*4*t*(1-t)
        for j,(side,rib) in enumerate(((1,0),(0,1),(-1,0),(0,-1))):
            off=width*size*side
            a=width*size*rib*inv
            d=t*length+dy*a
            m.p.append([x+u*d+w*off,h-length*a,z+w*d-u*off])
            m.c.append(bytes.fromhex(tip if i>=2 or (i and rib<0) else shade))
            if i:
                b=start+4*(i-1)
                c=b+(j+1)%4
                m.f.extend(((b+j,b+j+4,c),(c,b+j+4,c+4)))
    for j in (1,2):
        m.f.extend(((start,start+j,start+j+1),(start+12,start+13+j,start+12+j)))


def bamboo(m,lod):
    for i,(x,z,h) in enumerate(((-1,.09,5.57),(.45,.68,6.38),(1.11,-.48,4.27),
                                 (-.17,-.72,4.84),(-1.32,.91,3.48))[:3+lod]):
        def point(t):
            r=.45+.29*t+.26*t*t
            return (x*r,h*t,z*r)
        if lod:
            mid=point(.56)
            m.rod(point(0),mid,.154,'68913f',.94,6)
            m.rod(mid,point(1),.15,'90ae40',.72,6)
            for j in range(1,5):
                t=.18*j
                m.link(point(t),point(t+.02),.176-.034*t,'e4d886')
        else:
            m.link(point(0),point(1),.14,'7f9f44')
        # A pair of spreading fans and a shorter, darker branch below.
        for j in range(1+lod):
            a=2.37*i+2.73*j
            q=point((.985,.79,.58)[j])
            r=(.13,.63,.87)[j]
            b=(q[0]+r*math.cos(a),q[1]+.27,q[2]+r*math.sin(a))
            m.link(q,b,.058,'739044')
            for k in range(-1,2):
                blade(m,b,a+.85*k,(1.21-.25*abs(k))*(1-.1*j),.36-.51*abs(k)-.23*j,
                      .28,.203,'468440',('99c843','c0d850','77b646')[k+1])


def broadleaf(m,k,lod,bark):
    colors,spread,tilt,phase={
        'Elm':    (('548042','83aa44','c5d954'),1., .28,.65),
        'Gold':   (('80943b','b5c448','e4d960'),1.,-.22,1.2),
        'Green':  (('28684a','489355','98bf45'),1.11,-.52,.13),
        'Willow': (('438054','69a951','afd747'),1.18,.62,1.55),
        'Sapling':(('587f3a','88b945','cdd957'),.88,-.35,2.74),
    }[k]
    willow=k=='Willow'
    elbow=(tilt,1.73,.12)
    m.rod((0,-.14,0),elbow,.43,bark,.84,6)
    m.rod(elbow,(-tilt*.35,4.06,.04),.34,'8a5533',.63,6)
    if lod==2:
        for i in range(4):
            u=phase+i*math.pi/2
            m.link((tilt*.28,.6,0),(.72*math.cos(u),.079,.72*math.sin(u)),.175,bark)
    # Place the same main branches in near and mid views. Sizes and height
    # offset vary between species; large trunks no longer end in a single ball.
    lobes=4 if k=='Sapling' else 5
    for i in range(lobes):
        a=i*math.tau/lobes+phase
        r=spread*(1.28+.26*math.sin(a+phase))
        size=1.39+.16*math.sin(3*a+phase)
        x,z=math.cos(a)*r,math.sin(a)*r
        y=3.51+.26*math.cos(2*a)+.34*math.sin(a+phase)
        if lod:
            m.link(elbow,(x,y,z),.18 if k=='Sapling' else .21,bark)
        start=len(m.p)
        m.puff((x,y,z),(size,.73*size,size*.96),colors[0],(5,7,10)[lod])
        for t,(_,h,_) in enumerate(m.p[start:],start):
            if h>=y:
                m.c[t]=bytes.fromhex(colors[2 if h>y+.64*size else 1])
        if lod:
            b=a+.49
            r=.75+.17*math.sin(2*a)
            m.puff((x+.91*math.cos(b),y+.11,z+.91*math.sin(b)),(r,r*.76,r),colors[1],6)
        if willow:
            for j in range((1,2,4)[lod]):
                b=a+(j*.49-.72 if lod==2 else .66*j)
                length=1.75+.71*math.cos(i+2.7*j)
                blade(m,(x+.6*math.cos(b),y+.47,z+.6*math.sin(b)),b,
                      1.26-.14*(j%3),-length-.63,.71,.327,colors[1],colors[2])
        elif lod==2:
            for j in (-1,1):
                b=a+j*.51
                r=.49+.12*math.cos(i+j)
                m.puff((x+r*math.cos(b),y+.84,z+r*math.sin(b)),(r,.72*r,r),colors[2],6)
    crown(m,-tilt*.35,4.48,.04,1.73,colors[1],lod,.74)
    if lod:
        for j in range(3 if lod==1 else 5):
            a=j*2.4+phase
            r=1.04+.15*math.cos(a)
            m.puff((math.cos(a),5.02+.27*math.sin(2*a),math.sin(a)),
                   (r,r*.72,r),colors[2],8 if lod==2 else 6)


def fir(m,lod,bark):
    m.rod((0,-.13,0),(.21,5.41,.09),.42,bark,.48,6)
    for i in range(3):
        r=2.39-.46*i
        y=1.28+i*1.57
        n=(8,12,18)[lod]
        start=len(m.p)
        m.lathe((.1*i,y,0),(r,3.03,r),('296549','43874c','72a846')[i],
                [(0,.78),(.136,1),(.58,.66),(.94,.25),(1,.08)],n,.94)
        for t,v in enumerate(m.p[start:]):
            fold=math.sin(5*math.tau*(t%n)/n+.94*i)
            v[1]+=.21*fold*max(0,1-(v[1]-y)*.49)
            if t>=n*2 or (t>=n and fold>.46):
                m.c[start+t]=bytes.fromhex(('508d50','7dae46','b8cf57')[i])
        if lod==2:
            for j in range(6):
                a=(j+i*.5)*math.tau/6
                x,z=.73*r*math.cos(a),.73*r*math.sin(a)
                m.lathe((x,y+.16,z),(.35*r,1.4,.36*r),('437b49','5a984a','90bb4c')[i],
                        [(-.09,.53),(.15,1),(.59,.73),(1,.071)],7)


def tree(m,k,lod):
    bark='86502e'
    if k=='Bamboo':
        bamboo(m,lod)
        return
    if k in ('Maple','Birch'):
        # The slender blossom tree and the spreading peach have different
        # forks. Far views keep each limb and a single shaded crown per limb.
        slender=k=='Birch'
        palette=('ffdfcd','ffb4ac','ff9e99') if slender else ('ffcfb8','ffa09b','fa8c87')
        pivot=(.26,1.63,.2)
        if lod: m.rod((0,-.1,0),pivot,.48,bark,.75)
        else: m.link((0,-.1,0),pivot,.41,bark)
        for i in range(5):
            a=i*2.4+(.42 if slender else 1.14)
            r=(1.96,1.76,1.81,1.33,.76)[i]
            x,z=math.cos(a)*r,math.sin(a)*r
            y=3.15+i*(.54 if slender else .37)
            elbow=(x*.68,y-1.18,z*.68)
            if not lod:
                m.link(pivot,(x,y,z),.21,bark)
                start=len(m.p)
                m.puff((x,y,z),(1.48,1.16,1.45),'e77f79',6)
                for j,p in enumerate(m.p[start:],start):
                    if p[1]>=y: m.c[j]=bytes.fromhex(palette[int(p[1]==y)])
                continue
            m.rod(pivot,elbow,.24,bark,.8,5)
            m.rod(elbow,(x,y,z),.19,bark,.49,5)
            m.puff((x,y,z),(1.36,.81,1.23),'e47c79',6+lod)
            for j in range(4 if lod==1 else 8):
                u=a+2.4*j
                d=.86 if j else 0
                px,pz=x+d*math.cos(u),z+d*math.sin(u)
                t=.6+.11*math.sin(j*3.2+i)
                m.puff((px,y+(.81 if j==0 else .32*math.cos(2*u)+.28),pz),
                       (t,.83*t,t),palette[j%3],6)
        return
    if k in ('Pine','OldPine'):
        cloud_pine(m,lod,k=='OldPine')
        return
    if k=='Evergreen':
        fir(m,lod,bark)
    else:
        broadleaf(m,k,lod,bark)


# Local metres. Ridges are scaled much more along the contour than vertically.
# Leave the survey height and footprint intact and continue the lowest course
# below the steepest downhill face. Checked on all three LODs in test_q_landscape.
RIDGE_ROOT=-38.


def ridge(m,k,lod,rng):
    if k.startswith(('Boulder','Shoal')):
        # Rounded, asymmetric river rocks. Give each outcrop a different
        # shoulder and continue its moss down the lit side of the stone.
        moss=k.startswith('Boulder')
        phase={'BoulderA':.32,'BoulderB':1.47,'BoulderC':3.84,'ShoalA':1.1,'ShoalB':2.67}[k]
        n=(6,9,12)[lod]
        start=len(m.p)
        m.lathe((0,-.32,0),(1.21,1.23,1.21),'858f83',
                [(0,.86),(.19,1),(.49,.94),(.77,.79),(.94,.52),(1,.27)],n,.81)
        for j,p in enumerate(m.p[start:]):
            a=math.tau*(j%n)/n
            h=(p[1]+.32)/1.23
            fold=math.cos(3*a+phase)
            p[0]=p[0]*(1+.09*fold)+.45*math.cos(phase)*h
            p[2]=p[2]*(1+.12*fold)+.35*math.sin(phase)*h
            p[1]-=h*(.14*math.cos(a+phase)+.048*fold)
            t=j//n
            gradient=('788780','8b988b','acafa0','c9c4ac','dbd1b3','e3d8bb')
            if moss and (t>3 or t==3 and fold>.04):
                m.c[start+j]=bytes.fromhex(('719848','a4bd54','c3d767')[t-3])
            else: m.c[start+j]=bytes.fromhex(gradient[t])
        if lod:
            for t in range(3):
                a=t*2.1+phase
                r=(.45,.67,.91)[t]
                m.puff((math.cos(a),-.21+.14*t,math.sin(a)),(r,.73*r,.81*r),
                       ('dbcaac','aab199','beb6a1')[t],6 if lod==1 else 8,.79)
        return
    # Overlapping spurs descend from a common saddle. Maintain the same summit
    # and drainage directions even when the intermediate rings are stripped.
    snow=k.startswith('Snow')
    cliff=k.startswith('Cliff')
    mirror=-1 if k.endswith('B') else 1
    height=2.15 if cliff else 3.75
    flanks=[(-.32,.14,1.15,1),(.83,-.13,.89,.71),(-1.18,-.24,.64,.56)]
    if k.endswith('C'): flanks=[(.06,.13,1.22,.85),(-1.04,-.14,.87,.76),(1.18,-.18,.68,.61)]
    # Dark fractured beds at the foot, warm sunlit granite above. The
    # repeated inward steps are eroded seams, not independent stacked rocks.
    rock=('39494b','56625e','76817c','979d8d','b6b4a0')
    if snow: rock=('344554','506171','758691','9caab0','c7d1d0')
    moss=('dbe7ee','fffef8') if snow else ('667e3e','98a94e')
    rings=[(0,1.25),(.21,1.19),(.35,1.09),(.375,1.01),(.49,.93),(.535,.81),
           (.66,.74),(.69,.62),(.78,.56),(.815,.47),(.89,.38),(.95,.26),(.985,.14),(1,.047)]
    if cliff:
        rings=[(y,max(radius, .48+.035*(12-i)) if i<13 else .28) for i,(y,radius) in enumerate(rings)]
    for j,(x,z,r,h) in enumerate(flanks):
        n=(7,12,22 if snow else 21)[lod]
        lean=rng.uniform(-.40,.40)
        phase=rng.uniform(0,math.tau)
        rows=((0,1,5,9,13),(0,1,3,4,5,7,9,11,13),range(len(rings)))[lod]
        start=len(m.p)
        m.lathe((mirror*x,0,z),(r,height*h,r*.89),rock[0],[(-1,1)]+[rings[i] for i in rows],n)
        for t,point in enumerate(m.p[start+n:]):
            row=rows[t//n]
            a=math.tau*(t%n)/n
            y=rings[row][0]
            # Continuous ribs follow the fall line. Keep the summit convex
            # so its closing fan stays outward-facing at every LOD.
            fold=math.cos(5*a+phase+.55*y)
            ravine=max(0,math.cos(4*a+phase-.32*y))**6
            scree=math.sin(9*a+2*phase+y*4)*math.sin(math.pi*y)
            wave=math.sin(3*a+phase)
            relief=.21*fold+.105*wave-.23*ravine+.062*scree
            radius=r*rings[row][1]*(1+relief*min(1,8*(1-y)))
            point[0]=mirror*x+radius*math.cos(a)+lean*y
            point[2]=z+radius*.89*math.sin(a)+.11*math.sin(y*3+phase)
            point[1]=height*h*(y+(.055*wave+.026*fold-.038*ravine)*math.sin(math.pi*y)
                                 +.045*math.cos(a+phase)*y*(1-y))
            light=.52-.24*math.cos(a)+.17*fold+.09*wave
            tone=max(0,min(4,int(3.8*light+1.9*y-1.18)))
            # Snow descends into gullies. Vegetation follows flatter benches,
            # leaving the steep bedrock and exposed high crests bare.
            cap=(y>.65+.13*wave-.15*ravine+.10*(1-h)) if snow else (
                (cliff and row>=11) or (row in (3,5,7,9) and wave>.12 and fold<.55))
            base=bytes.fromhex(moss[int(light>.55)] if cap else rock[tone])
            shade=1-.20*ravine-.048*(row in (2,4,6,8))+.055*scree
            if row==0:
                # Follow each rib down, with the first horizontal cap safely
                # underground. The transition still catches light from the valley.
                m.p[start+t]=[point[0],-1,point[2]]
                base=bytes(round(.64*a+.36*b) for a,b in zip(base,(103,124,116)))
                m.c[start+t]=bytes(round(.79*value*shade) for value in base)
            m.c[start+n+t]=bytes(min(255,round(value*shade)) for value in base)
    if lod and not snow:
        # A wind-pruned pine on a shoulder, kept below the highest crest.
        x,z,y=mirror*.87,-.32,height*(.74 if cliff and k.endswith('C') else .68)
        a=(mirror*.69,y-.62,-.13)
        b=(x+.32*mirror,y+.18,z)
        c=(x+.19*mirror,y+.44,z)
        m.rod(a,b,.071,'785044',.8,5)
        m.rod(b,c,.055,'694738',.7,5)
        for dx,dy,dz,r,col in [(.44,.2,0,.32,'36735c'),(-.08,.34,-.04,.29,'46815e'),(.24,.49,.04,.36,'609659')]:
            m.puff((x+mirror*dx,y+dy,z+dz),(r,r*.43,r*.83),col,6)
            if lod==2:
                m.puff((x+mirror*dx,y+dy+.082,z+dz),(r*.73,r*.31,r*.63),'8eb554',6)


def garden(m,k,lod,rng):
    if k=='Ore':
        for i,(x,z,h,lean) in enumerate(((0,.39,2.23,-.28),(-.78,-.17,1.44,-.43),(.66,-.47,1.11,.47))):
            a=len(m.p)
            m.lathe((x,0,z),(.84,h,.79),('566879','7b8991','a89883')[i],
                    [(0,1),(.46,.95),(.86,.71),(1,.42)],8,.68)
            for j,p in enumerate(m.p[a:],a):
                p[0]+=lean*p[1]/h
                if p[1]>.8*h: m.c[j]=bytes.fromhex('bdc6b7')
        for x,y,z in ((-.48,.92,-.72),(-.09,1.07,-.63),(.31,.81,-.76)):
            m.lathe((x,y,z),(.236,.47,.214),GOLD,[(-1,.72),(.45,1),(1,.36)],6,.77)
        return
    if k=='Wood':
        for i,(x,y) in enumerate(((-.53,.52),(.53,.52),(0,1.39))):
            size=1.08+i*.11
            m.rod((x,y,-size),(x,y,size),.546,('a65b32','9b532e','b06431')[i])
            for side in (-1,1):
                for j,(r,c) in enumerate(((.412,'ffd487'),(.234,'d78a4f'),(.151,'ffcf84'))):
                    m.link((x,y,(size-.04)*side),(x,y,(size+.03+.011*j)*side),r,c)
        for z in (-.69,.69):
            m.rod((-1.03,.68,z),(-.37,1.77,z),.087,'dbab6a',1,6)
            m.rod((1.03,.68,z),(.37,1.77,z),.087,'dbab6a',1,6)
            m.link((-.39,1.78,z),(.39,1.78,z),.091,'ffe09b')
        for j in range(4):
            blade(m,(.91,.12,-.34),j*1.63,.61,.56+.28*(j%2),.23,.21,'669047','a6c346')
        return
    if k.startswith('Field') or k=='Food':
        m.coarse=lod==0
        m.mill(k,lod,False)
        return
    if k in ('Shingle','Foreshore','MossBank'):
        palette={'Shingle':('8e9489','aca699','d2c6a9'),
                 'Foreshore':('b79573','dfbf83','f5d79e'),
                 'MossBank':('638950','8ba94e','c3cf63')}[k]
        for j in range(3 if lod==1 else 5):
            x,z,r=((-0.41,-.09,.65),(.41,.08,.62),(.08,-.48,.36),(-.77,.47,.31),(.85,-.4,.25))[j]
            m.puff((x,.16*r,z),(r,.43*r,r*.81),palette[(j+1)%3],5,.76)
        return
    if k in ('Brush','Shrub'):
        for i in range(3):
            a=i*2.1+.45
            x,z=.49*math.cos(a),.49*math.sin(a)
            y=.44+.34*math.sin(a)
            m.puff((x,y,z),(.82,.64,.81),('4b833f','6f9d40','9fbb46')[i],7)
            if lod==2:
                m.puff((x-.11,y+.43,z),(.51,.34,.49),'b0cd57' if i else '76ad42',6)
                if k=='Brush':
                    blade(m,(x,y+.29,z),a,.53,.41,.21,.19,'74ad42','c5d961')
                else:
                    m.puff((x*2,y+.43,z*2),(.17,.18,.17),'f19461',6)
        return
    # Distinct local colours for grasses in meadows and at the waterline.
    # The arched ivory heads above the rushes echo the riverbank concept.
    palette={'Bracken':('3c8547','8db842'),'Fescue':('689836','cbcf46'),
             'Sedge':('639342','aec751'),'Tuft':('81aa3b','d7dc62'),
             'WildOat':('89a437','e5c454'),'Reedbed':('3c7d51','83b962')}
    shade,light=palette.get(k,('548a3f','b7cb55'))
    for i in range(5 if lod==1 else 9):
        a=i*2.4+rng.uniform(-.24,.24)
        q=.16 if k in ('Flowers','Yarrow') else .1
        base=(q*math.cos(a),0,q*math.sin(a))
        blade(m,base,a,.94-.13*(i%3),rng.uniform(.54,1.33),.37,.167,shade,light)
    if k in ('Cattail','Reeds','Reedbed','WildOat'):
        for i in range(2 if lod==1 else 4):
            a=2.4*i
            h=1.17+.14*i
            x,z=.33*math.cos(a),.33*math.sin(a)
            start=(x,h,z)
            m.link((0,0,0),start,.041,'91af49')
            if k=='Cattail':
                m.rod(start,(x*1.4,h+.44,z*1.4),.092,'ab5936',.91,6)
            else:
                blade(m,start,a,.37,.47,.092,.152,'dbb869' if k=='WildOat' else 'f6dfb7','fff3d0')
    if k in ('Flowers','Yarrow'):
        for i in range(2 if lod==1 else 3):
            x,z=.57*math.sin(i*2.1),.57*math.cos(i*2.1)
            y=.91+.18*i
            m.link((0,0,0),(x,y,z),.048,'77a441')
            c='fff2d9' if k=='Yarrow' else ('ff8a86','fff0db','ffb2a0')[i]
            if lod==2:
                for t in range(5):
                    u=t*math.tau/5
                    m.puff((x+.189*math.sin(u),y+.044,z+.189*math.cos(u)),(.157,.092,.157),c,6)
            else:
                m.puff((x,y,z),(.324,.105,.324),c,6)
            m.puff((x,y+.124,z),(.142,.095,.142),GOLD,6)


def ferry_boat(m):
    # A shallow river hull, curved gunwales and a small raised steering deck.
    def sheer(x):
        return (.52+.19*x/4.88)*(x/4.88)**4
    def breadth(x):
        return 1.18-.94*(x/4.88)**4
    for y,half,width,col in ((.31,.29,.89,'774731'),(.68,.16,1.,'a45d30'),
                             (.88,.066,1.04,'edb35b'),(1.01,.09,1.01,'814427')):
        a=len(m.p)
        m.lathe((0,y,0),(4.88,half,width),col,
                [(u,1-.8*u**4) for u in np.linspace(-1,1,23)],10,.49,axis=0)
        for p in m.p[a:]:
            p[2]*=1.18*(1-.22*max(0,.67-p[1]))
            p[1]+=sheer(p[0])
    for j in range(-10,11):
        x=j*.422
        m.beam((x,1.107+sheer(x),0),(.217,.055,breadth(x)*.88),
               'd9934d' if j%2 else 'e9ab60',roundness=.12)
    for sign in (-1,1):
        # Tie the narrowing side strakes into a continuous stem at the ends.
        end=4.73*sign
        m.rod((4.46*sign,.55+sheer(end),0),(4.91*sign,1.42+sheer(end),0),
              .391,'95542c',.51)
        m.tub(4.86*sign,1.29+sheer(end),0,.23,.124,'e8ab50')
        def rail(t):
            return (t,1.19+sheer(t),sign*breadth(t))
        for i in range(20):
            x=(i-10)*.475
            m.link(rail(x),rail(x+.475),.086,'e2a452')
        m.link((-3.6,1.39,sign*.71),(-2.42,1.39,sign*.71),.092,'72452a')
        m.link((-.15,5.38,-.01),(sign*3.67,1.33,-.11),.033,'d6af76')
        m.rod((sign*3.72,1.24,.02),(sign*3.72,1.78,.02),.118,WOOD,.93,6)
        m.link((sign*3.72,1.68,.02),(sign*3.72,1.78,.02),.138,'f7bf59')
    m.box(-3.04,1.355,0,1.31,.23,1.38,'ac632f')
    for j in range(2):
        m.tub(-2.66+j*.64,1.47,-.04,.298,.49,'d99545')
        for y in (1.54,1.85): m.tub(-2.66+j*.64,y,-.04,.31,.06,'775235')
    m.tub(-.15,1.,-.015,.129,4.88,'734128',.78)
    m.flag(-.15,5.57,-.015,1.04,'4179ac')
    # A continuous cloth surface with a shallow billow between the five
    # battens. Separate front/back vertices preserve normals under rotation.
    def silk(u,v):
        return (.14-.33*v+(2.28-.39*v)*u,
                1.98+3.42*v+(.31+.17*v)*u+.065*u*u,
                .116+.46*(1-u*u)+.082*math.sin(math.pi*4*v)**2)
    for side in (-1,1):
        for j in range(13):
            for i in range(13):
                x,y,z=silk(i/6-1,j/12)
                m.p.append([x,y,z+side*.028])
                m.c.append(bytes.fromhex('f5cf86' if i in (0,12) or j%3==0 else
                                         'fff1c0' if j>6 else 'ffe3a0'))
                if i and j:
                    p=len(m.p)-1
                    b,c=(p-1,p-13) if side==1 else (p-13,p-1)
                    m.f.extend(((p,b,c),(b,p-14,c)))
    for j in range(5):
        mid=silk(0,j/4)
        m.link((-.15,mid[1],0),mid,.043,'a16838')
        for i in range(12):
            m.link(silk(i/6-1,j/4),silk((i+1)/6-1,j/4),.048,'b16e34')
    for u in (-1,1):
        for j in range(4): m.link(silk(u,j/4),silk(u,(j+1)/4),.054,'925530')


def sampan(m):
    # Sweep a changing cross-section from stern to prow.
    for y,h,r,c in ((.21,.22,.85,'703425'),(.51,.13,.96,'bb5825'),
                    (.68,.048,1,'ffb530'),(.85,.14,1.04,'903821'),(1.01,.054,1.06,'e99438')):
        start=len(m.p)
        m.lathe((0,y,0),(4.67*r,h,1.19*r),c,
                [(u,1-.82*u**4) for u in np.linspace(-1,1,25)],12,.27,axis=0)
        for p in m.p[start:]:
            p[1]+=.97*(p[0]/5)**4
    for j in range(-10,11):
        x=j*.375
        m.box(x,1.067+.97*(x/5)**4,0,.365,.09,2.18*(1-.82*(x/5)**4),
              'e0a15b' if j%2 else 'f2bf72')
    for side in (-1,1):
        for i in range(-3,4):
            m.tub(i,1.02,side*1.07,.074,.45,RED)
            m.tub(i,1.44,side*1.07,.088,.07,GOLD)
        m.rod((-3,1.34,side*1.07),(3,1.34,side*1.07),.071,WOOD)
    # Woven canopy with an open end. Keep enough space underneath to see
    # the back of the boat, even on a steep camera.
    for i in range(7):
        a=-1.44+i*.54
        def edge(t):
            return (a,1.22+1.39*math.sin(t),1.02*math.cos(t))
        for j in range(8):
            u,v=j*math.pi/8,(j+1)*math.pi/8
            start=len(m.p)
            m.rod(edge(u),edge(v),.129,'e6aa58' if (i+j)%2 else 'efbb67',1,5)
            for p in m.p[start:]:
                p[0]=a+(p[0]-a)*2.72
    for x in (-1.69,.18,2.05):
        def rib(t):
            return (x,1.22+1.49*math.sin(t),1.09*math.cos(t))
        for j in range(8):
            m.link(rib(j*math.pi/8),rib((j+1)*math.pi/8),.072,'7c462b')
    m.rod((-3.67,1.29,.07),(-3.67,2.63,.07),.059,WOOD)
    m.link((-3.75,2.57,.07),(-3.02,2.57,.07),.058,WOOD)
    m.rod((-3.21,1.96,.07),(-3.21,2.54,.07),.2,RED)
    m.tub(-3.21,2.39,.07,.189,.089,'ffcc55')
    m.rod((3.17,1.27,-.2),(1.1,.48,-2.27),.067,'84492d')
    m.rod((1.67,.7,-1.7),(.79,.37,-2.58),.106,'a86836',1.67)


def avenue(m):
    # Warm staggered flagstones and paired red lanterns. Keep the top of the
    # stone course at the original height for WalkingHeight and footstep audio.
    for i in range(28):
        z=-9.82-i*.743
        for j in range(3):
            x=(j-1)*1.33
            c=('edd7b5','efdcbc','e3c9aa','f4e1c4')[(3*i+j)%4]
            if i%4==1 and j==1:
                for s in (-1,1): m.box(x+s*.333,.016,z,.65,.146,.73,c)
            else:
                m.box(x,.016,z,1.318,.146,.73,c)
        for side in (-1,1):
            m.box(side*2.13,.046,z,.26,.228,.743,'b7a68c' if i%2 else 'bcae99')
    for j in range(4):
        for side in (-1,1):
            x,z=side*2.49,-11.1-j*5.88
            m.box(x,.23,z,.73,.46,.72,'bbad9a')
            m.box(x,.51,z,.65,.13,.64,'ead6b1')
            m.tub(x,.57,z,.116,1.07,'a4462c')
            m.tub(x,1.36,z,.181,.24,GOLD)
            m.lathe((x,1.86,z),(.379,.39,.379),'fa5a37',
                    [(-1,.52),(-.72,.9),(0,1),(.72,.9),(1,.52)],12)
            for y in (1.54,2.13):
                m.tub(x,y,z,.279,.079,'f0b13c')
            m.lathe((x,2.21,z),(.433,.29,.433),'336f71',
                    [(0,.93),(.14,1),(.61,.49),(1,.16)],12,.48,upturn=.29)
            m.puff((x,2.51,z),(.098,.112,.098),'fcc45a',6)


def rock_planes(v,f):
    # Split the corners for a brushed change of value along the rock folds.
    # Blending normals keeps the slopes soft and the crest continuous.
    a,b,c=v['p'][f.T]
    normal=np.cross(b-a,c-a)
    normal/=np.linalg.norm(normal,axis=1)[:,None]
    out=v[f.ravel()].copy()
    n=out['n']
    n[:]=n*.40+normal.repeat(3,axis=0)*.60
    n/=np.linalg.norm(n,axis=1)[:,None]
    return out,np.arange(len(out),dtype='<u4').reshape(-1,3)


def build(group):
    from q_spring import Kit,DistantKit
    items={}
    for key,v,f in read(group):
        m=DistantKit() if key.startswith('Field') and key.endswith('Far') else Kit()
        m.coarse=False
        k=key.removesuffix('Mid').removesuffix('Far')
        lod=0 if key.endswith('Far') else 1 if key.endswith('Mid') else 2
        rng=random.Random(k)
        if group=='Canopy': tree(m,k,lod)
        elif group=='Ridges' or k.startswith('Shoal'): ridge(m,k,lod,rng)
        elif group=='Avenue': avenue(m)
        else: garden(m,k,lod,rng)
        lo,hi=v['p'].min(0),v['p'].max(0)
        if k.startswith(('Cliff','Peak','Snow')):
            # Old packs start at the first course. Rebaked packs also contain
            # the underground loop, which must not stretch the visible mesh.
            heights=v['p'][:,1]
            lo[1]=heights[heights>RIDGE_ROOT].min()
            points=np.asarray(m.p)
            buried=points[:,1]<0
            points[buried,1]=(RIDGE_ROOT-float(lo[1]))*points[:,1].max()/(float(hi[1])-float(lo[1]))
            m.p=points
            lo[1]=RIDGE_ROOT
        mesh=m.bake(lo,hi)
        items[key]=rock_planes(*mesh) if lod and k.startswith(('Cliff','Peak','Snow')) else mesh
    write(group,items)


def bridge_scale(x):
    # Transition over the final 1.6 local units at either bank.
    t=max(0,min(1,(5-abs(x))/1.6))
    return 1.12+.58*t*t*(3-2*t)


def prepare_decks():
    # Update the straight spans in place. The three bent trestles are unique
    # meshes built from their measured centre lines in the same scatter files.
    max_grade=math.tan(math.radians(19.5))
    trestles={}
    for tile in range(16):
        path=ROOT/f'CampaignProps4_{tile}.bytes'
        original=gzip.decompress(path.read_bytes())
        data=bytearray(original)
        _,_,groups,count=struct.unpack_from('<4sBHH',data)
        off=9
        spans=[]
        for _ in range(groups):
            off+=1+data[off]
            name=data[off+1:off+1+data[off]].decode()
            off+=1+data[off]
            n=struct.unpack_from('<I',data,off)[0]
            off+=4
            if name.startswith(('Bridge','ArchBridge')):
                for idx in range(off,off+n*28,28):
                    spans.append((name,idx,*struct.unpack_from('<7f',data,idx)))
            off+=28*n
        for _ in range(count):
            n=struct.unpack_from('<H',data,off)[0]
            off+=2
            samples=np.frombuffer(data,'<f4',n*4,off).reshape(-1,4)
            off+=16*n
            u,v=map(float,samples[n//2,:2])
            span=min(spans,key=lambda s:math.hypot(u-s[2],v+s[4]))
            spans.remove(span)
            name,idx,x,h,z,yaw,sx,sy,sz=span
            assert math.hypot(u-x,v+z)<.7
            survey=samples.astype(float)
            if name.startswith('BridgeTrestle_'):
                assert name not in trestles and (yaw,sx,sy,sz)==(0,1,1,1)
                # Change east, south, elevation to the local X, Y, Z frame.
                line=survey[:,[0,2,1]]
                line[:,2]*=-1
                trestles[name]=(line-[x,h,z],survey[:,3])
                continue
            assert n in (42,56)
            step=np.diff(survey[:,:3],axis=0)
            slope=np.max(np.abs(step[:,2])/np.hypot(step[:,0],step[:,1]))
            if slope>max_grade+.00001:
                flatten=max_grade/slope
                pivot=survey[0,2]
                struct.pack_into('<f',data,idx+4,pivot+(h-pivot)*flatten)
                struct.pack_into('<f',data,idx+20,sy*flatten)
                samples[:,2]=pivot+(survey[:,2]-pivot)*flatten
            w=sz*(1.14 if name=='ArchBridge' else 1.09)
            for j,(a,b) in enumerate(survey[:,:2]):
                samples[j,3]=w*bridge_scale(math.hypot(a-x,b+z)/sx)
        assert not spans and off==len(data)
        if data!=original: path.write_bytes(gzip.compress(data,6,mtime=0))
    return trestles


def trestle(path,width):
    m=Shape()
    # Average over ~2.2 units on each side of a joint so inner boards cannot
    # double back in a tight turn. Keep every survey sample on the deck.
    end=len(path)-1
    t=np.arange(end+1)
    d=path[np.minimum(end,t+6)]-path[np.maximum(0,t-6)]
    d[:,1]=0
    d/=np.linalg.norm(d,axis=1)[:,None]
    right=np.cross(np.array([0,1,0]),d)
    def point(i,w,h):
        return path[i]+w*right[i]+(0,h,0)
    def quad(a,b,c,d,color):
        q=len(m.p)
        m.p.extend(p.tolist() for p in (a,b,c,d))
        m.c.extend([bytes.fromhex(color)]*4)
        m.f.extend(((q,q+1,q+2),(q,q+2,q+3)))
    # Both boards use exactly the same two edge points at a joint. Set the
    # ends on solid timber; avoid coplanar interior faces along the path.
    down=np.array((0,-.163,0))
    for i in range(end):
        j=i+1
        l,r=(point(i,s*(width[i]+.4),0) for s in (-1,1))
        a,b=(point(j,s*(width[j]+.4),0) for s in (-1,1))
        assert np.dot(a-l,d[i])>0 and np.dot(b-r,d[i])>0
        quad(l,a,b,r,('df9f53','edb568','cf8749','e8a960')[i%4])
        quad(l+down,r+down,b+down,a+down,'845036')
        quad(l,l+down,a+down,a,'b46b39')
        quad(r,b,b+down,r+down,'b46b39')
        if i==0: quad(l+down,l,r,r+down,'a66941')
        if j==end: quad(a+down,b+down,b,a,'a66941')
    def rails(first,last,u):
        # Subdivide a rail wherever a straight chord would cut the inside
        # of the walkable path. Most adjacent posts need only one span.
        a,b=point(first,u,0),point(last,u,0)
        for j in range(first+1,last):
            err=point(j,u,0)-(a+(b-a)*(j-first)/(last-first))
            if np.linalg.norm(err)>.036:
                mid=(first+last)//2
                rails(first,mid,u)
                rails(mid,last,u)
                return
        for h,r,c in ((.55,.084,'a95231'),(.25,.059,'cd8742')):
            m.link(point(first,u,h),point(last,u,h),r,c)
    # A full bent every third railing section, plus a pair at the banks.
    last=0
    joints=list(range(0,end-1,6))+[end]
    for n,i in enumerate(joints):
        pier=n%3==0 or i==end
        w=width[i]+.29
        if pier:
            m.link(point(i,-2.22,-.28),point(i,2.22,-.28),.196,'794833')
        for side in (-1,1):
            u=w*side
            if pier:
                x,_,z=point(i,side*1.61,0)
                m.link((x,-3.75,z),point(i,side*1.61,-.22),.191,'845338')
            if n:
                rails(last,i,u)
            m.link(point(i,u,-.09),point(i,u,.78),.115,'bf5030')
            m.link(point(i,u,.704),point(i,u,.8),.145,'f9bd51')
            if pier:
                m.puff(point(i,u,.856),(.139,.12,.139),TILE,6)
        last=i
    return m.bake()


def arch(m,height):
    # A continuous stone vault below the deck. The radial blocks have a broad
    # central keystone and wrap over a shaded reveal at the underside.
    def inner(x):
        return max(-.59-height(x),-.68-.046*x*x)
    def arch_block(x,w,lower,upper,z,depth,col):
        start=len(m.p)
        m.beam((x,.5,z),(w,.5,depth),col,roundness=.13)
        for p in m.p[start:]:
            p[1]=lower(p[0])*(1-p[1])+upper(p[0])*p[1]
    for i in range(40):
        x=-4.875+i*.25
        arch_block(x,.131,inner,lambda t:-.003,0,1.409,'b4a89b')
    for side in (-1,1):
        z=1.414*side
        for j in range(-10,11):
            x=j*.46
            col=('e2d6c3','f5e5c8','e9ddce','d9ccbb')[(j+10)%4]
            foot=lambda t:inner(t)-(.058 if j==0 else 0.)
            top=lambda t:min(-.017,inner(t)+(.63 if j==0 else .415))
            arch_block(x,.229,foot,top,z,.122 if j==0 else .087,col)
            if abs(j)>=2:
                arch_block(x,.228,top,lambda t:-.038,z,.045,'cebfae' if j%2 else 'd8cdbc')
        # Low parapet: inset panels between ivory posts, lightly flared caps.
        for j in range(10):
            x=j-4.5
            m.beam((x,.191,z),(.505,.221,.137),'dbceba' if j%2 else 'e3d6c2')
            m.beam((x,.414,z),(.513,.084,.167),'f6e9d4',0)
        for j in range(6):
            x=(j-2.5)*1.92
            m.beam((x,.335,z),(.16,.42,.158),'eee0c6')
            m.beam((x,.722,z),(.18,.055,.172),'d9c9ac')
            m.lathe((x,.782,z),(.21,.105,.188),'fff0d7',
                    [(-.42,.89),(0,1),(.45,.94),(1,.66)],8,.25)
        # Dress the outside faces only. Recessed panels and end buttresses
        # stay below the rail caps and clear of the surveyed walkway.
        for j in range(5):
            x=(j-2)*1.92
            m.beam((x,.197,side*1.554),(.69,.116,.026),'aa9b87')
            m.beam((x,.214,side*1.579),(.61,.075,.018),'d4c5ad')
        for sign in (-1,1):
            for row in range(3):
                m.beam((sign*4.62,-.19-.31*row,side*1.43),
                       (.345,.152,.127+.016*row),('baab96','afa08c','958878')[row])
    # Staggered paving breaks the long grid without interrupting its surface.
    for row in range(-1,2):
        n=18 if row else 19
        for j in range(n):
            x=-5+(j+.5)*10/n
            m.beam((x,-.034,row*.784),(5/n-.001,.046,.389),
                   ('d7cbb8','c9bca9','e4d7c3','c1b59f')[(j+row)%4])


def deck_bed(m,stone):
    # A continuous strip below the bevels. Adjacent planks and capstones have
    # rounded ends which must not expose a slit down to the river.
    z=1.33
    col='ac9d87' if stone else '934d2a'
    for i in range(41):
        x=(i-20)*.25
        q=len(m.p)
        m.p.extend([[x,-.009,-z],[x,-.009,z],[x,-.142,-z],[x,-.142,z]])
        m.c.extend([bytes.fromhex(col)]*4)
        if i:
            m.f.extend(((q-4,q-3,q),(q,q-3,q+1),
                        (q-2,q+2,q-1),(q-1,q+2,q+3)))


def timber(m,creek):
    # The creek bridge uses amber posts. Main roads use lacquered rails.
    wood='a86437' if creek else 'bf4f29'
    for j in range(54):
        x=-5+(j+.5)*10/54
        m.beam((x,-.086,0),(5/54+.001,.086,1.401),
               ('ad703e','c3874d','d29b5c','b67c46','c18a55')[(j*j+3*j+j//5)%5],roundness=.14)
    for side in (-1,1):
        z=side*1.364
        for i in range(16):
            x=-5+i*.625
            m.beam((x+.3125,-.22,z),(.32,.088,.126),'794735',0)
            m.beam((x+.3125,.651,z),(.326,.084,.12),wood,0)
            m.beam((x+.3125,.331,z),(.326,.052,.072),'dca451',0)
        for i in range(-4,5):
            x=1.2*i
            m.beam((x,.33,z),(.105,.52,.11),wood)
            m.beam((x,.773,z),(.136,.062,.142),'f6b848')
            if i%2:
                m.puff((x,.952,z),(.143,.157,.144),'548b73' if creek else TILE,6)
            elif abs(i)<4:
                m.beam((x,.928,z),(.148,.124,.144),'ea9243' if creek else RED)
                m.beam((x,1.066,z),(.159,.042,.158),'ffce58')
        # Cross bracing connects each pair of piles below the joists.
        # No new vertices extend into the rolling surface.
        for j in range(-4,4):
            x=1.2*j
            m.link((x,-.17,z),(x+1.2,-.51,z),.052,'734630')
            m.link((x,-.51,z),(x+1.2,-.17,z),.052,'875838')
        for j in range(-4,5):
            m.beam((1.2*j,-.36,z),(.112,.21,.132),'70432c')
            m.beam((1.2*j,.127,z),(.129,.041,.133),'553b2b')
        # Lanterns at either bank stay clear of the swept width of the lane.
        z=side*1.47
        for x in (-4.46,4.46):
            m.beam((x,.211,z),(.205,.31,.204),'948274')
            m.beam((x,.92,z),(.098,.64,.103),wood)
            for y in (.57,1.48,2.17):
                m.beam((x,y,z),(.158,.059,.148),GOLD)
            m.lathe((x,1.83,z),(.261,.346,.231),'ff5d2a' if creek else 'fc4726',
                    [(-1,.56),(-.76,.88),(0,1),(.76,.88),(1,.56)],12)
            for y in (1.61,2.01):
                m.beam((x,y,z),(.228,.024,.203),'ffc750',roundness=1)
            m.lathe((x,2.19,z),(.333,.415,.328),TILE,[(0,1),(.2,.96),(.66,.37),(1,.13)],12,.34,upturn=.34)
            m.puff((x,2.63,z),(.082,.13,.082),GOLD)


def crossings():
    from q_spring import Kit
    from natural_bridges import _arch, _road
    bends=prepare_decks()
    items={}
    for k,v,f in read('Bridges'):
        if k in ('Sampan','Junk'):
            m=Kit()
            m.coarse=False
            if k=='Junk': ferry_boat(m)
            else: sampan(m)
            items[k]=m.bake(v['p'].min(0),v['p'].max(0))
            continue
        if k.startswith('BridgeTrestle'):
            items[k]=trestle(*bends.pop(k))
            continue
        stone=k=='ArchBridge'
        height=_arch if stone else _road
        c='c9baa4' if stone else '975534'
        m=Shape()
        deck_bed(m,stone)
        if stone: arch(m,height)
        else: timber(m,k=='BridgeCreek')
        for xyz in m.p:
            xyz[1]+=height(xyz[0])
        for x in ([-4.3,4.3] if stone else [-4.45,-2.5,0,2.5,4.45]):
            low=-4.35 if k=='BridgeCreek' else -.56
            top=height(x)-.14
            for z in (-1,1):
                start=len(m.p)
                m.beam((x,(low+top)*.5,z),(.46 if stone else .14,(top-low)*.5,.25),c)
                for p in m.p[start:]:
                    p[1]=min(p[1],height(p[0])-.14)
        for point in m.p:
            point[2]*=bridge_scale(point[0])
        items[k]=m.bake()
    assert not bends
    write('Bridges',items)
    from q_broad_bridges import bake
    bake()



if __name__=='__main__':
    crossings()
    for group in ('Ridges','Canopy','Herbs','Avenue'):
        build(group)
    from q_buildings import bake_all
    bake_all()
