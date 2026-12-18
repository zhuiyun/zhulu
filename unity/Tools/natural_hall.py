"""Timber hall and worn stone paving for the Empire campaign.

The local front is -Y. A row of cover tiles runs parallel to each roof
fall. The four curved hips, timber fascia and rafters share one surface.
"""
from math import cos, sin, pi, tau, sqrt
from random import Random
import numpy as np

STONE = (145, 143, 131)
DARKSTONE = (100, 101, 96)
PLASTER = (191, 177, 149)
ELM = (111, 65, 44)
PAINT = (127, 54, 35)
CARVED = (131, 82, 53)
OAK = (73, 45, 34)
TEAL = (64, 84, 79)
BRASS = (174, 134, 74)
TILE = (75, 83, 88)
MORTAR = (48, 49, 48)
SLATE = (101, 104, 99)


def shade(c,s):
    return tuple(min(255,max(0,round(a*s))) for a in c)


def plus(a,b,s=1.):
    return (a[0]+b[0]*s,a[1]+b[1]*s,a[2]+b[2]*s)


def delta(a,b):
    return tuple(x-y for x,y in zip(a,b))


def normal(a):
    l = sqrt(sum(x*x for x in a))
    return tuple(x/l for x in a)


def cross(a,b):
    return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])


class Build:
    """A minimal indexed builder. Profiles use counterclockwise rings."""
    def __init__(self,seed):
        self.v, self.f, self.c = [], [], []
        self.gen = Random(seed)

    def add(self,p):
        self.v.append(p)
        return len(self.v)-1

    def tint(self,c,j=.075):
        return shade(c,self.gen.uniform(1-j,1+j))

    def tri(self,a,b,c,col):
        self.f.append((a,b,c))
        self.c.append(col)

    def quad(self,a,b,c,d,col):
        self.tri(a,b,c,col)
        self.tri(a,c,d,col)

    def bridge(self,a,b,col,closed=True):
        for i in range(len(a) if closed else len(a)-1):
            j=(i+1)%len(a)
            self.quad(a[i],a[j],b[j],b[i],col)

    def cap(self,a,col):
        for i in range(2,len(a)):
            self.tri(a[0],a[i-1],a[i],col)

    def sweep(self,profiles,col):
        last=None
        for profile in profiles:
            ring=[self.add(p) for p in profile]
            if last is None: self.cap(ring[::-1],shade(col,.82))
            else: self.bridge(last,ring,col)
            last=ring
        self.cap(last,self.tint(col,.045))

    def box(self,p,size,col,bevel=0):
        x,y,z=p
        a,b,h=[s/2 for s in size]
        col=self.tint(col,.042)
        if bevel:
            r=min(a*.3,b*.35,h*.29,bevel)
            outline=[(-a+r,-b),(a-r,-b),(a,-b+r),(a,b-r),(a-r,b),(-a+r,b),(-a,b-r),(-a,-b+r)]
            profiles=(((x+u*f,y+v*g,w) for u,v in outline)
                      for f,g,w in ((1,1,z-h),(1,1,z+h-r),(1-r/a,1-r/b,z+h)))
        else:
            profiles=(((x-a,y-b,w),(x+a,y-b,w),(x+a,y+b,w),(x-a,y+b,w)) for w in (z-h,z+h))
        self.sweep(profiles,col)

    def beam(self,p,q,w,h,col):
        d=normal(delta(q,p))
        s=normal(cross((0,0,1),d))
        u=normal(cross(d,s))
        self.sweep(([plus(plus(c,s,a*w*.5),u,b*h*.5) for a,b in ((-1,-1),(1,-1),(1,1),(-1,1))]
                    for c in (p,q)),self.tint(col))

    def turn(self,x,y,profile,col,n=10):
        self.sweep(([(x+r*cos(tau*k/n),y+r*sin(tau*k/n),z) for k in range(n)]
                    for z,r in profile),col)

    def tube(self,points,r,col,n=6,close=True):
        """Normal section sweeps preserve thick roll ends and edge trim."""
        last=None
        for i,p in enumerate(points):
            d=normal(delta(points[min(len(points)-1,i+1)],points[max(0,i-1)]))
            side=normal(cross((0,0,1),d))
            up=normal(cross(d,side))
            rad=r if isinstance(r,(int,float)) else r[i]
            ring=[self.add(plus(plus(p,side,rad*cos(k*tau/n)),up,rad*sin(k*tau/n))) for k in range(n)]
            if last is None:
                if close:self.cap(ring[::-1],shade(col,1.18))
            else:self.bridge(last,ring,self.tint(col,.068))
            last=ring
        if close:self.cap(last,shade(col,1.08))

    def finish(self,key,mesh):
        v=np.array(self.v,dtype=np.float32)
        f=np.array(self.f,dtype=np.int32)
        a,b,c=v[f[:,0]],v[f[:,1]],v[f[:,2]]
        keep=(np.linalg.norm(np.cross(b-a,c-a),axis=1)>1e-8)
        # Match the original village footprint. Remove the duplicate apex
        # vertices of the triangular roof ends after the topology is built.
        used,index=np.unique(f[keep].ravel(),return_inverse=True)
        v=v[used]
        if key=='Village':
            v[:,0]*=4.09/max(abs(v[:,0]))
            v[:,1]*=3.23/max(abs(v[:,1]))
        else:
            v[:,:2]*=4.21/max(abs(v[:,:2]).ravel())
        assert len(v)<65536
        return mesh(key,v,index.reshape(-1,3),np.array(self.c,dtype=np.uint8)[keep])


CY=.135
W=4.055
D=2.577
RIDGE=2.37


def point(face,t,u,z=0):
    """t is signed offset on the eave, u is progress to the ridge."""
    w=W-(W-RIDGE)*u
    d=D*(1-u)
    if face%2:
        x,y=w,t*d
        if face==3:x,y=-x,-y
    else:
        x,y=w*t,-d
        if face==2:x,y=-x,-y
    h=2.646+1.83*u*(.42+.58*u)+.492*abs(t)**4*(1-u)**2+.106*u*(abs(x)/w)**5
    return (x,y+CY,h+z)


def roof(g):
    # A hip connects the outer-most drip edge to the ridge on each corner.
    for face in range(4):
        divisions=14 if face%2 else 22
        for dz in (-.119,0):
            last=None
            for j in range(10):
                u=j/9
                row=[g.add(point(face,2*i/divisions-1,u,dz)) for i in range(divisions+1)]
                if last:
                    for k in range(divisions):
                        tint=g.tint(OAK if dz else TILE,.08)
                        if dz:g.quad(last[k],row[k],row[k+1],last[k+1],tint)
                        else:g.quad(last[k],last[k+1],row[k+1],row[k],tint)
                last=row
        for dz,h,w,col in ((-.12,.112,.097,ELM),(-.057,.067,.11,TEAL),(-.171,.033,.095,CARVED)):
            for i in range(divisions):
                g.beam(point(face,2*i/divisions-1,0,dz),point(face,2*(i+1)/divisions-1,0,dz),w,h,col)
        # Parallel glazed half-barrels meeting the crest without a fan pattern.
        length=D if face%2 else W
        nr=30 if face%2 else 48
        for i in range(nr):
            s=(2*(i+.5)/nr-1)*length
            stop=1-abs(s)/D if face%2 else min(1,(W-abs(s))/(W-RIDGE))
            def centre(u,dz):
                half=D*(1-u) if face%2 else W-(W-RIDGE)*u
                return point(face,s/half,u,dz)
            if stop>.038:
                g.beam(centre(-.003,-.162),centre(min(stop,.28),-.162),.069,.081,g.tint(ELM,.14))
            # Clay tile contours with chipped collars and mixed firing tones.
            tile=g.tint((83,91,92),.083)
            n=max(1,round(stop*10))
            phase=g.gen.uniform(-.143,.143)
            last=None
            for k in range(n+1):
                u=stop*(k+phase if 0<k<n else k)/n
                p=centre(u,.004)
                if k==0:
                    p=plus(p,((0,-1,0),(1,0,0),(0,1,0),(-1,0,0))[face],.048)
                a=((1,0,0),(0,1,0),(-1,0,0),(0,-1,0))[face]
                r=.051*(1.12 if k==0 else 1.)
                ring=[g.add(plus(plus(p,a,r*cos(th)),(0,0,1),r*sin(th))) for th in (pi,2*pi/3,pi/3,0)]
                if last:
                    # Each fired section overlaps the one below. Give the
                    # overlap a small physical step and a dark underside.
                    g.bridge(last,ring,g.tint(tile,.126),False)
                    if k<n:
                        lip=[g.add(plus(plus(p,a,r*1.12*cos(th)),(0,0,1),r*1.12*sin(th)+.008))
                             for th in (pi,2*pi/3,pi/3,0)]
                        g.bridge(ring,lip,shade(tile,.8),False)
                        ring=lip
                else:
                    # Projecting drip tiles have a scalloped terminal disk.
                    center=g.add(plus(p,(0,0,-1),.053))
                    for j in range(3):g.tri(center,ring[j+1],ring[j],shade(tile,1.12))
                last=ring
        hp=[point(face,1,j/12,.067) for j in range(13)]
        g.tube(hp,.094,g.tint(SLATE),8)
        a=point(face,1,.0,.067)
        out=normal((a[0],a[1]-CY,0))
        g.tube([plus(plus(a,out,v), (0,0,1),z) for v,z in ((-.15,0),(.02,.02),(.065,.087),(.076,.20))],
               [.08,.085,.065,.012],TILE,7)
        for j in range(3):
            a=point(face,1,.088+j*.073,.146)
            g.turn(a[0],a[1],[(a[2],.042),(a[2]+.045,.057),(a[2]+.10,.018)],SLATE,6)

    # Rounded main ridge with raised courses and two upward finials.
    for i in range(28):
        def peak(k):
            t=2*k/28-1
            return (t*RIDGE,CY,4.559+.106*abs(t)**5)
        p,q=peak(i),peak(i+1)
        g.beam(p,q,.181,.183,g.tint(SLATE))
        g.tube([plus(p,(0,0,.10)),plus(q,(0,0,.10))],.092,g.tint(TILE,.12),7)
    for sign in (-1,1):
        p=[(sign*x,CY,z) for x,z in ((2.17,4.69),(2.32,4.73),(2.405,4.846),(2.433,4.95),(2.41,5.061))]
        g.tube(p,[.109,.139,.098,.054,.017],TILE,10)
        for j in range(4):
            g.turn(sign*(2.33-.068*j),CY,[(4.676,.045),(4.81+.039*(3-j),.022)],SLATE,6)


def podium(g):
    # The platform's footing reaches below the cultivated ground.
    g.box((0,.017,.12),(6.82,4.84,.36),DARKSTONE,.04)
    for sign in (-1,1):
        for i in range(10):
            g.box(((i-4.5)*.681,sign*2.404+.017,.168),(.673,.117,.271),g.tint(STONE,.15),.011)
        for i in range(7):
            g.box((sign*3.384,.017+(i-3)*.68,.166),(.12,.67,.267),g.tint(STONE,.12),.011)
    g.box((0,.017,.339),(6.966,4.99,.109),STONE,.025)
    for j in range(9):
        for i in range(10):
            g.box(((i-4.5)*.686,(j-4)*.547+.017,.393),(.68,.542,.036),g.tint(STONE,.067))
    for i in range(4):
        y=-3.13+i*.189
        g.box((0,y,.053*(1+i)-.012),(2.08,.211,.106*(i+1)+.007),g.tint(STONE),.011)
    for sign in (-1,1):
        g.beam((1.096*sign,-3.19,.082),(1.096*sign,-2.35,.50),.145,.136,STONE)
        g.box((sign*1.10,-2.42,.458),(.20,.20,.174),DARKSTONE,.022)


def screens(g):
    # Limewashed core, timber corner joints and recessed painted panels.
    g.box((0,.248,1.368),(5.41,3.037,1.89),g.tint(PLASTER))
    for sign in (-1,1):
        for px in (-2.1,-.74,.74,2.1):
            y=1.786 if sign==1 else -1.291
            if sign==-1 and abs(px)<1:continue
            g.box((px,y,1.528),(1.161,.065,1.024),OAK)
            g.box((px,y+.039*sign,1.555),(1.055,.017,.928),(153,131,94))
            for i in range(10):
                g.box((px+(i-4.5)*.111,y+.056*sign,1.557),(.024,.026,.965),CARVED)
            for z in (1.112,1.204,1.535,1.889,1.975):
                g.box((px,y+.064*sign,z),(1.071,.028,.027),ELM)
            g.box((px,y+.028*sign,.944),(1.201,.106,.082),ELM)
        for j in (-1,0,1):
            y=.245+j*.952
            g.box((sign*2.717,y,1.497),(.051,.792,.982),OAK)
            g.box((sign*2.741,y,1.518),(.025,.706,.839),(142,128,102))
            for k in range(7):
                g.box((sign*2.768,y+(k-3)*.104,1.518),(.033,.033,.882),CARVED)
            for z in (1.154,1.562,1.872):
                g.box((sign*2.77,y,z),(.036,.711,.029),ELM)
        for x in (-2.745,-1.335,1.335,2.745):
            g.box((x,.25+sign*1.536,1.365),(.119,.125,1.895),ELM)
        for z in (.497,.777,2.126):
            g.box((0,.25+sign*1.54,z),(5.514,.142,.116),ELM)
            g.box((sign*2.71,.25,z),(.126,3.08,.117),ELM)
    # Paired gates, threshold, bosses and bronze hoop pulls.
    g.box((0,-1.337,1.282),(1.957,.114,1.788),OAK)
    for sign in (-1,1):
        for i in range(6):
            x=sign*(i+.5)*.137
            g.box((x,-1.41,1.285),(.131,.075,1.588),g.tint(PAINT,.105))
            g.box((x+g.gen.uniform(-.047,.047),-1.449,1.259),(.007,.004,g.gen.uniform(.7,1.38)),g.tint(ELM,.22))
        g.box((sign*.909,-1.399,1.281),(.139,.157,1.711),ELM)
        for z in (.663,1.39,1.891):
            g.box((sign*.419,-1.451,z),(.796,.04,.066),OAK)
            for i in range(4):
                x=sign*(.123+i*.195)
                g.tube([(x,-1.46,z),(x,-1.495,z)],.021,BRASS,6)
        # Striations in the painted door follow the cut of each plank.
        for _ in range(32):
            x=sign*g.gen.uniform(.023,.812)
            z=g.gen.uniform(.79,1.951)
            r=g.gen.uniform(.0018,.0061)
            length=g.gen.uniform(.034,.238)
            g.tri(g.add((x-r,-1.450,z)),g.add((x+r,-1.450,z)),
                  g.add((x+g.gen.uniform(-.006,.006),-1.450,z-length)),
                  g.tint((115,54,32),.26))
        g.box((sign*.135,-1.493,1.288),(.097,.035,.121),BRASS)
        pts=[(sign*.135+.057*cos(tau*j/10),-1.53,1.229+.062*sin(tau*j/10))for j in range(11)]
        for a,b in zip(pts,pts[1:]):
            # Diamond-section hoop avoids a singular frame on the verticals.
            g.beam(a,b,.017,.015,BRASS)
    g.box((0,-1.445,.47),(1.886,.243,.094),ELM)
    g.box((0,-1.414,2.106),(2.006,.186,.116),CARVED)


def pillars(g):
    for sign in (-1,1):
        for z,t,k,col in [(2.179,.122,.15,ELM),(2.258,.048,.169,TEAL),(2.345,.122,.214,PAINT),
                          (2.411,.019,.229,CARVED),(2.506,.155,.243,OAK)]:
            g.box((0,sign*1.811+CY,z),(6.267,k,t),col)
            g.box((sign*3.01,CY,z),(k,3.85,t),col)
    # The arms of the bracket sets alternate between neighboring bays.
    def arm(x,y,nx,ny,full):
        if full:
            g.turn(x,y,[(.402,.188),(.471,.188),(.5,.143),(.556,.159),(.589,.12)],g.tint(STONE),12)
            g.turn(x,y,[(.567,.108),(.723,.112),(2.095,.094),(2.223,.105)],g.tint(PAINT,.11),12)
            for z in (.632,2.03):
                g.turn(x,y,[(z,.116),(z+.028,.114)],OAK,12)
            g.box((x,y,2.135),(.243,.243,.138),CARVED)
        else:
            g.box((x,y,2.298),(.151,.151,.135),OAK)
        for j in range(2):
            z=2.339+j*.123
            p=(x+nx*(.177+j*.161),y+ny*(.177+j*.161),z)
            extent=.44+j*.108
            g.box(p,(extent if ny else .136,.136 if ny else extent,.089),CARVED if j else TEAL)
            g.box((p[0]+.026*nx,p[1]+.026*ny,z+.062),(.171 if ny else .4,.4 if ny else .171,.064),ELM)
            for k in (-1,1):
                g.box((p[0]+ny*k*extent*.383,p[1]+nx*k*extent*.383,z+.057),(.097,.097,.076),PAINT)
        g.beam((x,y,2.165),(x+.52*nx,y+.52*ny,2.522),.098,.106,OAK)
        g.box((x+.46*nx,y+.46*ny,2.534),(.219,.219,.081),CARVED)
    for s in (-1,1):
        for i,x in enumerate((-3.01,-2.047,-1.089,0,1.089,2.047,3.01)):
            arm(x,CY+s*1.811,0,s,i%2==0)
        for i,y in enumerate((-.942,0,.942)):
            arm(s*3.01,CY+y,s,0,i==1)
        for y in (CY-1.811,CY+1.811):
            g.beam((s*3.01,y,2.211),(s*3.726,y+(.55 if y>CY else -.55),2.728),.153,.182,ELM)
        # Hanging lantern, ribs, cap and tassel. Leave the entrance clear.
        x,y=s*1.315,-1.95
        g.turn(x,y,[(1.962,.011),(2.378,.013)],OAK,6)
        g.turn(x,y,[(1.654,.068),(1.707,.126),(1.814,.143),(1.906,.128),(1.972,.078)],(170,62,34),14)
        for z in (1.649,1.964):
            g.turn(x,y,[(z-.021,.094),(z+.015,.091)],BRASS,10)
        for i in range(9):
            a=tau*i/9
            g.tube([(x+cos(a)*r,y+sin(a)*r,z) for r,z in ((.084,1.967),(.148,1.82),(.085,1.656))],.006,(117,50,29),4)
        g.turn(x,y,[(1.479,.029),(1.604,.019),(1.624,.01),(1.657,.011)],(137,48,28),7)
        # Joinery for the low side railings.
        for i in range(5):
            g.turn(s*(1.33+.468*i),-2.199,[(.411,.055),(.813,.05),(.84,.061),(.894,.024)],ELM,6)
        for z in (.529,.78):
            g.box((s*2.264,-2.20,z),(1.966,.069,.055),ELM)
        for j in range(12):
            g.box((s*(1.377+j*.16),-2.20,.654),(.028,.031,.24),PAINT)
    g.box((0,-1.852,2.151),(1.229,.087,.316),ELM)
    g.box((0,-1.904,2.151),(1.132,.021,.257),TEAL)
    for x in (-.496,0,.496):
        g.tube([(x,-1.902,2.15),(x,-1.937,2.15)],.052,BRASS,8)


def court(mesh):
    g=Build(324)
    # Staggered pavers thin out towards the border. Partially buried blocks
    # rather than a pronounced round plinth leave room for connecting roads.
    for j in range(-11,12):
        for i in range(-7,8):
            x,y=(i+.5*(j%2))*.617,j*.372
            r=sqrt(x*x+y*y)
            if r>4.12+g.gen.uniform(-.21,.17):continue
            worn=max(0,r-3.41)
            z=.103-.122*worn+g.gen.uniform(-.007,.002)
            c=g.tint((145,137,121),.115)
            a,b=.304,.180
            cut=[g.gen.uniform(.006,.047) for _ in range(4)]
            outline=[(-a+cut[0],-b),(a-cut[1],-b),(a,-b+cut[1]),(a,b-cut[2]),
                     (a-cut[2],b),(-a+cut[3],b),(-a,b-cut[3]),(-a,-b+cut[0])]
            g.sweep(([(x+u*f,y+v*h,top) for u,v in outline]
                     for f,h,top in ((1,1,-.18),(1,1,z-.011),(.96,.94,z))),c)
            if r>2.25 and g.gen.random()<.43:
                # Narrow moss trails and little weeds in the outer joints.
                width=g.gen.uniform(.012,.03)
                t=y+g.gen.uniform(-.064,.064)
                u=x+.305
                g.tri(g.add((u,t-.10,z+.002)),g.add((u+width,t,z+.002)),
                      g.add((u-width,t+.115,z+.002)),g.tint((91,98,59)))
                if r>2.84:
                    for _ in range(g.gen.randint(4,12)):
                        k=t+g.gen.uniform(-.045,.045)
                        g.tri(g.add((u-.013,k,z-.01)),g.add((u+.013,k,z-.01)),
                              g.add((u+g.gen.uniform(-.047,.047),k+g.gen.uniform(-.04,.04),z+g.gen.uniform(.022,.11))),
                              g.tint((107,123,64),.26))
    return g.finish('Court',mesh)


def make_hall(mesh):
    """Return two Blender mesh datablocks. The opening village scale is .67."""
    g=Build(185)
    podium(g)
    screens(g)
    pillars(g)
    roof(g)
    return {'Village':g.finish('Village',mesh),'Court':court(mesh)}
