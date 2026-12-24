"""Generate Wanli Shanhe buildings. Run after the Blender export, or via q_world.py.
Front is -Z. Keep source ground footprints for picking, paving, placement and wall joins.
"""
import math
import gzip
import struct
import numpy as np
from q_world import Shape, ROOT, read, write

GOLD, HONEY, RED, CORAL = 'ffd269','df9031','c43c27','dc6734'
TEAL, JADE, BLUE, INK = '237878','319675','34649a','23334b'
STONE, ROCK, MILK, SAND = 'ccc5b7','857f79','ffedc7','efc982'
WOOD, OAK, DARK, LEAF = '9b4c2b','c87636','532a20','86ac3d'
ROSE, PLUM = 'df5670','7c5698'

# The plot and the strategic settlement deliberately use different silhouettes.
PLOTS = ('base','Barracks','Village','Farm','Market','Infirmary','Arsenal',
         'Rampart','Pass','Beacon','Chevaux','Pitfall')
SITES = ('City','Hamlet','Granary','Bazaar','Checkpoint','Stable','Mine','Lumber',
         'Ferry','Harbor','Ruins','Mountain','Bandits','Stronghold','Pirates',
         'Nomads','Refugees','Uprising','Revolt','Remnants')
ALIAS = dict(Hamlet='Village', Granary='Farm', Bazaar='Market', Checkpoint='Pass')


class Kit(Shape):
    coarse=False

    def lathe(self,center,radii,color,profile,sides=8,power=1,axis=1,upturn=0):
        if self.coarse:
            # Keep the silhouette changes on fabric, omit subpixel edge bevels.
            sides=min(8 if power<.8 else 6,sides)
            if len(profile)==4 and profile[1][0]-profile[0][0] < .16*(profile[-1][0]-profile[0][0]):
                profile=[(profile[0][0],profile[1][1]),(profile[-1][0],profile[-2][1])]
        super().lathe(center,radii,color,profile,sides,power,axis,upturn)

    def puff(self,p,r,c,n=8,box=1):
        super().puff(p,r,c,5 if self.coarse else n,box)

    def lantern(self,x,y,z,r):
        # Ribbed silk lantern, two bronze caps and a short tassel.
        self.lathe((x,y,z),(r,r,r),'ed4021',[(-.94,.52),(-.68,.9),(0,1),(.68,.9),(.94,.52)],10)
        if self.coarse: return
        for sign in (-1,1):
            self.tub(x,y+sign*.97*r-r*.12,z,r*.59,r*.24,GOLD)
        self.tub(x,y-1.81*r,z,.24*r,.78*r,RED,.61)
        self.tub(x,y+1.04*r,z,.09*r,.78*r,DARK)

    def plinth(self,x,y,z,w,h,d,c):
        # Broad rounded edges read like painted wood even when the base is tiny.
        self.lathe((x,y,z),(w*.5,h,d*.5),c,[(0,.88),(.16,.98),(.36,1),(.74,.99),(.94,.93),(1,.84)],
                   16,.38)

    def cap(self,x,y,z,w,d,h,c):
        # A little pavilion roof with a plump curved skirt and bead finial.
        for tint,profile in ((DARK,[(-.13,.87),(.02,.99)]),
                             (GOLD,[(.01,1),(.14,1)]),
                             (c,[(.13,1),(.28,.96),(.49,.68),(.87,.32),(.99,.16)])):
            self.lathe((x,y,z),(w/2,h,d/2),tint,profile,16,.39,upturn=.19)
        self.ball(x,y+h,z,.13*w,GOLD)

    def arch(self,x,y,z,r,colour=RED):
        # Overlapping round and straight backs form a recessed arched gate.
        B=self.box
        self.drum(x,y+r,z,r*1.22,DARK)
        self.drum(x,y+r,z-.12,r,colour)
        B(x,y+.53*r,z-.14,r*2,r*1.06,.32,colour)
        for side in (-1,1):
            B(x+side*1.11*r,y+.52*r,z-.06,.31*r,r*1.1,.51,STONE)
            if not self.coarse:
                self.ring(x+side*.29*r,y+.89*r,z-.37,r*.142,.057,GOLD)
                for dy in (.34,1.27):
                    for col in (.22,.69):
                        self.ball(x+side*r*col,y+r*dy,z-.33,.074,GOLD)
        if self.coarse: return
        B(x,y+.94*r,z-.31,.056,r*1.86,.06,DARK)
        for j in range(9):
            a=(j+.5)*math.pi/9
            start=len(self.p)
            B(0,0,0,.34*r,.33*r,.44,STONE if j!=4 else GOLD)
            for v in self.p[start:]:
                radius=1.125*r+v[1]
                u=a-v[0]/r
                v[:]=[x+radius*math.cos(u),y+r+radius*math.sin(u),z-.13+v[2]]

    def seat(self,k):
        B=self.box
        tile={'base':TEAL,'City':BLUE,'Stronghold':PLUM}[k]
        # A broad stone gatehouse carries a short red pavilion. Side turrets
        # mark the two ends, leaving the approach and both lamps unobstructed.
        self.plinth(0,0,.03,7.1,.65,5.6,ROCK)
        self.plinth(0,.36,.04,6.85,2.23,5.24,STONE)
        B(0,2.35,.09,6.33,.35,4.63,ROCK)
        self.arch(0,.22,-2.49,1.04)
        for i in range(2):
            B(0,.07+i*.09,-3.42+i*.27,2.66-i*.23,.15+i*.18,.67,STONE)
        for a in (-1,1):
            # Twin sentry houses in front of a smaller, setback main hall.
            x=a*2.45
            self.plinth(x,.21,-1.67,1.99,2.18,2.11,'aaa39c')
            B(x,2.69,-1.67,1.53,1.14,1.59,RED)
            B(x,2.7,-2.49,.97,.61,.19,DARK)
            B(x,2.71,-2.58,.69,.36,.13,SAND)
            B(x,2.04,-1.67,1.82,.24,1.88,GOLD)
            if k=='Stronghold':
                self.wall(x,3.04,-1.67,1.86,.84,1.88)
                self.flag(x+.43,4.21,-1.65,1.41,RED)
            elif k=='City':
                self.cap(x,3.15,-1.67,2.29,2.25,.85,TEAL)
            else:
                self.cap(x,3.15,-1.67,2.42,2.39,1.11,tile)
            if not self.coarse:
                for j in (-1,1):
                    B(x+.56*j,2.61,-2.49,.15,.99,.17,HONEY)
                    B(x+j*.36,1.41,-2.7,.17,.57,.12,INK)
                for j in range(3):
                    B(a*3.09,2.29,j*1.12-.14,.63,.79,.63,STONE)
            self.lantern(a*1.58,1.68,-2.8,.32)
        # Oversized upturned eaves, golden trim, three lit lattice windows.
        B(0,3.13,.55,4.75,1.61,3.49,RED)
        self.rafter(0,3.68,.55,4.79,3.61)
        self.roof(0,3.72,.55,5.75,4.4,1.02,tile,True)
        B(0,4.92,.57,3.88,1.88,2.89,RED)
        for a in (-1,1):
            for b in (-1,1):
                self.tub(a*1.77,4.25,.58+b*1.32,.245,1.54,RED)
                self.tub(a*1.77,4.31,.58+b*1.32,.283,.23,HONEY)
            B(1.97*a,5.02,.51,.21,.56,1.51,DARK)
            for j in (-1,0,1):
                B(2.07*a,5.03,.51+j*.43,.15,.39,.28,SAND)
            B(a*1.08,5.05,-.92,.81,.72,.25,DARK)
            if not self.coarse:
                for b in (-1,1):
                    B(a*1.08+b*.164,5.03,-1.06,.23,.52,.14,SAND)
        self.rafter(0,5.72,.57,4.41,3.47)
        self.roof(0,5.79,.57,5.46,4.58,1.46,tile,True)
        self.crest(0,5.12,-1.34,.61)
        if k=='base':
            self.tub(0,7.25,.57,.43,.29,HONEY)
            self.ball(0,7.74,.57,.39,GOLD)
            if not self.coarse:
                for a in (-1,1):
                    self.rod((a*1.31,7.42,.57),(a*1.84,7.78,.57),.194,GOLD,.6)
                    self.ball(a*1.84,7.78,.57,.148,GOLD)
        elif k=='City':
            self.flag(0,7.21,.57,1.26,RED)

    def orchard(self,x,y,z,r):
        self.tub(x,y,z,.215*r,1.79*r,WOOD)
        for u,v,h,b,col in ((-.46,0,1.43,.69,'5f933d'),(.43,.06,1.52,.67,'8ab534'),
                            (.02,-.23,1.94,.83,'9bc539'),(.1,.33,2.33,.61,'bbcf47')):
            self.ball(x+u*r,y+h*r,z+v*r,b*r,col)
        if not self.coarse:
            for u,v,h in ((-.61,-.65,1.55),(.55,-.6,1.36),(-.03,-1,2.04),(.77,-.22,1.87)):
                self.ball(x+u*r,y+h*r,z+v*r,.18*r,'fa8029')

    def cottage(self):
        self.plinth(0,0,0,5.91,.38,4.68,'9ba947')
        self.hall(-.31,.22,.5,3.88,3.07,2.38,CORAL)
        # Chimney, round paper window, low garden and a persimmon tree.
        self.box(-1.5,3.72,.88,.72,1.32,.71,WOOD)
        self.box(-1.5,4.32,.88,.91,.28,.91,SAND)
        self.box(-1.5,4.45,.88,.58,.094,.58,DARK)
        self.drum(.99,1.56,-1.15,.54,WOOD)
        self.drum(.99,1.56,-1.24,.445,GOLD)
        self.box(.99,1.56,-1.44,.83,.09,.08,WOOD)
        self.box(.99,1.56,-1.44,.09,.83,.08,WOOD)
        self.orchard(2.23,.16,-.46,.97)
        self.plinth(-.33,.32,-1.79,1.76,.19,.64,STONE)
        for a in (-1,1):
            self.box(1.87*a,.76,-2.07,1.68,.21,.17,WOOD)
            for j in range(3):
                self.box(a*(1.25+j*.53),.69,-2.15,.32,.96,.25,OAK)
            self.greens(a*1.86,.34,-1.83,.96)
            if not self.coarse:
                for j in (-1,0,1):
                    self.ball(a*1.86+j*.29,1.14+.21*(j%2),-1.82,.21,ROSE if j else MILK)

    def rafter(self,x,y,z,w,d):
        self.box(x,y-.17,z,w,.28,d,DARK)
        self.box(x,y-.045,z,w+.12,.12,d+.12,HONEY)
        if not self.coarse:
            for s in (-1,1):
                for t in (-1,1):
                    self.box(x+s*w*.381,y-.34,z+t*d*.435,.52,.16,.54,RED)
                    self.box(x+s*w*.381,y-.23,z+t*d*.435,.71,.16,.71,OAK)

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
            # Eight corners, twelve triangles. Retain exact ends for wall joins.
            a=len(self.p)
            self.p.extend([[x+u*w/2,y+v*h/2,z+t*d/2]
                           for t in (-1,1) for v in (-1,1) for u in (-1,1)])
            self.c.extend([bytes.fromhex(c)]*8)
            for i,j,k,l in ((0,2,3,1),(4,5,7,6),(0,1,5,4),(2,6,7,3),(0,4,6,2),(1,3,7,5)):
                self.f.extend(((a+i,a+j,a+k),(a+i,a+k,a+l)))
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
        if self.coarse:
            self.lathe((x,y,z),(r+t,r+t,t),c,[(-1,1),(1,1)],8,axis=2)
            return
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
        self.lathe((0,0,0),(r,length,r),c,[(0,.91),(.11,1),(.89,tip),(1,.9*tip)],4 if self.coarse else n)
        self.p[start:]=(np.asarray(self.p[start:])@np.array([x,y,np.cross(x,y)])+a).tolist()

    def leaf(self,a,b,r,c):
        start=len(self.p)
        self.rod(a,b,r,c,.36,6)
        if self.coarse: return
        for i,p in enumerate(self.p[start:]):
            f=(.12,.84,.85,.14)[i//6]
            mid=np.array(a)+np.subtract(b,a)*(0,.11,.89,1)[i//6]
            p[:]=mid+(p-mid)*f
            p[1]+=(0,.06,.06,0)[i//6]

    def greens(self,x,y,z,r):
        for i in range(0,6,2 if self.coarse else 1):
            a=i*math.pi/3
            self.leaf((x,y,z),(x+.76*r*math.cos(a),y+r*(.48+.42*(i%2)),z+.76*r*math.sin(a)),
                      .21*r,('72972c','97bc33','599030')[i%3])

    def flag(self,x,y,z,h,c):
        self.tub(x,y,z,.083,h,WOOD)
        self.ball(x,y+h,z,.145,GOLD)
        # Swallowtail standard with a curved hem. Model both faces for orbit views.
        if self.coarse:
            self.box(x-.75,y+h-.5,z,1.5,.8,.16,c)
            return
        n=8
        for low,high,col in ((-.46,-.35,GOLD),(-.35,.35,c),(.35,.46,GOLD)):
            for j in range(n+1):
                u=j/n
                a=len(self.p)
                for sign in (-1,1):
                    for v in (low,high):
                        tip=.36*max(0,(u-.73)/.27)*(1-abs(v/.46))
                        self.p.append([x-1.64*u+tip,y+h-.59+v*(1-.19*u)+.19*u,
                                       z+.04*sign+.24*math.sin(5*u)])
                        self.c.append(bytes.fromhex(col))
                if j:
                    for i,k in ((0,1),(1,3),(3,2),(2,0)):
                        self.f.extend(((a+i-4,a+i,a+k),(a+i-4,a+k,a+k-4)))
                else:
                    self.f.extend(((a,a+1,a+2),(a+1,a+3,a+2)))
            self.f.extend(((a,a+2,a+1),(a+1,a+2,a+3)))
        self.drum(x-.51,y+h-.52,z+.17,.19,GOLD)

    def roof(self,x,y,z,w,d,h,c,hip=False,trim=True):
        # Continuous swept eave under the pantiles, with an exposed shadow line.
        # Shared profile keeps the corners of the four hip surfaces watertight.
        end=w*(.255 if hip else .48)
        rise=.41 if trim else .17
        def surface(face,t,u):
            sign=1 if face%2 else -1
            half=w*.5*(1-t)+end*t if hip else w*.5
            depth=d*.5*(1-t)
            dx,dz=(-sign*u*half,sign*depth) if face<2 else (sign*half,sign*u*depth)
            dy=(.34*t+.66*t*t+rise*u**4*(1-t))*h
            return (x+dx,y+dy,z+dz)
        for face in range(4 if hip else 2):
            n=4 if self.coarse else 12
            steps=(0,.56,1) if self.coarse else (0,.2,.42,.69,.86,1)
            lip=min(.185,h*.19)
            for t in steps:
                for i in range(n+1):
                    xx,yy,zz=surface(face,t,i*2/n-1)
                    # Thin vertical return below the drip edge.
                    a=len(self.p)
                    for depth,color in ((-.54,DARK),(-.32,HONEY if trim else WOOD),(.025,c)):
                        self.p.append([xx,yy+depth*lip*3,zz])
                        self.c.append(bytes.fromhex(color))
                    if i:
                        if t==0:
                            for v in (a-3,a-2):
                                self.f.extend(((v,v+1,v+3),(v+1,v+4,v+3)))
                        elif t==1 and face>=2:
                            # Last row converges to the ridge end. Use a triangle fan.
                            b=a-(n+1)*3
                            self.f.extend(((b-3,b,a-3),(b-1,a-1,b+2)))
                        else:
                            b=a-(n+1)*3
                            self.f.extend(((b-1,a-1,b+2),(b+2,a-1,a+2),
                                           (b-3,b,a-3),(b,a,a-3)))
            # Drop any unused interior vertices in the final packing pass.
        if self.coarse:
            self.box(x,y+h,z,end*2+.3,.28,.39,GOLD if trim else WOOD)
            if trim:
                for sign in (-1,1):
                    for side in (-1,1):
                        self.link((x+side*w*.5,y+rise*h,z+sign*d*.5),
                                  (x+side*end,y+h,z),.11,GOLD)
            return
        # Sweep a soft rectangular section along each curved tile.
        n=max(5,round(w/.78))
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
                        dy=(.34*t+.66*t*t+rise*u**4*(1-t))*h
                        self.p.append([x+dx*w/2,y+dy+v*min(.185,h*.19),z+dz*d/2])
                        self.c.append(bytes.fromhex(c if j%3 else
                            {TEAL:'2a8884',BLUE:'3f75ac',CORAL:'ec793c',JADE:'3caa85'}.get(c,c)))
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
                        p=(x+s*(w*.5*(1-t)+end*t),y+h*(.34*t+.66*t*t+rise*(1-t))+.14,z+sign*d*.5*(1-t))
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
        if self.coarse: return
        self.drum(x,y,z-.053,r*.83,WOOD)
        for j in range(3):
            a=j*math.tau/3
            self.ball(x+r*.44*math.cos(a),y+r*.44*math.sin(a),z-.24,r*.21,GOLD)
            self.rod((x,y,z-.25),(x+r*.46*math.cos(a),y+r*.46*math.sin(a),z-.25),
                     .09,GOLD,.65,6)

    def hall(self,x,y,z,w,d,h,c,wall=MILK):
        B=self.box
        B(x,y+h/2,z,w,h,d,wall)
        self.rafter(x,y+h,z,w*1.06,d*1.09)
        if not self.coarse:
            self.lantern(x-w*.39,y+h-.79,z-d*.57,min(.29,w*.077))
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
        self.roof(x,y+h,z,w*1.39,d*1.49,w*.39,c,False,c!=CORAL)

    def wall(self,x,y,z,w,h,d):
        rows=4 if w>=4 else 3
        self.box(x,y+h-.105,z,w,.27,d+.24,ROCK)
        self.box(x,y+.195,z,w,.39,d+.31,ROCK)
        if self.coarse: rows=1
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

def build(k,coarse=False):
    m=Kit()
    m.coarse=coarse
    B,T,H,F=m.box,m.tub,m.hall,m.flag
    if k in ('base','City','Stronghold'):
        m.seat(k)
    elif k=='Village':
        m.cottage()
    elif k in ('Infirmary','Stable','Lumber'):
        H(0,0,.28,4.18,3.44,2.38,dict(Infirmary=JADE,Stable=HONEY,Lumber=LEAF)[k])
        if k=='Infirmary':
            # Big glazed medicine gourd and a herb sprig on the ridge.
            for y,r in ((4.23,.61),(4.97,.42)):
                m.ball(0,y,.28,r,HONEY)
            T(0,5.23,.28,.16,.34,WOOD)
            T(0,4.54,.28,.44,.16,RED)
            m.leaf((0,5.39,.28),(.85,5.69,.27),.31,LEAF)
            for x in (-1.7,1.42):
                m.plinth(x,0,-1.94,1.23,.67,.97,CORAL)
                m.greens(x,.55,-1.95,1.13)
            m.rod((1.72,2.42,-1.65),(2.95,2.42,-1.65),.113,WOOD)
            T(2.64,1.73,-1.65,.065,.71,RED)
            for y,r in ((.92,.66),(1.66,.46)): m.ball(2.64,y,-1.65,r,GOLD)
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
        m.lathe((0,0,0),(2.92,1,2.42),BLUE,[(0,.98),(.21,1),(1.06,1),(2.89,.76)],16,.62)
        m.lathe((0,0,0),(2.92,1,2.42),INK,[(.08,1),(.42,1)],12,.42)
        m.lathe((0,0,0),(2.92,1,2.42),HONEY,[(2.57,.89),(2.79,.9)],12,.42)
        m.lathe((0,0,0),(2.92,1,2.42),'427bb6',[(2.75,1.03),(2.93,1.04),(3.19,.93),(3.44,.61),(4.04,.16)],16,.55)
        # Chunky scalloped tent rim, alternately indigo and sky blue.
        for j in range(12):
            a=j*math.tau/12
            u,v=math.cos(a),math.sin(a)
            m.puff((u*2.59,2.62,v*2.16),(.65,.44,.54),BLUE if j%2 else '659bd2',6)
        for side in (-1,1):
            for t in (-1,1):
                m.rod((side*2.13,2.94,t*1.76),(side*.34,4.01,t*.27),.075,SAND)
        T(0,3.95,0,.58,.33,GOLD)
        F(.54,4.11,0,1.68,RED)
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
        m.crest(0,2.29,-2.08,.66)
        for sign in (-1,1):
            m.rod((sign*.71,2.98,-1.98),(sign*1.46,.03,-2.22),.072,SAND)
        for x in (-2.32,-1.71):
            T(x,0,-2.17,.099,3.14,WOOD)
            T(x,3.03,-2.17,.26,.95,STONE,.047)
            T(x,2.49,-2.17,.21,.57,RED,.46)
        B(-2.02,.54,-2.17,1.24,.23,.33,OAK)
        for x in (1.2,2.19):
            m.rod((x-.19,0,-2.87),(x+.13,.81,-2.41),.117,RED)
        B(1.7,.38,-2.64,1.62,.21,.24,RED)
        m.rod((1.7,1.16,-2.12),(1.7,1.16,-3.14),.88,RED)
        for z in (-2.21,-3.02): m.drum(1.7,1.16,z,.90,SAND)
        for i in range(8):
            m.ball(1.7+.7*math.sin(i*math.pi/4),1.13+.7*math.cos(i*math.pi/4),-3.17,.059,GOLD)
    elif k=='Arsenal':
        for x in (-1.84,1.84):
            for z in (-1.31,1.31):
                B(x,1.41,z,.37,2.82,.38,WOOD)
                B(x,.24,z,.63,.48,.62,STONE)
        B(0,2.62,0,4.58,.39,3.47,OAK)
        # Covered forge with a fat stone chimney.
        m.plinth(1.14,2.63,.63,1.15,2.42,1.21,ROCK)
        B(1.14,4.83,.63,1.34,.43,1.33,STONE)
        B(1.14,5.04,.63,.87,.14,.82,INK)
        m.roof(0,2.76,0,4.54,3.97,1.04,BLUE,False,False)
        m.rafter(0,2.76,0,4.29,3.23)
        m.wheel(.44,1.24,-1.73,1.38)
        for i in (-1,1):
            B(1.89,.52,i*1.08,.35,.91,.36,INK)
            B(1.89,.81,i*1.08,.44,.21,.44,HONEY)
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
        m.rafter(0,4.45,0,2.92,2.92)
        m.roof(0,4.45,0,4.21,4.15,1.24,BLUE,True)
        m.lantern(.84,3.72,-1.35,.27)
        F(.45,5.55,0,1.53,RED)
        m.drum(0,3.12,-1.38,.52,RED)
        m.drum(0,3.12,-1.45,.36,MILK)
        m.drum(0,3.12,-1.51,.19,RED)
    elif k=='Rampart':
        m.wall(0,0,0,6.012,3.39,2)
        for sign in (-1,1):
            B(0,2.76,sign*1.04,5.99,.21,.19,WOOD)
            B(0,2.98,sign*1.06,5.99,.12,.18,HONEY)
            for x in (-2.21,0,2.21):
                B(x,2.31,sign*1.06,.25,.72,.14,INK)
    elif k in ('Pass','Checkpoint'):
        for s in (-1,1):
            m.wall(s*2.41,0,0,2.32,2.94,1.97)
            for i in range(2):
                B(s*1.36,.49+i*.98,-1.05,.51,.97,.51,STONE)
        B(0,1.52,0,2.64,3.035,1.87,ROCK)
        B(0,3.57,0,3.39,1.12,1.83,RED)
        for x in (-1.17,-.39,.39,1.17):
            B(x,3.71,-.93,.61,.39,.12,MILK)
        m.rafter(0,4.32,0,3.58,2.17)
        m.roof(0,4.32,0,4.22,2.91,1.02,TEAL if k=='Pass' else PLUM,True)
        for side in (-1,1): m.lantern(side*1.66,3.41,-1.41,.29)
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
            m.ring(x,1.17,-.43,.32,.082,INK)
            for s in (-1,1):
                m.rod((x-s*.67,0,s*.63),(x+s*.64,2.35,-s*.63),.291,WOOD)
                m.rod((x+s*.64,2.35,-s*.63),(x+s*.88,2.8,-s*.89),.284,SAND,.05)
                for j in (-.095,.095):
                    m.rod((x-.44,1.22-s*.29+j,-.38),(x+.44,1.22+s*.29+j,-.38),.135,GOLD)
    elif k=='Pitfall':
        B(0,.12,0,5.58,.24,4.23,DARK)
        for s in (-1,1):
            for i in range(7):
                B((i-3)*.84,.22,s*2.16,.84,.36,.63,WOOD)
            for j in range(5):
                B(2.64*s,.22,(j-2)*.73,.64,.36,.72,WOOD)
            for z in (-2,2): m.greens(s*2.56,.38,z,1.04)
        for i in range(4):
            T((i-1.5)*1.11,.23,-1.19,.34,.81,WOOD,.48)
            T((i-1.5)*1.11,1.01,-1.19,.20,.47,SAND,.04)
        for side in (-1,1):
            B(side*2.61,.57,-1.42,.41,.39,.43,RED)
        for i in range(10): B(0,.56,.17+i*.24,5.55,.24,.236,HONEY if i%2 else GOLD)
        for x in (-2,-.68,.68,2): B(x,.71,1.21,.14,.16,2.58,OAK)
    elif k=='Granary':
        T(0,0,0,2.28,3.07,MILK)
        for y in (.21,1.18,2.74): T(0,y,0,2.38,.23,WOOD)
        for i in range(16):
            a=i*math.pi/8
            x,z=math.cos(a),math.sin(a)
            m.rod((x*2.56,2.98,z*2.56),(x*.46,4.53,z*.46),.52,GOLD,.27)
        T(0,4.43,0,.74,.29,WOOD)
        m.crest(0,2.05,-2.33,.64)
        T(0,2.55,0,2.43,.12,RED)
        for i in range(8):
            a=i*math.pi/4
            T(2.26*math.cos(a),.28,2.26*math.sin(a),.113,2.51,WOOD)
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
                if coarse:
                    T(x,.26,z,.49,h-.14,LEAF,.72)
                    m.puff((x+.14,h+.21,z),(.52,.39,.32),GOLD)
                    continue
                for s in (-1,1):
                    m.leaf((x,.32,z),(x+s*.49,h*.83,z-.31),.17,LEAF)
                    m.leaf((x,.32,z),(x+s*.37,h*.78,z+.49),.16,'a6b32b')
                m.link((x,.29,z),(x+.08,h,z),.093,LEAF)
                m.leaf((x,.32,z),(x-.28,h*.99,z+.31),.185,'a4ae23')
                for l in range(4):
                    for s in (-1,1):
                        m.puff((x+.08+l*.145,h+l*.27-.047*l*l,z+s*.13),(.188,.229,.149),
                               HONEY if (i+j+l)%3==0 else GOLD,6)
        T(-1.64,.19,1.31,.101,2.19,WOOD)
        m.rod((-2.61,1.91,1.31),(-.67,1.91,1.31),.132,WOOD)
        T(-1.64,1.42,1.31,.374,.74,MILK,.78)
        T(-1.64,2.08,1.31,.311,.13,RED)
        m.ball(-1.64,2.48,1.31,.347,'8b4e26')
        T(-1.64,2.61,1.31,1.13,.69,GOLD,.14)
        T(-1.64,2.72,1.31,.98,.15,RED,.83)
        for x in (-1.94,-1.34): m.ball(x,2.36,.99,.09,ROSE)
        for s in (-1,1):
            m.ball(-1.64+s*.127,2.45,.993,.039,DARK)
            m.rod((-1.64,1.9,1.31),(-1.64+s*.68,1.9,1.31),.22,MILK)
    elif k in ('Market','Bazaar'):
        # Plump striped canopy and a giant hanging coin over the counter.
        m.ring(0,4.84,-.24,.63,.19,HONEY)
        for side in (-1,1):
            B(.34*side,4.84,-.24,.25,.9,.21,GOLD)
            B(0,4.84+.34*side,-.24,.9,.25,.21,GOLD)
        for x in (-2.23,2.23):
            for z in (-1.52,1.52):
                B(x,1.57,z,.34,3.14,.35,WOOD)
                B(x,.26,z,.61,.52,.62,STONE)
            for z in (-1.89,1.89): m.rod((x,3.86,0),(x,2.63,z),.161,WOOD)
            B(x,2.6,0,.33,.36,4.16,OAK)
        B(0,3.88,0,5.38,.35,.38,OAK)
        B(0,2.61,-1.89,5.64,.35,.37,OAK)
        for i in range(7):
            col=MILK if i%2 else (RED if k=='Market' else PLUM)
            x=(i-3)*.72
            for s in (-1,1):
                a=len(m.p)
                B(x,3.4,s*1.04,.728,.27,2.18,col)
                for p in m.p[a:]: p[1]+=.79-.34*p[2]**2
            B(x,2.69,-2.115,.73,.43,.27,col)
            m.drum(x,2.48,-2.105,.355,col)
        m.lantern(2.39,1.98,-1.82,.32)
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
            m.lantern(-1.88,3.11,-.1,.34)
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
            for i in range(3):
                x=-1.99+i*.41
                T(x,1.53,-.26,.39,1.88+.32*(i%2),'618893',.57)
                T(x,3.36+.32*(i%2),-.26,.226,.39,'abdbd3',.05)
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
            T(0,1.79,0,2.63,.13,CORAL,.92)
            m.wheel(2.4,.8,-1.7,.78)
            F(-2.15,.2,-1.45,2.65,TEAL)
            for i in range(12):
                a=i*math.pi/6
                m.ball(2.61*math.cos(a),1.65,2.61*math.sin(a),.115,GOLD)
        else:
            m.camp(k,c)
            if k in ('Bandits','Refugees','Remnants'):
                for sign in (-1,1):
                    m.rod((sign*.16,2.99,-1.32),(sign*2.68,.12,-1.32),.075,SAND)
            else:
                for side in (-1,1):
                    m.rod((side*.44,3.31,0),(side*2.26,2.69,-1.42),.084,MILK)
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
    # Compact the vertices at the roof seams before computing smooth normals.
    used, remap=np.unique(np.asarray(m.f).ravel(),return_inverse=True)
    m.p=[m.p[i] for i in used]
    m.c=[m.c[i] for i in used]
    m.f=remap.reshape(-1,3)
    return m


def bounds():
    sizes={}
    # Accept both the raw Blender layout and a previous two-tier bake.
    for group in ('Village','base'):
        for key,v,_ in read(group):
            if key in ('Village','base'):
                sizes[key]=(v['p'].min(0),v['p'].max(0))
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
    models, distant={},{}
    for k,(lo,hi) in bounds().items():
        # Fit the silhouette to the reference without moving the footprint or floor.
        ratio={'base':.94,'Village':.86,'Farm':.62,'Barracks':.83,
               'Market':.78,'Arsenal':.87,'Infirmary':.9,'Pass':.69,'Rampart':.65,
               'Pitfall':.48,'Chevaux':.63,'Beacon':1.28,'City':.93,'Hamlet':.83,
               'Granary':.99,'Stronghold':1.08,'Ferry':.78,'Harbor':.93,'Stable':.79,
               'Mine':.76,'Lumber':.92,'Bandits':.94,'Revolt':.96,'Nomads':.88,
               'Uprising':.99,'Remnants':.9,'Refugees':.79,'Pirates':1.03,
               'Ruins':.71,'Checkpoint':.79,'Mountain':.88,'Bazaar':.8}[k]
        hi=hi.copy()
        hi[1]=lo[1]+(hi[0]-lo[0])*ratio
        for coarse in (False,True):
            v,f=build(k,coarse).bake(lo,hi)
            assert np.isfinite(v['n']).all() and f.max()<len(v), k
            assert np.allclose(v['p'].min(0),lo,atol=1e-5)
            assert np.allclose(v['p'].max(0),hi,atol=1e-5)
            if coarse: distant[k+'Far']=(v,f)
            else: models[k]=(v,f)
    # Keep the existing Android resource allowlist and GUIDs. Stream the
    # small shared silhouettes first, then upload only visible close-ups.
    write('base',models)
    write('Village',distant)


if __name__=='__main__':
    bake_all()
