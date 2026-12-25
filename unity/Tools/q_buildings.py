"""Generate Wanli Shanhe buildings. Run after the Blender export, or via q_world.py.
Front is -Z. Keep source ground footprints for picking, paving, placement and wall joins.
"""
import math
import gzip
import struct
import numpy as np
from q_world import Shape, ROOT, read, write

GOLD, HONEY, RED, CORAL = 'ffbf35','eeb451','d6492c','ef6543'
TEAL, JADE, BLUE, INK = '368f88','479983','4179ac','35394b'
STONE, ROCK, MILK, SAND = 'f1dfc3','aaa292','fff5dc','f8d699'
WOOD, OAK, DARK, LEAF = '99512a','d88940','49281f','87b43a'
SLATE, PLUM = '526e85','823739'


# The plot and the strategic settlement deliberately use different silhouettes.
PLOTS = ('base','Barracks','Village','Farm','Market','Infirmary','Arsenal',
         'Rampart','Pass','Beacon','Chevaux','Pitfall')
SITES = ('City','Hamlet','Granary','Bazaar','Checkpoint','Stable','Mine','Lumber',
         'Ferry','Harbor','Ruins','Mountain','Bandits','Stronghold','Pirates',
         'Nomads','Refugees','Uprising','Revolt','Remnants')
ALIAS = dict(Hamlet='Village', Granary='Farm', Bazaar='Market', Checkpoint='Pass')


class Kit(Shape):
    far=False
    def ball(self,x,y,z,r,c):
        self.puff((x,y,z),(r,r,r),c)

    def tub(self,x,y,z,r,h,c,top=1):
        self.lathe((x,y,z),(r,h,r),c,[(0,.9),(.09,1),(.91,top),(1,top*.92)],10)

    def drum(self,x,y,z,r,c):
        self.lathe((x,y,z),(r,r,.19),c,[(-1,.88),(-.72,1),(.72,1),(1,.88)],12,axis=2)

    def spikes(self,x,z,n,h):
        for i in range(n):
            a=x+i*.46
            self.tub(a,0,z,.24,h,WOOD)
            self.tub(a,h,z,.24,.48,SAND,.08)
        self.box(x+.23*(n-1),h*.55,z-.2,n*.46,.21,.2,DARK)

    def camp(self,ruined):
        # The canvas hangs between two crossed pairs of poles. Drop one corner
        # on the abandoned camp, while preserving the open mouth of the tent.
        def fold(p):
            u=abs(p[0])/2.63
            t=p[2]/2.03
            p[1]+=3.23*(1-u)-.36*(1-t*t)*(1-u)-.39*math.sin(u*math.pi)

        for side in (-1,1):
            for i in range(5):
                a=len(self.p)
                self.box(side*(i+.5)*.527,0,0,.546,.132,4.05-.10*(i%2),
                         ('a68880','b5988d')[i%2] if ruined else ('635057','675561')[i%2])
                for p in self.p[a:]: fold(p)
            for z in (-1.91,1.91):
                self.rod((side*2.65,0,z),(-side*.43,3.75,z),.147,WOOD)
            if not self.coarse:
                a=len(self.p)
                self.box(side*1.54,.131,-.47,.72,.083,.77,'f4d09b')
                for p in self.p[a:]: fold(p)
                for dz in (-.39,.38):
                    for dx in (-.21,.17):
                        p=[side*(1.54+dx),.183,-.47+dz-.1]
                        q=[p[0],p[1],p[2]+.2]
                        fold(p);fold(q)
                        self.link(p,q,.046,WOOD)
        self.rod((0,3.22,-2.13),(0,3.22,2.10),.133,OAK)
        for z in (-1.91,1.91):self.tub(0,3.07,z,.29,.18,SAND)
        for i in range(10):
            a=len(self.p)
            self.box((i-4.5)*.504,.51,1.65,.507,1.02,.141,'3d3330')
            for p in self.p[a:]:
                rim=[p[0],0,p[2]]
                fold(rim)
                p[1]*=max(.014,rim[1])
        self.box(0,.056,.093,4.71,.11,3.46,'704337')
        if ruined:
            for p in self.p:
                p[1]*=.61-.067*p[0]-.069*p[2]
                p[0]-=.29*p[1]
            a=len(self.p)
            self.flag(-.45,0,.98,3.98,'885865')
            for p in self.p[a:]:p[0]+=p[1]*.34
            a=len(self.p)
            self.wheel(-1.67,.39,-2.13,.94)
            for p in self.p[a:]:
                p[1],p[2]=.62+.55*(p[1]-.39)-.835*(p[2]+2.13),-2.13+.835*(p[1]-.39)+.55*(p[2]+2.13)
            a=len(self.p)
            self.shield(1.47,-2.29,'925d55')
            for p in self.p[a:]:
                p[2]+=.56*p[1]
                p[1]*=.56
            self.garden_rock(-2.64,.37,.89,.75)
            for a,b in [((-2.95,.06,-1.97),(-.36,.09,-2.38)),((.21,.08,-2.28),(1.04,.08,-1.38))]:
                self.rod(a,b,.11,OAK)
        else:
            a=len(self.p)
            self.flag(.18,0,.46,4.90,INK)
            for p in self.p[a:]:p[0]+=.2*p[1]
            self.box(-2.32,.41,-1.96,1.03,.83,.89,WOOD)
            self.box(-2.32,.83,-1.96,1.13,.14,.95,OAK)
            self.basket(-1.69,0,-2.19,.38,SAND)
            for i in range(4):
                x=2.19+i*.327; z=-2.08+.81*i
                h=1.08+.16*(i%2)
                self.rod((x,0,z),(x+.23,h,z),.162,WOOD)
                self.tub(x+.23,h,z,.169,.36,SAND,.024)
            for i in range(8):
                t=i*math.pi/4
                self.puff((.61*math.cos(t),.17,-2.01+.56*math.sin(t)),(.27,.19,.19),ROCK,6)
            for x,z,h,c in ((0,-1.92,1.19,CORAL),(-.21,-2.12,.74,'ff972d'),(.16,-2.23,.66,GOLD)):
                b=len(self.p)
                self.lathe((x,.24,z),(.38,h,.36),c,[(0,.73),(.28,1),(.59,.57),(1,.045)],8)
                for p in self.p[b:]:p[0]+=.114*math.sin(5*p[1])
        self.bush(-2.53,0,.45,.55)

    def shield(self,x,z,c):
        self.drum(x,.61,z,.609,c)
        if not self.coarse:self.ring(x,.61,z-.166,.568,.074,HONEY)
        self.ball(x,.61,z-.19,.163,GOLD)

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
        # Each plane is one welded cloth of tiles. The thickness and overhang
        # are part of the geometry, so the lifted corners also read from below.
        straw=c in (HONEY,'f0bd67')
        edge=(GOLD if trim else 'fff0d2') if not straw else 'ae652d'
        deep={'368f88':'20645f','526e85':'344c63','eeb451':'ba7837',
              '4179ac':'234166','c9513a':'a03229'}.get(c,'3d5359')
        flare=(.31 if hip else .16) if not straw else .055
        end=.51 if hip else 1
        def surface(face,u,t):
            side=face>=2
            a=1-(1-end)*t
            b=1-.997*t
            X,Z=(a,u*b) if side else (u*a,-b)
            if face%2:X,Z=-X,-Z
            curl=flare*(abs(u)**3.4)*((1-t)**1.4+.27*t)
            rise=(.24*t+.76*t*t if not straw else .78*t+.22*t*t)
            return [x+X*w/2,y+(rise+curl)*h,z+Z*d/2]
        def vertex(p,col):
            self.p.append(p)
            self.c.append(bytes.fromhex(col))
        for face in range(4 if hip else 2):
            panels=max(5,min(16,round((w if face<2 else d)/(.37 if straw else .48))))
            count=(5 if self.far else 3) if self.coarse else panels*3
            profile=(0,.39,1) if self.coarse else (0,.044,.19,.38,.61,.81,1)
            start=len(self.p)
            thick=min(.16,.19*h)
            for j,t in enumerate(profile):
                for i in range(count+1):
                    u=i*2/count-1
                    p=surface(face,u,t)
                    seam=i%3==0 and not self.coarse
                    if seam:p[1]-=.032*min(h,1)
                    vertex(p,deep if seam else c)
                    if j and i:
                        v=len(self.p)-1
                        self.f.extend(((v-count-2,v-1,v-count-1),(v-count-1,v-1,v)))
            # Round the eave with a lower lip and close the cornice.
            lip=len(self.p)
            for i in range(count+1):
                p=surface(face,i*2/count-1,0)
                p[1]-=thick
                vertex(p,deep)
                if i:
                    a=start+i-1;b=lip+i-1
                    self.f.extend(((a,a+1,b),(b,a+1,b+1)))
            for i in (0,count):
                a=start+i
                for j in range(1,len(profile)):
                    tri=(a,a+count+1,lip+i)
                    self.f.append(tri if i==0 else tri[::-1])
                    a+=count+1
            # A straight soffit would poke through the concave upper surface.
            # Follow the same sweep a short distance underneath the tiles.
            lower=lip
            for t in (.36,.70,1):
                old=lower
                lower=len(self.p)
                for i in range(count+1):
                    p=surface(face,i*2/count-1,t)
                    p[1]-=thick
                    vertex(p,deep)
                    if i:self.f.extend(((old+i-1,old+i,lower+i-1),(lower+i-1,old+i,lower+i)))
        if self.coarse and not self.far:
            self.box(x,y+h,z,w*end,.13,.22,edge)
            return
        # Glazed ridge caps, slightly higher at the ends. The four hip caps
        # follow precisely the curves used by the roof above.
        radius=min(.139,w*.038)
        for sign in (-1,1):
            for direction in (-1,1):
                arc=[]
                for t in (0,.26,.53,.79,1):
                    p=surface(0,sign,t)
                    p[2]=z+direction*(p[2]-z)
                    p[1]+=.041
                    arc.append(p)
                if not self.coarse:
                    for a,b in zip(arc,arc[1:]):self.link(a,b,radius*.76,edge)
                    self.ball(*arc[0],radius*.91,edge)
            a=(x,y+h+.05,z)
            for t in (.68,1):
                b=(x+sign*w/2*end*t,y+h+.05+h*flare*.33*t**4,z)
                self.rod(a,b,radius,edge)
                a=b
            if not self.coarse:
                self.rod(a,(a[0]+sign*.08,a[1]+radius*.97,z),radius*1.11,edge,.85)
                self.ball(a[0]+sign*.08,a[1]+radius*.97,z,radius*.91,edge)

    def block(self,x,y,z,w,h,d,c,top=.80):
        # Stonework flares at the foot. Give towers a broader base than a wall.
        a=len(self.p)
        self.box(x,y+h*.5,z,w,h,d,c)
        for p in self.p[a:]:
            ratio=1-(1-top)*(p[1]-y)/h
            p[0]=x+(p[0]-x)*ratio;p[2]=z+(p[2]-z)*ratio

    def group(self,at,x,y,z,s,yaw=0):
        rot=math.radians(yaw);a,b=math.cos(rot),math.sin(rot)
        for p in self.p[at:]:
            u,h,v=p
            p[:]=[x+s*(u*a+v*b),y+s*h,z+s*(v*a-u*b)]

    def bush(self,x,y,z,size):
        colors=('4e8d4f','78b740','a5c73d','669c4d')
        for i,(a,b,h,r) in enumerate([(-.4,0,.29,.56),(.29,0,.48,.65),(.49,-.43,.26,.40),(-.21,-.3,.64,.37)]):
            if self.coarse and i!=1:continue
            self.puff((x+a*size,y+h*size,z+b*size),(r*size,.76*r*size,r*size),colors[i],8)

    def blossom(self,x,y,z,size,green=False):
        trunk='865030'
        a=len(self.p)
        self.rod((0,-.08,0),(.2,1.06,.12),.255,trunk,.77)
        self.rod((.2,1.04,.12),(-.18,1.63,.1),.20,trunk,.70)
        cols=('679f40','86b847','b4cd48') if green else ('ed7774','ff9b9a','ffb4b1')
        for i,(u,h,v,r) in enumerate([(-.9,1.78,.1,.74),(.91,1.68,-.15,.78),
                (.17,2.35,.17,.92),(-.35,1.99,-.65,.68),(.45,1.82,.67,.82)]):
            if self.coarse and i>2:continue
            self.rod((.13,1.13,.08),(u,h,v),.132,trunk,.61,6)
            self.puff((u,h,v),(r,.59*r,r*.91),cols[i%2],8)
            if not self.coarse:
                for j in range(5):
                    f=j*2.4+i
                    self.puff((u+.69*r*math.cos(f),h+.24*r*(j%2),v+.69*r*math.sin(f)),
                              (r*.52,r*.43,r*.54),cols[1+(j+i)%2],8)
        self.group(a,x,y,z,size)

    def window(self,x,y,z,w,h,beam=RED):
        self.box(x,y,z,w,h,.11,beam)
        self.box(x,y,z-.046,w*.82,h*.78,.13,'ffce73')
        if not self.coarse:
            self.box(x,y,z-.118,w*.055,h*.81,.04,beam)
            self.box(x,y+.08*h,z-.119,w*.84,h*.07,.044,beam)

    def balcony(self,x,y,z,w):
        self.box(x,y+.25,z,w,.105,.134,RED)
        n=max(2,round(w/.61))
        for i in range(n+1):
            self.box(x+w*(i/n-.5),y+.17,z,.117,.38,.14,RED)

    def eaves(self,x,y,z,w,h,d,c,hip=True,trim=True):
        # Lacquered timber pavilion with warm recessed windows.
        self.box(x,y+h*.5,z,w,h,d,'a9351e')
        for sign in (-1,1):
            self.box(x+sign*w*.5,y+h*.52,z,.124,h*.64,d*.68,'ffbd60')
            self.box(x+sign*w*.48,y+h*.48,z-d*.51,.16,h,.18,RED)
        for i in range(1 if self.coarse else 3):
            self.window(x+(i-1)*w*.30 if not self.coarse else x,y+.53*h,z-d*.507,
                        w*(.78 if self.coarse else .276),h*.81)
        self.box(x,y+h-.04,z,w*1.05,.17,d*1.06,RED)
        self.roof(x,y+h,z,w*1.35,d*1.38,w*.243,c,hip,trim)

    def portal(self,x,y,z,depth,r,spring,top,frame=STONE):
        a=len(self.p)
        self.arch(r,spring,depth,top)
        for p in self.p[a:]:
            p[0]+=x;p[1]+=y;p[2]+=z
        n=6 if self.coarse else 18
        for sign in (-1,1):
            # A coloured stone arch around a genuine open tunnel.
            if self.coarse and sign==1:continue
            tint=frame
            q=z+sign*depth*.5
            for side in (-1,1):
                self.box(x+side*(r+.144),y+spring/2,q,.29,spring,.136,tint)
            a=len(self.p)
            for i in range(n+1):
                t=math.pi*i/n
                for radius in (r,r+.29):
                    self.p.append([x+radius*math.cos(t),y+spring+radius*math.sin(t),q+.068*sign])
                    self.c.append(bytes.fromhex(tint))
                if i:
                    b=a+i*2
                    for tri in ((b-2,b-1,b),(b,b-1,b+1)):
                        self.f.append(tri if sign==1 else tri[::-1])

    def palace(self,home):
        B=self.box
        c=TEAL if home else SLATE
        # The back platform is recessed to leave the gate tunnel visible.
        self.block(0,0,1.38,7.45,1.86,3.85,STONE,.94)
        B(0,.76,-.572,1.92,1.52,.16,'523d36')
        B(0,1.84,1.4,7.22,.19,3.75,MILK)
        self.portal(0,0,-1.92,1.24,.76,.73,1.94,RED)
        for sign in (-1,1):
            x=sign*3.03
            B(sign*1.98,.96,-1.92,1.87,1.92,1.11,STONE)
            B(sign*1.98,.18,-1.93,1.87,.36,1.27,'b3aca0')
            B(sign*2.93,.94,.19,1.36,1.88,4.11,STONE)
            B(sign*1.84,1.92,-1.94,1.79,.205,1.27,MILK)
            self.balcony(sign*1.68,2,-2.31,1.27)
            # Splayed stone corner bastions with covered guard pavilions.
            self.block(x,0,-1.96,1.98,2.35,2.01,STONE,.72)
            self.block(x,0,-1.96,2.02,.37,2.05,'afa99d',.946)
            B(x,2.34,-1.96,1.61,.23,1.64,MILK)
            self.eaves(x,2.40,-1.96,1.26,.66,1.32,c,True,home)
            if home:self.ball(x,3.56,-1.96,.149,GOLD)
            if not self.coarse:
                for j in (1,2,3):
                    w=1.98*(1-.28*j/4)
                    B(x,j*.55,-1.96,w+.046,.048,w+.068,'d5c2aa')
                for dx in (-.197,.197):B(x+dx,1.94,-2.74,.10,.23,.09,'836453')
                B(sign*1.60,1.48,-2.49,.12,.22,.09,'836453')
                for k in range(2):
                    B(sign*1.84,.71+.53*k,-2.479,1.49,.034,.048,'cebca2')
            self.bush(sign*2.34,0,-2.89,.59)
            self.bush(sign*3.74,0,-1.37,.69)
            self.bush(sign*2.61,1.89,-.55,.64)
        B(0,1.94,-1.91,2.41,.19,1.472,MILK)
        for i in (-1,1):
            B(i*3.04,1.92,.84,1.42,.15,3.88,'e3c9a5')
            for j in range(3):B(i*3.52,2.09,.31+j*1.02,.42,.37,.55,STONE)
        if home:
            # A broad lower storey and a second, much narrower gold-capped roof.
            self.block(0,1.82,.91,4.6,.48,3.16,'e6ccab',.95)
            for j in range(4):B(0,1.86+.14*j,-1.47+.25*j,1.79,.17,.63,STONE)
            self.eaves(0,2.25,.89,4.15,1.03,2.76,c)
            self.eaves(0,3.85,.89,3.23,.78,2.24,c)
            a=len(self.p)
            self.antlers(5.50)
            self.group(a,0,5.5*(1-1.32),.88,1.32)
            for sign in (-1,1):
                start=len(self.p)
                self.flag(2.62,1.94,.35,3.61,'f04a31')
                if sign<0:
                    for p in self.p[start:]:p[0]*=-1
                    for i in range(len(self.f)-1,-1,-1):
                        if min(self.f[i])<start:break
                        self.f[i]=self.f[i][::-1]
        else:
            for x,y,z,f,a in ((0,1.91,1.96,.64,0),(-1.97,1.86,.24,.45,-12),(1.99,1.86,.25,.45,12)):
                start=len(self.p)
                self.cottage(0,0,0,4.18,3.44,2.71,SLATE)
                self.group(start,x,y,z,f,a)
            self.blossom(2.37,1.94,2.36,.87)
            self.blossom(-2.67,1.94,2.18,1.06,True)
            self.blossom(-3.06,1.92,.52,.64)
            self.bush(-1.01,1.94,.87,.57)
            self.bush(1.38,1.94,1.16,.64)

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
        self.rod((-.28,h+.02,0),(.28,h+.02,0),.124,GOLD)
        for sign in (-1,1):
            # A low, wide bifurcation makes the antlers legible in silhouette.
            for branch in [[(.15,0),(.28,.24),(.60,.32),(.79,.48),(.76,.74)],
                           [(.36,.25),(.51,.45),(.51,.69)]]:
                pts=[(sign*x,h+y,0) for x,y in branch]
                for i,(p,q) in enumerate(zip(pts,pts[1:])):
                    r=.126 if not i else .104
                    self.rod(p,q,r,GOLD,.54 if q==pts[-1] else 1)
                    self.puff(p,(r,r,r),GOLD,7)
                self.puff(pts[-1],(.059,.061,.059),GOLD,6)

    def cottage(self,x,y,z,w,d,h,c):
        B=self.box
        B(x,y+h*.48,z,w,h*.96,d,'fff0d9')
        B(x,y+.25,z,w+.14,.50,d+.19,'d9ccb3')
        # Cap the gables under, rather than through, the curved tile surface.
        height=w*.3
        for side in (-1,1):
            if not self.coarse:
                for half in (-1,1):
                    for i in range(6):
                        f=i/5
                        t=1-f/1.33
                        for top in (0,1):
                            self.p.append([x+side*w*.5,y+h-.25+top*(.12+height*(.24*t+.76*t*t)),z+half*d*.5*f])
                            self.c.append(bytes.fromhex('ffebcd'))
                        if i:
                            a=len(self.p)-4
                            for tri in ((a,a+1,a+2),(a+2,a+1,a+3)):
                                self.f.append(tri if side*half>0 else tri[::-1])
            a=len(self.p)
            self.window(0,0,0,w*.22,h*.32,WOOD)
            self.group(a,x+side*w*.5,y+.52*h,z,1,-90*side)
        B(x,y+h-.14,z,w+.12,.23,d+.18,WOOD)
        self.roof(x,y+h,z,w*1.21,d*1.33,height,c,False,False)
        front=z-d*.5
        B(x-w*.093,y+.38*h,front-.045,w*.325,h*.76,.18,'8f431f')
        for i in (0,1):
            B(x+w*(-.161+.134*i),y+.371*h,front-.143,w*.13,h*.68,.15,'bc4b2c')
        if not self.coarse:
            self.ball(x-w*.067,y+h*.36,front-.235,.068,GOLD)
            B(x-.37,y+.089,front-.47,1.64,.178,.69,STONE)
            B(x-.37,y+.18,front-.29,1.56,.23,.47,STONE)
        self.window(x+w*.288,y+.53*h,front,w*.206,h*.31,WOOD)

    def jar(self,x,y,z,f=1):
        self.lathe((x,y,z),(.51*f,.94*f,.51*f),'a24f2b',
                   [(0,.61),(.16,.84),(.44,1),(.67,.97),(.86,.72),(.90,.67),(1,.82)],7 if self.coarse else 15)
        self.tub(x,y+1.002*f,z,.31*f,.033*f,DARK)
        if not self.coarse:self.rim(x,y+.91*f,z,.399*f,.086*f,'d18441')

    def rim(self,x,y,z,r,h,c):
        self.lathe((x,y,z),(r,h,r),c,[(0,.92),(.24,1),(.8,1),(1,.94)],7 if self.coarse else 16)

    def basket(self,x,y,z,r,c):
        self.tub(x,y,z,r*.85,r*1.19,'c77c37',1.16)
        if not self.coarse:
            for i in range(4):self.rim(x,y+(.18+.28*i)*r,z,r*(.90+.039*i),r*.12,'efac58')
        for j in range(2 if self.coarse else 8):
            a=j*2.45
            f=.58 if j!=7 else .13
            self.ball(x+r*f*math.cos(a),y+r*(1.24+.29*(j==7)),z+r*f*math.sin(a),r*.38,c)

    def porch(self,x,y,z,w,d,h,c):
        for i in (-1,1):
            for j in (-1,1):
                a,b=x+i*w*.43,z+j*d*.39
                self.box(a,y+.5*h,b,.24,h,.27,WOOD)
                self.box(a,y+.18,b,.4,.36,.41,STONE)
                if not self.coarse:self.rod((a,y+h*.71,b),(a-i*.6,y+h-.06,b),.09,OAK)
            self.box(x,y+h-.08,z+i*d*.39,w,.21,.27,WOOD)
            self.box(x+i*w*.43,y+h-.09,z,.24,.22,d,OAK)
        self.roof(x,y+h,z,w*1.08,d*1.17,w*.29,c,False,False)

    def awning(self,x,y,z,w,d,col,striped=True):
        for sign in (-1,1):
            a=x+sign*w*.46
            self.box(a,y+1.55,z+d*.41,.19,3.15,.22,WOOD)
            self.rod((a,y+3,z+d*.41),(a,y+2.35,z-d*.50),.094,WOOD)
            if striped:self.rod((a,y+1.6,z+.96),(a,y+2.34,z-d*.46),.084,OAK)
        self.rod((x-w*.55,y+3.06,z+d*.44),(x+w*.55,y+3.06,z+d*.44),.143,OAK)
        for i in range(5):
            X=x+w*(i-2)/5
            hue=MILK if striped and i%2 else col
            a=len(self.p)
            self.box(X,y+2.31,z,w*.203,.16,d,hue)
            for p in self.p[a:]:
                t=(p[2]-z)/d+.5
                p[1]+=.2*t+.57*t*t+.07*((p[0]-x)/(w*.5))**2
            a=len(self.p)
            self.box(X,y+2.16,z-d*.5,w*.198,.41,.16,hue)
            for p in self.p[a:]:
                dx=(p[0]-X)/(w*.1)
                p[1]+=.15*dx*dx*max(0,(y+2.37-p[1])/.41)+.07*((p[0]-x)/(w*.5))**2
            if not self.coarse:
                self.puff((X,y+2.056+.07*((X-x)/(w*.5))**2,z-d*.5),(w*.098,.235,.079),hue,10,.82)

    def clinic(self):
        B=self.box
        B(0,1.32,.42,3.88,2.41,3.39,MILK)
        B(0,.24,.42,4.12,.48,3.58,STONE)
        B(0,1.31,-1.29,2.37,2.27,.19,DARK)
        for i in (-1,1):
            for j in (-1,1):
                self.tub(1.84*i,0,.36+j*1.68,.161,2.67,RED)
            B(i*1.21,1.23,-1.46,.24,2.46,.29,RED)
            a=len(self.p)
            B(i*.525,1.75,-1.465,1.021,1.12,.16,MILK)
            for p in self.p[a:]:
                f=(2.31-p[1])/1.12
                p[0]+=i*.24*f
                p[1]+=.34*f*(1-abs(p[0]))
            a=len(self.p)
            self.window(0,0,0,1.1,.95,WOOD)
            self.group(a,i*1.96,1.41,.32,1,-90*i)
        B(0,2.33,-1.41,4,.32,.38,RED)
        self.roof(0,2.52,.33,5.24,4.56,1.39,TEAL,True)
        for i in range(2): B(0,.095+.18*i,-2.18+.28*i,2.14,.21,.91,STONE)
        self.rod((1.87,2.49,-1.14),(3.29,2.49,-1.14),.114,WOOD)
        self.rod((2.92,2.54,-1.14),(2.92,1.67,-1.14),.056,RED)
        for y,r in ((1.12,.59),(1.78,.39)):self.ball(2.92,y,-1.14,r,GOLD)
        self.tub(2.92,1.46,-1.14,.275,.13,RED)
        self.tub(2.92,.36,-1.14,.1,.28,RED)
        self.basket(-1.65,0,-1.88,.53,'6eab48')
        self.basket(1.42,0,-2.12,.46,MILK)
        self.basket(2.17,0,-1.96,.32,RED)
        self.blossom(-2.02,0,.69,.73)
        self.bush(-2.22,0,-1.19,.65)

    def spears(self,x,z,n,scale=1):
        a=len(self.p)
        for i in range(n):
            dx=(i-(n-1)/2)*.47
            self.tub(dx,0,0,.056,2.36,WOOD)
            self.tub(dx,2.07,0,.079,.20,'716557')
            self.lathe((dx,2.29,0),(.145,.58,.145),'b9cbcf',[(0,.48),(.27,1),(1,.045)],6)
            self.tub(dx,1.58,0,.126,.5,'eb4234',.55)
        for dx in (-n*.224,n*.224):self.box(dx,.51,.05,.13,1.02,.27,OAK)
        for y in (.19,.91):self.box(0,y,-.14,n*.49+.18,.18,.24,WOOD)
        self.group(a,x,0,z,scale)

    def tent(self,k):
        red=k=='Revolt'
        nomad=k=='Nomads'
        ink='d63f2d' if red else MILK if nomad else BLUE
        trim=TEAL if nomad else MILK if red else GOLD
        lower='93251f' if red else 'e9c99b' if nomad else '254d78'
        x=0 if red else -.53
        n=10 if self.coarse else 30
        r=2.48 if not nomad else 2.26
        self.lathe((x,0,0),(r,1,r*.85),ink,[(0,.99),(.16,.99),(2.34,.825),(2.53,.83)],n,.68)
        self.lathe((x,2.32,0),(r,1,r*.85),ink,[(0,.899),(.17,.9),(.43,.59),(.79,.32),(1.24,.11)],n,.68)
        self.lathe((x,2.32,0),(r,1,r*.85),trim,[(0,.91),(.135,.917)],n,.68)
        if not self.coarse:
            # Shallow flutes separate the fabric panels.
            for j in range(10):
                def point(t,f,h):
                    p=(t+j)*math.tau/10
                    def coord(v):return math.copysign(abs(v)**.68,v)
                    return (x+coord(math.cos(p))*r*f,h,coord(math.sin(p))*r*.85*f)
                if not nomad:
                    self.rod(point(0,1.064,.06),point(0,.91,2.47),.063,'d89643')
                    self.ball(*point(0,.914,2.43),.106,GOLD)
                    self.link(point(0,.90,2.484),point(0,.60,2.76),.027,trim)
                    self.link(point(0,.60,2.76),point(0,.32,3.12),.028,trim)
                    self.link(point(0,.32,3.12),point(0,.09,3.58),.027,trim)
                else:
                    self.link(point(0,.91,2.484),point(0,.07,3.56),.032,WOOD)
                    self.rod(point(0,.99,.22),point(1,.99,.22),.061,OAK)
        self.tub(x,3.48,0,.32,.21,GOLD,.78)
        self.ball(x,3.72,0,.222,GOLD)
        if not red and not nomad:
            # Cloud crest on blue canvas, shielded by the drum and lances.
            for i in range(2):
                pts=[]
                for j in range(11):
                    u=(j-5)/5
                    h=1.19+.31*i+.23*math.cos(4.2*u)*(1-u*u)
                    v=1-.075*h
                    depth=r*.85*(v**(2/.68)-abs(u*.83/r)**(2/.68))**(.68/2)
                    pts.append((x+.83*u,h,-depth-.034))
                for a,b in zip(pts,pts[1:]):self.rod(a,b,.068,SAND)
            self.flag(x-2.13,.2,.74,3.95,BLUE)
            # A flared, studded war drum on its own painted wooden trestle.
            for s in (-1,1):
                self.rod((.77+.55*s,0,-2.42),(.77+.36*s,1.19,-2.30),.105,RED)
                self.rod((.77+.55*s,0,-1.67),(.77+.36*s,1.19,-1.96),.105,RED)
            self.box(.77,.33,-2.39,1.19,.15,.15,'aa321c')
            self.lathe((.77,1.17,-2.10),(.85,.85,.56),RED,[(-1,.91),(-.7,.98),(0,1),(.77,.99),(1,.91)],14,axis=2)
            for sign in (-1,1):
                self.drum(.77,1.17,-2.10+sign*.48,.80,HONEY)
                self.drum(.77,1.17,-2.10+sign*.53,.735,'ffe3a6')
            if not self.coarse:
                for i in range(12):
                    a=i*math.pi/6
                    self.ball(.77+.77*math.cos(a),1.17+.77*math.sin(a),-2.76,.045,'ffe997')
            self.spears(2.37,-1.01,3,1.01)
            self.bush(-2.41,0,-1.84,.59)
            return
        # Leave a deep, visible entrance between the two tied-back flaps.
        a=len(self.p)
        self.box(x,1.1,-2.04 if not nomad else -1.91,1.70,2.16,.13,'452e29')
        for p in self.p[a:]:p[2]+=.13*p[1]
        for s in (-1,1):
            a=len(self.p)
            self.box(x+s*.47,1.08,-2.15 if not nomad else -2.01,.82,2.12,.195,'bd3426')
            for p in self.p[a:]:
                p[2]+=.13*p[1]
                p[0]+=s*(2.13-p[1])*.15
            self.rod((x+s*1.11,0,-2.15),(x+s*.85,2.10,-1.88),.073,trim)
        self.box(x,2.09,-1.92 if not nomad else -1.73,1.98,.19,.22,trim)

    def mill(self,crop="FieldFarm",lod=2,plot=True):
        # Stepped paddies curl around a small straw-roofed store.
        tea=crop=="FieldTea"
        for band in range(3):
            top=.35+(.52 if plot else .28)*band
            w=2.36+.44*(band==1)
            x=(.51,-.15,-.38)[band]
            z=(band-1)*1.54
            def bend(u):return .29*math.sin(4*u+band*.12)+.22*u
            def contour(t,f):
                a=math.tau*t
                u=math.copysign(abs(math.cos(a))**.68,math.cos(a))*f
                return x+u*w,z+math.copysign(abs(math.sin(a))**.83,math.sin(a))*.998*f+bend(u)
            for c,profile in (('aaa598',[(0,1),(top-.04,.997),(top,.96)]),
                              ('619642' if tea else 'e8b832',[(top-.11,.88),(top+.12,.85),(top+.18,.82)])):
                start=len(self.p)
                self.lathe((0,0,0),(1,1,1),c,profile,14 if self.coarse else 36)
                for i,p in enumerate(self.p[start:]):
                    at=math.atan2(p[2],p[0])/math.tau
                    p[0],p[2]=contour(at,math.hypot(p[0],p[2]))
            if self.coarse:continue
            # Each curb stone follows the same bend as the planted strip.
            blocks=32 if plot else 18 if lod==2 else 0
            for i in range(blocks):
                start=len(self.p)
                self.box(0,top-.14,0,.97,min(.42,top+.12),.92,('c6b594','d2c7a4','b9b399')[i%3])
                for p in self.p[start:]:
                    p[0],p[2]=contour((i+.5+p[0])/blocks,.954+.14*p[2])
            n=18 if plot else 13 if lod==2 else 7
            rows=4 if plot else 3 if lod==2 else 2
            for j in range(rows):
                for i in range(n):
                    u=(i-(n-1)/2+.24*(j%2))*1.69/n
                    v=(j-(rows-1)/2)*1.42/rows
                    if u*u+v*v>.79:continue
                    a=x+w*u
                    b=z+v+bend(u)
                    h=.5+.11*math.sin(i*5.2+j*1.5)
                    if band==2 and a<.21 and crop=='FieldFarm':continue
                    k=len(self.p)
                    if tea:
                        self.puff((a,top+.32,b),(2.91/n,.35,1.13/rows),
                                  ('92bd42','72aa38','b2ca45')[(i+j)%3],8 if lod==2 else 6)
                        continue
                    palette=('ffe385','ffce51','ffeea0') if crop=='FieldRice' else ('ffde51','ffc630','ffe569')
                    self.lathe((a,top+.01,b),(2.74/n,h,.81/rows),palette[(i+j)%3],
                               [(0,.84),(.52,.99),(.81,.75),(1,.22)],5)
                    for p in self.p[k:]:p[0]+=.13*(p[1]-top)*math.sin(i+2*j)
        if crop!='FieldFarm':return
        start=len(self.p)
        self.porch(-1.48,1.52,1.32,2.31,1.76,1.04,HONEY)
        for x in (-1.85,-1.15):
            self.tub(x,1.47,.74,.32,.47,'edb54c')
            self.tub(x,1.71,.74,.334,.087,'b98129')
        if not plot:
            for p in self.p[start:]:p[1]-=.48
            return
        self.bush(-2.18,0,-.78,.54)
        self.bush(2.41,0,.91,.51)
        for i in range(3):
            self.box(.24+.61*i,1.44,1.94,.14,1.49,.14,WOOD)
        self.box(.85,1.96,1.95,1.35,.16,.13,OAK)

    def garden_rock(self,x,z,h,w,c='739b90'):
        n=7 if self.coarse else 10
        a=len(self.p)
        self.lathe((x,0,z),(w,h,.91*w),c,[(0,1),(.28,.90),(.74,.68),(.96,.42),(1,.31)],n,.81)
        for i,p in enumerate(self.p[a:]):
            p[0]+=(.23*p[1]/h+.096*math.sin(1.7*(i%n)))*w
            p[1]*=1+.13*math.sin(2.71*(i%n)+.51*(i//n))
            light=.96+.095*math.cos(2.4*(i%n))+.06*(i//n-2)
            self.c[a+i]=bytes(min(255,round(v*light)) for v in self.c[a+i])
            if i//n==4:self.c[a+i]=bytes.fromhex('9aba70' if c=='739b90' else 'a1aaaa')

    def pine_roof(self,x,y,z,f=1):
        a=len(self.p)
        self.rod((0,0,0),(-.18,.56,0),.155,'804923',.78)
        self.rod((-.18,.56,0),(.41,.91,.08),.124,'804923',.47)
        for i,(u,v,w) in enumerate([(-.5,.64,.49),(.5,.92,.52),(-.14,1.33,.62)]):
            self.rod((-.16,.48,0),(u,v,0),.093,WOOD,.54)
            self.puff((u,v,0),(w,.28,w*.84),'3c8161')
            if not self.coarse:
                for sign in (-1,1):self.puff((u+sign*w*.4,v+.14,.1),(w*.65,.21,w*.68),'68994f')
        self.group(a,x,y,z,f)

    def gate(self,rocks):
        B=self.box
        self.portal(0,0,0,2.36,1.13,1.39,3.01,MILK)
        for sign in (-1,1):
            B(sign*1.86,1.49,0,1.02,2.98,2.25,STONE)
            self.block(2.58*sign,0,0,1.62,3,2.66,STONE,.52)
            if not self.coarse:
                for j in range(4):
                    width=1.51-.16*j
                    B((1.35+width/2)*sign,.36+j*.72,-1.136,width,.691,.14,
                      ('ead5b8','f1dfc2','efdbbf','f5e4c7')[j])
            self.bush(sign*2.76,0,-1.31,.74)
            if rocks:
                self.garden_rock(sign*2.9,-.62,3.68,1.41)
                self.garden_rock(sign*3.74,.64,2.63,1.11)
                self.garden_rock(sign*2.44,-1.64,2.04,.88)
                self.pine_roof(sign*3.09,3.52,-.62,1.05 if sign<0 else .82)
                self.bush(sign*2.09,0,-2.03,.65)
        B(0,3,0,5.59,.34,2.79,MILK)
        self.eaves(0,3.1,0,4.29,1.16,2.13,TEAL,True,not rocks)
        self.balcony(0,3.17,-1.28,4.85)
        if not self.coarse:
            for sign in (-1,1):self.ball(sign*1.54,5.49,0,.153,GOLD)

    def bastion(self):
        B=self.box
        B(0,1.82,0,5.86,2.94,1.61,STONE)
        for i in range(5):
            x=1.19*(i-2)
            B(x,.27,0,1.174,.55,2.1,'a9a396')
            B(x,.728,0,1.168,.388,1.95,'c3b9aa')
            B(x,3.67,0,.74,.78,1.85,'ffeed6')
            if i<4:B(x+.595,2.21,-.814,.19,.49,.093,'715549')
        B(0,2.99,0,5.99,.24,1.77,RED)
        B(0,3.22,0,6,.25,1.89,'fff0d8')
        for sign in (-1,1):
            B(sign*2.59,1.76,0,.78,3.47,2,STONE)
            B(sign*2.59,3.64,0,.81,.81,2.04,'f2dec4')
        if not self.coarse:
            for j in range(2):
                B(0,1.24+j*.52,-.805,4.51,.042,.04,'cebaa3')
                for x in (-1.72,-.54,.64,1.82): B(x-j*.51,1.49+j*.49,-.81,.033,.45,.038,'dac6ae')

    def workshop(self):
        B=self.box
        self.porch(-.48,0,.48,3.69,3.39,2.64,SLATE)
        for i in range(3):
            for x in (-1.48,-.31):
                self.rod((x,.38+i*.62,-.29),(x,.38+i*.62,1.74),.32,WOOD)
                self.drum(x,.38+i*.62,-.31,.29,HONEY)
        self.wheel(-.21,1.19,-1.03,1.17)
        if not self.coarse:self.ring(-.21,1.19,-1.12,.92,.11,'8e552c')
        a=len(self.p)
        B(0,.34,0,1.82,.27,1.13,WOOD)
        for x in (-.72,.72):
            self.wheel(x,.33,-.58,.32)
            self.rod((x,.46,-.37),(0,1.16,-.37),.11,OAK)
            self.rod((x,.46,.37),(0,1.16,.37),.11,OAK)
        self.rod((-.64,.64,0),(1.09,1.93,0),.123,WOOD)
        self.tub(1.05,1.79,0,.33,.24,OAK,1.28)
        self.tub(1.05,2.01,0,.29,.046,DARK)
        self.group(a,1.51,0,-1.75,.93,13)
        self.bush(-2.05,0,-1.43,.44)

    def beacon(self):
        B=self.box
        for side in (-1,1):
            for back in (-1,1):
                x,z=side*1.42,back*1.33
                B(x,.23,z,.71,.46,.74,STONE)
                self.rod((x,.31,z),(x*.69,2.71,z*.69),.24,WOOD)
                self.rod((x*.95,.74,z*.95),(x*.88,1.01,z*.88),.251,'dfa352')
                self.rod((x*.84,1.47,z*.84),(-x*.69,2.49,z*.69),.09,OAK)
            B(0,1.16,side*1.13,2.77,.24,.21,WOOD)
            B(side*1.23,1.17,0,.21,.23,2.42,WOOD)
        B(0,2.61,0,3.03,.32,2.96,WOOD)
        for j in range(4):
            a=len(self.p)
            B(0,3.21,-1.36,2.93,.16,.16,OAK)
            for i in (-1,0,1):B(i*1.27,2.97,-1.36,.19,.61,.18,WOOD)
            self.group(a,0,0,0,1,j*90)
        self.eaves(0,2.73,.23,1.97,1.47,1.83,TEAL)
        for x in (-.37,.37):self.rod((x,.05,-1.83),(x,2.59,-1.46),.073,WOOD)
        for i in range(7):B(0,.33+i*.337,-1.78+i*.046,.83,.105,.11,OAK)
        self.rod((0,3.38,-1.84),(0,3.33,-.7),.089,WOOD)
        for side in (-1,1):self.rod((0,3.43,-1.55),(side*.69,3.39,-1.16),.084,OAK)
        self.flag(1.14,2.81,.91,1.91,CORAL)
        self.bush(-1.43,0,-.82,.42)

    def rail(self,x,z,u,v,n=4):
        for i in range(n+1):
            a=x+(u-x)*i/n;b=z+(v-z)*i/n
            self.box(a,.46,b,.182,.92,.186,WOOD)
            if not self.coarse:self.box(a,.88,b,.201,.108,.205,'dda861')
        self.rod((x,.51,z),(u,.51,v),.124,OAK)

    def hamlet(self):
        for x,z,f,a in ((-2.06,.16,.467,-25),(1.44,1.53,.53,14),(2.21,-.72,.4,29)):
            i=len(self.p)
            self.cottage(0,0,0,4,3.1,2.55,SLATE)
            self.group(i,x,0,z,f,a)
        self.blossom(-.81,0,1.71,1.25)
        self.bush(-2.62,0,-.68,.47)
        self.bush(.21,0,1.36,.62)
        self.bush(2.91,0,.51,.56)
        self.rail(.53,-1.82,1.96,-2.07,2)
        self.tub(-.41,0,-1.31,.77,.48,'a99f8e')
        self.tub(-.41,.44,-1.31,.83,.21,STONE)
        self.tub(-.41,.646,-1.31,.54,.03,'435a65')
        for side in (-1,1):
            self.tub(-.41+side*.62,.51,-1.31,.086,.91,WOOD)
        self.rod((-1.23,1.45,-1.31),(.42,1.45,-1.31),.104,OAK)
        self.tub(-.41,.91,-1.31,.031,.58,WOOD)
        self.tub(-.41,.79,-1.31,.131,.22,OAK,1.4)
        for x,z in ((-.45,-2.23),(-1.05,-1.94),(.07,-.57)):
            self.puff((x,.041,z),(.29,.063,.17),STONE)

    def granary(self):
        for x,z,f in ((-1.25,.65,1.08),(1.20,-.01,.89)):
            a=len(self.p)
            self.tub(0,0,0,1.22,.44,'ada699')
            self.tub(0,.34,0,1.17,2.02,'e6aa56')
            for y in (.61,1.42,2.08):self.tub(0,y,0,1.194,.084,'ce8f44')
            self.lathe((0,2.26,0),(1.38,1,1.38),'f5bb44',[(0,.95),(.16,1),(1.14,.11)],12)
            self.tub(0,3.28,0,.31,.23,HONEY,.76)
            if not self.coarse:
                for j in range(24):
                    ang=j*math.tau/24
                    u,v=math.cos(ang),math.sin(ang)
                    self.rod((u*1.28,2.36,v*1.28),(u*.15,3.31,v*.15),.174,
                             'f6bf53' if j%2 else 'f5b63b',.38,6)
            self.group(a,x,0,z,f)
        self.porch(-.22,0,-1.58,2.21,1.41,1.09,HONEY)
        for dx in (-.51,.13):
            for i in range(2):self.tub(dx,.28*i,-2.07,.309,.28,'f8c45c')
        for side in (-1,1):
            x=side*2.21
            self.tub(x,0,-1.08,.39,.9,HONEY,.79)
            for j in range(3 if self.coarse else 8):
                u,v=math.cos(j*2.37),math.sin(j*2.37)
                self.rod((x,.43,-1.11),(x+.45*u,1.46+.13*v,-1.11+.47*v),.137,'ffcf52',.45)
            self.tub(x,.54,-1.08,.374,.104,'a46924')
        self.blossom(.42,0,1.4,1.15,True)
        self.bush(1.46,0,-1.19,.46)

    def horse(self,x,z,f,yaw,blanket=False):
        a=len(self.p)
        coat='b9622b' if not blanket else '99542a'
        self.puff((0,.95,0),(.97,.53,.47),coat,12)
        self.rod((-.58,1.02,0),(-.94,1.74,0),.41,coat,.69)
        self.puff((-1.05,1.71,0),(.48,.46,.369),coat,11)
        self.puff((-1.42,1.52,0),(.29,.23,.295),'ffda91',9)
        for sign in (-1,1):
            self.tub(-.91,2.00,.22*sign,.138,.34,coat,.21)
            self.ball(-1.171,1.83,sign*.332,.076,INK)
            self.ball(-1.62,1.53,.137*sign,.035,WOOD)
            if not self.coarse:self.ball(-1.194,1.86,sign*.39,.02,MILK)
            for u in (-.56,.56):
                self.rod((u,.81,.22*sign),(u*1.14+.067*sign,.13,.21*sign),.18,coat,.69)
                self.tub(u*1.14+.067*sign,0,.21*sign,.141,.19,DARK,.84)
        self.rod((.72,1.2,0),(1.22,.69,.06),.169,DARK,.77)
        self.rod((1.22,.69,.06),(1.29,.36,.06),.156,DARK,.31)
        for i in range(4):
            self.puff((-.85+.11*i,2.03-i*.17,0),(.22,.21,.25),DARK,7)
        if blanket:
            self.box(.13,1.27,0,.81,.43,.96,GOLD)
            self.box(.13,1.32,0,.719,.4,.985,TEAL)
        self.group(a,x,0,z,f,yaw)

    def pastures(self,stable):
        self.porch(-.57,0,1.13,4.28,2.83,2.09,HONEY)
        self.bush(-2.57,0,.27,.69)
        self.bush(1.5,0,1.03,.59)
        self.blossom(-2.53,0,1.89,1.34,True)
        if stable:
            for i in range(3):
                self.tub(-1.91+.32*i,.02,.73-.2*i,.28,.65,HONEY)
            self.horse(.98,-.53,.91,-18)
            self.rail(-2.71,-1.81,2.58,-2.09,5)
            self.rail(2.58,-2.09,2.71,1.61,3)
            self.rail(-2.71,-1.81,-2.7,.96,2)
        else:
            for x,y in ((-1.83,.42),(-.93,.42),(-1.36,1.09)):
                self.rod((x,y,-1.92),(x,y,1.47),.434,WOOD)
                self.drum(x,y,-1.95,.364,'ecab54')
                if not self.coarse:self.ring(x,y,-2.157,.226,.019,'bb7337')
            self.rail(1.73,-.87,2.39,1.71,2)
            for dx in (-.13,.64):
                self.rod((dx,.33,.02),(dx,.33,1.73),.33,'aa6131')
                self.drum(dx,.33,.01,.294,'f3bc63')
            self.bush(-2.03,0,-2.03,.42)
            self.tub(1.05,0,-1.94,.48,.54,WOOD,.88)
            self.tub(1.05,.48,-1.94,.426,.08,SAND)
            self.rod((1.01,.70,-1.94),(2.09,1.38,-1.96),.084,OAK)
            self.box(1.09,.74,-1.95,.42,.41,.23,SLATE)
            self.greens(1.89,.04,-1.61,.49)

    def mountain_site(self,k):
        B=self.box
        if k=='Ruins':
            self.block(0,0,.11,4.92,.62,3.77,'b6ae9e',.93)
            for i in range(3):
                B(0,.105+.197*i,-2.49+.33*i,2.44,.225,.47,STONE)
            for i,(x,z,h) in enumerate([(-1.38,-.84,2.47),(1.36,-.84,2.47),(-1.51,.96,2.47),
                                     (1.55,.94,1.34),(-2.72,-1.51,1.24),(2.42,.83,2.69)]):
                y=.62 if i<4 else .0
                B(x,y+.17,z,.79,.39,.79,'c1b9aa')
                self.tub(x,y+.27,z,.28,h-.41,'e3d8c2',.81)
                B(x,y+h-.11,z,.71,.24,.68,'c7b79f')
            a=len(self.p)
            self.roof(0,3.07,.04,4,3.47,1.03,SLATE,False,False)
            # A collapsed corner, broken tiles on the ground, stone steps.
            for p in self.p[a:]:
                if p[0]>.64:
                    p[1]-=.65*(p[0]-.64)*(abs(p[2])+.19)
                    p[0]+=.17
            for i in range(6):
                a=len(self.p)
                B(0,.26,0,.88,.55,.81,STONE if i%2 else 'a69e8c')
                self.group(a,(-1 if i%2 else 1)*(1.69+i*.19),0,-1.93+.33*i,1,i*37)
            self.bush(1.74,0,-1.72,.67)
            self.bush(-1.53,3.28,-1.4,.89)
            self.bush(-1.28,3.59,-.93,.8)
            self.bush(-2.01,0,-.45,.79)
            for j in range(5):
                self.puff((-1.55+.09*math.sin(j*1.58),3.01-j*.31,-1.18),(.24,.29,.205),
                          LEAF if j%2 else '53944e',7)
            return
        mine=k=='Mine'
        rock='7e888c' if mine else '686f7a'
        for j,(x,z,h,r) in enumerate([(-1.92,.59,3.20,1.21),(-.49,1.22,4.17,1.54),
                (1.58,.83,3.38,1.56),(2.41,-.35,2.01,1.11),(-2.34,-.79,1.69,.94)]):
            a=len(self.p)
            self.garden_rock(x,z,h,r,rock if j%2 else ('939b9c' if mine else '798089'))
            for p in self.p[a:]:
                p[0]-=h*.041
                if not mine and j==1:p[1]*=.88
        for j in range(3):
            self.garden_rock(-2.89+.71*j,-1.59-.41*j,.69+.27*(j%2),.54,'909d9d')
            self.garden_rock(2.14+.27*j,-2.02+.60*j,1.17-.13*j,.63,'8b9398')
        self.bush(2.81,0,-1.32,.82)
        self.bush(-2.46,0,-1.46,.62)
        B(0,1.2,-1.16,2.24,2.46,.52,'3e3731')
        for sign in (-1,1):
            self.rod((sign*1.17,0,-1.58),(sign*.97,2.42,-1.58),.209,WOOD)
            self.rod((sign*1.03,1.67,-1.56),(sign*.47,2.36,-1.56),.152,OAK)
        B(0,2.36,-1.61,2.94,.39,.51,OAK)
        if mine:
            for sign in (-1,1):
                self.rod((sign*.48,.08,-1.41),(sign*.48,.09,-3.56),.063,SLATE)
                B(0,.105,-2.51+.72*sign,1.44,.11,.26,WOOD)
            B(0,.65,-2.29,1.52,.76,1.13,WOOD)
            for y in (.41,.73,.97):B(0,y,-2.29,1.61,.089,1.179,OAK)
            for x in (-.56,.56):self.wheel(x,.33,-2.84,.312)
            for i in range(7):
                self.puff((math.sin(i*2.54)*.43,1.16+.254*(i==6),-2.35+.3*math.cos(i*2.54)),
                          (.252,.34,.268),('99b7c9','6d8da8','b6c4d6')[i%3],5)
            self.rod((-2.49,0,-1.12),(-2.49,2.99,-1.12),.108,WOOD)
            self.rod((-2.61,2.86,-1.12),(-1.65,2.86,-1.12),.114,OAK)
            self.tub(-1.85,2.31,-1.12,.161,.36,GOLD)
            self.tub(-1.85,2.61,-1.12,.21,.13,DARK,.46)
            self.pine_roof(-1.36,3.01,.62,.95)
        else:
            self.roof(0,2.52,-1.51,2.86,1.59,.58,HONEY,False,False)
            for x in (-3.08,1.22):self.spikes(x,-1.98,5,1.42)
            for x in (-.95,1.01):
                for z in (.32,1.57):self.tub(x,2.51,z,.16,2.41,WOOD)
            B(0,4.07,.92,2.52,.31,2.08,WOOD)
            self.roof(0,4.97,.94,2.83,2.22,.86,CORAL,True,False)
            self.flag(.87,4.11,1.17,2.32,INK)
            self.bush(-2.19,0,-2.24,.52)
            self.bush(2.65,0,-1.97,.63)

    def dock(self,k):
        B=self.box
        pirate=k=='Pirates'
        harbor=k=='Harbor'
        hut=1.11 if pirate else -1.11
        level=1.09 if pirate else .74
        for i in range(9):
            B(hut,level-.12,(i-4)*.395+.78,4.53,.23,.39,'d99850' if i%3 else 'e7ab64')
        for x in (-2.01,0,2.01):
            for z in (-.74,2.29):
                self.tub(hut+x,0,z,.163,level+.39,WOOD)
                self.tub(hut+x,level+.14,z,.186,.11,SAND)
        if harbor:
            B(hut,1.74,1.12,3.67,1.98,2.17,RED)
            self.doors(hut,level,-.021,1.63,1.73,WOOD)
            self.roof(hut,2.63,1.12,4.38,3.06,1.19,SLATE,False,False)
            a=len(self.p)
            self.cottage(0,0,0,3.42,2.55,2.15,SLATE)
            self.group(a,hut-1.48,level,.06,.56,15)
            for i in range(3):
                self.tub(hut-.94+i*.51,level,-.51,.26,.49,HONEY)
        else:
            self.porch(hut,level,1,3.24,2.51,1.89,HONEY)
            if pirate:
                self.flag(hut+1.38,level+.46,1.48,2.74,INK)
                B(hut,level+.83,1.71,2.46,1.68,.22,WOOD)
                # Sagging rope net on the waterside.
                if not self.coarse:
                    def net(i,j):
                        return (hut+1.44+.06*math.sin(i),level+1.81-j*.21-.45*math.sin(i*math.pi/6),i*.32)
                    for i in range(7):
                        for j in range(6):
                            if i<6:self.link(net(i,j),net(i+1,j),.026,SAND)
                            if j<5:self.link(net(i,j),net(i,j+1),.026,SAND)
            else:
                self.blossom(hut-1.38,0,1.72,1.29)
                self.garden_rock(-3.12,-.87,.77,.55,'939e96')
                self.bush(-2.89,0,-.21,.69)
            for i in range(3):
                self.tub(hut-.74+.42*(i%2),level+.38*(i//2),.13,.235,.441,'f5b94e')
        a=len(self.p)
        for y,r,d,col in ((.36,.34,.73,'83442a'),(.66,.083,.79,'da893d'),(.74,.084,.684,DARK)):
            j=len(self.p)
            self.lathe((0,y,0),(2.19,r,d),col,
                       [(u,1-.78*u**4) for u in np.linspace(-1,1,9 if self.coarse else 17)],
                       6 if self.coarse else 10,.48,axis=0)
            for p in self.p[j:]:p[1]+=.53*(p[0]/2.19)**4
        if not self.coarse:
            for i in range(7):B((i-3)*.42,.846,0,.39,.08,1.19,'cc873e')
        if k=='Ferry':
            # An open woven barrel canopy. A coarse cuboid alone has only
            # two angular samples and would flatten the canopy when bent.
            bands=6 if self.coarse else 12
            for i in range(bands):
                j=len(self.p)
                B(.05,0,0,2.41,.109,1.015,HONEY if i%3 else 'f8ce7e')
                for p in self.p[j:]:
                    t=(i+.5+p[2])*math.pi/bands-math.pi*.5
                    radius=.68+p[1]
                    p[2]=radius*math.sin(t)
                    p[1]=.84+radius*math.cos(t)
            if not self.coarse:
                for x in (-1.11,-.41,.34,1.21):
                    for i in range(bands):
                        def rib(k):
                            t=k*math.pi/bands
                            return (x,.84+.729*math.sin(t),.729*math.cos(t))
                        self.link(rib(i),rib(i+1),.046,'be762b')
            self.rod((-1.69,1.12,0),(-1.26,.08,-1.09),.077,OAK)
        else:
            cloth=INK if pirate else 'da6439'
            self.tub(0,.79,0,.085,3.46,WOOD)
            for i in range(5):
                width=2.58-.252*i
                j=len(self.p)
                B(0,1.36+i*.52,0,width,.544,.108,cloth)
                for p in self.p[j:]:
                    p[2]-=.26*(1-(p[0]*2/width)**2)
                    p[1]+=.31*p[0]
                self.rod((-width/2,1.16+i*.52-.155*width,-.114),
                         (width/2,1.16+i*.52+.155*width,-.114),.062,OAK)
            self.rod((0,4.26,0),(-1.75,1.13,0),.039,SAND)
        self.group(a,-hut,.01,-1.86,.94 if not pirate else .88,-13 if pirate else 16)

    def cart(self):
        B=self.box
        # Covered refugee wagon. The hoops and the canvas end at the side rails.
        B(-.44,.89,.26,3.12,.32,2.46,WOOD)
        for side in (-1,1):
            for j in range(3):
                B(-.44,1.11+j*.24,.26+side*1.09,3.11,.246,.212,OAK if j%2 else 'bc7337')
            for x in (-1.81,.96):B(x,1.42,.26+side*1.11,.22,.92,.216,WOOD)
            self.wheel(-.47,.89,.26+side*1.27,.907)
            self.rod((-1.72,.86,.26+side*.78),(-3.44,.68,.26+side*.78),.116,WOOD)
        for i in range(12):
            a=len(self.p)
            B(-.46,0,0,3.27,.148,1.02,MILK if i%3 else 'f3d69e')
            for p in self.p[a:]:
                t=(i+.5+p[2])*math.pi/12-.5*math.pi
                r=1.22+p[1]
                p[2]=.26+r*math.sin(t)
                p[1]=1.71+r*math.cos(t)
        B(.97,2.15,.26,.061,.87,1.87,'c9a06b')
        B(.28,1.31,-.99,.62,.92,.1,'be5c44')
        for j in range(3):
            B(-2.11+.72*(j%2),.24+.46*(j==2),-1.41,.69,.49,.59,SAND if j%2 else 'afb77c')
        self.basket(-.45,0,-1.62,.38,'e7b448')
        for sign in (-1,1):
            self.rod((1.98+.74*sign,0,-.87),(1.98-.14*sign,1.93,-.87),.094,WOOD)
        self.tub(1.98,.23,-.87,.389,.38,CORAL,.21)
        self.tub(1.98,.63,-.87,.389,.44,INK,1.23)
        self.tub(1.98,1.07,-.87,.51,.094,DARK)
        self.tub(1.98,1.15,-.87,.426,.018,'b96a3a')
        if not self.coarse:self.ring(1.98,1.32,-.87,.419,.043,INK)
        self.bush(1.44,0,.77,.47)

    def grain_camp(self):
        B=self.box
        for side in (-1,1):
            for sign in (-1,1):
                self.tub(side*2.16,0,sign*1.29,.114,2.61,WOOD)
                self.rod((side*2.71,0,sign*1.67),(side*2.16,2.59,sign*1.29),.058,SAND)
            self.box(0,.91,side*1.19,3.58,.17,.89,'cb7831')
        for j in range(10):
            a=len(self.p)
            B((j-4.5)*.488,2.28,0,.495,.134,3.14,HONEY if j%2 else 'ffc436')
            for p in self.p[a:]:
                u=p[0]/2.47;v=p[2]/1.66
                p[1]+=.42*abs(u)**2+.72*(1-v*v)*(1-u*u)
        self.flag(-.43,2.78,.11,1.46,HONEY)
        for j in range(5):
            x=-1.79+(j%3)*.89+(j//3)*.16
            y=.33+.66*(j//3)
            B(x,y,-1.62,.86,.68,.94,'f9c653')
            for sign in (-1,1):B(x+sign*.23,y,-1.62,.059,.706,.96,'b98138')
        B(1.32,.55,-.19,.99,1.1,1.19,OAK)
        for x in (1.1,2.56):
            self.rod((x,0,-1.91),(x+.43,2.33,-1.34),.084,WOOD)
            B(x+.43,2.28,-1.34,.69,.103,.147,SLATE)
            for j in (-1,0,1):self.tub(x+.43+.26*j,2.31,-1.34,.069,.46,SLATE,.37)
        self.bush(-2.07,0,1.16,.61)

    def stockade(self):
        B=self.box
        self.spikes(-3.45,-.22,16,1.96)
        for j in range(8):
            B((j-3.5)*.38,1.07,-.64,.38,2.16,.23,WOOD if j%2 else 'b06432')
        for y in (.29,1.79):B(0,y,-.83,3.06,.31,.25,OAK)
        for side in (-1,1):
            x=side*2.06
            for dx in (-.57,.57):
                for z in (-1.18,.41):
                    self.tub(x+dx,0,z,.171,3.58,WOOD)
                    self.tub(x+dx,2.12,z,.197,.145,'dea34f')
            B(x,2.21,-.37,1.73,.28,2.05,WOOD)
            B(x,2.59,-1.21,1.57,.19,.18,OAK)
            B(x,1.48,-1.27,.82,1.31,.09,RED)
            B(x,3.39,-.37,1.61,.23,1.78,OAK)
            self.roof(x,3.48,-.36,2.16,2.4,.83,HONEY,True,False)
            self.flag(x,4.12,.02,1.27,INK)
            self.garden_rock(x+.37, -1.24,.58,.53,'979c96')
            self.bush(x+.84*side,0,-1.11,.74)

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



def build(k,distant=False):
    m=DistantKit() if distant or k=='baseFar' else Kit()
    m.far=k=='baseFar'
    m.coarse=distant or k=='baseFar'
    B,T,F=m.box,m.tub,m.flag
    if k in ('base','baseFar','City'):
        m.palace(k!='City')
    elif k=='Stronghold':
        m.stockade()
    elif k=='Village':
        m.cottage(-.14,0,.0,4.18,3.44,2.68,SLATE)
        m.blossom(1.48,0,1.69,1.48)
        m.jar(-1.73,0,-2.15,.93)
        for x,z in ((1.78,-1.6),(-2.02,-1.09),(2.01,.69)):m.bush(x,0,z,.68)
    elif k=='Infirmary':
        m.clinic()
    elif k in ('Stable','Lumber'):
        m.pastures(k=='Stable')
    elif k=='Barracks':
        m.tent(k)
    elif k=='Arsenal':
        m.workshop()
    elif k=='Beacon':
        m.beacon()
    elif k=='Rampart':
        m.bastion()
    elif k in ('Pass','Checkpoint'):
        m.gate(k=='Checkpoint')
    elif k=='Chevaux':
        m.rod((-3.29,1.21,0),(3.29,1.21,0),.265,WOOD)
        for sign in (-1,1):
            for i in range(2):
                m.rod((sign*2.7,1.28,-.06),(sign*3.31,1.17-i*.19,-.16),.101,RED)
                m.rod((sign*3.31,1.17-i*.19,-.16),(sign*3.74,.88-i*.19,-.29),.10,RED,.35)
        m.bush(-1.84,0,.9,.49)
        for x in (-2.29,0,2.29):
            for s in (-1,1):
                m.rod((x-s*.23,0,s*.92),(x+s*.23,2.35,-s*.92),.291,WOOD)
                m.rod((x+s*.23,2.35,-s*.92),(x+s*.32,2.8,-s*1.29),.284,SAND,.05)
                for j in (-.095,.095):
                    m.rod((x-.44,1.22-s*.29+j,-.38),(x+.44,1.22+s*.29+j,-.38),.135,SAND)
    elif k=='Pitfall':
        B(0,.11,0,5.59,.21,4.28,'43271e')
        for sign in (-1,1):
            for i in range(7):B((i-3)*.79,.28,sign*2.14,.782,.56,.41,'c4b196')
            for j in range(5):B(2.59*sign,.28,(j-2)*.78,.41,.56,.78,'cfc1a7')
            for z in (-1.32,1.86):m.bush(2.54*sign,0,z,.85)
        for j in range(2):
            for i in range(5):
                x,z=(i-2)*.88,-1.46+j*.88
                T(x,.18,z,.18,.36,WOOD)
                T(x,.53,z,.18,.66+.25*((i+j)%2),SAND,.04)
        for i in range(10):
            for j in range(5):
                B((i-4.5)*.505,.91+.047*((i+j)%2),.28+j*.431,.49,.19,.431,
                  ('f4b448','f5bf59','ffcf6a')[(i+j)%3])
        for side in (-1,1):B(side*2.1,.75,1.21,.31,.26,2.51,WOOD)
    elif k=='Granary':
        m.granary()
    elif k=='Farm':
        m.mill()
    elif k=='Market':
        m.awning(-.32,0,.18,4.68,3.15,'f15a3a')
        for x in (-1.95,1.39):
            for z in (-.86,1.16):B(x,.48,z,.24,.96,.29,WOOD)
        B(-.28,.92,0,4.24,.24,2.53,OAK)
        for x in (-2.31,1.66):B(x,1.26,-1.03,.139,2.41,.17,WOOD)
        B(-.26,.61,-1.01,4,.29,.21,WOOD)
        B(-.28,.49,.93,3.44,.91,.47,WOOD)
        for x,c in ((-1.32,'f06959'),(.75,'fdab29')):
            B(x,1.15,-.51,1.58,.29,1.1,'ae5e24')
            for i in range(6):m.ball(x+(i%3-1)*.42,1.38+.29*(i==4),-.74+(i//3)*.39,.272,c)
        B(-1.14,.6,-1.25,.85,.91,.12,'d54122')
        m.basket(1.93,0,-1.36,.54,'65a245')
        m.bush(-2.17,0,-.79,.53)
        m.rod((1.33,2.98,1.43),(2.47,2.98,1.43),.117,WOOD)
        T(2.24,1.09,1.42,.055,1.92,RED)
        m.drum(2.24,2.23,1.42,.49,GOLD)
        m.ring(2.24,2.23,1.28,.463,.061,HONEY)
        B(2.24,2.23,1.217,.238,.238,.04,WOOD)
        T(2.24,.93,1.42,.106,.61,RED,.56)
    elif k=='Bazaar':
        B(0,1.24,.42,4.03,2.48,3.11,RED)
        B(0,.18,.42,4.21,.36,3.35,STONE)
        m.doors(0,.11,-1.22,1.69,1.96,WOOD)
        m.roof(0,2.48,.42,4.95,3.81,1.16,SLATE,True,False)
        for j in range(2):B(0,.095+j*.16,-2.06+.36*j,1.91,.18,.73,STONE)
        m.eaves(0,3.04,.24,3.51,.86,2.31,SLATE,True,False)
        for side in (-1,1):
            start=len(m.p)
            m.awning(0,0,0,2.21,1.91,CORAL,False)
            m.group(start,side*1.79,0,-2.06,.76)
            m.ball(side*2.62,2.3,-1.47,.235,RED)
            m.basket(side*1.86,0,-2.23,.52,HONEY)
            m.jar(side*1.26,0,-1.84,.74)
    elif k=='Hamlet':
        m.hamlet()
    elif k in ('Ferry','Harbor','Pirates'):
        m.dock(k)
    elif k in ('Mine','Mountain','Ruins'):
        m.mountain_site(k)
    elif k in ('Bandits','Remnants'):
        m.camp(k=='Remnants')
    elif k=='Refugees':
        m.cart()
    elif k=='Uprising':
        m.grain_camp()
    elif k=='Nomads':
        m.tent(k)
        m.horse(2.35,-1.74,.86,-14,True)
        T(.79,0,-2.31,.109,1.13,WOOD)
        T(.79,.89,-2.31,.126,.1,HONEY)
        m.link((.79,.86,-2.31),(1.04,1.32,-2.06),.042,WOOD)
        F(1.84,0,.22,4.02,RED)
        m.bush(-2.19,0,-1.56,.61)
    elif k=='Revolt':
        m.tent(k)
        for i in range(3):
            m.shield(-2.76+.884*i,-1.99-.263*i,'b73729')
        m.spears(2.14,-1.72,2,.91)
        F(0,3.57,0,1.43,RED)
        m.bush(2.39,0,.63,.55)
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


def contact_tint(v,f):
    """Bake diffuse skylight occlusion. No runtime lights or extra triangles."""
    xyz=v['p']
    p=(xyz-(xyz.max(0)+xyz.min(0))*.5)/np.ptp(xyz,axis=0).max()
    a,b,c=p[f.T]
    cloud=np.vstack([p,(a+b+c)/3,(a+b)*.5,(a+c)*.5,(b+c)*.5])
    # Wide roof planes also cover the area between their sparsely spaced vertices.
    edges=np.maximum.reduce([np.sum(d*d,axis=1) for d in (a-b,b-c,c-a)])
    for div in (4,9,17):
        mask=edges>(div/80)**2
        if not mask.any():continue
        wide=np.array([(a[mask]*i+b[mask]*j+c[mask]*(div-i-j))/div
                       for i in range(div) for j in range(div-i)])
        cloud=np.concatenate([cloud,wide.reshape(-1,3)])
    lights=np.zeros(len(p))
    shade=np.zeros(len(p))
    normals=v['n']
    for i in range(16):
        az=math.tau*(i+.5*(i//8))/8
        alt=.26 if i<8 else .99
        x,y,z=math.cos(az),math.sin(alt),math.sin(az)
        d=math.cos(alt)
        basis=np.array([(-z,0,x),(-x*y,d,-z*y),(x*d,y,z*d)],np.float32)
        u,r,height=np.einsum('ij,kj->ik',basis,cloud)
        # Orthographic shadow maps in normalized model coordinates.
        index=(u*76+72).astype(int)*144+(r*76+72).astype(int)
        depth=np.full(144*144,-1,np.float32)
        np.maximum.at(depth,index,height)
        weight=np.maximum(0,np.einsum('ij,j->i',normals,basis[2])+.16)
        lights+=weight
        gap=depth[index[:len(p)]]-height[:len(p)]
        shade+=weight*np.clip((gap-.011)*42,0,1)
    near_ground=np.clip(1-(p[:,1]-p[:,1].min())*6,0,1)
    amount=.31*shade/np.maximum(lights,1)+.125*near_ground
    v['c'][:,:3]=np.rint(v['c'][:,:3]*(1-amount[:,None]*[.87,1,.93]))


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
        contact_tint(v,f)
        models[k]=(v,f)
        if k!='baseFar':
            low,faces=build(k,True).bake(lo,hi)
            assert np.isfinite(low['n']).all() and faces.max()<len(low),k
            contact_tint(low,faces)
            distant[k+'Low']=(low,faces)
    write('Distant',distant)
    write('base',{'base':models.pop('base')})
    write('Village',models)


if __name__=='__main__':
    bake_all()
