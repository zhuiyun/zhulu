"""Generate Wanli Shanhe buildings. Run after the Blender export, or via q_world.py.
Front is -Z. Keep source ground footprints for picking, paving, placement and wall joins.
"""
import math
import gzip
import struct
import numpy as np
from q_world import Shape, ROOT, read, write

GOLD, HONEY, RED, CORAL = 'ffca56','eda337','c63922','d46932'
TEAL, JADE, BLUE, INK = '287d78','579654','3269ba','35394b'
STONE, ROCK, MILK, SAND = 'e9d9bf','af9c8f','fff1d5','f8d699'
WOOD, OAK, DARK, LEAF = '99512a','d88940','49281f','87b43a'
SLATE, PLUM = '485d75','883e5c'


# The plot and the strategic settlement deliberately use different silhouettes.
PLOTS = ('base','Barracks','Village','Farm','Market','Infirmary','Arsenal',
         'Rampart','Pass','Beacon','Chevaux','Pitfall')
SITES = ('City','Hamlet','Granary','Bazaar','Checkpoint','Stable','Mine','Lumber',
         'Ferry','Harbor','Ruins','Mountain','Bandits','Stronghold','Pirates',
         'Nomads','Refugees','Uprising','Revolt','Remnants')
ALIAS = dict(Hamlet='Village', Granary='Farm', Bazaar='Market', Checkpoint='Pass')


class Kit(Shape):
    def ball(self,x,y,z,r,c):
        self.puff((x,y,z),(r,r,r),c)

    def tub(self,x,y,z,r,h,c,top=1):
        self.lathe((x,y,z),(r,h,r),c,[(0,.9),(.09,1),(.91,top),(1,top*.92)],10)

    def pine(self,x,y,z,h):
        self.tub(x,y,z,.15,h*.56,WOOD)
        for i,col in enumerate(('378568',LEAF)):
            self.tub(x,y+h*(.23+.28*i),z,h*(.32-.07*i),h*.49,col,.24)

    def drum(self,x,y,z,r,c):
        self.lathe((x,y,z),(r,r,.19),c,[(-1,.88),(-.72,1),(.72,1),(1,.88)],12,axis=2)

    def spikes(self,x,z,n,h):
        for i in range(n):
            a=x+i*.46
            self.tub(a,0,z,.24,h,WOOD)
            self.tub(a,h,z,.24,.48,SAND,.08)
        self.box(x+.23*(n-1),h*.55,z-.2,n*.46,.21,.2,DARK)

    def camp(self,k,c):
        army=k=='Revolt'
        if army:
            self.lathe((0,0,0),(2.81,1,2.36),c,[(0,1),(.23,.99),(2.31,.79),(2.56,.85),
                       (2.73,.84),(3.08,.48),(3.37,.19)],12,.54)
            self.lathe((0,0,0),(2.81,1,2.36),GOLD,[(2.47,.862),(2.61,.864)],12,.54)
            self.tub(0,3.27,0,.58,.22,GOLD)
            for side in (-1,1):
                self.rod((side*2.36,0,-1.57),(side*1.86,2.61,-1.26),.126,SAND)
                self.ball(side*1.86,2.61,-1.26,.203,GOLD)
        else:
            # A-frame sheet and crossed ridge poles.
            for side in (-1,1):
                start=len(self.p)
                self.box(side*1.35,1.52,0,2.81,.23,4.02,c)
                for v in self.p[start:]:
                    v[1]+=1.52-abs(v[0])*1.07
                for z in (-1.98,1.98):
                    self.rod((side*2.72,0,z),(-side*.41,3.58,z),.164,WOOD)
                start=len(self.p)
                self.box(side*.89,1.42,-1.81,1.78,2.84,.28,RED if k=='Bandits' else c)
                for v in self.p[start:]:
                    u=v[1]/2.84
                    v[0]=side*((1-u)*.96+abs(v[0])*(1-.92*u))
            self.rod((0,3.03,-2.33),(0,3.03,2.34),.22,OAK)
            for z in (-2,2): self.tub(0,2.86,z,.38,.25,SAND)
            for x in (-1.69,1.1):
                a=len(self.p)
                self.box(x,1.53,0,.79,.18,.79,SAND if k in ('Remnants','Refugees') else c)
                for v in self.p[a:]: v[1]+=1.74-abs(v[0])*1.07
        a=len(self.p)
        self.box(0,1.06,-2.37 if army else -1.62,2.04,2.12,.18,DARK)
        for v in self.p[a:]:
            v[0]*=1-v[1]*(.12 if army else .424)
            if army: v[2]+=.218*v[1]
        if army:
            for side in (-1,1):
                self.rod((side*1.09,.12,-2.34),(side*.93,.78,-2.26),.246,MILK,.63)
                self.rod((side*.93,.78,-2.26),(side*.49,1.85,-2.12),.194,MILK,2.26)
                self.tub(side*.93,.61,-2.26,.242,.22,RED)

    def box(self,x,y,z,w,h,d,c):
        # Simplify bevels on distant keeps.
        if self.coarse:
            self.beam((x,y,z),(w/2,h/2,d/2),c,roundness=.09)
            return
        # Rounded cuboid built from shared edge loops. Preserve flat panel centres.
        r=min(min(w,h,d)*.235,.158)
        dims=(w/2,h/2,d/2)
        center=(x,y,z)
        cache={}
        def vertex(q):
            key=tuple(q)
            if key not in cache:
                k=math.sqrt(sum(abs(i)==2 for i in q))
                pos=[center[j]+math.copysign(dims[j]-r+(r/k if abs(t)==2 else 0),t)
                     for j,t in enumerate(q)]
                cache[key]=len(self.p)
                self.p.append(pos)
                self.c.append(bytes.fromhex(c))
            return cache[key]
        coords=(-2,-1,1,2)
        for axis in range(3):
            for side in (-2,2):
                grid=[]
                for u in coords:
                    for v in coords:
                        q=[0,0,0]
                        q[axis]=side
                        q[(axis+1)%3]=u
                        q[(axis+2)%3]=v
                        grid.append(vertex(q))
                for i in (0,1,2,4,5,6,8,9,10):
                    a,b,d,e=[grid[i+j] for j in (0,4,1,5)]
                    if side<0: b,d=d,b
                    self.f.extend(((a,b,d),(b,e,d)))

    def ring(self,x,y,z,r,t,c,side=False):
        a=len(self.p)
        for i in range(12):
            u=i*math.pi/6
            for j in range(6):
                v=j*math.pi/3
                dx=(r+t*math.cos(v))*math.cos(u)
                dy=(r+t*math.cos(v))*math.sin(u)
                dz=t*math.sin(v)
                self.p.append([x+dz,y+dy,z-dx] if side else [x+dx,y+dy,z+dz])
                self.c.append(bytes.fromhex(c))
        for i in range(12):
            for j in range(6):
                b=a+i*6
                d=a+(i+1)%12*6
                k=(j+1)%6
                self.f.extend(((b+j,d+j,b+k),(b+k,d+j,d+k)))

    def rod(self,a,b,r,c,tip=1,n=8):
        v=np.subtract(b,a)
        length=np.linalg.norm(v)
        y=v/length
        x=np.cross(y,[0,0,1] if abs(y[2])<.9 else [1,0,0])
        x/=np.linalg.norm(x)
        start=len(self.p)
        self.lathe((0,0,0),(r,length,r),c,[(0,.91),(.11,1),(.89,tip),(1,.9*tip)],n)
        self.p[start:]=(np.asarray(self.p[start:])@np.array([x,y,np.cross(x,y)])+a).tolist()

    def leaf(self,a,b,r,c):
        start=len(self.p)
        self.rod(a,b,r,c,.36,6)
        for i,p in enumerate(self.p[start:]):
            f=(.12,.84,.85,.14)[i//6]
            mid=np.array(a)+np.subtract(b,a)*(0,.11,.89,1)[i//6]
            p[:]=mid+(p-mid)*f
            p[1]+=(0,.06,.06,0)[i//6]

    def wheat(self,x,z,h):
        for sign in (-1,1):
            self.leaf((x,.32,z),(x+sign*.41,h*.89,z-.3),.17,'c18a24')
        self.link((x,.26,z),(x,h,z),.073,HONEY)
        for i in range(3):
            for s in (-1,1):
                self.leaf((x,h-.38+i*.26,z),(x+s*.29,h+.19+i*.26,z),.21,
                          GOLD if (s+i)%2 else 'ffdf73')
        self.puff((x,h+.61,z),(.16,.36,.17),GOLD,6)

    def greens(self,x,y,z,r):
        for i in range(6):
            a=i*math.pi/3
            self.leaf((x,y,z),(x+.76*r*math.cos(a),y+r*(.48+.42*(i%2)),z+.76*r*math.sin(a)),
                      .21*r,('72972c','97bc33','599030')[i%3])

    def flag(self,x,y,z,h,c):
        self.tub(x,y,z,.083,h,WOOD)
        self.ball(x,y+h,z,.145,GOLD)
        for dy in (.16,.78):
            if not self.coarse: self.tub(x,y+h-dy,z,.114,.09,GOLD)
        # Split tail. The gold binding shares the same camber as the cloth.
        n=3 if self.coarse else 8
        for dy,half,col in ((0,.36,c),(.36,.031,GOLD),(-.36,.031,GOLD)):
            if dy and (self.coarse or c!=BLUE): continue
            for i in range(n+1):
                u=i/n
                for v in (dy-half,dy,dy+half):
                    self.p.append([x+1.38*u-.39*u**6*(1-abs(v)/.4),
                                   y+h-.49+v+.105*math.sin(5*u),z+.18*math.sin(6*u)])
                    self.c.append(bytes.fromhex(col))
                if i:
                    for a in (len(self.p)-6,len(self.p)-5):
                        self.f.extend(((a,a+1,a+3),(a+1,a+4,a+3)))

    def roof(self,x,y,z,w,d,h,c,hip=False,trim=True):
        # Tile strips follow a flared eave. The hip pieces meet on the diagonals.
        if self.coarse:
            if not hip:
                for face in (-1,1):
                    start=len(self.p)
                    self.box(x,y,z+face*d*.25,w,.29,d*.54,c)
                    for p in self.p[start:]: p[1]+=h*(1-abs(p[2]-z)*2/d)
                self.box(x,y+h,z,w,.21,.32,OAK)
                return
            self.lathe((x,y,z),(w*.5,h,d*.5),c,[(0,1),(.22,1),(.98,.51)],12,.16,upturn=.32)
            self.box(x,y+h,z,w*.6,.23,.38,GOLD)
            return
        # Sweep a soft rectangular section along each curved tile.
        end=w*(.255 if hip else .48)
        n=max(5,round(w/.48))
        rise=.38 if trim else .06
        for face in range(4 if hip else 2):
            side=face>=2
            sign=1 if face%2 else -1
            total=max(4,n-2) if side else n
            for j in range(total):
                a=len(self.p)
                for row,(t,r) in enumerate(((-.044,.62),(-.025,.91),(.015,1),(.29,1),(.57,1),(.82,1),(1,.94))):
                    for i in range(10):
                        angle=math.tau*i/10
                        u=((j+.5+.5*r*math.copysign(abs(math.cos(angle))**.72,math.cos(angle)))/total)*2-1
                        v=r*math.copysign(abs(math.sin(angle))**.72,math.sin(angle))
                        dx=u*(1-t*(.97 if side else .49) if hip else 1)
                        dz=sign*(1-t*(.49 if side else 1))
                        if side: dx,dz=dz,-dx*sign
                        else: dx*=sign
                        dy=(.25*t+.75*t*t+rise*u**4*(1-.75*t))*h
                        self.p.append([x+dx*w/2,y+dy+v*min(.215,h*.24),z+dz*d/2])
                        self.c.append(bytes.fromhex(c))
                        if row:
                            b=a+(row-1)*10+i
                            e=a+(row-1)*10+(i+1)%10
                            self.f.extend(((b,b+10,e),(e,b+10,e+10)))
                for i in range(1,9):
                    self.f.extend(((a,a+i,a+i+1),(a+60,a+61+i,a+60+i)))
        col=GOLD if trim else OAK
        self.rod((x-end,y+h+.07,z),(x+end,y+h+.07,z),.19,col)
        for s in (-1,1):
            self.drum(x+s*end,y+h+.1,z,.235,col)
            if not trim:
                for sign in (-1,1):
                    self.rod((x+s*end,y+h+.06,z),(x+s*end,y+.14,z+sign*d*.52),.16,OAK)
            if trim:
                for sign in (-1,1):
                    last=None
                    for t in (0,.27,.56,.82,1):
                        p=(x+s*(w*.5*(1-t)+end*t),y+h*(.54-.15*t+.72*t*t),z+sign*d*.5*(1-t))
                        if last is not None: self.link(last,p,.162,GOLD)
                        self.ball(*p,.166 if t else .226,GOLD)
                        last=p

    def doors(self,x,y,z,w,h,c=RED):
        if self.coarse:
            self.box(x,y+h*.5,z,w,h,.32,c)
            return
        self.box(x,y+h*.5,z,w+.32,h+.15,.27,WOOD)
        for s in (-1,1):
            self.box(x+s*w*.244,y+h*.5,z-.12,w*.48,h,.25,c if c!=WOOD else OAK)
            self.ball(x+s*w*.139,y+h*.59,z-.29,.078,GOLD)
            self.ring(x+s*w*.139,y+h*.53,z-.32,w*.081,.04,GOLD)

    def arch(self,r,spring,depth,top,closed=False):
        # The voussoirs span the entire passage. Fill the spandrels up to
        # the lintel without putting an opaque box through the opening.
        n=5 if self.coarse else 13
        for i in range(n):
            a,b=math.pi*i/n,math.pi*(i+1)/n
            start=len(self.p)
            self.beam((0,0,0),(.5,.5,depth/2),STONE if i%2 else 'd6c3af')
            for p in self.p[start:]:
                u=a+(b-a)*(.5-p[0])
                radius=r+.38*(.5+p[1])
                p[:]=[radius*math.cos(u),spring+radius*math.sin(u),p[2]]
            start=len(self.p)
            self.beam((0,0,0),(.5,.5,depth*.46),'c4af9d')
            for p in self.p[start:]:
                t=.5-p[0]
                x,y=[(r+.35)*((1-t)*f(a)+t*f(b)) for f in (math.cos,math.sin)]
                p[:]=[x,spring+y+(top-spring-y)*(.5+p[1]),p[2]]
        for side in (-1,1):
            self.box(side*(r+.19),spring*.5,0,.38,spring,depth,STONE)
        if not closed: return
        z=-depth*.5
        for side in (-1,1):
            for i in range(1 if self.coarse else 5):
                width=r if self.coarse else r/5
                x=(i+.5)*width
                h=spring+math.sqrt(r*r-x*x)
                self.box(side*x,h*.5,z+.19,width,h,.25,RED if i%2 else 'ac3020')
            if self.coarse: continue
            for h in (.36,spring-.18,spring+.44):
                for x in (.21,.55,.86):
                    self.ball(side*r*x,h,z+.04,.067,GOLD)
            self.drum(side*.29,.99,z+.13,.152,GOLD)
            self.ring(side*.29,.86,z-.087,.134,.038,GOLD)

    def antlers(self,h):
        self.drum(0,h,-.09,.23,GOLD)
        for sign in (-1,1):
            for a,b in [((.06,0),(.39,.31)),((.39,.31),(.75,.36)),
                        ((.75,.36),(.88,.56)),((.39,.31),(.38,.58))]:
                u=(sign*a[0],h+a[1],0)
                v=(sign*b[0],h+b[1],0)
                self.link(u,v,.108,GOLD)
                self.puff(v,(.115,.115,.115),GOLD,6)

    def hall(self,x,y,z,w,d,h,c,wall=MILK):
        B=self.box
        B(x,y+h/2,z,w,h,d,wall)
        for i in range(4):
            B(x+(i-1.5)*w*.25,y+.2,z,w*.254,.41,d+.26,STONE)
        for s in (-1,1):
            for t in (-1,1):
                a,b=x+s*w*.47,z+t*d*.47
                B(a,y+h/2,b,.31,h,.32,WOOD)
                B(a,y+.26,b,.51,.52,.55,STONE)
            B(x+s*w*.5,y+h*.55,z,.2,h*.5,d*.42,WOOD)
            for u in (-1,1):
                for v in (-1,1):
                    B(x+s*(w*.5+.08),y+h*(.55+.105*u),z+v*d*.087,.1,h*.16,d*.126,GOLD)
            B(x+s*w*.49,y+h-.15,z,.29,.32,d,WOOD)
        B(x,y+h-.18,z-d*.49,w,.37,.24,WOOD)
        # Cream triangular gables fill the space below the ridge.
        a=len(self.p)
        B(x,y+h+w*.14,z,w*.98,w*.31,d*.94,wall)
        for p in self.p[a:]:
            p[2]=z+(p[2]-z)*max(.03,1-(p[1]-y-h)/(w*.31))
        self.doors(x,y,z-d/2,w*.42,h*.79,WOOD)
        B(x,y+.09,z-d/2-.34,w*.5,.18,.58,STONE)
        self.roof(x,y+h,z,w*1.24,d*1.36,w*.31,c,False,False)

    def wall(self,x,y,z,w,h,d):
        rows=4 if w>=4 else 3
        for j in range(rows):
            n=max(2,round(w/1.46))
            edges=[0]+[(i-(.5 if j%2 else 0))/n for i in range(1,n+j%2)]+[1]
            for i,(l,r) in enumerate(zip(edges,edges[1:])):
                self.box(x+w*((l+r)*.5-.5),y+(j+.5)*h/rows,z,w*(r-l)-.012,h/rows-.012,
                         d+(.16 if j in (0,rows-1) else 0),('d9cabb','cebbab','ddccbb')[(i+j)%3])
        self.box(x,y+h-.06,z,w,.22,d+.26,STONE)
        n=max(2,round(w/1.49))
        for i in range(n):
            self.box(x+w*((i+.5)/n-.5),y+h+.29,z,w*.57/n,.62,d*.86,STONE)

    def wheel(self,x,y,z,r):
        self.ring(x,y,z,r*.86,r*.155,OAK)
        for j in range(8):
            a=math.pi*j/4
            self.rod((x,y,z),(x+r*.86*math.cos(a),y+r*.86*math.sin(a),z),r*.084,WOOD)
        self.drum(x,y,z,r*.29,WOOD)
        self.drum(x,y,z-.11,r*.195,GOLD)

class DistantKit(Kit):
    # Reuse the exact layout, including per-vertex deformations. Suppress
    # bevel rings, tiny fasteners and internal seams below phone resolution.
    def box(self,x,y,z,w,h,d,c):
        start=len(self.p)
        for i in range(8):
            self.p.append([x+(.5 if i&1 else -.5)*w,y+(.5 if i&2 else -.5)*h,z+(.5 if i&4 else -.5)*d])
            self.c.append(bytes.fromhex(c))
        for a,b,d,e in ((0,2,3,1),(4,5,7,6),(0,4,6,2),(1,3,7,5),(0,1,5,4),(2,6,7,3)):
            self.f.extend(((start+a,start+b,start+d),(start+a,start+d,start+e)))

    def rod(self,a,b,r,c,tip=1,n=8):
        if r>=.08: self.link(a,b,r,c)

    def leaf(self,a,b,r,c):
        if r>=.13: self.link(a,b,r,c)

    def tub(self,x,y,z,r,h,c,top=1):
        self.lathe((x,y,z),(r,h,r),c,[(0,1),(1,top)],6)

    def puff(self,p,r,c,n=8,box=1):
        if max(r)>=.14: super().puff(p,r,c,5,box)

    def ring(self,x,y,z,r,t,c,side=False):
        if r>.32: self.drum(x,y,z,r,c)

    def drum(self,x,y,z,r,c):
        self.lathe((x,y,z),(r,r,.16),c,[(-1,1),(1,1)],7,axis=2)

    def wheat(self,x,z,h):
        self.box(x,h*.6,z,.76,h*1.2,1.17,GOLD)

    def wall(self,x,y,z,w,h,d):
        self.box(x,y+h*.5,z,w,h,d,STONE)
        for i in range(3):
            self.box(x+(i-1)*w/3,y+h+.3,z,w*.19,.6,d,STONE)


def build(k,distant=False):
    m=DistantKit() if distant else Kit()
    m.coarse=distant or k=='baseFar'
    B,T,H,F=m.box,m.tub,m.hall,m.flag
    if k in ('base','baseFar','City','Stronghold'):
        home=k.startswith('base')
        timber=k=='Stronghold'
        c=TEAL if home else PLUM if timber else SLATE
        B(0,1.58,.21,4.36,3.16,3.54,WOOD if timber else MILK)
        B(0,3.83,.12,3.78,1.59,3.08,MILK)
        for y,w,d in ((3.04,4.62,3.97),(4.47,4.09,3.38)):
            B(0,y,0,w,.31,d,WOOD if timber else RED)
        for side in (-1,1):
            x=side*1.98
            for z in (-1.7,1.68):
                T(x,0,z,.244,3.16,WOOD if timber else RED)
                B(x,.29,z,.61,.58,.62,STONE)
            for z in (-1.46,1.58):
                for u in ((1.78,) if m.coarse else (.74,1.78)):
                    B(side*u,4.03,z,.22,1.05,.23,RED if not timber else WOOD)
            if home:
                if not m.coarse or distant: m.wall(side*2.94,0,-.89,1.89,1.53,1.62)
                else:
                    B(side*2.94,.76,-.89,1.89,1.52,1.62,STONE)
                    for u in (2.43,3.45): B(side*u,1.78,-.89,.59,.57,1.49,STONE)
                start=len(m.p)
                F(side*2.94,1.42,-.72,1.83,BLUE)
                if side<0:
                    for p in m.p[start:]: p[0]=-5.88-p[0]
                    # Mirror winding with the banner.
                    for i in range(len(m.f)-1,-1,-1):
                        if m.f[i][0]<start: break
                        m.f[i]=m.f[i][::-1]
                T(side*1.71,2.39,-2.17,.073,.64,HONEY)
                m.puff((side*1.71,2.32,-2.17),(.33,.41,.33),'fa4323',6 if m.coarse else 12)
                if not m.coarse:
                    for y in (1.87,2.64): T(side*1.71,y,-2.17,.21,.13,GOLD)
                    T(side*1.71,1.55,-2.17,.09,.36,RED)
            else:
                x=side*2.92
                if timber:
                    m.spikes(x-1.15,-2.03,6,2.01)
                    for dx in (-.56,.56): T(x+dx,0,-1,.16,3.73,WOOD)
                    F(x,4.38,-.88,1.24,PLUM)
                else: m.wall(x,0,-1,2.19,2.15,2.19)
                B(x,2.96,-1,1.71,1.41,1.86,WOOD if timber else RED)
                B(x,3.11,-1.96,1.19,.59,.15,DARK)
                m.roof(x,3.66,-1,2.41,2.46,.83,OAK if timber else c,True)
        if timber: m.doors(0,0,-1.76,3.04,2.67,WOOD)
        else:
            start=len(m.p)
            m.arch(1.16,1.32,1.02,2.99,True)
            for p in m.p[start:]: p[2]-=1.54
        m.roof(0,3.17,0,5.44,4.47,1.03,c,True)
        m.roof(0,4.61,0,4.82,4.08,1.17,c,True)
        if home:
            start=len(m.p)
            m.antlers(5.93)
            for p in m.p[start:]:
                p[0]*=1.27
                p[1]=5.93+(p[1]-5.93)*1.42
    elif k in ('Village','Infirmary','Stable','Lumber'):
        H(0,0,.28,4.18,3.44,2.71,dict(Village=TEAL,Infirmary=JADE,Stable=HONEY,Lumber=TEAL)[k])
        if k=='Village':
            m.lathe((-1.65,0,-1.97),(.54,.92,.54),CORAL,[(0,.69),(.27,1),(.74,.94),(.91,.71),(1,.83)],10)
            T(-1.65,.91,-1.97,.34,.04,DARK)
            B(1.32,1.28,-1.52,.96,.90,.16,WOOD)
            B(1.32,1.28,-1.57,.74,.68,.12,GOLD)
            B(1.32,1.28,-1.61,.76,.10,.09,WOOD)
            B(1.32,1.28,-1.61,.10,.70,.09,WOOD)
        if k=='Infirmary':
            m.rod((1.72,2.42,-1.65),(2.95,2.42,-1.65),.113,WOOD)
            T(2.64,1.73,-1.65,.065,.71,RED)
            for y,r in ((.92,.66),(1.66,.46)): m.ball(2.64,y,-1.65,r,GOLD)
            B(0,2.05,-1.62,1.54,.87,.22,SAND)
            for x in (-.94,.94):
                T(x,0,-2,.34,.58,'9c5835',.8)
                T(x,.57,-2,.32,.11,SAND)
            for s in (-1,0,1):
                m.leaf((0,1.77,-1.76),(s*.48,2.36-.25*abs(s),-1.79),.171,LEAF)
            m.rod((-2.39,2.16,-.9),(-2.39,2.16,1.45),.09,WOOD)
            for i in range(3):
                for j in (-1,0,1):
                    m.leaf((-2.4,2.17,i*.69-.51),(-2.65,1.21,i*.69-.51+j*.24),.17,LEAF if j else JADE)
        if k=='Lumber':
            for x,y in ((-1.99,.49),(-.92,.49),(-1.45,1.34)):
                m.lathe((x,y,-1.96),(.52,.52,1.14),WOOD,[(-1,1),(1,1)],10,axis=2)
                m.drum(x,y,-2.96,.4,SAND)
            T(.78,0,-1.95,.46,.62,WOOD)
            T(.78,.56,-1.95,.42,.08,SAND)
            m.rod((.72,.62,-1.95),(1.66,1.74,-1.95),.104,OAK)
            B(.84,.82,-1.95,.54,.4,.18,SLATE)
            m.pine(2.47,0,-1.47,3.26)
        if k=='Stable':
            for x in (-1.18,1.18):
                m.puff((x,1.39,-1.78),(.53,.78,.48),OAK)
                m.puff((x,1.13,-2.16),(.46,.32,.4),SAND)
                for s in (-1,1):
                    T(x+s*.28,1.93,-1.76,.16,.54,WOOD,.36)
                    m.ball(x+s*.22,1.63,-2.18,.085,INK)
            for x in (-2.37,0,2.37): B(x,.59,-2.29,.23,1.18,.29,WOOD)
            for y in (.25,.84): B(0,y,-2.29,5.14,.22,.27,OAK)
            B(2.32,.39,-2.87,1.06,.78,.84,HONEY)
            for x in (2,2.6): B(x,.41,-2.87,.06,.81,.89,SAND)
    elif k=='Barracks':
        # A long ridge and four tent corners, deliberately distinct from
        # the round rebel tent and the steep A-frame of an outlaw camp.
        for i in range(12):
            start=len(m.p)
            B((i-5.5)*.443,1.27,0,.452,2.54,4.14,BLUE if i%2 else '305ea6')
            for p in m.p[start:]:
                p[0]*=1-.029*p[1]
                p[2]*=1-.048*p[1]
        for side in (-1,1):
            for i in range(8):
                start=len(m.p)
                B((i-3.5)*.63,2.55,side*.98,.64,.18,2.02,BLUE)
                for p in m.p[start:]:
                    t=1-abs(p[2])/2
                    p[1]+=1.24*t
                    p[0]*=1-.61*t
            # End panels close the two trapezoids along the hip seams.
            start=len(m.p)
            B(side*2.5,2.55,0,.13,.14,4.02,'2d5da0')
            for p in m.p[start:]:
                t=.5-(p[0]*side-2.5)/.13
                p[0]=side*(2.5-1.54*t)
                p[1]+=1.24*t
                p[2]*=1-.985*t
            x=side*2.42
            m.rod((x*1.12,0,-2.08),(x,2.56,-1.91),.102,SAND)
            m.rod((x,2.56,-1.91),(side*.97,3.8,0),.102,MILK)
            m.rod((x,2.56,1.91),(side*.97,3.8,0),.102,MILK)
            m.rod((x,2.56,-1.91),(x,2.56,1.91),.104,SAND)
            B(0,2.53,side*1.94,5.16,.23,.21,MILK)
            m.ball(x,2.55,-1.94,.19,OAK)
            m.rod((side*1.09,.14,-2.28),(side*.31,2.41,-2.04),.22,'588ccd')
        m.rod((-1.12,3.81,0),(1.12,3.81,0),.142,OAK)
        F(-.73,3.82,0,1.56,BLUE)
        start=len(m.p)
        B(0,1.17,-2.08,2.24,2.34,.19,'222439')
        for p in m.p[start:]:
            p[0]*=1-.34*p[1]
            p[2]+=.085*p[1]
        for x in (-2.63,-2.11,-1.59):
            T(x,0,-2.56,.072,2.46,WOOD)
            T(x,2.46,-2.56,.16,.62,STONE,.047)
            T(x,2.17,-2.56,.133,.31,RED,.46)
        for x in (-2.77,-1.44): B(x,.49,-2.6,.17,.98,.31,WOOD)
        for y in (.19,.87): B(-2.11,y,-2.64,1.63,.18,.24,OAK)
        for x in (1.2,2.19):
            m.rod((x-.19,0,-2.87),(x+.13,.81,-2.41),.117,RED)
        B(1.7,.38,-2.64,1.62,.21,.24,RED)
        m.rod((1.7,1.16,-2.12),(1.7,1.16,-3.14),.88,RED)
        for z in (-2.21,-3.02): m.drum(1.7,1.16,z,.90,HONEY)
        m.drum(1.7,1.16,-3.09,.75,SAND)
        for i in range(8):
            m.ball(1.7+.7*math.sin(i*math.pi/4),1.13+.78*math.cos(i*math.pi/4),-3.24,.059,GOLD)
    elif k=='Arsenal':
        for x in (-1.84,1.84):
            for z in (-1.31,1.31):
                B(x,1.41,z,.37,2.82,.38,WOOD)
                B(x,.24,z,.63,.48,.62,STONE)
        B(0,2.62,0,4.58,.39,3.47,OAK)
        m.roof(0,2.76,0,4.54,3.97,1.04,BLUE,False,False)
        m.wheel(.44,1.24,-1.73,1.38)
        for i in range(3):
            for j in range(2 if i<2 else 1):
                z=j*.7-.35
                m.rod((-2.36,i*.58+.33,z),(1.68,i*.58+.33,z),.32,WOOD)
                m.rod((-2.42,i*.58+.33,z),(-2.34,i*.58+.33,z),.269,OAK)
        B(-1.63,.37,-2.28,2.04,.24,.86,WOOD)
        for x in (-2.37,-.91): m.wheel(x,.31,-2.74,.32)
        T(-1.74,.43,-2.28,.16,.83,OAK)
        m.rod((-2.31,.63,-2.28),(-.79,1.93,-2.28),.13,OAK)
        T(-.79,1.79,-2.28,.34,.29,WOOD,1.23)
    elif k=='Beacon':
        for s in (-1,1):
            for t in (-1,1):
                x,z=s*1.31,t*1.31
                B(x,.31,z,.87,.62,.87,STONE)
                m.rod((x,.48,z),(x*.78,2.87,z*.78),.231,WOOD)
                T(x,.54,z,.29,.16,GOLD)
                B(x*.78,3.36,z*.78,.28,2.27,.28,OAK)
            for t in (-1,1):
                m.rod((s*1.27,.68,t*1.27),(-s*1.09,2.48,t*1.09),.144,OAK)
                m.rod((s*1.27,.68,t*1.27),(s*1.09,2.48,-t*1.09),.147,OAK)
            for y in (2.53,3.34):
                B(0,y,s*1.26,2.94,.26,.29,OAK)
                B(s*1.26,y,0,.29,.26,2.91,OAK)
            for i in (-1,0,1):
                B(i*.78,2.93,s*1.26,.14,.66,.15,WOOD)
                B(s*1.26,2.93,i*.78,.15,.66,.14,WOOD)
        B(0,2.49,0,2.81,.34,2.81,WOOD)
        m.roof(0,4.41,0,3.46,3.46,1.04,TEAL,True)
        F(0,5.46,0,1.21,BLUE)
        for x in (-.41,.41): m.rod((x,.01,-1.96),(x,2.56,-1.37),.083,WOOD)
        for i in range(7): B(0,.31+i*.34,-1.89+i*.08,.91,.103,.16,OAK)
        T(0,2.55,-.47,.14,.93,WOOD)
        m.rod((0,3.52,-1.67),(0,3.41,.37),.122,WOOD)
        for x in (-.83,.83): m.rod((0,3.51,-1.31),(x,3.51,-.82),.084,DARK)
    elif k=='Rampart':
        m.wall(0,0,0,6.012,3.39,2)
    elif k in ('Pass','Checkpoint'):
        m.arch(1.18,1.58,2.36,3.23)
        for s in (-1,1):
            m.wall(s*2.49,0,0,1.98,2.64,1.94)
            B(s*1.58,1.66,-1.09,.29,3.32,.31,RED)
            B(s*1.58,.33,-1.1,.54,.66,.57,STONE)
            if k=='Checkpoint':
                for x,h in ((2.5,2.36),(3.31,1.56)):
                    m.lathe((s*x,0,-1.12),(.88,h,.94),'b9a59a',[(0,1),(.68,.76),(1,.49)],8,.61)
                    m.puff((s*x,h,-1.12),(.59,.34,.6),LEAF)
                F(s*2.64,3,.28,1.96,PLUM)
        B(0,3.32,0,3.62,.32,2.45,RED)
        if k=='Checkpoint':
            B(0,3.82,0,3.26,.78,1.94,MILK)
            for x in (-1.53,-.55,.55,1.53): B(x,3.82,0,.21,.78,2.07,RED)
        m.roof(0,4.21 if k=='Checkpoint' else 3.51,0,4.22,3.07,1.02,TEAL if k=='Pass' else PLUM,True)
    elif k=='Chevaux':
        m.rod((-3.29,1.21,0),(3.29,1.21,0),.265,WOOD)
        for x in (-2.29,0,2.29):
            for s in (-1,1):
                m.rod((x-s*.23,0,s*.92),(x+s*.23,2.35,-s*.92),.291,WOOD)
                m.rod((x+s*.23,2.35,-s*.92),(x+s*.32,2.8,-s*1.29),.284,SAND,.05)
                for j in (-.095,.095):
                    m.rod((x-.44,1.22-s*.29+j,-.38),(x+.44,1.22+s*.29+j,-.38),.135,SAND)
    elif k=='Pitfall':
        B(0,.12,0,5.58,.24,4.23,DARK)
        for s in (-1,1):
            for i in range(7):
                B((i-3)*.84,.22,s*2.16,.84,.36,.63,WOOD)
            for j in range(5):
                B(2.64*s,.22,(j-2)*.73,.64,.36,.72,WOOD)
            for z in (-2,2): m.greens(s*2.56,.38,z,1.04)
        for row in range(2):
            for i in range(5):
                T((i-2)*.89,.23,-1.43+row*.91,.24,.83+.13*((i+row)%2),OAK,.05)
        m.rod((-2.69,.88,.38),(2.69,.88,.38),.43,HONEY)
        for x in (-2.65,2.65): m.drum(x,.89,.38,.24,SAND)
        for i in range(10): B(0,.56,.17+i*.24,5.55,.24,.236,HONEY if i%2 else GOLD)
        for x in (-2,-.68,.68,2): B(x,.71,1.21,.14,.16,2.58,OAK)
    elif k=='Granary':
        for x,z,r in ((-1.15,.46,1.36),(1.37,-.52,1.07)):
            for dx in (-.61,.61):
                for dz in (-.61,.61): T(x+r*dx,0,z+r*dz,.16,.66,WOOD)
            T(x,.39,z,r,2.04*r,OAK)
            for y in (0,1.76): T(x,.39+y*r,z,1.07*r,.21*r,WOOD)
            for j in range(16):
                u=j*math.pi/8
                a,b=r*math.cos(u),r*math.sin(u)
                T(x+.97*a,.41,z+.97*b,.114*r,2*r,'bb6c2b')
                m.rod((x+1.14*a,.4+1.99*r,z+1.14*b),(x,.4+3*r,z),.26*r,HONEY,.39)
            T(x,.39+2.98*r,z,.3*r,.22*r,GOLD)
        for x in (-1.5,-.62):
            T(x,0,-1.63,.48,.93,SAND,.63)
            T(x,.86,-1.63,.31,.14,WOOD)
            T(x,.99,-1.63,.21,.19,SAND,1.41)
    elif k=='Farm':
        B(0,.18,0,6,.37,4.8,WOOD)
        for side in (-1,1):
            B(0,.39,side*2.37,6.04,.66,.23,OAK)
            B(side*2.93,.39,0,.23,.66,4.84,OAK)
            for z in (-2.34,2.34): B(side*2.93,.51,z,.46,1.02,.46,WOOD)
        for i in range(7):
            for j in range(3):
                x,z=(i-3)*.78,(j-1)*1.41
                m.wheat(x,z,1.41+.13*((i+j)%3))
    elif k in ('Market','Bazaar'):
        for x in (-2.23,2.23):
            for z in (-1.52,1.52):
                B(x,1.57,z,.34,3.14,.35,WOOD)
                B(x,.26,z,.61,.52,.62,STONE)
            for z in (-1.89,1.89): m.rod((x,3.86,0),(x,2.63,z),.161,WOOD)
            B(x,2.6,0,.33,.36,4.16,OAK)
        B(0,3.88,0,5.38,.35,.38,OAK)
        B(0,2.61,-1.89,5.64,.35,.37,OAK)
        for i in range(7):
            col=MILK if i%2 else RED
            x=(i-3)*.72
            for s in (-1,1):
                a=len(m.p)
                B(x,3.4,s*1.04,.728,.27,2.18,col)
                for p in m.p[a:]: p[1]+=.621*(1.05-abs(p[2]))
            B(x,2.59,-2.115,.73,.62,.27,col)
        for i in range(9): B((i-4)*.48,.52,-1.61,.48,1.04,.96,WOOD)
        B(0,1.03,-1.67,4.54,.23,1.34,OAK)
        for s in (-1,1):
            x=s*1.04
            T(x,1.14,-1.72,.677,.45,OAK,1.27)
            T(x,1.44,-1.72,.89,.12,SAND)
            for i in range(6):
                m.ball(x+.482*math.cos(i*math.pi/3),1.68,-1.72+.463*math.sin(i*math.pi/3),.34,
                       GOLD if s<0 else RED)
            m.ball(x,1.98,-1.72,.40,GOLD if s<0 else RED)
            m.leaf((x,2.12,-1.76),(x+.48,2.34,-1.69),.173,LEAF)
        if k=='Bazaar':
            # Reuse the stall at both sides of a taller central shop.
            stall=np.asarray(m.p)*[.57,.69,.62]
            m.p=(stall+[-2.36,0,-.46]).tolist()
            offset=len(m.p)
            m.p.extend((stall+[2.36,0,-.46]).tolist())
            m.c.extend(m.c[:])
            m.f.extend([tuple(i+offset for i in f) for f in m.f[:]])
            H(0,0,1.09,3.54,3.69,4.18,CORAL)
            B(0,2.47,-.91,3.89,.29,.59,WOOD)
            for x in (-1.17,0,1.17):
                B(x,3.45,-.86,.76,.81,.23,WOOD)
                B(x,3.45,-.99,.54,.53,.08,SAND)
    elif k=='Hamlet':
        H(0,0,1.22,2.47,2.34,2.57,HONEY)
        for side in (-1,1):
            H(side*1.68,0,-.53,1.89,1.93,1.61,TEAL if side<0 else HONEY)
            m.puff((side*1.72,.47,1.13),(.83,.82,.74),LEAF)
            T(side*.55,0,-1.98,.087,1.39,WOOD)
        T(0,0,-1.98,.69,.53,ROCK)
        T(0,.51,-1.98,.76,.15,STONE)
        T(0,.66,-1.98,.52,.035,INK)
        m.rod((-.77,1.32,-1.98),(.77,1.32,-1.98),.11,OAK)
        T(0,.57,-1.98,.04,.75,SAND)
    elif k in ('Ferry','Harbor','Pirates'):
        pirate=k=='Pirates'
        for i in range(7):
            B(0,.33,(i-3)*.61,6.4,.46,.61,OAK)
        for x in (-2.98,2.98):
            for z in (-1.84,1.84):
                T(x,0,z,.247,1.27,WOOD)
                T(x,.86,z,.272,.17,GOLD)
        if k=='Harbor':
            H(-1.25,.54,.6,2.94,2.67,2.73,SLATE,RED)
            for x in (-2.37,-1.48):
                B(x,1.03,-1.61,.86,.91,.83,OAK)
                for j in (-1,1):
                    m.rod((x-.35,1+j*.35,-2.06),(x+.35,1-j*.35,-2.06),.058,WOOD)
            T(1.51,.62,-2.25,.11,4.22,WOOD)
            for i in range(5):
                w=2.72-.26*i
                start=len(m.p)
                B(1.52,1.46+i*.66,-2.31,w,.69,.16,'f49334')
                for p in m.p[start:]:
                    p[2]-=.43*(1-((p[0]-1.52)*2/w)**2)
                    p[1]+=.25*(p[0]-1.52)
                m.rod((1.52-w/2,1.15+i*.66-w/8,-2.46),
                      (1.52+w/2,1.15+i*.66+w/8,-2.46),.067,WOOD)
        else:
            y=2.09 if pirate else .59
            if pirate:
                m.spikes(-2.88,1.56,13,1.64)
                for x in (-1,1):
                    m.rod((1+x*1.1,.45,-.54),(1-x*1.1,y,-.54),.157,OAK)
                B(1,y,0,3.44,.38,2.34,WOOD)
                F(2.58,1.32,-.31,2.88,INK)
            for x in (-.28,2.28):
                for z in (-.75,.9):
                    B(x,1.21+y,z,.33,2.48,.36,WOOD)
                    B(x,y+.2,z,.54,.5,.55,STONE)
            B(1,y+2.33,0,3.23,.31,2.25,OAK)
            m.roof(1,y+2.52,0,3.91,3.04,1.19,INK if pirate else HONEY,False,False)
            T(1.84,y,-.46,.43,.88,OAK)
            if pirate: B(1,y+.65,-.87,3.3,.21,.22,OAK)
        x=1.48 if k=='Harbor' else -1.35
        for y,r,d,col in ((.52,.39,.81,WOOD),(.91,.084,.86,OAK),(.94,.064,.69,DARK)):
            start=len(m.p)
            m.lathe((x,y,-2.32),(2,r,d),col,
                    [(u,1-.74*u**4) for u in np.linspace(-1,1,13)],8,.38,axis=0)
            for p in m.p[start:]: p[1]+=.46*((p[0]-x)/2)**4
        if pirate:
            T(x,.96,-2.31,.082,2.13,WOOD)
            for j in range(5):
                w=1.39-j*.22
                B(x-w*.5,1.49+j*.31,-2.31,w,.32,.16,'302c30')
            B(1,3.25,.74,2.86,2.15,.28,WOOD)
        elif k=='Ferry':
            m.rod((x+.41,1.22,-2.65),(x+1.68,.31,-3.74),.099,OAK)
            for i in range(6):
                m.lathe((x-.34+i*.29,1,-2.31),(.17,.82,.72),RED if pirate else HONEY,
                        [(-1,.88),(-.76,1),(.76,1),(1,.88)],10,axis=0)
            m.drum(x,1.21,-3.02,.22,GOLD)
    elif k in ('Mine','Mountain','Ruins'):
        for x,z,h in [(-2,.6,3.14),(.25,1.24,4.67),(2.05,.16,3.51),(-2.49,-.92,1.86),(2.57,-1.17,1.43)]:
            if k=='Ruins':
                m.wall(x,0,z,1.65,h*.64,1.5)
            else:
                m.lathe((x,0,z),(1.62,h,1.46),'978c86' if k=='Mine' else '7d8675',
                        [(0,1),(.53,.94),(.88,.69),(1,.41)],7,.71)
                m.puff((x,h,z),(.88,.3,.75),LEAF)
        if k=='Mine':
            B(0,1,-1.14,2.57,2,.42,INK)
            for s in (-1,1):
                B(s*1.32,1.21,-1.46,.42,2.42,.48,WOOD)
                m.rod((s*.6,.41,-2.62),(s*.6,.63,-3.85),.076,OAK)
            B(0,2.33,-1.46,3.5,.48,.55,OAK)
            for x in (-1.31,1.31):
                m.ball(x,1.86,-1.81,.203,GOLD)
                B(x,2.07,-1.81,.35,.13,.36,DARK)
            B(0,.69,-2.62,1.76,.82,1.03,WOOD)
            for x in (-.58,.58): m.wheel(x,.37,-3.19,.36)
            for x in (-.5,.11,.58): m.ball(x,1.11,-2.61,.39,'7b8093')
        elif k=='Mountain':
            H(0,.08,-1.13,2.85,2.26,1.87,OAK,WOOD)
            for x in (-3.15,1.41): m.spikes(x,-2.12,5,1.65)
            F(-1.28,2.35,-.74,2.15,RED)
            m.pine(-2.61,0,-1.36,2.53)
        else:
            for i in range(5):
                B(i-2,.3,-1.36+.37*(i%2),.94,.6,.83,STONE)
            T(-2.31,0,-1.45,.49,2.6,RED)
            T(-2.31,2.29,-1.45,.56,.2,CORAL)
            T(1.31,.09,-1.34,.39,1.97,RED)
            T(1.31,1.91,-1.34,.46,.25,CORAL)
            for i in range(3): B(0,.14+i*.24,-2.37+i*.37,2.43,.29,.43,STONE)
            m.greens(1.98,0,-1.85,1.32)
            m.roof(-1,.25,-2.69,2.04,1.36,.53,TEAL,False,False)
    elif k in ('Bandits','Nomads','Refugees','Uprising','Revolt','Remnants'):
        c=dict(Bandits=INK,Nomads=MILK,Refugees=SAND,Uprising='ffb925',
               Revolt=RED,Remnants='708195')[k]
        if k=='Nomads':
            T(0,0,0,2.58,1.74,MILK)
            T(0,1.48,0,2.68,.31,TEAL)
            T(0,1.77,0,2.63,1.32,MILK,.34)
            T(0,3,0,.91,.24,CORAL)
            m.doors(0,0,-2.48,1.33,1.78)
            for i in range(14):
                a=i*math.tau/14
                T(2.54*math.cos(a),.09,2.54*math.sin(a),.066,1.42,WOOD)
            T(0,.15,0,2.61,.14,TEAL)
            # Tethered pony beside the felt tent.
            for x in (2.11,3.16):
                for z in (-1.22,-2.04):
                    T(x,0,z,.137,1.06,WOOD)
                    T(x,0,z,.148,.24,DARK)
            m.puff((2.65,1.22,-1.65),(.99,.64,.66),OAK)
            m.puff((2.75,1.65,-1.65),(.46,.32,.68),RED)
            m.puff((1.93,1.95,-1.68),(.58,.71,.54),WOOD)
            m.puff((1.66,1.74,-2.04),(.43,.32,.46),SAND)
            for x in (1.65,2.19):
                T(x,2.39,-1.69,.145,.48,OAK,.32)
                m.ball(x,2.14,-2.12,.085,DARK)
            m.rod((3.46,1.51,-1.48),(3.83,.61,-1.45),.19,DARK)
            for i in range(12):
                a=i*math.pi/6
                m.ball(2.61*math.cos(a),1.65,2.61*math.sin(a),.115,GOLD)
        else:
            m.camp(k,c)
            if k=='Remnants':
                for p in m.p:
                    p[1]*=.63+.08*p[0]
                    p[0]-=.35*p[1]
            if k=='Revolt':
                for side in (-1,1):
                    for x in (1.56,2.47):
                        T(side*x,0,-1.98,.083,2.53,WOOD)
                        T(side*x,2.53,-1.98,.18,.59,STONE,.09)
                        m.drum(side*x,.64,-2.21,.56,RED)
                        m.ring(side*x,.64,-2.38,.51,.064,GOLD)
                        m.ball(side*x,.64,-2.43,.149,GOLD)
            if k=='Refugees':
                B(.82,.74,-2.24,2.12,.97,1.24,OAK)
                for j in range(3): m.ball(.15+j*.64,1.23,-2.26,.39,SAND)
                B(.82,.51,-2.24,2.32,.18,1.37,WOOD)
                m.wheel(.82,.68,-2.88,.66)
                T(-1.47,0,-2.43,.58,.96,WOOD,.83)
                T(-1.47,.91,-2.43,.51,.17,OAK)
                T(-.52,0,-2.18,.44,.22,ROCK)
                T(-.52,.18,-2.18,.28,.56,CORAL,.08)
                T(-.52,.22,-2.28,.18,.38,GOLD,.08)
                T(-.52,.61,-2.25,.46,.58,INK,.86)
                T(-.52,1.13,-2.25,.45,.14,DARK)
            else:
                if k=='Remnants':
                    start=len(m.p)
                    F(.21,.2,.1,3.37,c)
                    for p in m.p[start:]: p[0]-=p[1]*.31
                else: F(0,3.02,.32,1.69,c)
                if k=='Bandits':
                    m.drum(0,2.14,-2.11,.404,INK)
                    for sign in (-1,1):
                        m.rod((-.31,2.14+.29*sign,-2.34),(.31,2.14-.29*sign,-2.34),.06,MILK)
                if k=='Bandits':
                    for x in (-3,1.17): m.spikes(x,-1.75,5,.76)
                if k=='Remnants':
                    m.wheel(1.84,.86,-2.11,.83)
                    m.puff((-.98,.37,-2.31),(.6,.53,.58),SLATE)
                    T(-.98,.11,-2.31,.69,.14,ROCK)
                if k=='Uprising':
                    for x in (1.81,2.62): T(x,0,-2.23,.079,2.17,WOOD)
                    B(1.81,2.11,-2.23,.71,.19,.17,SLATE)
                    for x in (1.53,1.81,2.09): T(x,2.09,-2.23,.063,.59,SLATE)
                    B(2.62,2.14,-2.39,.46,.14,.64,SLATE)
                    for x in (-2.19,-1.39):
                        B(x,.58,-2.42,.78,1.16,.87,HONEY)
                        B(x,.54,-2.42,.8,.13,.91,SAND)
            if k=='Bandits':
                T(0,0,-2.12,.55,.39,ROCK)
                T(0,.35,-2.12,.39,.86,CORAL,.06)
                T(0,.36,-2.34,.26,.58,GOLD,.08)
                B(1.18,.42,-2.05,.96,.68,.64,WOOD)
                B(1.18,.78,-2.05,1.00,.14,.68,GOLD)
                B(1.18,.52,-2.38,.22,.22,.08,GOLD)
    else:
        raise KeyError(k)
    return m


def bounds():
    sizes={}
    for key,v,_ in read('Village'):
        if key in ('Village','baseFar'):
            sizes[key]=(v['p'].min(0),v['p'].max(0))
    if 'baseFar' not in sizes:
        _,v,_=next(read('base'))
        sizes['baseFar']=(v['p'].min(0),v['p'].max(0))
    sizes['base']=sizes['baseFar']
    for key in PLOTS+SITES:
        if key in sizes: continue
        if key in ALIAS:
            sizes[key]=sizes[ALIAS[key]]
            continue
        with gzip.open(ROOT/f'Model_{key}.bytes','rb') as f:
            magic,unit,n=struct.unpack('<4sHB',f.read(7))
            assert magic==b'ZWM2' and f.read(n).decode()==key
            count,_=struct.unpack('<HH',f.read(4))
            p=np.frombuffer(f.read(count*6),'<i2').reshape(-1,3)/unit
            sizes[key]=(p.min(0),p.max(0))
    return sizes


def bake_all():
    models={}
    distant={}
    for k,(lo,hi) in bounds().items():
        # Fit the silhouette to the reference without moving the footprint or floor.
        ratio={'base':.94,'baseFar':.94,'Village':.86,'Farm':.62,'Barracks':.83,
               'Market':.78,'Arsenal':.87,'Infirmary':.9,'Pass':.69,'Rampart':.65,
               'Pitfall':.48,'Chevaux':.63,'Beacon':1.28,'City':.93,'Hamlet':.83,
               'Granary':.99,'Stronghold':1.08,'Ferry':.78,'Harbor':.93,'Stable':.79,
               'Mine':.76,'Lumber':.92,'Bandits':.94,'Revolt':.96,'Nomads':.88,
               'Uprising':.99,'Remnants':.9,'Refugees':.79,'Pirates':1.03,
               'Ruins':.71,'Checkpoint':.79,'Mountain':.88,'Bazaar':.8}[k]
        hi=hi.copy()
        hi[1]=lo[1]+(hi[0]-lo[0])*ratio
        v,f=build(k).bake(lo,hi)
        assert np.isfinite(v['n']).all() and f.max()<len(v)
        assert np.allclose(v['p'].min(0),lo,atol=1e-5)
        assert np.allclose(v['p'].max(0),hi,atol=1e-5)
        models[k]=(v,f)
        if k!='baseFar':
            distant[k+'Low']=build(k,True).bake(lo,hi)
    write('Distant',distant)
    write('base',{'base':models.pop('base')})
    write('Village',models)


if __name__=='__main__':
    bake_all()
