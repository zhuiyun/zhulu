"""Generate Wanli Shanhe buildings. Run after the Blender export, or via q_world.py.
Front is -Z. Keep source ground footprints for picking, paving, placement and wall joins.
"""
import math
import gzip
import struct
import numpy as np
from q_world import Shape, ROOT, read, write

GOLD, HONEY, RED, CORAL = 'f7c644','e6a13c','d1422c','eb7d38'
TEAL, JADE, BLUE, INK = '2e8b7d','3da388','4a709a','2e415e'
STONE, ROCK, MILK, SAND = 'c7c0b8','9e948c','f7ecd4','f4cb8c'
WOOD, OAK, DARK, LEAF = 'b26835','d48746','6d3621','84b53e'
ROSE, PLUM = 'df5670','7c5698'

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
        army=k in ('Revolt','Uprising')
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
                self.box(x,1.53,0,.79,.18,.79,WOOD if k=='Remnants' else BLUE)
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

    def greens(self,x,y,z,r):
        for i in range(6):
            a=i*math.pi/3
            self.leaf((x,y,z),(x+.76*r*math.cos(a),y+r*(.48+.42*(i%2)),z+.76*r*math.sin(a)),
                      .21*r,('72972c','97bc33','599030')[i%3])

    def flag(self,x,y,z,h,c):
        self.tub(x,y,z,.083,h,WOOD)
        self.ball(x,y+h,z,.145,GOLD)
        for dy in (.16,.78):
            self.tub(x,y+h-dy,z,.114,.09,GOLD)
        start=len(self.p)
        self.box(x-.84,y+h-.49,z,1.68,.73,.125,c)
        for p in self.p[start:]:
            u=(x-p[0])/1.68
            p[1]=y+h-.49+(p[1]-y-h+.49)*(1-.83*u*u)+.23*u
            p[2]+=.26*math.sin(5*u)

    def roof(self,x,y,z,w,d,h,c,hip=False,trim=True):
        # Tile strips follow a flared eave. The hip pieces meet on the diagonals.
        if self.coarse:
            self.lathe((x,y,z),(w*.5,h,d*.5),c,[(0,1),(.22,1),(.9,.48)],12,.19,upturn=.32)
            self.box(x,y+h,z,w*.6,.23,.38,GOLD)
            return
        # Sweep a soft rectangular section along each curved tile.
        end=w*(.255 if hip else .48)
        n=max(4,round(w/.76))
        rise=.48 if trim else .04
        for face in range(4 if hip else 2):
            side=face>=2
            sign=1 if face%2 else -1
            total=max(4,n-2) if side else n
            for j in range(total):
                a=len(self.p)
                for row,(t,r) in enumerate(((-.044,.62),(-.025,.91),(.015,1),(.29,1),(.57,1),(.82,1),(1,.94))):
                    for i in range(10):
                        angle=math.tau*i/10
                        u=((j+.5+.5*r*math.copysign(abs(math.cos(angle))**.42,math.cos(angle)))/total)*2-1
                        v=r*math.copysign(abs(math.sin(angle))**.42,math.sin(angle))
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
                            self.f.extend(((b,e,b+10),(e,e+10,b+10)))
                for i in range(1,9):
                    self.f.extend(((a,a+i+1,a+i),(a+60,a+60+i,a+61+i)))
        col=GOLD if trim else 'c55d25'
        self.rod((x-end,y+h+.07,z),(x+end,y+h+.07,z),.19,col)
        for s in (-1,1):
            self.box(x+s*end,y+h*1.13,z,.37,.51,.5,col)
            if trim:
                for sign in (-1,1):
                    last=None
                    for t in (0,.27,.56,.82,1):
                        p=(x+s*(w*.5*(1-t)+end*t),y+h*(.54-.11*t+.71*t*t),z+sign*d*.5*(1-t))
                        if last is not None: self.link(last,p,.162,GOLD)
                        self.ball(*p,.174 if t else .214,GOLD)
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

    def crest(self,x,y,z,r):
        self.drum(x,y,z,r,GOLD)
        self.drum(x,y,z-.053,r*.83,WOOD)
        for j in range(3):
            a=j*math.tau/3
            self.ball(x+r*.44*math.cos(a),y+r*.44*math.sin(a),z-.24,r*.21,GOLD)
            self.rod((x,y,z-.25),(x+r*.46*math.cos(a),y+r*.46*math.sin(a),z-.25),
                     .09,GOLD,.65,6)

    def hall(self,x,y,z,w,d,h,c,wall=MILK):
        B=self.box
        B(x,y+h/2,z,w,h,d,wall)
        for i in range(4):
            B(x+(i-1.5)*w*.25,y+.2,z,w*.254,.41,d+.26,STONE)
        for s in (-1,1):
            for t in (-1,1):
                a,b=x+s*w*.47,z+t*d*.47
                B(a,y+h/2,b,.31,h,.32,RED if c==TEAL else WOOD)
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
        self.doors(x,y,z-d/2,w*.42,h*.79,WOOD if c==CORAL else RED)
        B(x,y+.09,z-d/2-.34,w*.5,.18,.58,STONE)
        self.roof(x,y+h,z,w*1.24,d*1.36,w*.31,c,False,c!=CORAL)

    def wall(self,x,y,z,w,h,d):
        rows=4 if w>=4 else 3
        for j in range(rows):
            n=max(2,round(w/1.46))
            edges=[0]+[(i-(.5 if j%2 else 0))/n for i in range(1,n+j%2)]+[1]
            for i,(l,r) in enumerate(zip(edges,edges[1:])):
                self.box(x+w*((l+r)*.5-.5),y+(j+.5)*h/rows,z,w*(r-l)-.012,h/rows-.012,
                         d+(.16 if j in (0,rows-1) else 0),('b9b2ac','aaa5a2','c4bdb4')[(i+j)%3])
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

def build(k):
    m=Kit()
    m.coarse=k=="baseFar"
    B,T,H,F=m.box,m.tub,m.hall,m.flag
    if k in ('base','baseFar','City','Stronghold'):
        c=TEAL if k.startswith('base') else BLUE if k=='City' else PLUM
        near=k!='baseFar'
        B(0,.5,0,6.38,1,4.75,STONE)
        B(0,1.95,0,5.14,2.46,3.84,MILK)
        B(0,2.91,0,5.52,.47,4.12,RED)
        B(0,2.33,0,5.36,.26,4,RED)
        B(0,4.06,0,4.29,1.42,3.08,RED)
        B(0,4.41,0,4.45,.38,3.14,HONEY)
        for s in (-1,1):
            for t in (-1,1):
                x,z=s*2.48,t*1.86
                B(x,1.95,z,.51,2.45,.54,RED)
                B(x,1.04,z,.73,.52,.72,GOLD)
                B(x,.49,z,.98,.98,1.02,STONE)
                B(s*2.01,4.33,t*1.52,.33,1.05,.34,RED)
            for j in (-1,0,1):
                B(s*2.91,1.14,j*1.37,.58,1.12,.66,RED)
                B(s*2.91,1.69,j*1.37,.71,.22,.73,GOLD)
            B(s*1.32,1.97,-1.99,.25,2.19,.33,RED)
            B(s*1.32,1.04,-2.09,.43,.42,.51,GOLD)
        for i in range(4):
            B(0,.12+i*.12,-3.17+i*.24,2.8,.24+i*.24,.48,STONE)
        for s in (-1,1):
            start=len(m.p)
            B(1.42*s,.5,-2.76,.37,.78,1.35,STONE)
            for p in m.p[start:]: p[1]+=(p[2]+2.76)*.56
        m.doors(0,.89,-2,2.19,1.91)
        B(0,2.82,-2.24,2.77,.23,.39,GOLD)
        if near:
            for side in (-1,1):
                m.rod((side*1.22,2.81,-2.41),(side*.91,3.06,-2.41),.11,GOLD)
            B(0,3.06,-2.41,1.89,.2,.2,GOLD)
        m.roof(0,3.18,0,6.22,5.22,1.02,c,True)
        m.roof(0,4.81,0,5.24,4.37,1.28,c,True)
        if near:
            m.crest(0,4.68,-2.11,.57)
            for s in (-1,1):
                for j in (-1,0,1):
                    B(s*2.61,1.92,j*.83,.16,.63,.56,WOOD)
                    B(s*2.69,1.92,j*.83,.1,.45,.43,GOLD)
        if k in ('City','Stronghold'):
            for side in (-1,1):
                m.wall(side*2.31,0,-2.61,2.14,1.78,1.01)
                if k=='Stronghold':
                    m.wall(side*2.73,1.65,-1.46,1.77,1.59,1.82)
                    B(side*2.73,3.91,-1.46,1.58,1.29,1.62,RED)
                    B(side*2.73,3.91,-2.31,.69,.62,.16,GOLD)
                    m.roof(side*2.73,4.56,-1.46,2.42,2.29,1.01,TEAL,True)
        if k=='Stronghold':
            for s in (-1,1): F(s*3.14,1,.15,3.64,RED)
    elif k in ('Village','Infirmary','Stable','Lumber'):
        H(0,0,.28,4.18,3.44,2.71,dict(Village=CORAL,Infirmary=JADE,Stable=HONEY,Lumber=LEAF)[k])
        if k=='Village':
            m.lathe((-1.65,0,-1.97),(.46,.84,.46),WOOD,[(0,.69),(.27,1),(.74,.94),(.91,.71),(1,.83)],10)
            m.greens(-1.65,.72,-1.97,.96)
            B(1.36,1.28,-1.52,.82,.78,.14,WOOD)
            B(1.36,1.28,-1.56,.62,.58,.1,GOLD)
            B(1.36,1.28,-1.59,.64,.09,.08,WOOD)
            B(1.36,1.28,-1.59,.09,.60,.08,WOOD)
        if k=='Infirmary':
            m.rod((1.72,2.42,-1.65),(2.95,2.42,-1.65),.113,WOOD)
            T(2.64,1.73,-1.65,.065,.71,RED)
            for y,r in ((.94,.53),(1.57,.37)): m.ball(2.64,y,-1.65,r,GOLD)
            B(0,2.05,-2.14,1.54,.87,.22,SAND)
            for s in (-1,0,1):
                m.leaf((0,1.77,-2.29),(s*.48,2.36-.25*abs(s),-2.31),.171,LEAF)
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
            m.rod((.72,.62,-1.95),(1.28,1.34,-1.95),.075,OAK)
            B(.84,.82,-1.95,.36,.28,.12,STONE)
            m.pine(2.47,0,-1.47,3.26)
        if k=='Stable':
            for x in (-1.48,1.48):
                m.puff((x,1.39,-1.78),(.53,.78,.48),OAK)
                m.puff((x,1.13,-2.16),(.46,.32,.4),SAND)
                for s in (-1,1):
                    T(x+s*.28,1.93,-1.76,.16,.54,WOOD,.36)
                    m.ball(x+s*.22,1.63,-2.18,.085,INK)
            B(0,.52,-2.29,5.45,.26,.27,WOOD)
    elif k=='Barracks':
        m.lathe((0,0,0),(2.92,1,2.42),BLUE,[(0,.98),(.21,1),(2.89,.76),(3.09,.76),(4.04,.16)],12,.42)
        m.lathe((0,0,0),(2.92,1,2.42),SAND,[(2.86,.782),(3.08,.782)],12,.42)
        T(0,3.95,0,.58,.24,GOLD)
        F(.01,4.13,0,1.42,RED)
        for s in (-1,1):
            for t in (-1,1):
                m.rod((s*2.55,0,t*1.78),(s*1.97,3,t*1.37),.116,MILK)
                m.ball(s*1.97,3,t*1.37,.18,GOLD)
            m.rod((s*.97,0,-2.47),(s*.84,1.84,-2.04),.25,MILK,.79)
            m.rod((s*.88,.65,-2.31),(s*.31,1.77,-2.1),.21,MILK,1.86)
            T(s*.91,.54,-2.36,.263,.21,RED)
        a=len(m.p)
        B(0,.87,-2.42,1.89,1.82,.17,DARK)
        for p in m.p[a:]: p[2]+=.18*p[1]
        m.crest(0,2.29,-2.08,.51)
        for sign in (-1,1):
            m.rod((sign*.71,2.98,-1.98),(sign*1.46,.03,-2.22),.072,SAND)
        for x in (-2.32,-1.71):
            T(x,0,-2.17,.077,2.72,WOOD)
            T(x,2.62,-2.17,.21,.77,STONE,.047)
            T(x,2.13,-2.17,.17,.45,RED,.46)
        B(-2.02,.54,-2.17,1.24,.23,.33,OAK)
        for x in (1.2,2.19):
            m.rod((x-.19,0,-2.87),(x+.13,.81,-2.41),.117,RED)
        B(1.7,.38,-2.64,1.62,.21,.24,RED)
        m.rod((1.7,1.13,-2.14),(1.7,1.13,-3.1),.76,RED)
        for z in (-2.23,-2.99): m.drum(1.7,1.13,z,.78,SAND)
        for i in range(8):
            m.ball(1.7+.7*math.sin(i*math.pi/4),1.13+.7*math.cos(i*math.pi/4),-3.17,.059,GOLD)
    elif k=='Arsenal':
        for x in (-1.84,1.84):
            for z in (-1.31,1.31):
                B(x,1.41,z,.37,2.82,.38,WOOD)
                B(x,.24,z,.63,.48,.62,STONE)
        B(0,2.62,0,4.58,.39,3.47,OAK)
        m.roof(0,2.76,0,4.54,3.97,1.04,BLUE,False,False)
        m.wheel(.44,1.16,-1.73,1.19)
        for i in range(3):
            for j in range(2 if i<2 else 1):
                z=j*.7-.35
                m.rod((-2.36,i*.58+.33,z),(1.68,i*.58+.33,z),.32,WOOD)
                m.rod((-2.42,i*.58+.33,z),(-2.34,i*.58+.33,z),.269,OAK)
        B(-1.82,2.48,.91,.41,4.76,.42,WOOD)
        m.rod((-1.82,4.44,.91),(-3.79,4.94,.91),.19,OAK)
        m.rod((-1.82,3.53,.91),(-3.32,4.77,.91),.145,WOOD)
        T(-3.67,2.51,.91,.077,2.34,SAND)
        for s in (-1,1):
            m.rod((-3.67,2.7,.91),(-3.67+s*.43,2.11,.91),.047,WOOD)
            B(-3.67+s*.28,1.89,.91,.54,.55,.78,ROCK)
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
        for i in range(12):
            a=len(m.p)
            B(0,0,0,1.04,.226,1.99,BLUE)
            theta=i*math.pi/6
            for p in m.p[a:]:
                r=p[2]+1
                x=p[0]*(.045+.49*r)
                p[:]=[r*math.cos(theta)-x*math.sin(theta),5.52+p[1]-.59*r,r*math.sin(theta)+x*math.cos(theta)]
        m.ball(0,5.63,0,.28,GOLD)
        F(-.88,4.82,0,1.39,RED)
    elif k=='Rampart':
        m.wall(0,0,0,6.012,3.39,2)
    elif k in ('Pass','Checkpoint'):
        for s in (-1,1):
            m.wall(s*2.41,0,0,2.32,2.94,1.97)
            for i in range(2):
                B(s*1.36,.49+i*.98,-1.05,.51,.97,.51,STONE)
        B(0,1.52,0,2.64,3.035,1.87,ROCK)
        B(0,3.57,0,3.39,1.12,1.83,RED)
        for x in (-1.17,-.39,.39,1.17):
            B(x,3.71,-.93,.61,.39,.12,MILK)
        m.roof(0,4.18,0,4.22,2.91,1.02,TEAL if k=='Pass' else PLUM,True)
        for i in range(8):
            x=(i-3.5)*.286
            h=1.76+math.sqrt(1.18**2-x*x)
            B(x,h/2,-1.019,.283,h,.19,RED)
        for i in range(9):
            a=(i+.5)*math.pi/9
            start=len(m.p)
            B(0,0,0,.47,.54,.56,STONE if i!=4 else 'ded1bf')
            for p in m.p[start:]:
                r=1.33+p[1]
                u=a-p[0]*.71
                p[:]=[r*math.cos(u),1.84+r*math.sin(u),p[2]-1.09]
        for s in (-1,1):
            m.ring(.32*s,1.12,-1.23,.17,.051,GOLD)
            for y in (.48,1.76):
                for x in (.3,.8): m.ball(s*x,y,-1.15,.073,GOLD)
            if k=='Checkpoint': F(s*2.86,3.19,.28,1.92,PLUM)
    elif k=='Chevaux':
        m.rod((-3.29,1.21,0),(3.29,1.21,0),.265,WOOD)
        for x in (-2.29,0,2.29):
            for s in (-1,1):
                m.rod((x-s*.67,0,s*.63),(x+s*.64,2.35,-s*.63),.291,WOOD)
                m.rod((x+s*.64,2.35,-s*.63),(x+s*.88,2.8,-s*.89),.284,SAND,.05)
                for j in (-.082,.082):
                    m.rod((x-.41,1.22-s*.29+j,-.36),(x+.41,1.22+s*.29+j,-.36),.096,SAND)
    elif k=='Pitfall':
        B(0,.12,0,5.58,.24,4.23,DARK)
        for s in (-1,1):
            for i in range(7):
                B((i-3)*.84,.22,s*2.16,.84,.36,.63,WOOD)
            for j in range(5):
                B(2.64*s,.22,(j-2)*.73,.64,.36,.72,WOOD)
            for z in (-2,2): m.greens(s*2.56,.38,z,1.04)
        for i in range(4):
            T((i-1.5)*1.11,.23,-1.19,.27,.69,SAND,.05)
        for i in range(10): B(0,.56,.17+i*.24,5.55,.22,.236,OAK if i%3 else SAND)
        for x in (-2,-.68,.68,2): B(x,.69,1.21,.124,.15,2.58,HONEY)
    elif k=='Granary':
        T(0,0,0,2.28,3.07,MILK)
        for y in (.21,1.18,2.74): T(0,y,0,2.38,.23,WOOD)
        for i in range(16):
            a=i*math.pi/8
            x,z=math.cos(a),math.sin(a)
            m.rod((x*2.56,2.98,z*2.56),(x*.46,4.53,z*.46),.52,GOLD,.27)
        T(0,4.43,0,.74,.29,WOOD)
        m.crest(0,2.05,-2.33,.64)
        for x in (1.39,2.24):
            T(x,.02,-1.82,.65,1.31,SAND,.73)
            T(x,1.14,-1.82,.53,.15,RED)
            m.ball(x,1.31,-1.82,.45,GOLD)
        m.greens(-1.84,0,-1.88,1.46)
    elif k=='Farm':
        B(0,.18,0,6,.37,4.8,WOOD)
        for s in (-1,1):
            for i in range(8): B((i-3.5)*.78,.29,s*2.31,.77,.59,.52,OAK)
            for j in range(6): B(s*2.88,.29,(j-2.5)*.68,.52,.59,.67,OAK)
        for i in range(5):
            for j in range(3):
                if i<2 and j==2: continue
                x,z=(i-2)*1.08,(j-1)*1.34
                h=1.69+.21*((i+j)%3)
                for s in (-1,1):
                    m.leaf((x,.32,z),(x+s*.49,h*.83,z-.31),.17,LEAF)
                    m.leaf((x,.32,z),(x+s*.37,h*.78,z+.49),.16,'a6b32b')
                m.link((x,.29,z),(x+.08,h,z),.093,LEAF)
                m.leaf((x,.32,z),(x-.28,h*.99,z+.31),.185,'a4ae23')
                for l in range(4):
                    for s in (-1,1):
                        m.puff((x+.08+l*.154,h+l*.22-.043*l*l,z+s*.106),(.198,.181,.152),
                               GOLD if s==1 else 'ffcc39',8)
        T(-1.64,.19,1.31,.101,2.19,WOOD)
        m.rod((-2.61,1.91,1.31),(-.67,1.91,1.31),.132,WOOD)
        T(-1.64,1.42,1.31,.374,.74,MILK,.78)
        T(-1.64,2.08,1.31,.311,.13,RED)
        m.ball(-1.64,2.48,1.31,.347,'8b4e26')
        T(-1.64,2.61,1.31,.763,.524,HONEY,.16)
        for s in (-1,1):
            m.ball(-1.64+s*.127,2.45,.993,.039,DARK)
            m.rod((-1.64,1.9,1.31),(-1.64+s*.68,1.9,1.31),.22,MILK)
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
            col=MILK if i%2 else (CORAL if k=='Market' else RED)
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
                m.ball(x+.482*math.cos(i*math.pi/3),1.66,-1.72+.463*math.sin(i*math.pi/3),.285,
                       GOLD if s<0 else RED)
            m.ball(x,1.92,-1.72,.341,GOLD if s<0 else RED)
            m.leaf((x,2.12,-1.76),(x+.48,2.34,-1.69),.173,LEAF)
        B(-2.88,2.47,-.89,1.67,.14,.17,WOOD)
        B(-3.02,1.76,-.89,.99,1.41,.15,RED if k=='Market' else PLUM)
        B(-3.02,1.94,-.99,.52,.74,.093,GOLD)
        if k=='Bazaar':
            H(3.68,0,.33,2.94,3.21,3.09,TEAL)
            m.ball(4.97,2.16,-1.64,.51,RED)
            for x in (2.78,3.71,4.56): T(x,.25,-1.83,.42,.92,OAK,.53)
    elif k=='Hamlet':
        H(1.12,0,.48,2.79,2.65,2.44,CORAL)
        H(-1.32,0,-.28,2.14,2.18,1.87,CORAL)
        T(-1.15,0,1.29,.27,3.18,WOOD)
        for j in range(7):
            a=j*math.pi/3
            m.ball(-1.15+.81*math.cos(a),3.14+.24*(j%2),1.29+.61*math.sin(a),.77,LEAF)
        m.ball(-1.15,3.93,1.26,.88,'9abc2a')
        m.greens(-.23,0,-1.74,.81)
    elif k in ('Ferry','Harbor','Pirates'):
        pirate=k=='Pirates'
        for i in range(7):
            B(0,.33,(i-3)*.61,6.4,.46,.61,OAK)
        for x in (-2.98,2.98):
            for z in (-1.84,1.84):
                T(x,0,z,.247,1.27,WOOD)
                T(x,.86,z,.272,.17,GOLD)
        if k=='Harbor':
            B(-1.84,2.28,.36,.39,3.64,.41,WOOD)
            m.rod((-1.84,4,.36),(-.06,3.92,.36),.24,OAK)
            m.rod((-1.84,2.73,.36),(-.73,3.94,.36),.14,WOOD)
            T(-.29,2.11,.36,.079,1.78,SAND)
            for x,y,z in ((-.29,1.96,.36),(-1.65,1,-1),(-2.56,1,-1)):
                B(x,y,z,.87,.87,.87,OAK)
                for j in (-1,1):
                    m.rod((x-.35,y+j*.35,z-.45),(x+.35,y-j*.35,z-.45),.067,WOOD)
            T(1.51,.61,-1,.118,4.49,WOOD)
            F(1.51,4.16,-1,1.24,RED)
            for i in range(4):
                B(1.56,1.78+i*.76,-1.18-.38*math.sin(i),2.59,.82,.61,RED if i in (0,3) else MILK)
            m.crest(1.53,2.94,-1.83,.46)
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
                    B(x,1.21+y,z,.33,2.48,.36,WOOD if pirate else RED)
                    B(x,y+.2,z,.54,.5,.55,STONE)
            B(1,y+2.33,0,3.23,.31,2.25,OAK)
            m.roof(1,y+2.52,0,3.91,3.04,1.19,TEAL if pirate else BLUE,True)
            m.ball(2.46,y+1.84,-1.02,.366,RED)
            if pirate: B(1,y+.65,-.87,3.3,.21,.22,OAK)
        x=1.48 if k=='Harbor' else -1.35
        start=len(m.p)
        B(x,.48,-2.32,3.93,.83,1.57,RED if k=='Harbor' else WOOD)
        for p in m.p[start:]:
            p[1]+=.39*((p[0]-x)/2)**4
            p[2]=-2.32+(p[2]+2.32)*(1-.54*((p[0]-x)/2)**4)
        B(x,.93,-2.32,3.48,.19,1.42,OAK)
        if k!='Harbor':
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
                if k=='Mountain': m.ball(x,h,z,.54,LEAF)
        if k=='Mine':
            B(0,1,-1.14,2.57,2,.42,INK)
            for s in (-1,1):
                B(s*1.32,1.21,-1.46,.42,2.42,.48,WOOD)
                B(s*.66,.09,-2.52,.19,.18,2.36,ROCK)
            B(0,2.33,-1.46,3.5,.48,.55,OAK)
            for x in (-1.31,1.31):
                m.ball(x,1.86,-1.81,.203,GOLD)
                B(x,2.07,-1.81,.35,.13,.36,DARK)
            for j in range(3): B(0,.12,-1.65-j*.77,1.88,.15,.21,WOOD)
            B(0,.69,-2.62,1.76,.82,1.03,WOOD)
            for x in (-.58,.58): m.drum(x,.37,-3.11,.31,INK)
            for x in (-.5,.11,.58): m.ball(x,1.11,-2.61,.39,'7b8093')
        elif k=='Mountain':
            H(0,.08,-1.13,2.85,2.26,1.87,TEAL,WOOD)
            for x in (-3.15,1.41): m.spikes(x,-2.12,5,1.65)
            F(-1.28,2.35,-.74,2.15,RED)
            m.pine(-2.61,0,-1.36,2.53)
        else:
            for i in range(5):
                B(i-2,.3,-1.36+.37*(i%2),.94,.6,.83,STONE)
            T(-2.31,0,-1.45,.49,2.6,RED)
            T(-2.31,2.29,-1.45,.56,.2,GOLD)
            m.greens(1.98,0,-1.85,1.32)
            m.roof(-1,.25,-1.88,2.04,1.36,.53,TEAL,False,False)
    elif k in ('Bandits','Nomads','Refugees','Uprising','Revolt','Remnants'):
        c=dict(Bandits=INK,Nomads=MILK,Refugees=SAND,Uprising=HONEY,
               Revolt=RED,Remnants=BLUE)[k]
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
            m.wheel(2.4,.8,-1.7,.78)
            F(-2.15,.2,-1.45,2.65,TEAL)
            for i in range(12):
                a=i*math.pi/6
                m.ball(2.61*math.cos(a),1.65,2.61*math.sin(a),.115,GOLD)
        else:
            m.camp(k,c)
            if k in ('Uprising','Revolt'):
                m.crest(0,2.19,-2.06,.46)
                for x in (-2.68,-2.21):
                    T(x,0,-1.79,.088,2.63,WOOD)
                    T(x,2.56,-1.79,.23,.69,STONE,.04)
                    T(x,2.17,-1.79,.18,.42,RED,.39)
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
            else:
                F(0,3.25,.32,1.41,c if k!='Bandits' else INK)
                if k=='Bandits':
                    m.drum(0,2.14,-2.11,.404,INK)
                    for sign in (-1,1):
                        m.rod((-.31,2.14+.29*sign,-2.34),(.31,2.14-.29*sign,-2.34),.06,MILK)
                if k in ('Revolt','Bandits'):
                    for x in (-3,1.17): m.spikes(x,-1.75,5,1.16 if k=='Revolt' else .69)
                if k=='Remnants':
                    m.wall(2.28,0,.61,2.58,2.42,1.46)
                    m.drum(-1.84,.87,-2.31,.86,WOOD)
                    m.ring(-1.84,.87,-2.49,.76,.09,ROCK)
                    m.ball(-1.84,.87,-2.49,.224,STONE)
                if k=='Uprising':
                    m.rod((1.68,1.03,-2.53),(1.68,1.03,-1.59),.79,RED)
                    m.drum(1.68,1.03,-2.55,.79,SAND)
                    for x in (1.26,2.1): B(x,.21,-2.07,.31,.42,1.18,RED)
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
    write('base',{'base':models.pop('base')})
    write('Village',models)


if __name__=='__main__':
    bake_all()
