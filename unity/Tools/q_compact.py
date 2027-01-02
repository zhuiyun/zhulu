"""Rebake selected chibi buildings directly in the three ZCM1 packets.

Only the listed models change. Preserve authored floor, footprint, bounds, map
keys, pivots, placement and the exact vertex/index streams of all other entries.
No Blender/NumPy required. Run after the generic export and gate pass.
"""
from pathlib import Path
from math import sin, cos, tau, pi, hypot, sqrt
from struct import pack, unpack_from, iter_unpack
import gzip

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources/ZhuluWorld/Stream'
WOOD, DARK, IVORY, ROCK, PAPER = '96512f','5f3424','e5bc82','97735b','f5d598'
GOLD, RED, JADE, TERRA, SLATE = 'ffba30','bd341e','168c7c','e96526','47577c'


def sub(p,q):
    return tuple(a-b for a,b in zip(p,q))


def cross(p,q):
    x,y,z = p
    a,b,c = q
    return y*c-z*b, z*a-x*c, x*b-y*a


def unit(p):
    length = hypot(*p)
    return tuple(v/length for v in p)


def tint(c,f):
    return bytes(min(255,round(v*f)) for v in bytes.fromhex(c)).hex()


class Model:
    def __init__(self,level):
        self.level = level
        self.near = level == 0
        self.royal = False
        self.low = level == 2
        self.points, self.colours, self.faces = [], [], []

    def loft(self, rings, colour):
        # Rings wind counterclockwise around the outward end normal.
        a = len(self.points)
        n = len(rings[0])
        for j,ring in enumerate(rings):
            self.points.extend(ring)
            self.colours.extend([bytes.fromhex(colour)]*n)
            if j:
                for i in range(n):
                    u, v = a+i, a+(i+1)%n
                    self.faces.extend(((u-n,v-n,v),(u-n,v,u)))
            a+=n
        for side,b in ((-1,a-n*len(rings)),(1,a-n)):
            # Fan from the centre keeps cap normals symmetric.
            if n==4:
                self.faces.extend(((b,b+side%4,b+2),(b,b+2,b+(-side)%4)))
                continue
            middle = len(self.points)
            self.points.append(tuple(sum(axis)/n for axis in zip(*self.points[b:b+n])))
            self.colours.append(bytes.fromhex(colour))
            for j in range(n):
                self.faces.append((middle,b+j,b+(j+side)%n))

    def box(self,x,y,z,w,h,d,c,bevel=.12):
        r=min(w*.18,h*.22,d*.18,bevel) if self.near else 0
        rings=[]
        for dy,cut in ([(-h/2,r*.76),(-h/2+r,0),(h/2-r,0),(h/2,r*.76)] if r else [(-h/2,0),(h/2,0)]):
            u=w/2-cut
            v=d/2-cut
            s=r*.8
            corners=[(u,v-s),(u,-v+s),(u-s,-v),(-u+s,-v),
                     (-u,-v+s),(-u,v-s),(-u+s,v),(u-s,v)] if r else [(u,v),(u,-v),(-u,-v),(-u,v)]
            rings.append([(x+i,y+dy,z+k) for i,k in corners])
        self.loft(rings,c)

    def rod(self,p,q,r,c,tip=1,n=None):
        axis=sub(q,p)
        u=unit(cross(axis,(0,0,1) if abs(axis[2])<.85*hypot(*axis) else (1,0,0)))
        v=unit(cross(axis,u))
        n=n or ((10,7,6) if self.royal else (10,6,4))[self.level]
        profile=[(0,1),(1,tip)]
        if self.near:
            t=min(.23,r*.22/hypot(*axis))
            profile=[(0,.85),(t,1),(1-t,tip),(1,tip*.85)]
        rings=[]
        for t,s in profile:
            ring=[]
            for j in range(n):
                angle=tau*(j+.5)/n
                ring.append(tuple(p[k]+axis[k]*t+r*s*(cos(angle)*u[k]+sin(angle)*v[k]) for k in range(3)))
            rings.append(ring)
        self.loft(rings,c)

    def oval(self,x,y,z,a,b,d,c):
        n,m=(((10,6),(6,3),(6,3)) if self.royal else ((10,6),(6,3),(4,2)))[self.level]
        rings=[]
        for j in range(m+1):
            t=1.38*(2*j/m-1)
            rings.append([(x+a*cos(t)*cos(tau*i/n),y+b*sin(t),z-d*cos(t)*sin(tau*i/n)) for i in range(n)])
        self.loft(rings,c)

    def bead(self,x,y,z,r,c=GOLD):
        self.oval(x,y,z,r,r,r,c)

    def roof(self,x,y,z,w,d,h,c,hip=.68):
        # The hip, raised ridge and dark rolled underside share one skin.
        # Broad lighting is baked into its vertices. No tile strips or trim.
        ts=((-1,-.905,-.61,-.27,-.082,0,.082,.27,.61,.905,1),
            (-1,-.54,0,.54,1),(-1,0,1))[self.level]
        xs=((-1,-.916,-.78,0,.78,.916,1),(-1,0,1),(-1,0,1))[self.level]
        n=len(xs)
        start=len(self.points)
        thickness=min(.31,h*.32)
        for row,t in enumerate(ts):
            length=abs(t)
            half=w*.5*(hip+(1-hip)*length**1.3)
            crest=(1-length)**1.33
            at=len(self.points)
            for side in (0,1):
                for a in (xs if not side else reversed(xs)):
                    corner=abs(a)
                    kick=corner**3 * (.10+.24*length**2)
                    ridge=.115*max(0,1-length/.082)
                    height=y+h*(crest+kick+ridge)-(1-side)*thickness
                    # Slight bowed eaves soften the silhouette from above.
                    depth=t*(1-.067*corner**3)
                    self.points.append((x+a*half,height,z+depth*d*.5))
                    value=.52
                    if side:
                        value=(.89+.16*length-.12*a+.075*(1-corner))
                        if not length:value=1.29-.09*a
                        elif length==1:value=.76-.08*a
                        if corner==1:value*=.78
                        elif corner>.9:value*=1.10
                        if self.royal and y<3:value*=.83+.17*length
                    self.colours.append(bytes.fromhex(tint(c,value)))
            if row:
                for i in range(2*n):
                    a,b=at+i,at+(i+1)%(2*n)
                    self.faces.extend(((a-2*n,b-2*n,b),(a-2*n,b,a)))
        for first,flip in ((start,True),(at,False)):
            for i in range(n-1):
                a,b=first+i,first+2*n-1-i
                quad=((a,a+1,b-1),(a,b-1,b))
                self.faces.extend((u,k,j) if flip else (u,j,k) for u,j,k in quad)

    def doors(self,x,y,z,w,h,c):
        self.box(x,y+h*.5,z,w,h,.25,DARK)
        for s in (-1,1):
            self.box(x+s*w*.23,y+h*.46,z-.15,w*.44,h*.94,.15,c)
            if self.near:
                self.bead(x+s*w*.11,y+h*.48,z-.28,.095)
        self.box(x,y+h,z-.09,w*1.14,.21,.35,WOOD)

    def window(self,x,y,z,w,h):
        self.box(x,y,z,w,h,.16,DARK)
        self.box(x,y,z-.085,w*.81,h*.8,.09,'ffbf50')
        if self.near:self.box(x,y,z-.15,.09,h*.83,.08,WOOD)

    def flag(self,x,y,z,h):
        self.rod((x,y,z),(x,y+h,z),.08,WOOD)
        self.box(x+(.36 if x>0 else -.36),y+h*.75,z,.75,h*.45,.13,'dd3722')
        if self.near:
            self.bead(x,y+h,z,.125)

    def bake(self,limits):
        xyz=list(zip(*self.points))
        bounds=[(min(q),max(q)) for q in xyz]
        def fit(i,a):
            u,v=bounds[i]
            l,h=limits[i]
            return l if a==u else h if a==v else l+(h-l)*(a-u)/(v-u)
        ps=[tuple(fit(i,a) for i,a in enumerate(p)) for p in self.points]
        ns=[[0.,0.,0.] for p in ps]
        for i,j,k in self.faces:
            e=cross(sub(ps[j],ps[i]),sub(ps[k],ps[i]))
            if hypot(*e)<1e-10:
                raise ValueError(('degenerate triangle',i,j,k))
            for v in (i,j,k):
                for t in range(3):
                    ns[v][t]+=e[t]
        buf=bytearray(pack('<II',len(ps),len(self.faces)*3))
        for p,n,c in zip(ps,ns,self.colours):
            normal=unit(n)
            # Subtle ambient occlusion below the eaves and at the foot.
            shade=(.86+.14*min(1,(p[1]-limits[1][0])*.85))*(1+.16*min(0,normal[1]))
            buf.extend(pack('<6f4B',*p,*normal,*(round(v*shade) for v in c),255))
        for f in self.faces:
            buf.extend(pack('<III',*f))
        return buf

    def palace(self):
        self.royal=True
        # Keep the path open back to the door. Steps begin past the clearance
        # test line. Outside the approach the low stone cheeks meet the paving.
        for s in (-1,1):
            self.box(s*2.21,.32,0,2.58,.64,5.55,IVORY)
            self.box(s*1.1,.23,-3.08,.32,.46,1.5,IVORY)
            self.flag(s*3.09,.55,-1.94,1.12)
            for dx in (1.12,2.84):
                for z in (-1.49,1.82):
                    self.rod((s*dx,.46,z),(s*dx,2.52,z),.19,RED)
            self.window(s*1.98,1.45,-1.49,1.0,1.04)
            if self.near:
                for j in range(3):
                    self.box(s*(1.46+.78*j),.33,-2.79,.765,.56,.14,'edc491')
                self.window(s*1.99,1.42,1.89,1.1,1.1)
                for j in (-.63,.67):
                    self.box(s*2.88,1.42,j,.14,1.68,.16,RED)
        self.box(0,.28,1.0,2,.56,3.6,IVORY)
        self.box(0,.067,-2.38,1.95,.134,2.9,'ebca9c')
        for j in range(3):
            self.box(0,.16+j*.08,-2.05+j*.235,1.94,.30+j*.16,.32,IVORY)
        self.box(0,1.57,.22,5.71,1.99,3.31,PAPER)
        self.doors(0,.56,-1.52,2.08,1.8,RED)
        self.box(0,2.46,.18,6.04,.33,3.91,'962c17')
        self.roof(0,2.64,.15,6.86,4.77,.93,'267477',.73)
        self.box(0,3.35,.16,4.78,.82,2.79,PAPER)
        for s in (-1,1):
            self.box(0,3.67,.18+s*1.41,4.95,.17,.2,RED)
            for x in (-2.25,0,2.25):
                self.box(x,3.4,.18+s*1.41,.2,.68,.2,RED)
        self.roof(0,3.92,.15,5.89,3.59,1.14,'32847b',.70)
        # Gilded deer, visible from either side of the roof ridge.
        self.oval(-.08,5.60,.15,.41,.18,.16,GOLD)
        self.rod((.13,5.55,.15),(.34,5.98,.15),.125,GOLD,.7)
        self.oval(.4,5.96,.15,.205,.13,.14,GOLD)
        for s in (-1,1):
            self.rod((-.08+s*.23,5.58,.15),(-.08+s*.32,5.13,.15),.07,GOLD)
            self.rod((.33,6,.15),(.27+s*.17,6.26,.15),.048,GOLD)
            if self.near:
                self.rod((.27+s*.11,6.15,.15),(.26+s*.27,6.24,.15),.04,GOLD)
        self.rod((-.38,5.62,.15),(-.56,5.75,.15),.072,GOLD)

    def cottage(self):
        for x,w,h,z in ((-1.,4.45,3,.18),(1.99,2.68,1.97,.43)):
            self.box(x,.24,z,w,.48,3.28,ROCK)
            self.box(x,h/2+.16,z,w*.95,h-.13,3.06,PAPER)
            for s in (-1,1):
                post = 1.86 if x<0 and s>0 else h
                self.box(x+s*w*.43,post/2,z-1.48,.24,post,.26,WOOD)
            self.roof(x,h,z,w*1.19,4.1,h*.51,'c85534',.79)
        self.doors(-.98,.36,-1.36,1.92,2.32,WOOD)
        self.box(-1,.14,-1.79,2.29,.28,.7,IVORY)
        self.window(2.45,1.12,-1.14,1.08,.95)
        self.oval(-2.99,2.08,-1.77,.36,.47,.36,'ef3e1c')
        if not self.low:
            self.rod((-2.99,1.45,-1.77),(-2.99,2.89,-1.77),.115,GOLD)

    def shop(self):
        self.rod((0,0,0),(0,.44,0),2.37,ROCK,n=12)
        self.rod((0,.4,0),(0,2.55,0),2.18,PAPER,n=12)
        for i in range(6):
            t=tau*(i+.5)/6
            x,z=2.1*sin(t),-2.1*cos(t)
            self.rod((x,.33,z),(x,2.64,z),.15,WOOD)
        self.box(0,1.32,-2.16,1.69,1.92,.33,DARK)
        self.box(0,2.21,-2.3,2.15,.19,.33,GOLD)
        if not self.low:
            for s in (-1,1):
                self.box(0,.26,-2.45+s*.18,1.95,.33-s*.09,.43,IVORY)
                self.box(0,.93,-2.36,1.5,.13,.18,WOOD)
                self.oval(s*.38,1.19,-2.36,.21,.24,.18,IVORY)
        # One bell-shaped canopy, keeping the medicine gourd above it.
        n=(16,10,8)[self.level]
        self.loft([[(r*cos(tau*i/n),y,-r*sin(tau*i/n)) for i in range(n)]
                   for r,y in ((2.82,2.51),(2.94,2.73),(1.58,3.43),(.52,4.1))],'31a774')
        self.oval(0,4.43,0,.53,.47,.53,GOLD)
        self.oval(0,5.13,0,.34,.37,.34,'ffcb48')
        self.rod((0,4.76,0),(0,4.9,0),.33,RED)
        self.rod((.2,4.86,0),(.77,4.3,0),.084,RED)
        self.box(2,.46,-1.92,1.21,.82,.93,WOOD)
        for x in (1.62,2,2.38):
            self.oval(x,.99,-1.95,.24,.18,.34,'86b532')

    def awning(self,x,y,z,w,d,c,rise,tail,count=7):
        # Sewn cloth rises to the ridge and turns down at the street. Each
        # stripe and its rounded valance have a closed underside for orbiting.
        n=count if self.near else 1
        for j in range(n):
            a=x-w*.5+j*w/n
            b=a+w/n
            colour='ffe4b3' if j%2 else c
            curve=((-1,0),(-.48,.30),(-.16,.83),(0,1),(.25,.82),(1,.36))
            rings=[]
            for v,h in (curve if not self.low else (curve[0],curve[3],curve[-1])):
                t=y+h*rise
                u=z+v*d*.5
                rings.append([(a,t-.104,u),(b,t-.104,u),(b,t,u),(a,t,u)])
            self.loft(rings,colour)
            u=z-d*.5
            if self.near:
                edge=[(a,y-.012),(a,y-tail*.66),(a+.23*w/n,y-tail*.94),
                      ((a+b)/2,y-tail),(b-.23*w/n,y-tail*.94),(b,y-tail*.66),(b,y-.012)]
                self.loft([[(i,k,f) for i,k in edge] for f in (u-.05,u+.044)],colour)
            else:
                self.box(x,y-tail*.5,u,w,tail,.11,PAPER)

    def market(self):
        self.box(-.48,.27,.07,4.93,.54,3.4,ROCK)
        self.box(-.48,1.75,.77,4.6,2.93,1.98,WOOD)
        for s in (-1,1):
            self.box(-.48+s*2.15,1.62,-1.23,.29,3.10,.36,DARK)
        self.roof(-.48,3.22,.12,5.67,3.77,1.04,'405277',.85)
        self.awning(-.48,2.62,-1.81,5.10,1.76,'ce4125',.67,.30)
        self.box(-.48,.86,-1.7,4.63,1.19,1.07,WOOD)
        self.box(-.48,1.37,-1.7,4.86,.2,1.31,'da8e3f')
        for j,c in enumerate(('d33a28','b4c73d','ff9b18','de4528','ffbe2b')):
            x=-2.12+j*.83
            if self.near:self.rod((x,1.45,-2.16),(x,1.68,-2.16),.30,'d7a356',1.32)
            self.bead(x,1.74,-2.16,.34,c)
        # The sign hangs from a beam on the right, like the close-up model.
        self.box(2.33,2.70,-1.16,1.77,.16,.154,DARK)
        self.box(2.73,1.87,-1.16,.85,1.58,.134,'a72919')
        if self.near:
            self.box(2.73,1.87,-1.24,.697,1.39,.073,'dd6f32')
            self.rod((2.73,1.94,-1.27),(2.73,1.94,-1.36),.251,GOLD)
            self.box(2.73,1.94,-1.363,.184,.184,.04,DARK)
            for j in range(3):self.bead(-1.38+j*.88,1.88,-1.44,.31)
            for j in range(7):
                self.box(-.48+(j-3)*.63,.79,-2.25,.51,.96,.10,'bc713b')
            self.box(-.48,.76,-2.32,4.63,.12,.12,DARK)
            self.rod((-2.92,4.45,.12),(1.96,4.45,.12),.09,'223254')
            for s in (-1,1):
                x=-.48+s*2.39
                self.bead(x,4.45,.12,.164,SLATE)
                self.oval(x,2.04,-2.22,.23,.34,.23,'d73a18')
                self.box(x,1.76,-2.22,.26,.105,.26,GOLD)

    def barracks(self):
        # Asymmetric command hall with an attached open drum platform.
        self.box(-1.05,.29,.13,4.9,.58,3.65,IVORY)
        self.box(-1.05,1.88,.13,4.52,2.63,3.19,PAPER)
        for side in (-1,1):
            self.window(-1.05+side*1.61,1.85,-1.45,.84,1.02)
            for dx in (.96,2.12):
                self.box(-1.05+side*dx,1.86,-1.46,.21,2.67,.24,WOOD)
        self.box(-1.05,1.53,-1.57,1.66,2.21,.35,'472217')
        for j in range(2):
            self.box(-1.05,.15+j*.14,-2.11+j*.37,2,.29+j*.28,.46,IVORY)
        for s in (-1,1):
            self.box(-1.05+s*.7,1.58,-1.84,.36,2.01,.54,RED)
            self.rod((-1.05,2.85,-1.85),(-1.05+s*.85,2.33,-1.86),.22,'ffcc12',.55)
            self.rod((-1.05+s*.85,2.38,-1.86),(-1.05+s*1.05,1.33,-1.86),.115,'ffbd0f',1.86)
        self.roof(-1.05,3.09,.07,5.63,4.32,1.32,'415f84',.69)
        for u in (-1,1):
            for v in (-1,1):
                x,z=2.48+u*.96,v*1.16
                self.box(x,.24,z,.53,.48,.56,IVORY)
                self.box(x,2.53,z,.28,4.51,.28,WOOD)
            self.box(2.48,2.07,u*1.12,2.52,.23,.28,DARK)
            self.box(2.48,2.89,u*1.12,2.5,.16,.19,WOOD)
        self.box(2.48,2.36,0,2.57,.39,2.77,WOOD)
        self.roof(2.48,4.76,0,3.05,3.28,.96,'f7b319',.32)
        self.rod((2.48,3.52,-.85),(2.48,3.52,.72),.774,RED)
        self.rod((2.48,3.52,-.95),(2.48,3.52,-.82),.677,IVORY)
        self.rod((2.48,5.5,0),(2.48,7.15,0),.085,DARK)
        self.box(3.27,6.63,0,1.62,.97,.14,'ffce0f')
        if self.near:
            # Raised brush strokes on the standard.
            for x,y,w,h in ((-.18,0,.065,.69),(-.31,.12,.09,.13),(-.31,-.13,.09,.11),
                             (.11,.22,.33,.07),(.11,.01,.49,.063),(.22,-.12,.07,.4),
                             (.02,-.15,.08,.092),(.15,-.31,.14,.067),(.06,.15,.057,.15)):
                self.box(3.24+x,6.64+y,-.081,w,h,.04,DARK)
            self.bead(2.48,7.15,0,.149)


    def pass_gate(self):
        # Extruded voussoirs connect both piers; no trim spans the reveal.
        for s in (-1,1):
            self.box(s*2.12,1.59,0,1.51,3.18,2.32,RED)
            self.box(s*1.55,.87,0,.4,1.74,2.6,IVORY)
            self.box(s*3.26,1.13,0,1.48,2.26,2.49,'ecd1a6')
            self.box(s*3.26,.29,0,1.48,.58,2.73,ROCK)
            for j in (-1,1):
                self.box(s*(3.26+j*.45),2.44,0,.59,.58,2.51,IVORY)
            self.box(s*1.99,3.49,0,.38,1.29,1.92,RED)
        n=(16,8,6)[self.level]
        for i in range(n):
            rim=[]
            for z in (-1.32,1.32):
                def p(j,r):
                    a=j*pi/n
                    return (r*cos(a),1.68+r*sin(a),z)
                rim.append([p(i,1.35),p(i,1.76),p(i+1,1.76),p(i+1,1.35)])
            self.loft(rim,IVORY if i%2 else 'f2d2a4')
        self.box(0,3.4,0,5.49,.8,2.29,RED)
        self.box(0,3.97,0,3.98,.53,1.83,PAPER)
        self.box(0,3.81,-1.23,.84,.78,.35,GOLD)
        self.box(0,3.84,-1.41,.62,.52,.16,'72ae61')
        self.roof(0,4.27,0,6,3.42,1.26,'ca4426',.65)

    def arsenal(self):
        self.box(-.54,.29,0,4.92,.58,3.51,ROCK)
        self.box(-.54,1.5,.32,4.65,2.57,2.88,WOOD)
        self.doors(-1.25,.48,-1.15,1.8,1.98,DARK)
        self.box(-1.21,.16,-1.78,1.92,.32,.84,IVORY)
        for s in (-1,1):
            self.box(-.54+s*2.14,1.61,-1.27,.29,2.75,.31,DARK)
        self.roof(-.54,2.87,0,5.08,4.28,1.27,SLATE,.73)
        self.rod((2,.02,.09),(2,2.64,.09),1.19,'8e786c',.67)
        self.rod((2,2.56,.09),(2,4.72,.09),.63,'72605c',.72)
        self.rod((2,4.49,.09),(2,4.92,.09),.65,ROCK)
        self.box(2,1.02,-1.01,1.4,1.05,.21,DARK)
        for i in range(3):
            self.box(1.58+.42*i,1.01,-1.14,.27,.74,.18,'ffad14')
        # Broad curved bow, gold pivot, gray bolt tip and a timber stock.
        self.box(-.65,4.28,0,.72,1.18,.78,WOOD)
        self.rod((-2.54,5,0),(1.12,4.83,0),.19,DARK)
        self.rod((-2.51,5,0),(-3.18,5.04,0),.34,'b4b4ac',.1)
        for s in (-1,1):
            a=(-1.59,4.99,0)
            b=(-1.17,5.13,1.08*s)
            d=(-.52,5.32,1.73*s)
            self.rod(a,b,.17,WOOD)
            self.rod(b,d,.17,WOOD)
            self.rod(d,(.79,4.85,0),.05,IVORY)
            self.bead(*d,.18)
        self.bead(-.69,4.88,-.17,.29)
        for j in range(3 if not self.low else 1):
            x,z=(1.28+.65*j,-1.97) if j<2 else (1.66,-1.97)
            h=.35 if j<2 else .92
            self.rod((x,h,z),(x,h,z+1.31),.34,WOOD)
            self.rod((x,h,z-.04),(x,h,z+.03),.25,IVORY)

    def field(self):
        self.box(0,.23,0,6.6,.46,4.96,'b68142')
        for s in (-1,1):
            self.box(0,.42,2.35*s,6.55,.47,.32,IVORY)
            self.box(s*3.13,.42,0,.31,.46,4.61,IVORY)
        for i in range(4):
            for j in range(3 if i<2 else 2):
                x,z=-2.35+1.15*i,-1.54+j*1.46
                if self.near:
                    for k in range(4):
                        self.oval(x+.28*(1 if k&1 else -1),1.09+.12*(k%3),z+.35*(1 if k&2 else -1),
                                  .33,.87,.41,'ffda43' if k%2 else 'edae1b')
                else:
                    self.rod((x,.4,z),(x,2.05,z),.83,'ffd23b',.28)
        for s in (-1,1):
            self.box(1.15+s,1.55,1.41,.24,2.5,.28,WOOD)
        self.roof(1.15,2.75,1.41,2.95,2.23,1.13,'ffbc32',.82)
        x,y,z=2.25,1.73,-1.19
        self.rod((x,y,z-.56),(x,y,z+.68),.29,WOOD)
        n=(14,8,5)[self.level]
        for j in range(n):
            def point(i):
                a=tau*i/n
                return (x+1.16*cos(a),y+1.16*sin(a),z)
            p=point(j)
            self.rod(p,point(j+1),.17,WOOD,n=6 if self.near else 4)
            if self.near or j%2==0:
                self.rod((x,y,z),p,.099,'cb7636',n=4)
            if self.near:
                self.box(p[0],p[1],z,.24,.25,.65,'ad5725')

    def rampart(self):
        self.box(0,.28,0,6,.56,2,ROCK)
        for j in range(3):
            n=(4-j%2) if not self.low else 1
            for i in range(n):
                self.box(-3+(i+.5)*6/n,.9+.69*j,0,6/n,.695,1.81,'edc492',.045)
        self.box(0,2.77,0,6,.37,2.02,IVORY)
        for i in range(4):
            self.box(-2.5+i*5/3,3.25,-.42,.97,.79,1.07,IVORY)

    def lookout(self):
        for x in (-1,1):
            for z in (-1,1):
                self.box(1.56*x,.31,1.56*z,.93,.62,.93,IVORY)
                self.rod((1.56*x,.54,1.56*z),(x*1.15,3.29,1.15*z),.303,WOOD,n=6)
                self.box(x*1.32,4.58,z*1.32,.25,2.8,.25,WOOD)
            self.box(0,3.94,x*1.64,3.6,.96,.18,'b76432')
            self.box(1.64*x,3.94,0,.18,.96,3.39,'b76432')
            self.box(0,1.6,1.41*x,3.29,.24,.31,DARK)
        self.box(0,3.21,0,4,.39,4,DARK)
        self.box(0,4.45,0,3.86,.22,3.86,DARK)
        self.roof(0,5.89,0,4.7,4.68,1.47,SLATE,.32)
        self.bead(0,7.62,0,.22)
        self.box(2.1,5.42,-.72,2.04,.15,.2,WOOD)
        self.box(2.55,4.36,-.72,.91,2.07,.16,'dc3424')

    def barricade(self):
        self.rod((-3,1.28,0),(3,1.28,0),.31,WOOD)
        for x in (-2,0,2):
            for side in (-1,1):
                def p(t):return (x+side*(t-.46)*1.61,.14+2.55*t,side*(t-.46)*2)
                self.rod(p(0),p(.82),.307,WOOD)
                self.rod(p(.82),p(1.07),.305,'ffda92',.09)
                if self.near:
                    self.rod(p(.39),p(.53),.371,'e39c3d')
            self.oval(x,1.32,0,.46,.38,.43,'edab48')

    def trap(self):
        self.oval(0,.43,0,2.61,.46,1.93,'5e331b')
        for i in range(12):
            t=i*tau/12
            x,z=2.42*cos(t),1.74*sin(t)
            self.oval(x,.68,z,.81,.65,.72,'b47c44' if i%4 else ROCK)
            if i%3==1:
                self.oval(x,1.26,z,.67,.34,.38,'88b838')
        for x,z in ((-1,0),(1,0),(0,-.72),(-.69,.82),(.69,.82)):
            self.rod((x,.71,z),(x,1.84,z),.24,WOOD)
            self.rod((x,1.8,z),(x,2.49,z),.24,'ffda8a',.085)



    # All sites use the map's original identifier, pivot and authoring box.
    def hall(self,x,z,s,tiles,y=0,wall=IVORY):
        self.box(x,y+s,z,2.65*s,2*s,2.24*s,wall)
        self.box(x,y+.25*s,z,2.84*s,.5*s,2.35*s,WOOD)
        self.roof(x,y+2*s,z,3.54*s,3.11*s,1.07*s,tiles,.56)
        self.box(x,y+.86*s,z-1.1*s,.93*s,1.61*s,.19*s,DARK)
        if not self.low:
            for a in (-1,1):
                self.box(x+a*.9*s,y+1.2*s,z-1.12*s,.4*s,.65*s,.16*s,GOLD)
                if self.near:self.box(x+a*1.26*s,y+s,z-1.13*s,.16*s,2*s,.18*s,WOOD)

    def pennant(self,x,h,z,c):
        self.rod((x,.1,z),(x,h,z),.097,DARK)
        d=.55 if x>0 else -.55
        self.box(x+d,h-.63,z,1.12,1.02,.16,c)
        if not self.low:self.box(x+d,h-.24,z,1.09,.12,.2,GOLD)
        if self.near:self.bead(x,h,z,.17)

    def fortress(self,city):
        # Ground-level passage stays clear. The city has a rear courtyard;
        # the twin towers of the pass have no connecting floor.
        stone='b5a396' if city else '798096'
        for sign in (-1,1):
            x=sign*2.7
            self.box(x,1.58,0,2.73,3.16,2.58,stone)
            self.box(x,.38,0,2.79,.76,2.8,ROCK)
            self.box(x,3,0,2.95,.51,2.87,IVORY)
            self.box(sign*1.48,.93,0,.37,1.86,2.9,IVORY)
            if not city:
                self.box(x,3.9,0,2.49,1.5,2.55,'99929c')
                self.box(x,4.54,0,2.71,.4,2.81,SLATE)
                self.pennant(x,6.4,0,RED)
                self.box(x,3.83,-1.29,.4,.67,.15,DARK)
            for j in (-1,0,1):
                self.box(x+.95*j,3.44 if city else 4.95,-1,.58,.61,.66,IVORY if city else 'aaa7ab')
                if self.near:
                    self.box(x+.89*j,1.88,-1.31,.7,.37,.12,tint(stone,.89))
        n=(12,7,5)[self.level]
        for i in range(n):
            def ring(j,r,z):
                a=j*pi/n
                return r*cos(a),1.7+r*sin(a),z
            self.loft([[ring(i,1.29,z),ring(i,1.7,z),ring(i+1,1.7,z),ring(i+1,1.29,z)]
                       for z in (-1.47,1.47)],IVORY if i%2 else 'eac48f')
        self.box(0,3.39,0,3.92,.75,2.5,stone)
        self.box(0,3.68,-1.35,.97,.58,.28,GOLD)
        if city:
            self.box(0,4.02,0,3.42,1.09,2.4,PAPER)
            self.roof(0,4.58,0,4.95,3.5,1.48,'354b7c',.66)
            self.box(0,1.14,6.8,8,2.28,.64,stone)
            for s in (-1,1):
                self.box(s*3.62,1.27,3.71,.78,2.54,6.42,stone)
                self.hall(s*1.48,4.46,1.01 if s<0 else 1.22,RED if s>0 else TERRA,1.76)
        elif not self.low:
            self.box(0,3.74,0,3.58,.22,2.6,SLATE)

    def homestead(self):
        self.hall(-1.4,-.57,.96,'db8731')
        self.hall(1.28,1.11,1.12,'e59833')
        self.rod((2.02,0,-1.35),(2.02,2.47,-1.35),.23,DARK)
        for i in range(3):
            x=2.07+(.56,-.5,0)[i]
            self.oval(x,2.53+(i==2)*.63,-1.35,.82,.82,.79,'86ad3c')
            if not self.low:self.bead(x,2.5+(i==2)*.78,-2.06,.19,TERRA)
        self.box(.03,.11,.05,5.85,.22,5.02,'b98849')

    def granary(self):
        self.rod((0,.12,.6),(0,2.55,.6),1.84,'c77635',.91,6 if self.low else None)
        for y in (.37,2.19):
            self.rod((0,y,.6),(0,y+.21,.6),1.88,DARK,1,6 if self.low else None)
        self.rod((0,2.39,.6),(0,4.32,.6),2.45,'e99c30',.15,6 if self.low else None)
        self.bead(0,4.41,.6,.33,'ffca4c')
        self.box(0,1.47,-1.14,1.3,1.38,.31,WOOD)
        self.box(0,.24,-2.2,4.9,.48,1.32,'879f34')
        for i in range(-3,4):
            self.oval(i*.66,.85,-2.2,.32,.68,.43,'ffc62e')
            if self.near:self.rod((i*.66,.55,-2.56),(i*.66+.22,1.44,-2.46),.08,'fff17e')

    def bazaar(self):
        # Unequal adjoining street stalls, lower cloth in front of the pole.
        for side in (-1,1):
            x=side*1.49
            y=2.25 if side<0 else 2.80
            dye='ce3d25' if side<0 else '1d9283'
            self.box(x,.53,.15,2.76,1.06,1.95,WOOD)
            self.box(x,1.006,.04,2.83,.178,2.11,'dc9047')
            for a in (-1,1):
                self.box(x+a*1.14,(y+.59)*.5,.29,.19,y+.59,.23,DARK)
            self.awning(x,y,.06,2.91,2.83,dye,.82,.30,5)
            if self.near:
                self.box(x,.72,-.873,2.63,.51,.096,dye)
                self.box(x,.36,-.88,2.64,.097,.10,IVORY)
                for j in (-1,0,1):
                    bx=x+.79*j
                    self.rod((bx,1.086,-.58),(bx,1.279,-.58),.29,'a95a28',1.24)
                    self.bead(bx,1.357,-.58,.303,('f6a21b','a5b741','cf3224')[j*side+1])
                self.oval(x+side*1.18,y-.481,-1.185,.19,.28,.19,'e95525')
                self.box(x+side*1.18,y-.722,-1.185,.17,.096,.17,GOLD)
        self.pennant(0,4.15,.64,RED)
        self.rod((0,3.64,.64),(0,3.64,-1.47),.115,DARK)
        self.rod((0,3.64,-1.38),(0,3.64,-1.77),.79,'b16324')
        if self.near:
            self.rod((0,3.64,-1.745),(0,3.64,-1.854),.687,GOLD,n=16)
        self.box(0,3.64,-1.83,.48,.48,.12,DARK)

    def pony(self,x,z,s=1):
        self.oval(x,1.21*s,z,.79*s,.85*s,1.34*s,'9d4928')
        for side in (-1,1):
            self.box(x+side*.37*s,.52*s,z-.47*s,.35*s,1.04*s,.38*s,DARK)
            self.rod((x+side*.34*s,2.41*s,z-s),(x+side*.46*s,3.06*s,z-s),.19*s,WOOD,.27)
        self.oval(x,2.1*s,z-s,.77*s,.86*s,.73*s,'b45324')
        self.oval(x,1.85*s,z-1.56*s,.62*s,.43*s,.46*s,IVORY)
        for side in (-1,1):self.bead(x+side*.36*s,2.31*s,z-1.58*s,.108*s,'291711')
        if not self.low:self.oval(x,2.72*s,z-1.12*s,.35*s,.21*s,.63*s,DARK)

    def pasture(self):
        for x in (-2.12,2.12):
            for z in (-.69,1.78):self.box(x,1.57,z,.32,3.14,.32,WOOD)
        self.box(0,1.37,1.85,4.41,2.74,.29,DARK)
        self.roof(0,3.23,.35,5.67,4.37,1.35,'c47534')
        self.pony(-.44,-.18)
        for y in (.55,1.19):self.box(0,y,-2.27,5.84,.25,.25,WOOD)
        for x in (-2.55,1.18,2.55):
            self.box(x,.83,-2.27,.35,1.66,.41,'ba6734')

    def mine(self):
        for x,r in ((-1.59,1.35),(.49,2.06),(1.76,1.31)):
            self.oval(x,r,1.07,r,r,1.38,'645e72')
        self.box(0,1.43,-.42,3.54,2.86,1.26,'302839')
        for s in (-1,1):self.box(s*1.5,1.4,-1.22,.51,2.8,.63,WOOD)
        self.box(0,2.81,-1.2,4.16,.62,.78,'be6a33')
        for x,z,h in [(-2.2,-1.5,1.59),(-1.58,-1.95,1.31),(2,-.7,2.1),(.96,-2.2,1.37)]:
            self.rod((x,0,z),(x+.13,h,z),.44,'69b8dc',.28,5)
        self.box(.76,.64,-2.28,1.61,.75,1.31,WOOD)
        self.rod((.84,.45,-2.86),(.84,.45,-3.1),.45,DARK)
        if not self.low:self.bead(.84,.45,-3.1,.17,GOLD)

    def sawmill(self):
        self.hall(-.6,1.04,1.22,'527a65',wall=WOOD)
        for k in range(3):
            for j in range(3-k):
                x=-1.52+1.12*j+.56*k
                y=.53+.95*k
                self.rod((x,y,-2.09),(x,y,.87),.55,DARK)
                self.rod((x,y,-2.2),(x,y,-2.08),.45,'ffb863')
                if self.near:self.bead(x,y,-2.24,.16,WOOD)
        self.rod((1.49,0,-1.44),(2.27,3.44,-1.44),.149,WOOD)
        self.box(1.95,3.17,-1.44,1.55,1.04,.45,'8194ad')
        if not self.low:self.box(1.19,3.18,-1.44,.19,1.16,.49,'d3effc')

    def quay(self,kind):
        pirate=kind=='Pirates'
        port=kind=='Harbor'
        self.box(0,.36,.77,5.42,.47,2.87,WOOD)
        for x in (-2.36,2.36):
            for z in (-.42,1.92):
                self.rod((x,0,z),(x,1.08,z),.19,DARK)
                if not self.low:self.bead(x,1.04,z,.2,GOLD)
        self.hall(1.01,.88,.99 if port else .72,SLATE if port else WOOD if pirate else '2889bf',.53)
        # Hull, short mast and cloth canopy.
        self.rod((-2.45,.59,-1.43),(1.54,.59,-1.43),.66,WOOD,1,7)
        for side in (-1,1):
            self.rod((-.46+side*1.91,.63,-1.43),(-.46+side*2.61,1.09,-1.43),.66,DARK,.27)
        if kind=='Ferry':
            for x in (-1.31,.56):self.box(x,1.39,-1.43,.18,1.16,.21,DARK)
            self.roof(-.37,1.98,-1.43,2.79,1.67,.62,'2586b5',.79)
        else:
            self.rod((-1.67,.83,-1.28),(-1.67,4.19,-1.28),.11,DARK)
            self.oval(-.85,2.77,-1.32,1.05,1.42,.35,'423249' if pirate else PAPER)
            self.box(-1.18,4.17,-1.28,1.28,.38,.17,RED)
            if pirate:
                self.oval(-.84,2.93,-1.67,.46,.42,.13,IVORY)
                for s in (-1,1):self.bead(-.84+s*.17,2.97,-1.78,.1,DARK)
            else:
                self.box(-1.51,2.31,1.22,.41,4.43,.46,WOOD)
                self.rod((-1.5,3.5,1.22),(-3.43,5.11,1.22),.23,DARK)
                self.rod((-3.25,4.81,1.22),(-3.25,2.92,1.22),.067,'644737')
                self.box(-3.25,2.76,1.22,.79,.74,.73,'cc8a48')

    def ruins(self):
        for x,h in ((-1.73,4.03),(1.73,2.7),(2.35,1.63),(-2.21,1.17)):
            z=1.22 if abs(x)<2 else -1.39
            self.box(x,h*.5,z,.92,h,.95,'a39788')
            self.box(x,.53,z,1.28,1.06,1.28,'80746e')
            self.box(x,h,z,1.18,.35,1.21,'889448')
        self.box(-.71,4.31,1.22,3.78,.75,1.36,'ada190')
        self.box(-1.35,4.71,1.22,2.67,.29,1.46,'858f42')
        self.rod((0,.45,-1.06),(0,1.42,-1.06),.86,'36635f',1.36)
        self.rod((0,1.35,-1.06),(0,1.59,-1.06),1.24,'739170')
        for x in (-.77,.77):
            self.rod((x,0,-1.12),(x,.84,-1.12),.2,'346055')
            if not self.low:self.box(x,1.83,-1.04,.26,.75,.43,'396e67')

    def mountain(self):
        for x,y in ((-1.64,1.63),(-.56,2.34),(1.65,1.45)):
            self.oval(x,y,.75,1.29,y,1.37,'786f76')
        self.hall(.36,-.87,1.01,'9a482b',.67,WOOD)
        self.box(0,.65,-1.22,4.87,.38,3.52,WOOD)
        self.pennant(-1.78,5.28,-.26,RED)
        for x in (-2,-1.5,1.5,2):
            self.rod((x,0,-2.56),(x,1.71,-2.56),.23,DARK,.77)

    def stockade(self):
        for s in (-1,1):
            for j in range(6):
                z=1.74-.72*j
                self.rod((s*2.17,0,z),(s*2.17,2.32,z),.39,WOOD)
            for x in (1.45,2.25):
                self.box(s*x,1.49,-1.48,.33,2.98,.33,DARK)
            self.box(s*1.85,2.77,-1.36,1.81,.45,1.64,'b86432')
            self.box(s*1.85,3.39,-1.36,1.3,1.13,1.23,WOOD)
            self.roof(s*1.85,3.88,-1.36,2.17,2.11,.92,'643539',.29)
        self.box(0,2.58,-1.55,3.36,.67,.63,DARK)
        self.box(0,2.58,-1.94,1.37,.59,.18,RED)
        self.pennant(.26,5.63,.85,'a6221c')
        self.box(0,1.37,1.81,4.23,2.74,.57,WOOD)

    def bivouac(self,x,z,s,c):
        self.loft([[(x-1.7*s,.02,z+d*s),(x+1.7*s,.02,z+d*s),
                    (x+.23*s,2.54*s,z+d*s),(x-.23*s,2.54*s,z+d*s)] for d in (-1.33,1.33)],c)
        self.loft([[(x-s,.04,z-d*s),(x+s,.04,z-d*s),
                    (x+.06*s,1.96*s,z-d*s),(x-.06*s,1.96*s,z-d*s)] for d in (1.47,1.22)],'452627')
        for side in (-1,1):
            self.rod((x+1.63*side*s,.08,z-1.38*s),(x+.14*side*s,2.61*s,z-1.38*s),.092*s,IVORY)
        if not self.low:self.box(x,.13*s,z-1.33*s,2.13*s,.18*s,.39*s,WOOD)

    def cart(self,x,z,broken):
        if not broken:
            self.box(x,.89,z,1.91,.83,1.36,'b87535')
            self.rod((x-.87,1.36,z),(x+.87,1.36,z),.41,'bdd0b7')
        self.rod((x,.61,z-.68),(x,.61,z-.93),.66,DARK)
        for i in range(3):
            a=i*pi/3
            self.rod((x+.58*cos(a),.61+.58*sin(a),z-.95),(x-.58*cos(a),.61-.58*sin(a),z-.95),.078,'d88b3c')
        if not self.low:self.bead(x,.61,z-.95,.16,GOLD)

    def warband(self,kind):
        if kind=='Nomads':
            self.rod((-.63,0,.2),(-.63,1.93,.2),1.96,PAPER)
            self.rod((-.63,1.92,.2),(-.63,3.03,.2),2.09,PAPER,.29)
            for y in (.19,1.77,2.97):
                self.rod((-.63,y,.2),(-.63,y+.22,.2),2.04 if y<2 else .64,'346abc')
            self.box(-.63,.87,-1.71,1.18,1.74,.34,WOOD)
            self.pony(1.92,-.91,.85)
        elif kind=='Bandits':
            self.bivouac(-1.26,.32,.99,'a75331')
            self.bivouac(1.34,1.11,.76,'c5773b')
            self.pennant(-2.31,3.83,1.24,'372b38')
            self.oval(.17,.47,-1.68,.62,.79,.58,'ff6324')
            self.oval(.14,.42,-1.99,.39,.52,.35,GOLD)
            self.oval(1.63,.51,-1.13,.72,.54,.66,'4a3e49')
        elif kind=='Revolt':
            self.hall(0,.64,1.23,'51324e',wall='873c2f')
            for s in (-1,1):
                self.pennant(s*2.16,4.75,-.96,'b7281b')
                self.oval(s*1.59,.98,-1.54,.64,.99,.31,DARK)
                self.oval(s*1.59,1.02,-1.73,.48,.78,.23,RED)
                if not self.low:self.bead(s*1.59,1.07,-1.94,.21)
        elif kind=='Uprising':
            self.bivouac(-.68,.31,1.29,'339467')
            self.pennant(.63,4.62,.69,JADE)
            for x in (1.84,2.58):
                self.box(x,1.28,-1.02,.18,2.56,.16,DARK)
                self.box(x,2.31,-1.02,.56,.19,.17,'929097')
                for i in (-1,0,1):self.box(x+i*.23,2.61,-1.02,.1,.68,.13,'ded8bc')
                if not self.low:self.box(x,1.69,-1.02,.3,.48,.31,GOLD)
            self.bead(-.68,2.82,-1.68,.37,GOLD)
        else:
            old=kind=='Remnants'
            self.bivouac(-.61,.37,.94 if old else 1.1,'4c779b' if old else 'd49b55')
            self.cart(1.62,-.76,old)
            if old:
                self.rod((1.26,.07,.45),(2.12,3.73,.45),.1,DARK)
                self.box(2.46,3.07,.45,1.16,.77,.14,'3c6893')
                self.oval(-1.83,.79,-1.27,.61,.91,.22,SLATE)
            else:
                self.box(.21,1.89,-.5,.5,.6,.36,'a66541')
                self.oval(-2.31,.44,-1.51,.52,.5,.57,'534042')
                self.rod((-.72,.38,-1.87),(.64,.38,-1.87),.33,'98846b')


RECIPES = {'base': Model.palace, 'Barracks': Model.barracks, 'Village': Model.cottage, 'Infirmary': Model.shop,
           'Farm': Model.field, 'Market': Model.market, 'Beacon': Model.lookout,
           'Pass': Model.pass_gate, 'Arsenal': Model.arsenal,
           'Rampart': Model.rampart, 'Chevaux': Model.barricade, 'Pitfall': Model.trap}


RECIPES.update({
    'City':lambda m:m.fortress(True), 'Checkpoint':lambda m:m.fortress(False),
    'Hamlet':Model.homestead, 'Granary':Model.granary, 'Bazaar':Model.bazaar,
    'Mine':Model.mine, 'Lumber':Model.sawmill, 'Stable':Model.pasture,
    'Ruins':Model.ruins, 'Mountain':Model.mountain, 'Stronghold':Model.stockade,
})
for name in ('Ferry','Harbor','Pirates'):
    RECIPES[name]=lambda m,k=name:m.quay(k)
for name in ('Bandits','Nomads','Uprising','Revolt','Refugees','Remnants'):
    RECIPES[name]=lambda m,k=name:m.warband(k)


def bake_packet(raw,level,suffix):
    magic,n=unpack_from('<4sH',raw)
    assert magic==b'ZCM1' and (n==32 or (level==0 and n==39))
    out=bytearray(raw[:6])
    at=6
    pending=set(RECIPES)
    for _ in range(n):
        size=raw[at]
        key=raw[at+1:at+1+size].decode()
        out.extend(raw[at:at+1+size])
        at+=size+1
        start=at
        nv,ni=unpack_from('<II',raw,at)
        at+=8+nv*28+ni*4
        kind=key.removesuffix(suffix)
        if kind not in pending:
            out.extend(raw[start:at])
            continue
        pending.remove(kind)
        old=iter_unpack('<6f4B',raw[start+8:start+8+nv*28])
        limits=[(min(v),max(v)) for v in list(zip(*old))[:3]]
        model=Model(level)
        RECIPES[kind](model)
        out.extend(model.bake(limits))
        print(key, len(model.faces))
    assert not pending and at==len(raw)
    return out


def bake_all(root=ROOT):
    changes={}
    for level,(name,suffix) in enumerate([('base',''),('Village','Far'),('Distant','Low')]):
        path=root/f'CampaignModel_{name}.bytes'
        data=gzip.decompress(path.read_bytes())
        generated=bake_packet(data,level,suffix)
        if generated!=data:
            changes[path]=gzip.compress(bytes(generated),6,mtime=0)
    for path,data in changes.items():
        path.write_bytes(data)


if __name__=='__main__':
    bake_all()
