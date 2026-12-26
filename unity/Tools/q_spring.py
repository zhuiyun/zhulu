"""Spring scenery and boat primitives used by q_world. Bake buildings with q_buildings."""
import math
import numpy as np
from q_world import Shape

GOLD, HONEY, RED, CORAL = 'ffbf35','eeb451','d6492c','ef6543'
TEAL, JADE, BLUE, INK = '368f88','479983','4179ac','35394b'
STONE, ROCK, MILK, SAND = 'f1dfc3','aaa292','fff5dc','f8d699'
WOOD, OAK, DARK, LEAF = '99512a','d88940','49281f','87b43a'
SLATE, PLUM = '526e85','823739'


class Kit(Shape):
    far=False

    def ball(self,x,y,z,r,c):
        self.puff((x,y,z),(r,r,r),c)

    def tub(self,x,y,z,r,h,c,top=1):
        self.lathe((x,y,z),(r,h,r),c,[(0,.9),(.09,1),(.91,top),(1,top*.92)],10)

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

    def rod(self,a,b,r,c,tip=1,n=8):
        v=np.subtract(b,a)
        length=np.linalg.norm(v)
        y=v/length
        x=np.cross(y,[0,0,1] if abs(y[2])<.9 else [1,0,0])
        x/=np.linalg.norm(x)
        start=len(self.p)
        self.lathe((0,0,0),(r,length,r),c,[(0,.91),(.11,1),(.89,tip),(1,.9*tip)],n)
        self.p[start:]=(np.asarray(self.p[start:])@np.array([x,y,np.cross(x,y)])+a).tolist()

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

    def bush(self,x,y,z,size):
        colors=('4e8d4f','78b740','a5c73d','669c4d')
        for i,(a,b,h,r) in enumerate([(-.4,0,.29,.56),(.29,0,.48,.65),(.49,-.43,.26,.40),(-.21,-.3,.64,.37)]):
            if self.coarse and i!=1:continue
            self.puff((x+a*size,y+h*size,z+b*size),(r*size,.76*r*size,r*size),colors[i],8)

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


class DistantKit(Kit):
    def box(self,x,y,z,w,h,d,c):
        start=len(self.p)
        for i in range(8):
            self.p.append([x+(.5 if i&1 else -.5)*w,y+(.5 if i&2 else -.5)*h,z+(.5 if i&4 else -.5)*d])
            self.c.append(bytes.fromhex(c))
        for a,b,d,e in ((0,2,3,1),(4,5,7,6),(0,4,6,2),(1,3,7,5),(0,1,5,4),(2,6,7,3)):
            self.f.extend(((start+a,start+b,start+d),(start+a,start+d,start+e)))

    def rod(self,a,b,r,c,tip=1,n=8):
        if r>=.08: self.link(a,b,r,c)

    def tub(self,x,y,z,r,h,c,top=1):
        self.lathe((x,y,z),(r,h,r),c,[(0,1),(1,top)],6)

    def puff(self,p,r,c,n=8,box=1):
        if max(r)>=.14: super().puff(p,r,c,5,box)
