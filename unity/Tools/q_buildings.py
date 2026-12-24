"""Generate Wanli Shanhe buildings. Run after the Blender export, or via q_world.py.
Front is -Z. Keep source ground footprints for picking, paving, placement and wall joins.
"""
import math
import gzip
import struct
import numpy as np
from q_world import Shape, ROOT, read, write

GOLD, WOOD, LEAF = 'ffd269', '9b4c2b', '86ac3d'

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


# Broad blocks of vermilion, ink and porcelain separate the tiers at map scale.
INK, NIGHT, SLATE, RAIN = '242139', '2a3554', '435c7c', '6486a6'
JADE, MINT, MOSS, BUD = '159983', '54d5ac', '558c43', 'accd42'
PLUM, CEDAR, CHESTNUT, OCHRE = '511f35', '612938', 'a34b2d', 'e68b3b'
RUBY, VERMILION, CORAL = 'de1e36', 'ec4026', 'ff6851'
BRASS, GILT, CREAM, IVORY = 'ed8922', 'ffca42', 'ffdf99', 'fff5df'
ASH, GRANITE, CHALK = '535374', '85859d', 'ccc7c8'
BLUE, LAKE, SEA = '2463d3', '42b4d5', '1e7897'


def tone(colour, factor):
    return bytes(min(255, round(c * factor)) for c in bytes.fromhex(colour)).hex()


class House(Kit):
    """Local coordinates for an individual model. Y is up and the entry faces -Z."""

    def __init__(self, coarse):
        super().__init__()
        self.coarse = coarse

    def move(self, start, x=0, y=0, z=0, angle=0, scale=1):
        cs, sn = math.cos(angle), math.sin(angle)
        transform = np.array([[cs, 0, sn], [0, 1, 0], [-sn, 0, cs]])
        self.p[start:] = ((np.asarray(self.p[start:]) * scale) @ transform + (x, y, z)).tolist()

    def band(self, a, b, r, c, tip=1, sides=8):
        # Short end bevels keep the flat ends of long logs and poles.
        v = np.subtract(b, a)
        length = np.linalg.norm(v)
        y = v / length
        x = np.cross(y, [0, 0, 1] if abs(y[2]) < .9 else [1, 0, 0])
        x /= np.linalg.norm(x)
        edge = min(.19, r*.21/length)
        profile = [(0, 1), (1, tip)] if self.coarse else [
            (0, .82), (edge, 1), (1-edge, tip), (1, .82*tip)]
        start = len(self.p)
        self.lathe((0,0,0), (r, length, r), c, profile, 5 if self.coarse else sides)
        self.p[start:] = (np.asarray(self.p[start:]) @ np.array([x,y,np.cross(x,y)]) + a).tolist()

    def ribbon(self, rows, colour, flipped=False):
        # Consecutive closed cross-sections. Keep end fans centred to allow
        # flat-bottomed tile profiles and preserve rounded edge normals.
        base = len(self.p)
        n = len(rows[0])
        for row in rows:
            self.p.extend([list(p) for p in row])
        first = len(self.f)
        for j in range(len(rows)-1):
            a = base + j*n
            for i in range(n):
                u, v = a+i, a+(i+1)%n
                self.f.extend(((u,v,u+n),(v,v+n,u+n)))
        for side, row in ((0, rows[0]),(len(rows)-1, rows[-1])):
            a = base + side*n
            mid = len(self.p)
            self.p.append(np.mean(row,axis=0).tolist())
            for i in range(n):
                u, v = a+i, a+(i+1)%n
                self.f.append((mid,u,v) if side else (mid,v,u))
        self.c.extend([bytes.fromhex(colour)]*(len(self.p)-base))
        if flipped:
            self.f[first:] = [(a,c,b) for a,b,c in self.f[first:]]

    def lantern(self,x,y,z,r):
        """Red silk with brass collars and a short tassel, centred at y."""
        profile = [(-1,.58),(-.41,1),(.42,1),(1,.58)] if self.coarse else [
            (-1,.503),(-.801,.824),(-.44,.978),(0,1.03),(.44,.978),(.801,.824),(1,.503)]
        self.lathe((x,y,z),(r,1.14*r,r),'f62914',profile,12)
        self.tub(x,y+r,z,r*.56,r*.356,GILT)
        if not self.coarse:
            self.tub(x,y-1.301*r,z,r*.552,r*.266,BRASS)
            self.tub(x,y-1.862*r,z,r*.162,r*.559,GILT,.82)
            self.tub(x,y+1.22*r,z,.102*r,1.043*r,BRASS)

    def arch(self,x,y,z,r,straight,depth,c):
        # Round-headed doors with a continuous timber arch.
        n = 6 if self.coarse else 16
        rows = []
        for a,scale in ([(-.5,1),(.5,1)] if self.coarse else
                        [(-.5,.94),(-.32,1),(.32,1),(.5,.94)]):
            w = r*scale
            line = [(x-w,y,z+a*depth),(x+w,y,z+a*depth)]
            for j in range(n+1):
                t = j*math.pi/n
                line.append((x+w*math.cos(t),y+straight+w*math.sin(t),z+a*depth))
            rows.append(line)
        self.ribbon(rows,c)

    def sprout(self, a, b, r, c):
        if self.coarse:
            self.band(a,b,r,c,.18)
            return
        # A broad leaf with an arched centre vein and a soft taper.
        direction=np.subtract(b,a)
        unit=direction/np.linalg.norm(direction)
        side=np.cross(unit,[0,1,0] if abs(unit[1])<.999 else [1,0,0])
        side/=np.linalg.norm(side)
        up=np.cross(unit,side)
        section=[(math.cos(i*math.pi/3),math.sin(i*math.pi/3)) for i in range(6)]
        rows=[]
        for t,f in ((0,.202),(.298,.9),(.57,1),(.843,.647),(1,.127)):
            pt=np.add(a,direction*t)
            pt[1]+=r*math.sin(math.pi*t)*.926
            rows.append([pt+r*f*(u*side+v*up*.628) for u,v in section])
        self.ribbon(rows,c)

    def spear_rack(self,x,z,size=1):
        a = len(self.p)
        for s in (-1,1):
            u=s*.315
            self.band((u,0,0),(u,2.82,0),.079,CHESTNUT)
            self.tub(u,1.98,0,.18,.58,RUBY,.58)
            self.tub(u,2.51,0,.132,.13,BRASS)
            self.lathe((u,2.59,0),(.228,.86,.179),'d6d2c6',
                       [(0,.43),(.25,1),(.92,.21),(1,.064)],6)
            if not self.coarse:
                self.tub(u,.03,-.13,.096,.64,CEDAR)
                self.tub(u,.03,.13,.096,.64,CEDAR)
        self.block(0,.41,0,1.15,.26,.51,OCHRE)
        self.move(a,x,0,z,scale=size)

    def war_drum(self,x,z,size=1):
        a = len(self.p)
        for u in (-.39,.39):
            for v in (-.32,.32):
                self.band((u*1.38,0,v),(u*.75,.87,v),.124,PLUM)
        self.block(0,.31,0,1.31,.17,.85,PLUM)
        self.band((0,1,-.49),(0,1,.49),.722,RUBY,sides=12)
        for s in (-1,1):
            self.band((0,1,s*.29),(0,1,s*.524),.75,CREAM,sides=12)
        self.move(a,x,0,z,.674,size)

    def block(self, x, y, z, w, h, d, colour, taper=1):
        """Cut, flat-sided masonry. Each end lining follows the same taper."""
        if self.coarse:
            start = len(self.p)
            self.box(x, y+h*.5, z, w, h, d, colour)
            for p in self.p[start:]:
                if p[1] > y+h*.5:
                    p[0], p[2] = x+(p[0]-x)*taper, z+(p[2]-z)*taper
            return
        r = min(w, h, d, .48)*.13
        rows = []
        for dy, inset in ((0,r), (r,0), (h-r,0), (h,r)):
            scale = 1 + (taper-1)*dy/h
            a, b = w*.5*scale-inset, d*.5*scale-inset
            c = min(r, a*.42, b*.42)
            rows.append([(x+u,y+dy,z+v) for u,v in (
                (-a+c,-b), (a-c,-b), (a,-b+c), (a,b-c),
                (a-c,b), (-a+c,b), (-a,b-c), (-a,-b+c))])
        self.ribbon(rows, colour, True)

    def turn(self, start, angle, x=0, y=0):
        cs, sn = math.cos(angle), math.sin(angle)
        for p in self.p[start:]:
            u, v = p[0]-x, p[1]-y
            p[0], p[1] = x+cs*u-sn*v, y+sn*u+cs*v

    def disc(self, x, y, z, r, c, d=.085):
        self.band((x,y,z-d*.5), (x,y,z+d*.5), r, c, sides=16)

    def plaque(self, x, y, z, size, colour):
        a = len(self.p)
        self.block(x,y-size*.5,z,size,size,.088,colour)
        self.turn(a,math.pi/4,x,y)

    def pennant(self, x, y, z, h, colour=RUBY, left=False):
        # Square silk standard with a split tail. The pole anchors at the ground.
        a = len(self.p)
        self.tub(0,0,0,.074,3.83,INK)
        self.tub(0,3.68,0,.127,.406,GILT,.13)
        rows = []
        for u in ([0,.52,.72,1] if self.coarse else np.linspace(0,1,13)):
            wave = .235*math.sin(6.17*u)
            hem = .14*math.sin(5*u) + .32*u*u
            rows.append([(1.68*u-(.45*max(0,(u-.72)/.28) if not v else 0),
                          3.05+.525*v+hem, wave+.037*q)
                         for v,q in ((-1,-1),(0,-1),(1,-1),(1,1),(0,1),(-1,1))])
        self.ribbon(rows,colour)
        if not self.coarse:
            for side in (-1,1):
                self.plaque(.57,3.21,.187+.06*side,.402,CREAM)
            self.block(.087,2.511,0,.102,1.084,.142,GILT)
        self.move(a,x,y,z,math.pi if left else 0,h/4)

    def canopy(self, x,y,z,w,d,h, colour, hip=.51, sweep=.22, trim=None, royal=False):
        """Slender hipped eaves. Sample all four faces on common corner lines.

        Each ring follows the upward kick at the corners. A narrow shadow
        line below the tiles separates wall and roof even on a small screen.
        """
        rows = []
        n = (5 if royal else 2) if self.coarse else (24 if royal else 8)
        t = min(w*.043,h*.21)
        slope = [0,.47,1] if self.coarse else np.linspace(0,1,15 if royal else 6)
        for u,lift,inset in ([(0,-t,.94)] if self.coarse else
                             [(0,-1.35*t,.89),(0,-.83*t,.996),(0,-.26*t,1.008)]) + [
                                 (s,0,1-.035*s) for s in slope]:
            a = w*.5*(1-u*(1-hip))*inset
            b = d*.5*(1-.947*u)*inset
            row = []
            for face in range(4):
                for j in range(n):
                    v = j*2/n-1
                    dx,dz = ((v,-1),(1,v),(-v,1),(-1,-v))[face]
                    tip = (dx*dz)**4
                    sy = h*(u*(.47+.53*u) + sweep*tip*(1-.69*u))
                    row.append((x+a*dx,y+sy+lift,z+b*dz))
            rows.append(row)
        a = len(self.p)
        self.ribbon(rows,colour,True)
        count = n*4
        for j in range(len(rows)):
            if j==0:
                shade = INK
            elif j==1 and not self.coarse:
                shade = trim or tone(colour,.58)
            else:
                shade = tone(colour,1.06-.24*(j/len(rows))**2)
            self.c[a+j*count:a+(j+1)*count] = [bytes.fromhex(shade)]*count
        self.c[-2] = bytes.fromhex(INK)
        if royal and not self.coarse:
            for s in (-1,1):
                # The ridge caps extend past the finials like the ends of a scroll.
                half = .539*w*hip
                self.disc(x+half*s,y+h+.88*t,z-.039*d,.611*t,BRASS,.137*d)
        if not self.coarse or royal:
            a = len(self.p)
            self.block(x,y+h-.081*w*.25,z,w*hip*1.087,t*1.14,d*.105,trim or NIGHT)
            for p in self.p[a:]:
                p[1] += sweep*h*.27*((p[0]-x)/(.551*w*hip))**4
        if royal and not self.coarse:
            # Follow the four hips with raised gold seams.
            for i in range(4):
                seam = []
                for row in rows[3:]:
                    u,v,q = row[n*i]
                    du,dv = ((d,-w),(d,w),(-d,w),(-d,-w))[i]
                    r = .085*t*6
                    seam.append([(u+r*du*math.cos(a)/math.hypot(w,d),
                                  v+.7*r*math.sin(a),
                                  q+r*dv*math.cos(a)/math.hypot(w,d))
                                  for a in (j*math.pi/5 for j in range(10))])
                self.ribbon(seam,trim or GILT)
        if royal:
            # Two carved, outward-facing finials, with a clean gold tip.
            for s in (-1,1):
                u = x+s*w*hip*.48
                self.band((u,y+h+.028*w,z),(u+s*.099*w,y+h+.145*w,z),
                          .041*w,BRASS,.216,12)

    def steps(self, x,z,w,h,depth,n=3):
        for i in range(n):
            self.block(x,0,z-depth*(.5+i)/n,w-.184*(n-1-i),
                       h*(n-i)/n,depth/n+.033,CHALK if i%2 else 'e9ded2')

    def panes(self, x,y,z,w,h,cols=2):
        self.block(x,y,z,w,h,.14,INK)
        if self.coarse:
            self.block(x,y+h*.11,z-.07,w*.79,h*.8,.08,CREAM)
            return
        for i in range(cols):
            u = (i-(cols-1)/2)*.88*w/cols
            self.block(x+u,y+h*.145,z-.069,w*.686/cols,h*.71,.068,CREAM)
        self.block(x,y+h*.613,z-.105,w*.95,h*.087,.059,CEDAR)

    def portal(self, x,y,z,r,opening=False):
        a = len(self.p)
        self.arch(0,0,0,1.17,.875,.299,IVORY)
        self.arch(0,0,-.108,1,.869,.262,INK)
        if not opening:
            self.arch(0,.001,-.236,.851,.842,.203,PLUM)
            self.arch(0,.003,-.329,.794,.852,.125,VERMILION)
            self.block(0,0,-.401,.054,1.593,.061,PLUM)
            if not self.coarse:
                for s in (-1,1):
                    self.disc(.231*s,.799,-.446,.093,GILT)
                    self.ring(.231*s,.738,-.511,.135,.037,BRASS)
        self.move(a,x,y,z,scale=r)

    def tower(self, x,z,scale, royal=False):
        a = len(self.p)
        B = self.block
        B(0,0,0,3.08,.31,2.68,INK)
        B(0,.212,0,2.89,1.266,2.389,VERMILION if royal else IVORY)
        B(0,1.327,0,3.26,.276,2.762,PLUM)
        if not self.coarse:
            for s in (-1,1):
                for t in (-1,1):
                    self.band((1.329*s,.085,1.117*t),(1.329*s,1.426,1.117*t),
                              .139,PLUM if royal else VERMILION,sides=12)
                k = len(self.p)
                self.panes(0,.367,-1.422,1.323,.808,3)
                self.move(k,angle=s*math.pi/2)
                k = len(self.p)
                self.panes(0,.376,-1.204,1.825,.824,4 if royal else 3)
                self.move(k,angle=math.pi if s>0 else 0)
        else:
            self.panes(0,.337,-1.191,1.88,.864,2)
        cap = 'f6a11d' if royal else SLATE
        self.canopy(0,1.691,0,4.193,3.593,1.219,cap,hip=.51 if royal else .33,
                    sweep=.51 if royal else .41, trim=GILT if royal else NIGHT,royal=royal)
        if royal:
            for sign in (-1,1):
                self.lantern(sign*1.272,.905,-1.497,.261)
        self.move(a,x,0,z,scale=scale)

    def palace(self):
        # A walled courtyard, twin low corner keeps, one recessed great hall.
        B = self.block
        B(0,0,.203,7.496,.383,5.88,ASH)
        B(0,.284,.203,7.29,1.449,5.51,'969bae',.925)
        B(0,1.633,.203,6.973,.316,5.184,CHALK)
        B(0,1.901,.394,6.682,.125,4.534,'c59882')
        B(0,1.968,.891,4.425,.57,3.466,IVORY,.951)
        B(0,2.445,.891,4.59,.221,3.755,PLUM)
        a = len(self.p)
        self.tower(0,.96,1.379,True)
        self.move(a,y=2.574)
        B(0,0,-2.462,3.226,2.103,1.326,ASH,.946)
        B(0,2.002,-2.45,3.329,.26,1.399,CHALK)
        self.portal(0,.299,-3.116,1.012)
        self.steps(0,-3.38,2.411,.345,1.06)
        for side in (-1,1):
            x = 2.859*side
            B(x,0,-1.827,2.168,2.252,2.801,SLATE,.899)
            B(x,.222,-1.827,2.203,1.682,2.831,GRANITE,.871)
            B(x,2.118,-1.827,2.127,.221,2.768,CHALK)
            B(x,.465,-3.21,.636,1.638,.142,VERMILION)
            B(x,1.885,-3.202,.842,.116,.239,BRASS)
            if not self.coarse:
                self.plaque(x,1.163,-3.302,.351,GILT)
            a = len(self.p)
            self.tower(x,-1.829,.697)
            self.move(a,y=2.279)
            if not self.coarse:
                B(x+side*1.003,.873,-1.88,.142,.674,.279,NIGHT)
                B(side*3.323,1.946,1.098,.344,.388,3.258,IVORY)
                # Link each bastion to the curtain wall with a recessed course.
                for dz in (-.438,.797,2.032):
                    B(side*3.497,.924,dz,.153,.351,1.161,GRANITE)
                B(side*3.481,.303,.944,.249,.238,3.752,ASH)
                for j in range(3):
                    B(side*3.323,2.284,.042+j*1.169,.356,.275,.629,IVORY)
        for u in (-1,0,1):
            B(u*1.16,2.233,-2.471,.625,.341,.758,IVORY)
        if not self.coarse:
            for j in (-1,1):
                self.lantern(1.253*j,1.336,-3.351,.221)
                B(1.253*j,1.759,-3.229,.104,.119,.451,CEDAR)

    def blossom(self, x,y,z, scale, green=False):
        """An asymmetric canopy, big enough to read when windows disappear."""
        a = len(self.p)
        self.band((.03,0,0),(-.149,1.417,.12),.209,CEDAR,.78)
        self.band((-.141,1.326,.112),(.352,2.68,.16),.165,CEDAR,.52)
        self.band((-.144,1.271,.11),(-.717,2.072,-.27),.123,CEDAR,.51)
        shades = (MOSS,'8cc540','bbd744') if green else ('da3862','ff7390','ffadc0')
        clusters = ((.158,2.885,.112,1.036,1),(-.571,2.394,-.127,.79,0),
                    (.731,2.613,-.17,.704,1),(-.217,3.234,.14,.828,2))
        for u,v,t,r,k in clusters:
            self.puff((u,v,t),(r,r*.74,r*.907),shades[k],10,.781)
        if not self.coarse:
            self.puff((.092,2.486,-.69),(.749,.539,.636),shades[1],10)
            self.puff((.504,3.047,-.411),(.586,.427,.512),shades[2],9)
        self.move(a,x,y,z,scale=scale)

    def gable(self, x,z,w,d,h, colour=NIGHT, wing=False):
        # Jiangnan white gables face the street. A dark continuous ridge runs
        # towards the rear, perpendicular to the larger hipped civic roofs.
        a = len(self.p)
        B = self.block
        B(0,0,0,3,.295,3.206,ASH)
        B(0,.196,0,2.917,2.128,3.143,IVORY)
        cap = ((-1.462,2.254),(1.462,2.254),(.073,3.594),(-.073,3.594))
        self.ribbon([[(u,v,t) for u,v in cap] for t in (-1.572,1.572)],IVORY)
        B(0,.287,0,2.949,.158,3.181,CEDAR)
        for s in (-1,1):
            # Each wave is one continuous fold, a bevel and a coloured fascia.
            rows = []
            for i in range(3 if self.coarse else 9):
                q = i/(2 if self.coarse else 8)
                t = (q-.5)*3.812
                y = .164*(q*2-1)**4
                rows.append([(s*u,v+y,t) for u,v in
                             ((-.078,3.434),(.855,2.535),(1.801,1.984),
                              (1.889,2.243),(1.007,2.804),(.032,3.789))])
            self.ribbon(rows,colour,s<0)
            B(0,3.58,s*1.844,.295,.446,.297,INK)
            if not self.coarse:
                B(s*1.307,.24,-1.567,.129,2.028,.127,CEDAR)
                self.disc(0,2.785,s*1.57,.286,SLATE)
                k=len(self.p)
                self.panes(0,.902,-1.449,1.814,.982,3)
                self.move(k,angle=math.pi*.5*s)
        if not self.coarse:
            k = len(self.p)
            self.panes(0,.853,-1.568,1.415,.942,2)
            self.move(k,angle=math.pi)
        if wing:
            self.panes(0,.651,-1.573,1.765,1.234,3)
        else:
            B(0,.239,-1.568,1.212,1.861,.181,PLUM)
            B(0,.25,-1.661,.917,1.751,.093,CHESTNUT)
            if not self.coarse:
                self.plaque(0,1.347,-1.754,.412,RUBY)
                self.disc(.313,.928,-1.779,.061,GILT)
                self.lantern(-.894,1.628,-1.855,.256)
            B(0,2.029,-1.763,2.307,.156,.834,SLATE)
            self.steps(0,-1.599,1.661,.248,.734,2)
        self.move(a,x,0,z,scale=(w/3.8,h/4.03,d/3.81))

    def cottage(self):
        self.gable(-1.167,.227,3.966,3.747,4.274)
        self.gable(1.183,-.888,2.479,2.412,2.586,SLATE,True)
        self.blossom(2.543,0,.789,1.159)
        self.puff((-2.342,.258,-1.584),(.622,.482,.614),MOSS,10)
        self.puff((-1.984,.233,-1.798),(.383,.404,.474),BUD)

    def medicine(self, x,y,z,scale):
        # Pinched waist and an angled stopper in silhouette, red silk knot
        # visible above the porch from every side.
        a = len(self.p)
        profile = [(0,.791),(.277,1),(.623,.966),(1,.506)] if self.coarse else [
            (0,.73),(.062,.84),(.224,.961),(.428,1),(.644,.962),
            (.793,.854),(.931,.621),(1,.485)]
        self.lathe((0,0,0),(2.152,2.753,1.966),'ffcb4b',profile,24)
        self.lathe((0,2.572,0),(1.303,2.175,1.237),'ffad24',
                   [(0,.639),(.464,1),(.765,.807),(1,.321)] if self.coarse else
                   [(0,.587),(.161,.836),(.368,1),(.555,.978),(.736,.822),
                    (.902,.493),(1,.35)],24)
        self.tub(0,2.467,0,1.297,.311,RUBY,.973)
        self.tub(0,4.633,0,.554,.341,CEDAR,1.157)
        self.tub(0,4.927,0,.439,.391,'d8843a',1.123)
        self.band((.033,5.168,0),(-.236,5.822,.052),.121,MOSS,.612)
        for s in (-1,1):
            self.sprout((-.037,5.27,0),(s*1.316,5.503-.176*s,.083),.463,
                        MOSS if s==1 else BUD)
        self.ball(.68,2.682,-1.156,.318,RUBY)
        for j in (0,1):
            self.band((.659,2.692,-1.154),(1.81+j*.264,2.041+j*.498,-1.238),
                      .153,RUBY,1.317)
        self.move(a,x,y,z,scale=scale)

    def shop(self):
        self.tub(0,0,.189,2.319,.412,JADE)
        self.medicine(0,.294,.189,1)
        self.canopy(0,1.963,-1.758,3.64,2.051,.742,JADE,.46,.522,MINT)
        self.arch(0,.132,-1.801,.973,.762,.61,PLUM)
        self.arch(0,.21,-2.112,.734,.584,.195,'229885')
        if not self.coarse:
            self.disc(0,.993,-2.232,.28,GILT)
            self.block(0,.203,-2.249,.053,1.297,.066,NIGHT)
        self.steps(0,-2.022,1.932,.288,1.075,2)
        for s in (-1,1):
            self.tub(1.218*s,0,-2.076,.143,2.054,CEDAR)
            self.tub(1.686*s,0,-1.572,.574,.773,'429896',1.079)
            for j in (-1,0,1):
                self.sprout((s*1.686,.642,-1.543),(s*1.935+j*.602,1.811-.429*abs(j),-1.711),
                            .257,MOSS if not j else BUD)

    def field_tent(self,x,z,scale,colour,open_front=True):
        """A pitched field tent, sagging between two ridge poles."""
        a = len(self.p)
        for sign in (-1,1):
            cross = [(0,3.731),(.645,2.154),(1.868,.45),(2.07,.052),(2.242,.136),
                     (2.058,.556),(1.998,.639),(.805,2.237),(.086,3.86)]
            rows = []
            for q in np.linspace(-1,1,3 if self.coarse else 13):
                rows.append([(sign*u,v*(.866+.134*q*q),q*2.031) for u,v in cross])
            k = len(self.p)
            self.ribbon(rows,colour,sign<0)
            for j in range(len(rows)):
                for t in (4,5):
                    self.c[k+j*9+t] = bytes.fromhex(CREAM)
        for back in (-1,1):
            section = [(-2.101,0),(2.101,0),(.694,2.217),(.033,3.816),
                       (-.033,3.816),(-.694,2.217)]
            self.ribbon([[(u,v,back*1.92+t) for u,v in section] for t in (-.101,.101)],
                        INK if open_front and back==-1 else colour)
            if not self.coarse:
                self.band((0,2.818,back*1.939),(0,4.228,back*1.939),.099,PLUM)
                self.ball(0,4.235,back*1.939,.121,GILT)
        if open_front:
            for s in (-1,1):
                canvas = [(1.147,0),(2.037,0),(.715,2.23),(.038,3.771),(.038,2.247),(1.229,.728)]
                self.ribbon([[(s*u,v,t) for u,v in canvas] for t in (-2.169,-2.013)],
                            colour,s<0)
                self.band((s*1.238,.767,-2.16),(s*.034,2.734,-2.149),.111,IVORY,.91)
                self.band((s*1.217,.755,-2.135),(s*1.654,.013,-2.152),.131,IVORY,1.213)
                self.tub(s*1.273,.627,-2.16,.182,.218,BRASS)
            if not self.coarse:
                self.plaque(0,3.108,-2.189,.507,GILT)
                self.disc(0,3.108,-2.257,.114,RUBY)
        self.move(a,x,0,z,scale=scale)

    def barracks(self):
        self.field_tent(.513,.344,1,BLUE)
        self.field_tent(-1.849,.916,.676,'349ccc',False)
        self.pennant(-1.493,0,.211,5.646)
        self.war_drum(-1.652,-1.848,.959)
        self.spear_rack(2.246,-1.872,.874)

    def wheel(self, x,y,z, r, paddles=False):
        a = len(self.p)
        if self.coarse:
            self.disc(0,0,0,1,CHESTNUT,.307)
            self.disc(0,0,0,.747,CEDAR,.334)
        else:
            for i in range(4):
                u,v = math.cos(i*math.pi/4)*.931, math.sin(i*math.pi/4)*.931
                self.band((-u,-v,0),(u,v,0),.066,OCHRE)
            self.ring(0,0,-.135,.893,.099,CHESTNUT)
            self.ring(0,0,.135,.893,.099,CHESTNUT)
            if paddles:
                for j in range(12):
                    b = len(self.p)
                    self.block(0,.756,0,.127,.353,.487,'d88539')
                    self.turn(b,j*math.pi/6)
        self.disc(0,0,0,.181,BRASS,.561)
        self.disc(0,0,0,.109,CEDAR,.668)
        self.move(a,x,y,z,scale=r)

    def rice(self,x,y,z,index):
        # Short bundles with only the grains at the outer edge picked out.
        a = len(self.p)
        self.lathe((0,0,0),(.47,1,.38),'b6bd31',
                   [(0,.673),(.639,1),(.912,.468)],7)
        if self.coarse:
            self.puff((0,.85,0),(.512,.367,.43),GILT)
        else:
            for u in (-1,0,1):
                self.sprout((.15*u,.142,0),(.586*u,1.062-.28*abs(u),-.108),.16,
                            MOSS if u==-1 else BUD)
                self.puff((u*.276,1.026-.183*abs(u),.091*u),
                          (.204,.429,.235),GILT if u else 'ffe453',8)
        self.move(a,x,y,z,.473*math.sin(index),.911+.131*math.sin(2*index))

    def farm(self):
        B = self.block
        B(0,0,0,6.1,.416,4.811,CHESTNUT,.977)
        B(0,.27,0,5.98,.215,4.726,LAKE)
        # Three terraces meet a single irrigation channel.
        for i in range(3):
            z = (i-1)*1.447
            h = .593+.312*i
            x = -.977-.158*i
            B(x,.263,z,3.628-.252*i,h-.164,1.637,'b77932',.972)
            B(x,h,z,3.491-.219*i,.206,1.516,'889e2c')
            for j in range(3):
                self.rice(x+(j-1)*(.979-.059*i),h+.086,z,i*3+j)
        for z in (.461,1.568):
            self.band((1.078,.386,z),(1.679,1.716,z),.132,CEDAR)
            self.band((2.344,.386,z),(1.679,1.716,z),.136,CEDAR)
        self.wheel(1.689,1.712,.989,1.308,True)
        if not self.coarse:
            for i in (0,1):
                B(2.083-.737*i,.478,-1.774+.614*i,.97,.023,.098,'b8fcf5')

    def parasol(self, x,z,h,r,colour):
        # A single oil-paper umbrella with radial folds and a scalloped hem.
        self.tub(x,0,z,r*.071,h,CEDAR)
        n = 10 if self.coarse else 40
        rows = []
        for t,v in ([(.058,-.043),(1,-.388),(1,-.329),(.659,-.147),(.057,0)] if self.coarse else
                    [(.058,-.05),(.97,-.388),(1,-.379),(1,-.337),(.887,-.268),
                     (.659,-.147),(.282,-.064),(.044,.019)]):
            row = []
            for i in range(n):
                angle = math.tau*i/n
                crease = (1-math.cos(angle*10))*.5
                rim = r*t*(1-.038*crease)
                row.append((x+rim*math.cos(angle),h+r*(v+.041*t*crease),z+rim*math.sin(angle)))
            rows.append(row)
        a = len(self.p)
        self.ribbon(rows,colour,True)
        self.c[a:a+n] = [bytes.fromhex(PLUM)]*n
        if not self.coarse:
            self.c[a+n:a+3*n] = [bytes.fromhex(CREAM)]*(2*n)
            for i in range(a+3*n,len(self.p)-2,4):
                self.c[i] = bytes.fromhex(tone(colour,.801))
        self.tub(x,h-.071,z,r*.117,r*.176,BRASS,.542)

    def basket(self,x,z,c,y=0,r=.591):
        a = len(self.p)
        self.tub(0,0,0,.764,.842,OCHRE,1.25)
        self.tub(0,.672,0,1,.21,CREAM)
        if self.coarse:
            self.puff((0,.873,0),(.914,.576,.842),c)
        else:
            for i in range(4):
                t = math.tau*i/4+.392
                self.ball(.496*math.cos(t),.97,.496*math.sin(t),.418,c)
            self.ball(0,1.366,0,.416,c)
            self.sprout((0,1.712,0),(.614,1.996,.14),.241,MOSS)
        self.move(a,x,y,z,scale=r)

    def market(self):
        self.parasol(-.306,.147,4.017,2.471,'f83338')
        self.block(-.062,0,-.542,4.217,.982,1.661,PLUM,.932)
        self.block(-.062,.836,-.542,4.461,.277,1.868,OCHRE)
        for i,c in enumerate((BUD,'ff9423',RUBY)):
            self.basket((i-1)*1.336,-.876,c,1.059,.668)
        self.block(-.062,.211,-1.383,3.831,.647,.097,JADE)
        if not self.coarse:
            for i in (-1,0,1):
                self.plaque(-.062+i*1.223,.549,-1.467,.347,IVORY)
        self.basket(2.108,-1.426,GILT,r=.527)
        self.lantern(1.49,2.49,-.688,.301)
        if not self.coarse:
            self.tub(1.49,2.757,-.688,.043,.516,CEDAR)
        self.basket(-1.561,.872,'e63835',r=.741)

    def fire(self,x,y,z,r):
        # S-shaped tongues of flame are geometry, so remain legible from the rear.
        for i in (0,-1,1):
            rows = []
            n = 5 if self.coarse else 11
            for u,v in [(0,.42),(.317,1),(.695,.582),(1,.037)]:
                spread = .718 if not i else .432
                dx = i*(.395+.439*u) + .217*math.sin(u*6.2+1.485)
                dy = u*(2.506-.757*abs(i))
                rows.append([(x+r*(dx+spread*v*math.cos(j*math.tau/n)),y+r*dy,
                              z+r*(i*.198+spread*v*math.sin(j*math.tau/n))) for j in range(n)])
            a = len(self.p)
            self.ribbon(rows,VERMILION,True)
            self.c[a:a+2*n] = [bytes.fromhex('ffe832' if i==0 else BRASS)]*(2*n)

    def workshop(self):
        B = self.block
        B(-.092,0,0,5.146,.418,4.308,ASH)
        # A kiln that steps into an off-centre blackened chimney.
        B(-.778,.298,.341,3.656,2.221,3.026,'b4492a',.817)
        B(-.778,2.252,.341,3.29,.396,2.856,INK)
        B(-1.14,2.568,.639,2.014,1.971,1.951,'9b3f30',.693)
        B(-1.14,3.692,.639,1.852,.201,1.792,ASH)
        B(-1.14,4.358,.639,1.982,.429,1.93,SLATE)
        B(-1.14,4.753,.639,1.464,.105,1.426,INK)
        self.puff((-1.14,5.086,.638),(.52,.592,.534),'a7acbd',10)
        self.puff((-.628,5.683,.667),(.701,.663,.621),'dbd5d5',11)
        self.arch(-.878,.347,-1.108,1.202,.681,.539,ASH)
        self.arch(-.878,.389,-1.389,.961,.601,.181,INK)
        self.fire(-.95,.33,-1.584,.578)
        # Projecting anvil and mallet, sharing a broad oak pedestal.
        self.tub(1.482,.308,-.759,.941,1.338,CHESTNUT,.842)
        self.tub(1.482,.45,-.759,.971,.208,INK)
        B(1.482,1.544,-.759,1.353,.732,1.172,SLATE,.676)
        B(1.482,2.117,-.759,2.312,.436,1.312,NIGHT)
        a = len(self.p)
        self.band((0,0,0),(0,2.301,0),.193,OCHRE)
        B(0,1.842,0,1.992,.941,.891,SLATE)
        for s in (-1,1):
            B(.909*s,1.811,0,.27,.997,.977,GRANITE)
        B(0,1.787,0,.312,1.082,.976,GILT)
        self.turn(a,-.678)
        self.move(a,.514,2.24,.05)
        if not self.coarse:
            for u in (0,1):
                self.ball(.354+.532*u,.65,-1.74,.294,NIGHT)
            self.ball(.579,1.11,-1.716,.294,SLATE)

    def parapet(self,x,z,w,count):
        for i in range(count):
            u = x+w*((i+.5)/count-.5)
            self.block(u,0,z,.59*w/count,.642,.497,CHALK)
            if not self.coarse:
                self.block(u,.529,z,.667*w/count,.158,.567,IVORY)

    def rampart(self):
        # Full six-unit length at both ends. Only the cross-section tapers.
        B = self.block
        B(0,0,0,6,.476,2.196,NIGHT)
        a = len(self.p)
        B(0,.347,0,6,1.929,2.178,SLATE)
        for p in self.p[a:]:
            p[2] *= 1-.106*(p[1]-.347)
        B(0,2.154,0,6,.324,2.027,GRANITE)
        B(0,2.412,0,6,.28,2.195,CHALK)
        B(0,2.65,0,6,.064,1.351,ASH)
        for s in (-1,1):
            a = len(self.p)
            self.parapet(0,s*.825,6,4)
            self.move(a,y=2.628)
            for u in (-1.47,1.47):
                B(u,.866,s*.939,.237,.834,.232,INK)
                if not self.coarse:
                    B(u-.416,1.724,s*.862,.593,.27,.198,RAIN)
                    B(u+.48,.574,s*.96,.798,.275,.177,RAIN)

    def gate(self, checkpoint=False):
        # Two padded gate towers frame the central arch. An open checkpoint
        # has a suspended portcullis and a tall pennant instead of gate leaves.
        B = self.block
        for s in (-1,1):
            x = 2.051*s
            B(x,0,0,1.923,2.54,3.035,SLATE,.891)
            B(x,0,0,2.023,.449,3.169,NIGHT)
            B(x,2.361,0,1.891,.438,3.009,CHALK)
            a = len(self.p)
            self.parapet(x,-1.207,1.927,2)
            self.move(a,y=2.755)
            B(x,.695,-1.482,.768,1.833,.172,JADE if checkpoint else RUBY)
            B(x,2.211,-1.52,.977,.154,.214,GILT)
            if not self.coarse:
                self.plaque(x,1.533,-1.586,.407,IVORY)
                self.lantern(s*1.259,2.07,-1.748,.239)
        B(0,0,0,2.918,2.917,2.727,GRANITE)
        self.portal(0,0,-1.374,1.238,checkpoint)
        a = len(self.p)
        self.portal(0,0,-1.374,1.238,checkpoint)
        self.move(a,angle=math.pi)
        B(0,2.599,0,3.157,.255,3.086,PLUM)
        if checkpoint:
            self.pennant(-1.964,2.689,.048,2.746,JADE)
            self.brazier(1.963,2.748,.058,.538)
            for s in (-1,1):
                B(.707*s,2.821,-.65,.641,.582,.528,ASH)
            B(0,2.794,.713,2.861,.514,.731,ASH)
            B(0,3.183,.713,3.174,.187,.932,CHALK)
            for i in range(-2,3):
                B(i*.424,1.476,-1.761,.172,.991,.19,CHESTNUT)
            B(0,1.677,-1.769,2.246,.203,.316,INK)
        else:
            B(0,2.703,.034,2.782,1.308,2.333,VERMILION)
            for s in (-1,1):
                a = len(self.p)
                self.panes(0,2.92,-1.178,1.965,.767,4)
                self.move(a,angle=math.pi if s>0 else 0)
            self.canopy(0,4.013,0,3.927,3.226,.941,SLATE,.635,.522,NIGHT)

    def brazier(self,x,y,z,r):
        self.tub(x,y,z,r,.372*r,INK,1.276)
        self.tub(x,y+.317*r,z,1.264*r,.188*r,BRASS)
        self.fire(x,y+.398*r,z,r)

    def lookout(self):
        # A battered octagonal shaft, cut-out gallery and open beacon bowl.
        self.lathe((0,0,0),(1.811,1,1.774),NIGHT,[(0,1),(.483,.964)],8,.774)
        self.lathe((0,.334,0),(1.66,1,1.512),SLATE,[(0,1),(2.719,.719)],8,.747)
        for i in range(4):
            a = len(self.p)
            self.block(0,1.373,-1.286,.297,.794,.264,INK)
            if not self.coarse:
                self.block(.417,.833,-1.471,.641,.246,.181,RAIN)
                self.block(-.308,2.26,-1.192,.59,.239,.18,RAIN)
            self.move(a,angle=i*math.pi/2)
        self.tub(0,2.81,0,1.269,.488,CHALK,1.385)
        self.tub(0,3.227,0,1.908,.29,PLUM)
        for i in range(6):
            a = len(self.p)
            self.tub(0,3.423,-1.344,.141,1.291,VERMILION)
            self.block(0,3.498,-1.151,1.362,.397,.251,CHESTNUT)
            self.move(a,angle=math.tau*i/6)
        self.tub(0,4.611,0,1.791,.243,CEDAR)
        self.lathe((0,4.782,0),(2.027,.687,1.996),NIGHT,[(0,1),(.838,.652),(1,.513)],8)
        self.brazier(0,5.311,0,.954)

    def stake(self, a,b,r, steel=False):
        stem = np.add(a,(.61 if steel else .49)*np.subtract(b,a))
        self.band(a,stem,r,CHESTNUT if not steel else CEDAR,.949)
        self.band(stem,b,r*1.039,CREAM if not steel else 'b4c6d8',.06)
        if not self.coarse:
            self.band(np.add(a,(.51 if steel else .37)*np.subtract(b,a)),stem,r*1.048,INK)

    def chevaux(self):
        # A shield with three forward pikes, lashed to a dark trestle.
        B = self.block
        for s in (-1,1):
            self.band((1.823*s,.104,1.187),(1.823*s,1.871,-.312),.219,PLUM)
            self.band((1.823*s,.104,-.774),(1.823*s,1.871,.613),.219,PLUM)
        B(0,.795,0,5.787,.883,.632,CHESTNUT)
        for i in (-1,0,1):
            self.stake((2.239*i,.189,.881),(2.239*i,3.562-.419*abs(i),-.437),.316,True)
        for s in (-1,1):
            B(1.456*s,.691,0,.282,1.052,.789,GILT)
        self.plaque(0,1.231,-.999,1.702,INK)
        self.plaque(0,1.231,-1.068,1.444,RUBY)
        self.disc(0,1.231,-1.161,.436,GILT)

    def pitfall(self):
        # A camouflaged round pit. The exposed stake tips clear the terrain.
        self.lathe((0,0,0),(2.494,.735,2.197),CHESTNUT,
                   [(0,.923),(.201,1),(1,.914)],16)
        self.lathe((0,.581,0),(2.389,.271,2.069),MOSS,[(0,1),(1,.946)],16)
        self.lathe((0,.79,0),(1.823,.131,1.584),INK,[(0,1),(1,1)],16)
        for i in range(5):
            a = i*math.tau/5-.27
            u,v = math.cos(a),math.sin(a)
            self.stake((1.108*u,.865,.918*v), (1.337*u,2.164+.199*v,1.153*v),.24)
        self.stake((0,.821,0),(0,2.611,0),.279)
        for i in (-1,0,1):
            a = len(self.p)
            self.sprout((2.151,.752,0),(.998,1.335,.014),.423,MOSS if i else BUD)
            self.move(a,angle=2.99+.489*i)

    def city(self):
        # A round walled town with a tall blue drum hall in the middle.
        self.lathe((0,0,.1),(3.15,1,2.635),SLATE,[(0,1),(1.251,.942)],16)
        self.lathe((0,1.147,.1),(3.151,.254,2.688),CHALK,[(0,.961),(1,1)],16)
        for i in range(10):
            a = len(self.p)
            self.block(0,1.356,-2.387,.762,.487,.447,CHALK)
            self.move(a,z=.1,angle=(i+.5)*math.tau/10,scale=(1.159,1,1))
        self.portal(0,0,-2.318,.894)
        for j in range(2):
            a = len(self.p)
            self.tower(0,.135,1.053-.266*j)
            self.move(a,y=1.386+j*1.937)
        self.pennant(-2.515,1.257,-.559,3.132,VERMILION,True)

    def hamlet(self):
        for x,z,size,hue in ((-.535,.923,1,NIGHT),(-1.533,-.859,.709,SLATE),
                             (1.056,-.649,.815,NIGHT)):
            self.gable(x,z,2.916*size,2.583*size,3.283*size,hue,wing=z>0)
        self.blossom(1.921,0,1.147,.942,True)

    def silo(self,x,z,scale):
        a = len(self.p)
        self.tub(0,0,0,1.314,2.543,'f4b850',.933)
        for y in (.132,1.827):
            self.tub(0,y,0,1.361-.033*y,.174,CHESTNUT)
        self.lathe((0,2.204,0),(1.659,1.433,1.675),'dc7623',
                   [(0,1),(.271,.911),(1,.142)] if self.coarse else
                   [(0,.913),(.122,1),(.271,.911),(1,.142)],16)
        self.tub(0,3.543,0,.276,.328,GILT,.79)
        self.block(0,.229,-1.283,1.02,1.452,.194,CEDAR)
        self.plaque(0,1.129,-1.394,.451,CREAM)
        if not self.coarse:
            for i in range(7):
                b = len(self.p)
                self.tub(0,.198,1.27,.053,2.062,OCHRE)
                self.move(b,angle=i*math.tau/7)
        self.move(a,x,0,z,scale=scale)

    def granary(self):
        self.silo(-1.056,.396,1.233)
        self.silo(1.492,-.252,.91)
        for i in range(3):
            self.rice(-.418+i*.736,0,-1.681,i)

    def bazaar(self):
        self.parasol(-1.396,.186,3.805,1.942,'ff8d2b')
        self.parasol(1.457,.443,2.956,1.596,'147f95')
        for i in (-1,1):
            self.block(i*1.233,0,-.927,2.432,.973,1.521,CHESTNUT)
            self.block(i*1.233,.893,-.927,2.475,.232,1.606,CREAM)
            for j in (-1,1):
                self.basket(i*1.213+j*.569,-.964, RUBY if i==j else BUD,1.112,.549)
        self.lantern(-2.336,2.678,-.904,.283)

    def fence(self,x,z,n,scale=1):
        a = len(self.p)
        for j in range(n):
            self.block((j-(n-1)*.5)*.91,0,0,.295,1.343,.327,CHESTNUT)
        for y in (.209,.876):
            self.block(0,y,-.173,.909*n,.274,.268,OCHRE)
        self.move(a,x,0,z,scale=scale)

    def pony(self, x,y,z,scale):
        a = len(self.p)
        self.puff((0,1.118,.413),(.571,1.051,.724),CHESTNUT,12)
        self.puff((0,1.69,-.345),(.803,.951,.828),'c75a2c',12,.818)
        self.puff((0,1.116,-1.029),(.752,.506,.556),CREAM,10,.796)
        self.puff((0,2.38,-.763),(.538,.327,.42),CEDAR,11)
        self.puff((0,1.989,.214),(.442,.824,.631),PLUM,9)
        for s in (-1,1):
            self.ball(.391*s,1.813,-1.015,.117,INK)
            self.ball(.254*s,1.203,-1.532,.079,CEDAR)
            self.band((s*.479,2.139,-.364),(s*.648,2.987,-.24),.222,CHESTNUT,.199)
            if not self.coarse:
                self.band((s*.639,.975,-.949),(s*.831,1.655,-.368),.069,RUBY)
        self.move(a,x,y,z,.203,scale)

    def stable(self):
        for s in (-1,1):
            self.block(1.637*s,0,.377,.258,2.663,2.104,CHESTNUT)
        self.block(0,0,1.372,3.531,2.624,.238,OCHRE)
        self.canopy(0,2.693,.454,4.373,2.65,1.077,'da8134',.773,.213,PLUM)
        self.pony(-.311,.091,-.958,1.077)
        self.fence(-.502,-2.012,4,.818)
        self.tub(1.645,0,-1.425,.676,.904,'b97238',1.17)
        for i in (-1,0,1):
            self.sprout((1.588,.561,-1.43),(1.634+i*.763,2.053-.372*abs(i),-1.633),
                        .319,BUD if not i else MOSS)

    def pine_tree(self,x,z,r):
        self.tub(x,0,z,.22*r,2.48*r,CEDAR)
        for i,c in enumerate(('106459','15876a','66ae54')):
            w = (1.439-.198*i)*r
            self.lathe((x,(.614+i*.932)*r,z),(w,r*1.892,w),c,
                       [(0,1),(.558,.622),(1,.066)] if self.coarse else
                       [(0,.776),(.13,1),(.558,.622),(1,.066)],9)

    def logging(self):
        self.pine_tree(-1.156,.371,1.105)
        self.pine_tree(.763,1.081,.736)
        for j in range(3):
            x,y = (j-1)*.855,.576+.941*(j==1)
            self.band((x,y,-1.91),(x+.929,y,.086),.553,CHESTNUT)
            self.disc(x,y,-1.921,.409,CREAM,.104)
        self.tub(2.216,0,-.21,.923,.952,CHESTNUT,.82)
        self.tub(2.216,.911,-.21,.716,.059,CREAM)
        a = len(self.p)
        self.block(0,0,0,.204,2.37,.234,CEDAR)
        self.block(-.277,.035,0,1.201,.704,.333,SLATE,.711)
        self.block(-.698,.003,0,.422,.737,.353,CHALK,.754)
        self.turn(a,-.365)
        self.move(a,2.34,.686,-.175)

    def crag(self, x,z, r,h,c):
        profile = [(0,1),(.691,.839),(1,.563)] if self.coarse else [
            (0,.933),(.225,1),(.751,.835),(.953,.669),(1,.535)]
        self.lathe((x,0,z),(r,h,r*.848),c,profile,7,.675)

    def pass_fence(self,x,z,n,h):
        for i in range(n):
            u=x+(i-(n-1)*.5)*.442
            self.stake((u,0,z),(u,h*(1.14 if i%2 else 1),z),.222)
        self.block(x,.397*h,z-.191,n*.454,.211,.187,PLUM)

    def rocky_site(self, fort):
        self.crag(.212,.675,2.141,3.732 if fort else 3.424,SLATE)
        self.crag(-1.731,.342,1.101,2.421,RAIN)
        self.crag(1.799,-.137,1.118,2.144,GRANITE)
        if fort:
            a = len(self.p)
            self.tower(.261,.676,.835)
            self.move(a,y=3.497)
            self.pennant(-1.455,2.061,.242,2.436,PLUM)
            self.block(0,0,-.847,2.852,1.84,1.689,CHESTNUT,.819)
            self.portal(0,0,-1.699,.914)
            for s in (-1,1):
                self.pass_fence(1.884*s,-1.541,3,1.746)
            self.steps(0,-2.051,2.086,.353,.749)
            return
        # A large, faceted blue vein above a timber-lined mine and ore cart.
        for i in (-1,0,1):
            a = len(self.p)
            self.lathe((0,0,0),(.612,1,.565),LAKE if i else '4c85dc',
                       [(0,.773),(1.706-.47*abs(i),1),(2.36-.53*abs(i),.022)],6)
            self.turn(a,-i*.527)
            self.move(a,i*.538,2.719,.546)
        self.arch(0,0,-1.022,1.144,1.322,1.105,INK)
        for s in (-1,1):
            self.band((1.416*s,.024,-1.493),(1.165*s,2.501,-1.493),.238,CHESTNUT)
            self.block(.554*s,0,-2.094,.159,.17,2.498,ASH)
        self.block(0,2.117,-1.526,3.429,.454,.581,OCHRE)
        self.block(.302,.319,-2.421,1.806,.966,1.137,CHESTNUT,1.111)
        for u in (-.327,.917):
            self.disc(u,.348,-3.041,.321,NIGHT,.153)
            self.disc(u,.348,-3.133,.132,BRASS)
            self.puff((u,1.287,-2.413),(.47,.429,.503),LAKE,7,.743)
        self.puff((.252,1.405,-2.371),(.469,.569,.51),'578add',6,.862)

    def wharf(self, kind):
        # A reed-roofed sampan, a red-sailed merchant and a black-sailed raider.
        ferry, pirate = kind=='Ferry', kind=='Pirates'
        self.lathe((0,0,0),(3.258,.224,2.471),SEA,[(0,.818),(.68,1),(1,.981)],16,.613)
        self.lathe((0,.194,0),(3.151,.102,2.426),LAKE,[(0,1),(1,.951)],16,.621)
        for j in range(3 if ferry else 2):
            self.block(-.176,.324,1.919-.554*j,4.941,.335,.539,
                       OCHRE if j%2 else CHESTNUT)
        for u in (-2.424,2.041):
            self.tub(u,0,1.491,.212,1.089,CEDAR)
            self.tub(u,.832,1.491,.231,.162,CREAM)
        if ferry:
            self.pennant(-2.381,1.013,1.488,2.886,VERMILION)
            self.basket(1.213,1.419,BRASS,.621,.479)
        else:
            for u in (-1.637,1.029):
                self.block(u,.656,1.628,1.263,.782,.947,CHESTNUT)
                self.block(u,1.303,1.628,1.319,.204,.973,OCHRE)
        # Hull beams share the same curved keel. The bow is higher than the stern.
        for y,h,c,width in ((.292,.731,PLUM if pirate else CHESTNUT,2.427),
                            (.953,.169,GILT,2.616),(1.057,.221,NIGHT if pirate else CEDAR,2.685)):
            rows = []
            for u in np.linspace(-1,1,6 if self.coarse else 15):
                v = y+(.464+.178*u)*abs(u)**3
                rows.append([(width*u,v+h*t,-.782+.918*(1-.73*u**4)*j)
                             for t,j in ((0,-.686),(1,-1),(1,1),(0,.686))])
            self.ribbon(rows,c)
        if ferry:
            self.band((-1.277,1.28,-.778),(.606,1.28,-.778),.892,'d98c36',sides=16)
            self.band((.553,1.266,-.778),(.701,1.266,-.778),.929,CREAM)
            self.band((.682,1.269,-.778),(.741,1.269,-.778),.772,INK)
            self.band((-2.19,.347,-2.249),(-1.406,2.146,-1.31),.086,CEDAR)
            return
        if pirate:
            # A swept triangular black sail and tall forked pennant. Its
            # profile has no horizontal battens in common with the port.
            self.tub(-.964,1.212,-.706,.097,3.099,INK)
            self.pennant(-.964,3.18,-.706,2.906,VERMILION)
            rows = []
            for u in np.linspace(0,1,4 if self.coarse else 13):
                x = -.979+3.138*u
                base = 1.514+.303*u
                top = base+.118+3.327*(1-u)**1.399
                z = -.857-.442*math.sin(math.pi*u)
                rows.append([(x,base,z-.072),(x,top,z-.072),
                             (x,top,z+.072),(x,base,z+.072)])
            self.ribbon(rows,NIGHT)
            self.plaque(.012,2.501,-1.343,1.132,RUBY)
            self.plaque(.012,2.501,-1.398,.583,IVORY)
            self.band((-1.123,1.567,-.755),(2.454,1.967,-.806),.089,BRASS)
            return
        self.tub(.129,1.131,-.617,.106,3.892,PLUM)
        self.pennant(.129,4.702,-.617,1.593,BRASS)
        for i in range(3):
            a = len(self.p)
            width = 3.408-.508*i
            x,y = .27-.319*i,1.589+1.017*i
            self.block(x,y,-.782,width,.996,.199,
                       CORAL if i==1 else VERMILION,.926)
            for p in self.p[a:]:
                p[2] -= .46*(1-((p[0]-x)/(.501*width))**2)
                p[1] += .232*((p[0]-x)/(.501*width))
            self.band((x-width*.51,y+.794,-.777),(x+width*.51,y+1.257,-.777),
                      .079,CEDAR)
        self.disc(.062,3.006,-1.358,.516,CREAM,.198)

    def ruins(self):
        # Partly buried bronze bell and the remaining half of its gate.
        B = self.block
        for s in (-1,1):
            B(s*1.587,0,.381,1.536,.627,1.397,ASH,.837)
            B(s*1.587,.549,.381,.972,3.16 if s<0 else 1.09,.965,GRANITE)
        B(-.682,3.421,.381,3.491,.67,1.302,CHALK)
        self.puff((-1.145,4.096,.328),(1.195,.39,.69),MOSS,9)
        a = len(self.p)
        self.lathe((0,0,0),(1.058,2.24,1.103),'47887e',
                   [(0,1),(.291,.771),(.787,.668),(1,.243)],12)
        self.tub(0,0,0,1.127,.236,BRASS)
        self.ring(0,2.196,0,.29,.089,BRASS)
        self.turn(a,-.644)
        self.move(a,-.051,.688,-1.146)
        self.puff((-1.891,.445,-.272),(.698,.548,.723),MOSS,8)
        self.puff((-1.074,.295,-.592),(.636,.439,.697),BUD,8)

    def yurt(self):
        self.lathe((0,0,0),(2.609,1,2.609),IVORY,[(0,1),(1.98,.931)],20)
        self.lathe((0,.028,0),(2.683,.311,2.683),SEA,[(0,1),(1,.977)],20)
        self.lathe((0,1.792,0),(2.721,1,2.658),CREAM,
                   [(0,1),(.728,.707),(1.106,.327)],20)
        self.tub(0,1.715,0,2.795,.283,SEA)
        self.tub(0,2.756,0,1.017,.321,SEA,.777)
        self.tub(0,3.023,0,.561,.27,INK,.778)
        self.arch(0,.029,-2.541,.88,.879,.39,PLUM)
        self.arch(0,.051,-2.78,.635,.856,.202,VERMILION)
        for u in (-1.534,1.534):
            a = len(self.p)
            self.plaque(0,.953,-2.535,.577,SEA)
            self.move(a,angle=math.copysign(.675,u))
        self.pennant(2.13,0,-1.814,4.327,SEA)

    def fort(self):
        self.block(0,0,0,5.079,2.215,3.627,NIGHT,.793)
        self.block(0,2.107,0,4.494,.389,3.423,SLATE)
        self.portal(0,0,-1.673,1.059)
        for s in (-1,1):
            self.pass_fence(1.796*s,-1.663,3,2.646)
            self.pennant(s*1.911,2.296,.538,2.153,PLUM,s<0)
        a = len(self.p)
        self.gable(0,0,3.737,3.011,2.555,PLUM,True)
        self.move(a,y=2.441,angle=math.pi/2)
        self.brazier(0,2.263,-1.568,.435)

    def wagon(self):
        self.block(0,.696,0,3.289,.667,3.446,CHESTNUT)
        self.arch(0,1.203,0,1.598,.501,3.213,'ffde95')
        self.arch(0,1.229,-1.584,1.186,.414,.126,PLUM)
        for s in (-1,1):
            self.arch(0,1.226,.936*s,1.652,.533,.146,BRASS)
            for z in (-.853,.923):
                a = len(self.p)
                self.wheel(0,.827,0,.821)
                self.move(a,s*1.698,0,z,math.pi/2)
            self.band((s*.717,.791,-1.537),(s*.717,.223,-3.007),.107,CEDAR)
        self.basket(.217,-1.894,'e18742',r=.563)

    def encampment(self, kind):
        if kind=='Refugees':
            self.wagon()
        elif kind=='Bandits':
            self.field_tent(0,.281,1,'663755')
            self.pass_fence(-1.966,-1.707,3,2.202)
            self.pass_fence(1.967,-1.681,3,1.886)
            self.brazier(.294,0,-2.037,.432)
            self.pennant(-2.063,0,.892,4.443,INK,True)
        elif kind=='Uprising':
            self.block(0,0,0,4.233,.464,2.873,PLUM)
            for s in (-1,1):
                self.pennant(1.734*s,.387,.831,5.429-.487*s,'fa9227',s<0)
            a = len(self.p)
            self.war_drum(0,0,2.083)
            self.move(a,y=.439,angle=-.674)
            self.disc(0,2.546,-1.173,.756,VERMILION)
            for s in (-1,1):
                self.band((s*.872,3.318,.028),(1.468*s,4.139,.019),.127,CEDAR)
                self.ball(1.457*s,4.14,.019,.229,VERMILION)
        elif kind=='Revolt':
            self.field_tent(-.395,0,.839,RUBY)
            self.spear_rack(-1.728,-1.827,.941)
            self.block(1.353,0,-.749,1.876,1.639,1.537,ASH,.836)
            self.brazier(1.353,1.577,-.74,.581)
            self.pennant(1.377,0,.564,4.823,PLUM)
        elif kind=='Remnants':
            self.block(0,0,0,4.788,.356,2.891,ASH)
            self.block(-.891,.213,.233,2.804,1.613,1.147,SLATE)
            self.block(-1.652,1.731,.249,1.366,.821,1.266,GRANITE)
            a = len(self.p)
            self.pennant(0,0,0,4.041,SLATE)
            self.turn(a,-.369)
            self.move(a,-.621,.277,.386)
            self.disc(-.448,1.233,-.769,1.169,CEDAR,.308)
            self.ring(-.448,1.233,-.967,1.031,.127,BRASS)
            self.disc(-.448,1.233,-1.081,.341,IVORY)
            self.spear_rack(1.557,-.233,.739)

# Height in units of footprint width. Keep near and far on one scale.
ASPECT = {
    'base': .715, 'Village': .67, 'Farm': .53, 'Barracks': .915,
    'Market': .84, 'Arsenal': .98, 'Infirmary': 1.13, 'Pass': .63,
    'Rampart': .56, 'Pitfall': .35, 'Chevaux': .54, 'Beacon': 1.49,
    'City': .81, 'Hamlet': .63, 'Granary': .81, 'Stronghold': .91,
    'Ferry': .64, 'Harbor': .94, 'Stable': .74, 'Mine': .84,
    'Lumber': .73, 'Bandits': .79, 'Revolt': .78, 'Nomads': .67,
    'Uprising': .91, 'Remnants': .76, 'Refugees': .69, 'Pirates': .86,
    'Ruins': .78, 'Checkpoint': .74, 'Mountain': 1.04, 'Bazaar': .69,
}


# Keep the palette of 32 map identities explicit. Both LODs are generated
# by the same recipe and use the same bounds, pivot and cardinal orientation.
RECIPES = {
    'base': House.palace, 'Barracks': House.barracks, 'Village': House.cottage,
    'Farm': House.farm, 'Market': House.market, 'Infirmary': House.shop,
    'Arsenal': House.workshop, 'Rampart': House.rampart, 'Pass': House.gate,
    'Beacon': House.lookout, 'Chevaux': House.chevaux, 'Pitfall': House.pitfall,
    'City': House.city, 'Hamlet': House.hamlet, 'Granary': House.granary,
    'Bazaar': House.bazaar, 'Checkpoint': lambda m:m.gate(True), 'Stable': House.stable,
    'Mine': lambda m:m.rocky_site(False), 'Lumber': House.logging,
    'Ferry': lambda m:m.wharf('Ferry'), 'Harbor': lambda m:m.wharf('Harbor'),
    'Ruins': House.ruins, 'Mountain': lambda m:m.rocky_site(True),
    'Bandits': lambda m:m.encampment('Bandits'), 'Stronghold': House.fort,
    'Pirates': lambda m:m.wharf('Pirates'), 'Nomads': House.yurt,
    'Refugees': lambda m:m.encampment('Refugees'),
    'Uprising': lambda m:m.encampment('Uprising'), 'Revolt': lambda m:m.encampment('Revolt'),
    'Remnants': lambda m:m.encampment('Remnants'),
}


def build(k, coarse=False):
    m=House(coarse)
    RECIPES[k](m)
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
        # Heights are art direction. The original XZ rectangle and floor
        # belong to the simulation, including rotated sites and wall joins.
        ratio = ASPECT[k]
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
