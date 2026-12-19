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


def blade(m,base,tip,width,color):
    # A folded, curved leaf with a closed underside and a tapered point.
    x,y,z=base
    dx,dy,dz=tip
    r=math.hypot(dx,dz)
    u,v=-width*dz/r,width*dx/r
    j=len(m.p)
    m.p.extend([base,(x+dx*.42+u,y+dy*.68,z+dz*.42+v),
                (x+dx*.42-u,y+dy*.68,z+dz*.42-v),
                (x+dx*.43,y+dy*.68+width*.6,z+dz*.43),(x+dx,y+dy,z+dz)])
    m.c.extend([bytes.fromhex(color)]*5)
    m.f.extend(tuple(j+i for i in face) for face in
               [(0,1,3),(0,3,2),(1,4,3),(3,4,2),(0,2,1),(1,2,4)])


def leaf_spray(m,origin,a,length,rise,width,color,maple=False):
    """Radial folded leaf groups on the outside of the crown."""
    x,y,z=origin
    for t in (-1,0,1):
        b=a+t*(.53 if maple else .68)
        f=1-.19*abs(t)
        blade(m,(x,y,z),(length*f*math.cos(b),rise*f-.075*abs(t),
                          length*f*math.sin(b)),width*f,color)


def bamboo(m,lod):
    # Distinct culms with visible nodes and swept fans rather than solid ovals.
    for j in range(5):
        a=j*2.4
        x,z=math.cos(a),math.sin(a)
        h=4.6+.43*j
        m.link((x*.52,0,z*.52),(x,h,z),.095,'708b35')
        for i in range(2,7):
            t=i/6
            u,v=x*(.52+.48*t),z*(.52+.48*t)
            y=h*t
            if lod==2:
                m.lathe((u,y,v),(.114,.044,.114),'bad760',[(-1,1),(1,1)],6)
            for side in (-1,1):
                b=a+i*1.67+side*.85
                dx,dz=math.cos(b),math.sin(b)
                tip=(u+.68*dx,y+.42,v+.68*dz)
                if lod==2:
                    m.link((u,y,v),tip,.034,'669033')
                    leaf_spray(m,tip,b,.9,-.29,.124,'8ebd34')
                    leaf_spray(m,(u+.36*dx,y+.23,v+.36*dz),b+side*.52,.83,.38,.138,'b9d83d')
                else:
                    leaf_spray(m,(u,y,v),b,1.5,.35,.31,'93c63c' if i%2 else '539733')


def maple_leaf(m,base,angle,span,lift,color):
    # A fan with five lobes. Raised midrib catches light as the camera turns.
    x,y,z=base
    u,v=math.cos(angle),math.sin(angle)
    def point(a,b,h):
        return (x+span*(a*u-b*v),y+a*lift+h*span,z+span*(a*v+b*u))
    j=len(m.p)
    rim=[(0,0),(.05,.33),(.14,.32),(.23,.60),(.38,.24),(.71,.48),
         (.65,.16),(1,0),(.65,-.16),(.71,-.48),(.38,-.24),(.23,-.60),
         (.14,-.32),(.05,-.33)]
    m.p.append(point(.35,0,.16))
    for a,b in rim:
        m.p.append(point(a,b,-.19*abs(b)-.08*a*a))
    m.c.extend([bytes.fromhex(color)]*(1+len(rim)))
    for i in range(len(rim)):
        m.f.append((j,j+i+1,j+(i+1)%len(rim)+1))


def broadleaf(m,k,lod,dark,light):
    # Use independent streams for the silhouette and the leaf clusters. A
    # detail transition must not move the major limbs or the crown centres.
    seed=random.Random(k+'branch')
    detail=random.Random(k+'leaf')
    bark='e4c799' if k=='Birch' else '874327'
    def blend(f):
        f=max(0,min(1,f))
        return bytes(round(a+(b-a)*f) for a,b in
                     zip(bytes.fromhex(dark),bytes.fromhex(light))).hex()
    # Tapered root flare, bent bole and two woody collars at the fork.
    def bend(y):
        return (.14*math.sin(2.16*y),.11*math.sin(1.4*y))
    n=12 if lod==2 else 7
    start=len(m.p)
    rings=[(0,.5),(.22,.41),(.68,.29),(1.23,.27),(1.76,.33),(2.14,.29),(2.94,.16),(3.64,.09)]
    m.lathe((0,0,0),(1,1,1),bark,rings,n)
    for i in range(start,len(m.p)):
        x,y,z=m.p[i]
        dx,dz=bend(y)
        grain=(i-start)%n
        r=1+.074*math.cos(grain*math.tau*4/n)
        m.p[i]=[x*r+dx,y,z*r+dz]
        if k!='Birch':
            m.c[i]=bytes.fromhex(('814026','ad6539','914b2a','9d5531')[grain%4])
    if lod==2:
        for j in range(6):
            a=math.tau*j/6+.23
            x,z=math.cos(a),math.sin(a)
            root=len(m.p)
            m.lathe((0,0,0),(1,1,1),bark,
                    [(0,.22),(.09,.21),(.26,.145),(.52,.09)],7)
            reach=.72+.105*math.cos(j*2.62)
            for i in range(root,len(m.p)):
                u,h,v=m.p[i]
                t=h/.52
                m.p[i]=(u+x*reach*(1-t)**2+.12*t,h,v+z*reach*(1-t)**2+.08*t)
    tips=random.Random(k+"rim")
    maple=k=='Maple'
    for j in range(10):
        t=j/9
        a=j*2.39996+seed.uniform(-.15,.15)
        dx,dz=math.cos(a),math.sin(a)
        r=1.93*math.sqrt(1-t)
        x,z=r*dx,r*dz
        y=3.15+2.31*t+seed.uniform(-.22,.22)
        size=seed.uniform(.91,1.13)
        fork=1.12+t*1.72
        bx,bz=bend(fork)
        stem=(x*.58,1.96+t*1.94,z*.58)
        m.link((bx,fork,bz),stem,.192-.075*t,bark)
        m.link(stem,(x,y,z),.145-.048*t,bark)
        if lod==2:
            m.puff(stem,(.19,.19,.19),bark,8)
            m.link(stem,(x-.51*dz,y-.17,z+.51*dx),.077,bark)
        base=.04+.46*t
        m.lathe((x,y,z),(size*1.06,size*.77,size),blend(base),
                [(-1,.21),(-.64,.81),(.07,1),(.71,.75),(1,.23)],12 if lod==2 else 7)
        for i in range(12 if lod==2 else 5):
            b=a+i*2.39996
            u,v=math.cos(b),math.sin(b)
            f=.05+.92*i/(11 if lod==2 else 4)
            rr=size*math.sqrt(1-f*f)*.93
            xx,yy,zz=x+rr*u,y+f*size*.81,z+rr*v
            s=detail.uniform(.37,.55)
            tint=base+.12+f*.28+detail.uniform(-.09,.1)
            pigment=blend(tint)
            m.puff((xx,yy,zz),(s*1.05,s*.88,s),pigment,8 if lod==2 else 5)
            if lod!=2:
                continue
            if maple:
                # The petiole starts inside the pad. The lobes project past its rim.
                tip=(xx+.22*s*u,yy+.88*s,zz+.22*s*v)
                maple_leaf(m,tip,b,.85,tips.uniform(-.18,.13),blend(tint+.22))
                maple_leaf(m,(xx,yy+.82*s,zz),b+1.43,.61,.12,blend(tint+.34))
            else:
                # Vary offset and aspect so the pads nest around the limb.
                for side in ((-1,1) if i%3==0 else (1,)):
                    angle=b+side*tips.uniform(.36,1.22)
                    r=tips.uniform(.44,.79)*s
                    p=(xx+r*math.cos(angle),yy+s*tips.uniform(.37,.64),zz+r*math.sin(angle))
                    l=s*tips.uniform(.52,.74)
                    m.lathe(p,(l,.84*l,l*.82),blend(tint+.08+side*.085),
                            [(-.92,.38),(-.12,1),(.64,.81),(.97,.26)],7)


def crown_detail(m,k,dark,light):
    bark='e6cf98' if k=='Birch' else '86502e'
    if k!='Bamboo':
        for j in range(5):
            a=math.tau*j/5
            x,z=math.cos(a),math.sin(a)
            m.link((0,.55,0),(.76*x,.11,.76*z),.105,bark)
            m.link((0,1.57+.17*(j%2),0),(1.33*x,3.38,1.33*z),.14,bark)
    if k in ('Evergreen','Pine'):
        for layer in range(3):
            radius=2.18-.43*layer
            for j in range(9):
                a=j*math.tau/9+layer*.37
                x,z=math.cos(a),math.sin(a)
                y=1.57+layer*1.38+.14*(j%3)
                m.lathe((radius*.74*x,y+.52,radius*.74*z),
                        (.34*radius,.83,.34*radius),[dark,'24855b',light][layer],
                        [(-.8,.69),(-.54,1),(.24,.69),(1,.13)],7)
    else:
        for j in range(12):
            a=j*math.tau/12
            x,z=math.cos(a),math.sin(a)
            y=3.35+.42*(j%3)
            for t in range(4):
                b=a+.48*(t-1.5)
                blade(m,(1.84*x,y,1.84*z),(.83*math.cos(b),.51-.22*t,
                      .83*math.sin(b)),.18,light if t%3 else dark)
            if k!='Willow':
                # Break the crown silhouette into smaller sunlit leaf clusters.
                for i in range(3):
                    b=a+(i-1)*.185
                    m.puff((2.04*math.cos(b),y+.21-.23*(i%2),2.04*math.sin(b)),
                           (.39,.34,.4),light if i==0 else dark,6)
            if k=='Willow':
                for i in range(4):
                    blade(m,(2.16*x,y-i*.42,2.16*z),(.27*x,-.85,.27*z),.14,light)


def tree(m,k,lod):
    dark,light={
        'Maple':('ac1e28','ff7050'),'Gold':('bf5719','ffce37'),
        'Pine':('126251','42a95d'),'Evergreen':('175953','279274'),
        'Birch':('90ac28','d4de47'),'Willow':('519c38','9ed642'),
        'OldPine':('265e39','68a83b'),'Bamboo':('428839','95c942')
    }.get(k,('275527','aacc34'))
    n=[5,7,12][lod]
    if k=='Bamboo' and lod:
        bamboo(m,lod)
        return
    if lod==2 and k in ('Pine','Evergreen','Willow'):
        crown_detail(m,k,dark,light)
    if lod and k not in ('Pine','Evergreen','Willow'):
        broadleaf(m,k,lod,dark,light)
        return
    m.lathe((0,1.5,0),(.32,1.5,.32),'ece1ba' if k=='Birch' else WOOD,
            [(-1,1.4),(1,.6)],n)
    if k in ('Pine','Evergreen'):
        for j in range(3):
            r=2.18-j*.43
            m.lathe((0,2.5+j*1.38,0),(r,1.43,r),[dark,'268957',light][j],
                    [(-.78,.78),(-.57,1),(.65,.42),(1,.12)] if lod else [(-.72,1),(1,.12)],n)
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
        if lod==2:
            # Off-centre ledges and bands break up the repeated rounded cones.
            profile=[(-1,.88),(-.64,.96),(-.34,1),(-.12,.87),(.08,.89),(.52,.69),(.68,.65),(.9,.48),(1,.27)]
            icy=snow or (k.startswith('Peak') and j==0)
            if icy:
                # Sculpt the snow lip into the summit itself, avoiding interpenetration.
                profile=profile[:6]+[(.56,.72),(.65,.71),(.88,.52),(1,.29),(1.04,.15)]
            lean=rng.uniform(-.19,.19)
            start=len(m.p)
            m.lathe((x,h-1,z),(s,h,s*.91),color,profile,n,.69)
            for i in range(start,len(m.p)):
                v=m.p[i]
                row,col=divmod(i-start,n)
                a=math.tau*col/n
                # Keep both cap contours convex for fan triangulation. Scale
                # erosion by the local radius so narrow snow tips cannot fold.
                band=(math.sin(3*a+j)*.056+math.cos(5*a+j)*.034)*profile[row][1]
                if row==0 or row==len(profile)-1:
                    band=0
                v[0]+=s*(math.cos(a)*band+lean*min(1,row/6))
                v[2]+=s*math.sin(a)*band
                if 0<row<len(profile)-1:
                    v[1]+=h*.048*math.sin(a*2+j)
                if icy and row>=5:
                    v[1]+=h*.085*math.cos(a*4+j)*max(0,1-(row-5)/4)
                    if row>=6:
                        self_color='c1d9ef' if row==6 else 'f1f7ff'
                        m.c[i]=bytes.fromhex(self_color)
                if row in (1,3):
                    m.c[i]=bytes(int(c*.83) for c in m.c[i])
            if not snow and j%2==0:
                for t in range(3):
                    a=t*.46+j
                    m.puff((x+s*.74*math.cos(a),h*.99-1,z+s*.67*math.sin(a)),
                           (.29*s,.093*h,.27*s),'86a640' if t%2 else 'aec64f',7)
            if icy:
                continue
            x+=lean*s
        else:
            m.lathe((x,h-1,z),(s,h,s*.91),color,profile,n,.69)
        if snow or (k.startswith('Peak') and j==0):
            m.lathe((x,1.79*h-1,z),(s,.32*h,s*.91),'f4f8ff',
                    [(-.77,.68),(-.38,.71),(.58,.42),(1,.25)],n,.68)
        elif not low and j%3==1:
            m.puff((x,2*h-1,z),(.44*s,.15,.5*s),'95bb38',7)


def granary(m,x,y,z,detailed):
    # Open storage bay on the top terrace. Leave the front clear for the bales.
    m.beam((x,y+.06,z),(1.46,.11,.68),'99613a')
    for side in (-1,1):
        for end in (-1,1):
            p=x+1.25*side
            q=z+.51*end
            m.beam((p,y+.74,q),(.093,.74,.091),'a66733')
            if detailed:
                m.beam((p,y+.19,q),(.13,.14,.13),'71502b')
                m.link((p,y+.93,q),(p-.46*side,y+1.36,q),.069,'955329')
        m.beam((x,y+1.38,z+.54*side),(1.52,.094,.092),'894d27',0)
    for row in range(2):
        for j in range(4-row):
            xx=x+(j-1.5+.5*row)*.51
            yy=y+.41+.44*row
            m.lathe((xx,yy,z),(.244,.244,.51),'eda532' if j%2 else 'ffcc54',
                    [(-1,.81),(-.89,1),(.92,1),(1,.83)],9,axis=2)
            if detailed:
                for b in (-.29,.29):
                    m.lathe((xx,yy,z+b),(.256,.256,.035),'b06723',[(-1,1),(1,1)],9,axis=2)
                m.puff((xx,yy,z-.51),(.12,.12,.027),'d88928',7)
    # Rounded ridge with two offset courses of bundled thatch.
    n=23 if detailed else 10
    for i in range(n):
        xx=x+3.23*((i+.5)/n-.5)
        for side in (-1,1):
            fall=.041*math.cos(i*2.33)
            m.link((xx,y+1.99,z),(xx,y+1.34+fall,z+side*.93),1.97/n,
                   ('e9a43e','ffcc66','f9b847','ec9e33')[i%4])
            if detailed:
                m.link((xx,y+2.04,z),(xx,y+1.58+fall,z+side*.73),.088,'ffce67' if i%3 else 'fbb849')
    m.beam((x,y+2.12,z),(1.72,.116,.116),'ac642f',0,1)
    for j in (-1,0,1):
        m.beam((x+j*1.3,y+2.12,z),(.05,.14,.14),'eab55c',0,1)


def garden(m,k,lod,rng):
    if k.startswith('Field') or k=='Food':
        crop={'FieldTea':'78ac2c','FieldRice':'cddd42'}.get(k,'ffbb1b')
        if not lod:
            m.lathe((0,0,0),(4,.6,2.5),crop,[(-1,1),(1,.91)],8,.3)
            return
        for row in range(3):
            y,z=.39*row,1.54*(row-1)
            m.beam((0,y,z),(3.9-.32*row,.42,.83),'996135')
            if lod==2:
                for lane in range(4):
                    m.beam((0,y+.45,z-.47+.29*lane),(3.73-.32*row,.124,.159),
                           '829b24' if k=='FieldTea' else '9eac29' if k=='FieldRice' else 'ab771b',0)
                continue
            m.beam((0,y+.49,z),(3.74-.32*row,.18,.77),crop)
            for j in range(11-row):
                x=(j-5+.5*row)*.65
                if row==2 and k in ('FieldFarm','Food') and -3.08<x<.48:
                    continue
                m.puff((x,y+.72,z+.16*(j%2)),(.34,.37+.18*rng.random(),.51),
                       'ffe152' if j%3==0 and crop=='ffbb1b' else crop,5)
        if lod==2:
            for side in (-1,1):
                for i in range(5):
                    z=-2.2+i*1.03
                    x=side*(3.85-i*.2)
                    m.beam((x,.48+i*.21,z),(.091,.63,.096),WOOD)
                    if i<4:
                        for y in (.4,.89):
                            m.link((x,y+i*.21,z),(x-side*.2,y+(i+1)*.21,z+1.03),.063,'b86b35')
            for row in range(3):
                w=3.9-.32*row
                z=1.54*(row-1)
                y=.39*row
                # Staggered retaining stones, moss caps and the earthen lip.
                for j in range(13):
                    x=(j-6)*w/6.5
                    m.beam((x,y+.24,z-.79),(w/13.15,.331,.126),
                           ('d3b18b','ead2a9','cba27e')[(j+2*row)%3])
                    m.beam((x,y+.56,z-.79),(w/13,.049,.14),
                           ('92b331','b9c94a','a2ba33')[(row+j)%3])
                    if j%3==row:
                        m.puff((x,y+.51,z-.925),(.18,.103,.054),'91ab2f',6)
                for lane in range(4):
                    for j in range(23):
                        x=(j-11+.34*(lane%2))*(w-.4)/11.5+rng.uniform(-.064,.064)
                        if row==2 and k in ('FieldFarm','Food') and -3.08<x<.48:
                            continue
                        a=z-.45+.288*lane+rng.uniform(-.051,.051)
                        b=y+.52
                        dx=.11*math.sin(x*.93+row)+rng.uniform(-.055,.1)
                        h=rng.uniform(.46,.69)
                        if k=='FieldTea':
                            blade(m,(x,b,a),(dx,h,.18),.165,'9dcc37')
                            blade(m,(x,b,a),(-dx,h*.94,-.16),.14,'69a22a')
                            continue
                        blade(m,(x,b,a),(-.16,h*.86,.075),.065,crop)
                        blade(m,(x,b,a),(.17,h*.74,-.14),.076,'efa416')
                        blade(m,(x,b,a),(.095,h*.92,.17),.083,'ffd752')
                        blade(m,(x,b,a),(dx,h,.028),.049,'e9ac1c')
                        # Tapered seed head with a contrasting awn.
                        g=rng.choice(['fff298','ffd447','ffc329','ffde55'])
                        m.lathe((x+dx,b+h,a+.028),(.096,.19,.093),g,
                                [(-1,.31),(-.26,1),(.43,.76),(1,.14)],5)
                        # A second, shorter panicle fills the gaps between drill lines.
                        xx=x-.125
                        tip=b+h*.84
                        blade(m,(x,b,a),(-.125,h*.84,-.068),.054,'da9514')
                        m.lathe((xx,tip,a-.068),(.068,.147,.075),
                                'ffbd24' if j%2 else 'f9d552',[(-1,.27),(.04,1),(1,.17)],4)
                        blade(m,(x+dx,b+h,a+.028),(.069,.24,.04),.021,'fff3a2')
        if k in ('FieldFarm','Food'):
            granary(m,-1.3,1.25,1.54,lod==2)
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
            for i in range(5):
                m.beam((0,.045,-.84-i*.27),(.52,.045,.075),WOOD)
            for sign in (-1,1):
                m.link((.64*sign,1.08,-1.09),(.23*sign,1.56,-1.09),.07,'c98648')
                for y in (.38,1.31):
                    m.beam((sign*.67,y,-.96),(.14,.056,.15),'465267')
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
        for j in range(12 if lod==2 else 6):
            if j>=6:
                r=rng.uniform(.051,.135)
                m.puff((rng.random(),.085,rng.random()),(r,.65*r,.91*r),
                       ['c1b598','88867d','a1ad74'][j%3],7,.65)
                continue
            m.puff((rng.random(),.1*rng.random(),rng.random()),(.28,.17,.24),
                   '89af37' if k=='MossBank' else 'c6a88c',6,.72)
        return
    flowers=k in ('Flowers','Yarrow','Brush','Shrub')
    for j in range(2 if k=='Tuft' else 7):
        x,z=rng.uniform(-1,1),rng.uniform(-1,1)
        h=rng.uniform(.28,.83)
        m.lathe((x,h*.5,z),(.17,h*.5,.15),'91bc32' if j%2 else '659731',
                [(-1,.57),(0,1),(1,.17)],5)
        if lod==2:
            for i in range(5):
                a=i*math.tau/5+j
                reach=.23+.09*(i%3)
                blade(m,(x,.01,z),(reach*math.cos(a),h*(.52+.12*i),reach*math.sin(a)),
                      .074,('7da82d','b9d946','559336')[i%3])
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
                     for r,a in [(1,0),(.99,.13),(.73,.34),(.43,.72),(.19,1)]]
                for a,b in zip(rib,rib[1:]):
                    m.link(a,b,.068,'ffb52a' if color!=TILE else '41839b')
    for side in [-1,1]:
        for end in [-1,1]:
            m.puff((x+side*w*.92,y+.41*h,z+end*d*.92),(.14,.17,.14),GOLD)
        for i in range(-8,9):
            # Gold-capped ends of the individual roof tiles.
            m.puff((x+w*i*.102,y+.38*h*(i/9)**2,z+side*d*.99),(.052*w,.08,.11),color,6)


def hut(m,x,y,z,c,detailed=True):
    m.beam((x,y+.64,z),(1.34,.65,.98),'f5d194')
    for a in [-1,1]:
        m.beam((x+a*1.24,y+.64,z-.99),(.102,.64,.12),RED)
    m.beam((x,y+.49,z-1),(.46,.53,.08),WOOD)
    if not detailed:
        roof(m,x,y+1.31,z,1.71,1.32,.88,c)
        return
    m.beam((x,y+.06,z),(1.46,.11,1.07),'9a8570')
    m.beam((x,y+.1,z-1.22),(.63,.12,.24),'d4b795')
    for side in (-1,1):
        xx=x+side*.84
        m.beam((xx,y+.69,z-1),(.26,.34,.048),'ffb844')
        for t in (-1,0,1):
            m.beam((xx+t*.22,y+.69,z-1.05),(.024,.36,.035),'713622')
            m.beam((xx,y+.69+t*.27,z-1.05),(.25,.028,.039),'713622')
        m.puff((x+side*.13,y+.56,z-1.09),(.06,.061,.038),GOLD)
        for j in range(-5,6):
            u=j*.15
            rib=[(x+1.71*r*u,y+1.31+.88*(a+.45*u*u*r)+.052,z+side*1.34*r)
                 for r,a in [(1,0),(.99,.13),(.73,.34),(.43,.72),(.19,1)]]
            for a,b in zip(rib,rib[1:]):
                m.link(a,b,.047,'4689a6' if c==TILE else 'ffca52')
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
            hut(m,x,3.55,z,TILE,False)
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
        c='d6a574' if stone else WOOD
        m=Shape()
        # Warp a continuous slab and separate stone courses onto the surveyed profile.
        for i in range(40):
            x=-4.875+.25*i
            t=.17+(.26+.06*abs(x) if stone else 0)
            m.beam((x,-t/2,0),(.132,t/2,1.36),
                   (c if i%3 else 'f0ca93') if stone else (c if i%2 else 'bc7540'))
        for side in (-1,1):
            z=1.32*side
            for j in range(11):
                x=j-5
                if j<10:
                    m.beam((x+.5,.56,z),(.54,.11,.11),c,0)
                    if not stone:
                        m.link((x,.06,z),(x+1,.51,z),.055,'884225')
                        m.link((x,.51,z),(x+1,.06,z),.055,'884225')
                    if stone:
                        m.beam((x+.5,.24,z),(.49,.26,.105),
                               ('c28c60','ddb17f','efca99')[j%3])
                if j%2==0:
                    x=max(-4.82,min(4.82,x))
                    m.beam((x,.37,z),(.14,.46,.135),c)
                    m.puff((x,.89,z),(.17,.16,.17),STONE if stone else GOLD)
        if stone:
            # Radial voussoirs on each face follow the measured deck.
            for side in (-1,1):
                for j in range(25):
                    x=(j-12)*.36
                    start=len(m.p)
                    m.beam((x,-.42-.028*x*x,side*1.33),(.177,.27,.105),
                           ('efc792','c98f61','dca975')[j%3])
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


def build(group):
    old={k:(v['p'].min(0),v['p'].max(0)) for k,v,f in read(group)}
    if group=='Village':
        _,keep,_=next(read('base'))
        old['baseFar']=(keep['p'].min(0),keep['p'].max(0))
    if group=='Herbs':
        for key in list(old):
            if key.startswith('Field') and not key.endswith(('Mid','Far')):
                old[key+'Mid']=old[key]
        for key,x,y,z in [('Food',1.44,1.74,1.27),('Wood',1.475,2.94,1.225),('Ore',1.455,2.5,1.325)]:
            old[key]=(np.array([-x,0,-z]),np.array([x,y,z]))
        # Grass and river stones use lighter meshes below 16 projected pixels.
        # Derive keys from the source export as well as already baked packets.
        for key in list(old):
            if not key.startswith('Field') and not key.endswith(('Mid','Far')) and key not in ('Wood','Food','Ore'):
                old[key+'Mid']=old[key]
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
        if group=='Canopy':
            # Bake ambient shade in local space so the underside keeps depth
            # even when the mobile camera rotates or shadows are unavailable.
            v=out[key][0]
            y=v['p'][:,1]
            t=(y-y.min())/(y.max()-y.min())
            sky=np.clip(.54+.46*v['n'][:,1],0,1)
            gain=.62+.23*t+.19*sky
            v['c'][:,:3]=np.clip(v['c'][:,:3]*gain[:,None],0,255)
    write(group,out)


if __name__=='__main__':
    crossings()
    for group in ('Canopy','Ridges','Herbs','Village'):
        build(group)
