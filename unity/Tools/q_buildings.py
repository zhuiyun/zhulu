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

# The atlas buildings use a small palette of fired clay, lacquer, limestone
# and copper. Keep the shared scenery primitives above independent of this kit.
BRASS, GILT = 'f89a20', 'ffcc44'
LACQUER, VERMILION, RUBY = '8e2427', 'cd3122', 'f43224'
CEDAR, CHESTNUT, OCHRE = '582632', '944331', 'e08334'
GLAZE, INDIGO, CELADON = '157d87', '2858a4', '2bb581'
CREAM, IVORY, BLACK = 'ffda88', 'fff0c7', '301b28'
ASH, GRANITE, CHALK = '666282', '9290a6', 'd5c9bd'
MOSS, BUD, STRAW = '45983e', 'acce2c', 'ffb219'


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

    def block(self, x, y, z, w, h, d, colour, taper=1):
        # Bottom-centred softened timber or a tapered stone shoe.
        start = len(self.p)
        self.box(x, y + h/2, z, w, h, d, colour)
        if taper != 1:
            for p in self.p[start:]:
                f = 1 + (p[1]-y)/h * (taper-1)
                p[0], p[2] = x + (p[0]-x)*f, z + (p[2]-z)*f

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

    def roof(self, x, y, z, w, d, h, colour, *, count=5, hip=.53, rise=.26,
             edge=None, thickness=.45, ends=True):
        """Continuous pitched roof with a rounded eave and a shallow upsweep."""
        gable = hip == 1
        cap = thickness*.5
        edge = edge or tone(colour,.76)

        def surface(face,t,u,lift):
            a, b = w*.5*(1-(1-hip)*t), d*.5*(1-t)
            i,j = ((a*u,-b),(a,u*b),(-a*u,b),(-a,-u*b))[face]
            curve = .096*t*t + rise*(1-t)**2
            top = .31*t + .69*t*t + curve*u**4
            return (x+i,y+h*top+cap*lift,z+j)

        for face in ([0,2] if gable else range(4)):
            side = face%2
            n = max(3,round(count*d/w*.84)) if side else count
            end = .994 if side else 1
            rows = []
            section = ((0,-.84),(0,.91),(.44,.91),(end,.91),(end,-.5),(.42,-.72))
            if not self.coarse:
                section = ((.006,-.87),(-.067,-.59),(-.083,.09),(-.054,.727),
                           (.024,.953),(.21,.877),(.46,.845),(.73,.804),
                           (end,.754),(end,-.541),(.57,-.736),(.23,-.844))
            # The keep occupies the largest close-up footprint. Sample its
            # tile crowns more finely to smooth the long front and side eaves.
            relief = (0,.826,1,.826)
            if edge == BRASS:
                relief = (0,.436,.792,.957,1,.957,.792,.436)
                if not self.coarse:
                    section = ((.006,-.87),(-.067,-.59),(-.083,.09),(-.054,.727),
                               (.024,.953),(.107,.929),(.21,.877),(.337,.859),
                               (.46,.845),(.591,.823),(.73,.804),(.863,.777),
                               (end,.754),(end,-.541),(.57,-.736),(.23,-.844))
            steps = 4 if self.coarse else len(relief)*n
            for i in range(steps+1):
                u = i*2/steps-1
                hump = 0 if self.coarse else relief[i%len(relief)]
                rows.append([surface(face, t-hump*.026*max(0,1-5*t),u,
                             v+.318*hump*max(0,1-t)) for t,v in section])
            first=len(self.p)
            self.ribbon(rows,colour)
            if not self.coarse:
                shades = (.63,.718,.88,1.053,1.09,1.01,.969,.899,.866,.67,.61,.617)
                if edge == BRASS:
                    shades = (.63,.718,.88,1.053,1.09,1.062,1.01,.987,
                              .969,.944,.899,.876,.866,.67,.61,.617)
                for i in range(len(rows)):
                    f = min(1., .87+.16*relief[i%len(relief)])
                    for j,b in enumerate(shades):
                        self.c[first+i*len(section)+j] = bytes.fromhex(tone(colour,b*f))

        half = w*hip/2
        # A single low ridge with soft end caps.
        if ends:
            start = len(self.p)
            self.band((x-half-.094,y+h+.494*cap,z),(x+half+.094,y+h+.494*cap,z),
                      1.364*cap,edge,sides=12)
            for p in self.p[start:]:
                p[1] += .104*h*((p[0]-x)/half)**2
        if gable:
            return
        for sign in (-1,1):
            for face in (0,2):
                direction = 1 if face==0 else -1
                dx, dz = direction*d, direction*sign*w*(1-hip)
                rows=[]
                # Only the main hall uses gold trim along the hips.
                profile = ((-.071,.79),(.04,1.08),(.46,.914),(.997,.91)) if self.coarse else (
                    (-.093,.327),(-.079,.846),(-.052,1.087),(.006,1.198),
                    (.166,1.107),(.394,.992),(.602,.914),(.82,.902),(.997,.931))
                for t,r in profile:
                    # Lift the gold moulding clear of both adjoining tile
                    # crowns so the colour stays solid at grazing angles.
                    xx,yy,zz = surface(face,t,sign,.536 if edge==BRASS else .232)
                    if edge==BRASS:
                        r *= 1.105
                    sides = 4 if self.coarse else (12 if edge == BRASS else 8)
                    ring=[]
                    for j in range(sides):
                        a = j*math.tau/sides
                        f = math.cos(a)*cap*r/math.hypot(dx,dz)
                        ring.append((xx+dx*f,yy+math.sin(a)*cap*r*1.045,zz+dz*f))
                    rows.append(ring)
                self.ribbon(rows,edge if edge==BRASS else tone(colour,.93))

    def handle(self, x, y, z, r=.15):
        if not self.coarse:
            self.ball(x,y+r*.87,z,.58*r,GILT)
        self.ring(x,y,z-.043,r,r*.29,BRASS)

    def twin_door(self,x,y,z,w,h,trim=True):
        self.block(x,y,z,w+.23,h+.14,.26,CEDAR)
        for s in (-1,1):
            self.block(x+s*w*.248,y,z-.119,w*.497,h,.184,VERMILION)
            self.handle(x+s*w*.15,y+h*.45,z-.248,w*.079)
            if not self.coarse and trim:
                self.block(x+s*w*.455,y+.035,z-.195,.074,h-.08,.063,LACQUER)
        if trim:
            start = len(self.p)
            self.block(x,y+h-.147,z-.107,w+.52,.227,.39,BRASS)
            for p in self.p[start:]:
                u = abs(p[0]-x)/(w*.5+.26)
                p[1] += .13*(1-u*u)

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

    def bush(self,x,z,r):
        self.puff((x,r*.51,z),(r*.826,r*.741,r*.784),MOSS,10)
        self.puff((x+.701*r,r*.41,z-.049*r),(r*.67,r*.621,r*.612),'8bc435',9)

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

    def round_window(self,x,y,z,r):
        mark = len(self.p)
        self.band((0,0,-.099),(0,0,.08),r,CEDAR,sides=12)
        self.band((0,0,-.14),(0,0,-.066),.846*r,'ffb827',sides=12)
        if not self.coarse:
            self.ring(0,0,-.11,r*.936,r*.119,CHESTNUT)
            for a in (0,math.pi*.5):
                u,v = r*.91*math.cos(a),r*.91*math.sin(a)
                self.band((-u,-v,-.162),(u,v,-.162),r*.087,CEDAR)
        self.move(mark,x,y,z)

    def palace(self):
        B = self.block
        # Low marble terrace, grand opening and an overhanging pair of roofs.
        B(0,0,.17,5.05,.768,4.034,GRANITE,.896)
        B(0,.62,.17,4.893,.26,3.992,CHALK)
        B(0,.798,.171,4.373,1.988,3.46,IVORY)
        B(0,.866,.143,4.55,.236,3.603,LACQUER)
        B(0,2.382,.153,4.875,.38,3.961,LACQUER)
        B(0,2.605,.15,5.326,.279,4.346,BRASS)
        for s in (-1,1):
            for t in (-1,1):
                x,z = 2.077*s,1.687*t+.139
                B(x,0,z,1.043,.827,1.122,CHALK,.87)
                self.tub(x,.719,z,.464,.367,BRASS,.897)
                self.tub(x,.962,z,.342,1.765,VERMILION,.86)
                if not self.coarse:
                    self.tub(x,2.221,z,.394,.299,BRASS)
                    B(x,2.406,z,1.019,.287,.816,LACQUER)
            for t in (-1,1):
                B(s*2.175,1.16,.163+t*.716,.184,1.004,1.293,CEDAR)
                B(s*2.188,1.24,.163+t*.716,.191,.796,1.032,'ffba34')
                if not self.coarse:
                    B(s*2.261,1.213,.163+t*.716,.113,.873,.118,VERMILION)
            self.lantern(s*1.986,1.949,-2.049,.397)
            # Flared cheeks at the foot of the stairs.
            self.band((s*1.353,.172,-3.105),(s*1.35,.934,-1.652),.183,CHALK)
            B(s*1.464,0,-1.994,.497,1.043,.561,CHALK,.918)
            self.ball(s*1.464,1.072,-1.994,.223,GILT)
        steps = 2 if self.coarse else 4
        for j in range(steps):
            B(0,0,-3.246+(j+.5)*1.782/steps,2.601-j*.39/steps,
              (j+1)*.814/steps,1.919/steps,CHALK)
        self.arch(0,.731,-1.578,1.21,.894,.421,CEDAR)
        self.arch(0,.744,-1.806,1.074,.827,.227,BRASS)
        self.arch(0,.759,-1.872,.977,.816,.227,VERMILION)
        B(0,.771,-1.99,.063,1.773,.041,LACQUER)
        for s in (-1,1):
            self.handle(s*.291,1.491,-2.041,.146)
        self.roof(0,2.954,.212,5.752,4.883,1.087,GLAZE,hip=.5,count=6,thickness=.494,edge=BRASS,rise=.351)
        B(0,3.307,.12,3.504,1.335,3.087,LACQUER)
        B(0,3.888,.105,3.673,.59,3.172,'ffbf38')
        for s in (-1,1):
            for t in (-1,1):
                self.tub(s*1.663,3.457,t*1.414+.079,.277,1.246,VERMILION)
        B(0,4.455,.112,4.042,.306,3.482,LACQUER)
        self.roof(0,4.794,.146,4.711,3.942,1.284,GLAZE,hip=.47,count=5,thickness=.508,edge=BRASS,rise=.386)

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

    def cottage(self, small=False):
        B = self.block
        B(0,0,.032,3.923,.518,3.589,GRANITE,.882)
        B(0,.284,.055,3.747,2.171,3.222,IVORY,.931)
        B(0,2.159,.084,4.025,.39,3.687,CHESTNUT)
        for s in (-1,1):
            for t in (-1,1):
                self.tub(s*1.675,.208,1.521*t+.082,.186,2.184,CHESTNUT,.91)
                B(s*1.699,0,1.484*t+.087,.629,.514,.658,CHALK,.793)
        self.round_window(.918,1.286,-1.53,.544)
        self.arch(-.578,.107,-1.537,.867,1.079,.383,CEDAR)
        self.arch(-.578,.115,-1.731,.697,1.023,.233,'dc702a')
        self.handle(-.228,.845,-1.913,.128)
        B(-.578,0,-1.959,1.93,.282,.756,CHALK,.86)
        self.roof(0,2.39,.104,4.661,4.035,1.272,'f5752f',count=5,hip=.62,
                  rise=.138,edge='c14a22',thickness=.552)
        if not small:
            self.bush(1.064,-1.823,.596)

    def standard(self,x,y,z,r,colour=RUBY):
        a = len(self.p)
        self.tub(0,0,0,.079,1.43,CEDAR)
        self.tub(0,1.35,0,.127,.17,BRASS)
        if not self.coarse:
            self.ball(0,1.52,0,.12,GILT)
            self.tub(0,.58,0,.10,.14,BRASS)
        rows=[]
        for u in np.linspace(0,1,5 if self.coarse else 15):
            lift = -.115*math.sin(u*math.tau-.64) -.09*u
            mid = .997+lift
            spread = .35*(1-u**3*.975)
            depth = .13*math.sin(6*u)
            rows.append([(2.12*u,mid+v*spread,depth+q*.047) for v,q in
                         ((-1,-1),(1,-1),(1,1),(-1,1))])
        self.ribbon(rows,colour)
        self.move(a,x,y,z,scale=r)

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
                self.band((u*1.38,0,v),(u*.75,.87,v),.124,LACQUER)
        self.block(0,.31,0,1.31,.17,.85,LACQUER)
        self.band((0,1,-.49),(0,1,.49),.722,RUBY,sides=12)
        for s in (-1,1):
            self.band((0,1,s*.29),(0,1,s*.524),.75,CREAM,sides=12)
        self.move(a,x,0,z,.674,size)

    def tent(self,colour,side_flag=False):
        # Plump campaign pavilion. The lower canvas flares to meet the ground.
        n = 8 if self.coarse else 24
        self.lathe((0,0,0),(2.616,1,2.065),colour,[(0,1),(.531,.962),(2.388,.824)],n,.738)
        self.lathe((0,0,0),(2.629,.227,2.073),tone(colour,.614),[(0,1),(1,.992)],n,.738)
        self.lathe((0,2.321,0),(2.614,1.519,2.197),colour,
                   [(0,1),(.282,.666),(1,.124)] if self.coarse else [
                    (-.142,.91),(-.013,1),(.107,.924),(.273,.685),(.45,.498),(.692,.312),(1,.114)],
                   n,.839)
        self.lathe((0,2.214,0),(2.689,.201,2.261),GILT,[(0,.989),(.661,1),(1,.979)],n,.837)
        self.tub(0,3.677,0,.464,.255,BRASS,.729)
        if side_flag:
            # Offset the uprising banner so its skyline never matches the barracks.
            self.tub(-2.227,0,.396,.116,3.27,CHESTNUT)
            self.standard(-2.227,3.19,.396,1.149,'e45322')
        else:
            self.standard(.01,3.794,0,.842)
        # Dark opening, ivory curtain rolls, knotted crimson bands.
        self.arch(0,0,-1.964,1.109,.844,.361,BLACK)
        for side in (-1,1):
            self.band((side*1.193,.027,-2.103),(side*1.093,.641,-2.098),.337,IVORY,.592)
            self.band((side*1.093,.594,-2.103),(side*.801,1.424,-2.093),.219,CREAM,1.572)
            self.band((side*.811,1.267,-2.112),(side*.307,1.892,-2.062),.33,IVORY,1.383)
            self.tub(side*1.11,.489,-2.11,.263,.21,RUBY)
            self.band((side*1.644,.016,-1.818),(side*1.36,2.315,-1.668),.072,GILT)

    def barracks(self):
        self.tent(INDIGO)
        self.war_drum(-1.923,-2.072,.912)
        self.spear_rack(1.956,-2.042,.832)

    def shop(self):
        # Green glazed dispensary with a single hanging gourd.
        B = self.block
        B(0,0,0,4.518,.472,3.76,GRANITE,.911)
        B(0,.268,0,4.12,2.254,3.406,IVORY,.931)
        for s in (-1,1):
            for t in (-1,1):
                self.tub(s*1.888,.237,t*1.557,.239,2.35,'863227')
                self.tub(s*1.888,.203,t*1.557,.322,.319,'f0b048')
            B(0,2.247,1.617*s,4.364,.286,.453,CHESTNUT)
        self.arch(-.53,.123,-1.682,1.019,1.177,.307,CEDAR)
        self.arch(-.53,.175,-1.822,.874,1.116,.219,'198678')
        B(-.53,.199,-1.941,.078,1.906,.051,'123f49')
        for s in (-1,1):
            self.handle(-.53+s*.194,.998,-1.969,.119)
        B(-.53,0,-1.95,2.13,.266,.761,CHALK)
        self.round_window(1.148,1.297,-1.641,.516)
        self.roof(0,2.591,0,4.941,4.152,1.286,'259b72',hip=.326,
                  rise=.282,thickness=.48,count=5)
        # A short red binding separates the two lobes of the hanging bottle.
        self.band((-1.941,2.475,-1.57),(-1.941,2.475,-2.473),.123,CHESTNUT)
        self.tub(-1.941,1.712,-2.339,.061,.801,GILT)
        self.lathe((-1.941,1.364,-2.339),(.62,.812,.62),'ffae19',
                   [(-1,.451),(-.832,.824),(-.453,1),(-.149,.849),(.103,.447),
                    (.391,.703),(.633,.712),(.886,.467),(1,.161)],14)
        self.tub(-1.941,1.363,-2.339,.404,.151,RUBY)

    def produce(self,x,z,col):
        a=len(self.p)
        self.tub(0,0,0,.525,.408,OCHRE,1.32)
        self.tub(0,.298,0,.719,.17,'f1a737')
        if not self.coarse:
            self.tub(0,.104,0,.608,.095,'e99a3a')
        for j in range(5):
            angle=math.tau*j/5
            self.ball(.381*math.cos(angle),.551,.381*math.sin(angle),.27,col)
        self.ball(-.064,.836,.016,.288,col)
        for s in (-1,1):
            self.sprout((s*.288,.722,0),(s*.69,1,.087),.123,MOSS)
        self.move(a,x,.676,z)

    def market(self, stall=False):
        # A travelling fruit cart with a curved canopy and two baskets.
        B = self.block
        for x in (-1.894,1.894):
            for z in (-.922,.946):
                self.tub(x,.115,z,.169,2.645,CHESTNUT)
        B(0,.275,0,4.162,.49,2.711,CHESTNUT,.959)
        B(0,.663,0,4.338,.244,2.845,OCHRE)
        if not stall:
            for sign in (-1,1):
                start = len(self.p)
                self.wheel(0,0,0,.812)
                self.move(start,sign*2.165,.813,.015,sign*math.pi/2)
        else:
            B(0,0,0,3.971,.41,2.634,CEDAR)
        self.band((-2.293,3.488,.231),(2.293,3.488,.231),.119,CHESTNUT)
        for s in (-1,1):
            self.band((-2.491,2.676,1.539*s),(2.491,2.676,1.539*s),.135,BRASS)
            self.band((1.902*s,2.569,-.901),(1.902*s,3.497,.207),.121,CHESTNUT)
            if not self.coarse:
                self.band((1.902*s,2.598,.918),(1.902*s,3.497,.207),.143,CHESTNUT)
        # Soft, bell-shaped hems are part of the same closed canopy.
        for j in range(5):
            rows = []
            for i in range(3 if self.coarse else 7):
                x = i/(1 if self.coarse else 3)-1
                edge = 2.437 + .208*x*x
                profile = [(-1.652,edge),(-1.629,2.86),(-.34,3.648),
                           (.36,3.688),(1.632,2.806),(1.651,edge)]
                if not self.coarse:
                    profile = [(-1.693,edge),(-1.723,2.704),(-1.592,2.932),
                               (-.679,3.523),(-.191,3.725),(.312,3.773),
                               (.749,3.596),(1.553,2.975),(1.707,2.771),(1.671,edge)]
                section = [(z,h-.183) for z,h in reversed(profile)]+profile
                row = [((j-2)*.914+.459*x,h+.062*(1-x*x),z*(
                       .928 if k<len(profile) else 1)) for k,(z,h) in enumerate(section)]
                rows.append(row)
            self.ribbon(rows,'ef4632' if j%2==0 else IVORY)
        for x,c in ((-.866,'e33020'),(.859,'ffb215')):
            a=len(self.p)
            self.produce(0,0,c)
            self.move(a,x,.153,-.911,scale=1.071)

    def wheel(self,x,y,z,r):
        if self.coarse:
            self.band((x,y,z-r*.17),(x,y,z+r*.17),r,CHESTNUT)
            self.band((x,y,z-r*.372),(x,y,z+r*.372),r*.241,BRASS)
            return
        for j in range(4):
            a=j*math.pi/4
            u,v=.848*r*math.cos(a),.848*r*math.sin(a)
            self.band((x-u,y-v,z),(x+u,y+v,z),r*.099,CHESTNUT,sides=7)
        # Blocks of the felloe with rounded outside edges and separate spokes.
        for j in range(10):
            rows=[]
            for t in (0,.111,.5,.889,1):
                a=(j+t*.995)*math.tau/10
                section=[(.753,-.21),(.958,-.21),(1,-.168),(1,.168),(.958,.21),
                         (.753,.21),(.72,.169),(.72,-.169)]
                rows.append([(x+r*u*math.cos(a),y+r*u*math.sin(a),z+r*v) for u,v in section])
            self.ribbon(rows,OCHRE if j%3 else 'be682e',True)
        self.band((x,y,z-.339*r),(x,y,z+.32*r),.25*r,CEDAR)
        self.band((x,y,z-.441*r),(x,y,z-.321*r),.194*r,BRASS)

    def lumber(self,x,z,n=3):
        for i in range(n):
            u,v=x+(i%2)*.605+(i//2%2)*.302,.296+.51*(i//2)
            self.band((u,v,z),(u,v,z+1.865),.301,CHESTNUT)
            self.band((u,v,z-.067),(u,v,z+.024),.248,'f1af59')

    def workshop(self):
        B = self.block
        B(-.478,0,.19,4.481,.494,3.81,GRANITE,.891)
        B(-.573,.273,.287,3.823,2.317,2.794,CEDAR)
        for s in (-1,1):
            x = -.58+s*1.721
            for z in (-1.081,1.538):
                B(x,.328,z,.494,2.029,.482,CHESTNUT,.816)
                B(x,.23,z,.652,.518,.666,CHALK)
                B(x,2.042,z,.533,.273,.529,BRASS)
        B(-.453,2.235,.156,4.371,.336,3.617,OCHRE)
        self.roof(-.504,2.662,.179,4.865,3.966,1.252,'375883',count=5,hip=.598,
                  rise=.21,thickness=.462)
        self.wheel(-.705,1.227,-1.698,1.242)
        self.lumber(1.286,-1.613,3)
        # Pulley and sling with a single heavy stone counterweight.
        self.tub(1.797,0,.058,.303,3.949,CHESTNUT,.834)
        self.tub(1.797,3.412,.058,.349,.345,BRASS)
        self.band((1.796,2.677,.058),(3.185,4.124,.058),.16,CHESTNUT)
        self.band((1.517,3.699,.058),(3.723,4.36,.058),.239,OCHRE)
        self.band((3.583,4.302,-.297),(3.583,4.302,.396),.374,CHESTNUT)
        self.band((3.583,4.302,-.381),(3.583,4.302,-.244),.177,GILT)
        self.tub(3.583,2.43,.036,.078,1.856,CREAM)
        self.tub(3.583,2.481,.036,.142,.212,BRASS)
        self.puff((3.583,2.014,.036),(.552,.548,.532),ASH,10,.682)

    def stonework(self,x,width,n,merlons,*,z=0,scale=1):
        # Large, lightly battered courses. The end faces meet at WallStep.
        B = self.block
        a = len(self.p)
        B(0,.029,0,width-.046,2.764,1.749,'98919b')
        for row in range(3):
            if self.coarse and row == 1:
                continue
            cols = n if row != 1 else max(n-1,1)
            for j in range(cols):
                stride = width/cols
                c = ('bab4b2','cec6b9','c1bbb7')[(row+j)%3]
                B((j+.5-cols/2)*stride,row*.895,0,stride-.01,.908,
                  2.175-.163*row,c,.957 if row==0 else 1)
        B(0,2.646,0,width,.499,1.979,CHALK)
        for j in range(merlons):
            span = width/merlons
            B((j+.5-merlons/2)*span,3.094,-.091,span*.607,.841,1.474,'bbb4ae',.921)
        self.move(a,x,0,z,scale=scale)

    def rampart(self):
        self.stonework(0,6,4,3)

    def archway(self,x,z,radius):
        # A pale arched surround reads clearly even below the LOD threshold.
        a = len(self.p)
        self.arch(0,0,-.134,1.951,1.574,.827,CHALK)
        self.arch(0,0,-.426,1.493,1.452,.367,CEDAR)
        self.arch(0,0,-.557,1.355,1.385,.302,VERMILION)
        self.block(0,0,-.718,.075,2.697,.046,LACQUER)
        for sign in (-1,1):
            self.block(sign*1.748,0,-.228,.716,.741,1.015,'b7aaa3',.872)
            self.handle(sign*.358,1.224,-.764,.201)
            if not self.coarse:
                for h in (.573,1.923):
                    self.block(sign*1.125,h,-.721,.549,.134,.101,BRASS)
        self.move(a,x,0,z,scale=radius/1.36)

    def gate(self, checkpoint=False):
        B=self.block
        for sign in (-1,1):
            self.stonework(2.647*sign,2.076,2,1,scale=1)
        B(0,0,0,3.926,3.687,1.89,GRANITE)
        self.archway(0,-.996,1.344)
        B(0,3.514,0,4.21,.29,2.207,CEDAR)
        B(0,3.741,0,3.593,.737,1.845,IVORY)
        for s in (-1,1):
            B(0,3.748,s*.915,3.786,.17,.233,LACQUER)
            for u in (-1.688,0,1.688):
                B(u,3.722,s*.94,.196,.777,.214,VERMILION)
            if checkpoint:
                self.standard(s*2.834,3.37,-.596,1.191,'873443')
        B(0,4.224,0,3.846,.29,2.106,LACQUER)
        self.roof(0,4.544,0,4.626,2.664,.987,INDIGO if checkpoint else GLAZE,
                  hip=.581,rise=.29,count=5,thickness=.452)

    def lookout(self,flag=True):
        # Compact timber watch platform on a broad X-braced frame.
        B = self.block
        for s in (-1,1):
            for t in (-1,1):
                B(1.277*s,0,1.061*t,1.043,.719,1.063,CHALK,.786)
                self.band((1.272*s,.57,1.061*t),(1.084*s,2.438,.891*t),
                          .349,CHESTNUT,.872)
                self.tub(1.116*s,2.421,.933*t,.192,1.652,CHESTNUT)
                self.band((1.218*s,.657,.901*t),(-.953*s,2.346,.901*t),.162,OCHRE)
            B(0,2.32,s*1.281,3.398,.76,.216,CHESTNUT)
            B(s*1.575,2.32,0,.246,.76,2.472,CHESTNUT)
            B(0,3.029,s*1.281,3.647,.187,.317,OCHRE)
            B(s*1.645,3.029,0,.309,.187,2.737,OCHRE)
        B(0,2.152,0,3.615,.396,2.955,CEDAR)
        B(0,3.921,0,3.162,.269,2.645,CEDAR)
        self.roof(0,4.232,0,4.378,3.862,1.086,'355e87',hip=.149,count=5,
                  rise=.207,thickness=.43,ends=False)
        self.tub(0,5.388,0,.411,.239,BRASS)
        if flag:
            self.standard(0,5.534,0,.766)
        else:
            self.ball(0,5.737,0,.278,BRASS)

    def crop(self,x,z,size,angle):
        # A single golden ear above two broad leaves.
        start = len(self.p)
        self.band((0,.015,0),(.183,1.217,0),.137,MOSS,.66)
        for side in (-1,1):
            self.sprout((0,0,0),(.708*side,.934+.146*side,.169*side),
                        .204,MOSS if side<0 else BUD)
        if self.coarse:
            self.band((.112,1.071,0),(.721,1.708,0),.285,STRAW,.683)
        else:
            for i in range(3):
                u = .151+.225*i
                v = 1.213+.502*math.sin(.731*i)
                for sign in (-1,1):
                    self.puff((u,v,.132*sign),(.204,.324-.028*i,.157),
                              STRAW if sign>0 else 'ffcf29',9)
            self.ball(.853,1.739,0,.156,'ffdc42')
        self.move(start,x,.42,z,angle,size)

    def farmer(self,x,z):
        a = len(self.p)
        self.tub(0,0,0,.107,1.724,CHESTNUT)
        self.band((-.978,1.745,0),(.978,1.745,0),.142,CHESTNUT)
        self.tub(0,.962,0,.489,1.073,IVORY,.797)
        self.ball(0,2.375,0,.583,'ffc060')
        self.tub(0,1.781,0,.476,.252,RUBY)
        if not self.coarse:
            for s in (-1,1):
                self.ball(.212*s,2.293,-.524,.071,BLACK)
            self.band((.029,1.887,-.392),(.281,1.411,-.514),.121,RUBY,.697)
        self.lathe((0,2.523,0),(.873,.623,.873),'e59723',
                   [(0,.987),(.142,1),(.847,.473),(1,.237)],12)
        self.move(a,x,.382,z,.39,1.011)

    def farm(self):
        self.lathe((0,0,0),(2.822,.521,2.295),'b6692e',
                   [(0,.913),(.201,1),(.804,1),(1,.921)],24,.32)
        self.lathe((0,.341,0),(2.497,.205,1.971),'945327',[(0,.958),(1,1)],24,.329)
        self.farmer(1.776,.941)
        for j in range(2):
            for i in range(4-j):
                self.crop(-2.019+1.183*i+.133*j,(j-.5)*2.104,
                          .922+.12*((i+j*2)%3),.436*math.sin(i*3+j))

    def stake(self,a,b,r):
        v=np.subtract(b,a)
        shoulder=np.add(a,.778*v)
        self.band(a,shoulder,r,'ad5926',.982,9)
        self.band(shoulder,b,r,'edaa55',.091,9)

    def chevaux(self):
        self.band((-3,1.316,0),(3,1.316,0),.415,CHESTNUT,sides=12)
        for side in (-1,1):
            self.band((side*2.911,1.316,0),(side*3.037,1.316,0),.326,'efb766')
            x = side*1.517
            for s in (-1,1):
                u=x+s*.293
                self.stake((u,.189,s*1.274),(u,3.183,-s*1.479),.357)
                for t in (-1,1):
                    self.band((x-.703,1.264+s*.474,t*.539),
                              (x+.678,1.264-s*.474,t*.539),.186,CREAM)
            if not self.coarse:
                for d in (-1,1):
                    self.band((x+d*.649,1.728,-.521),(x+d*.649,1.728,.521),.138,CREAM)

    def pitfall(self):
        # Raised rim and partly pulled-back slats keep the spikes above terrain.
        B = self.block
        B(0,0,0,4.966,.352,4.057,'522729')
        B(0,0,1.609,5.017,1.215,.863,CHESTNUT,.95)
        for s in (-1,1):
            start = len(self.p)
            B(s*2.119,0,0,.924,1.151,4.034,'af5d28')
            for p in self.p[start:]:
                p[1] *= .715+.235*p[2]
            for j in (-1,0,1):
                self.sprout((s*2.096,1.074,1.592),
                            (s*2.18+.624*j,1.936-.434*abs(j),1.724),.222,BUD if j else MOSS)
        B(0,0,-1.872,4.842,.456,.474,OCHRE)
        for i in (-1,0,1):
            self.stake((i*1.023,.287,-1.044),(i*1.023,1.395,-1.044),.261)
        for i in (-2,-1,0,1,2):
            B(i*.922,1.169,.861,.913,.247,2.446,STRAW if i%2 else 'fdbe38')
        for z in (-.137,1.665):
            self.band((-2.293,1.428,z),(2.293,1.428,z),.084,CHESTNUT)

    def city(self):
        # Outer fortifications frame a single blue gatehouse.
        B = self.block
        B(0,0,0,5.111,2.526,4.084,GRANITE,.938)
        B(0,2.257,0,5.19,.496,4.167,CHALK)
        for side in (-1,1):
            for back in (-1,1):
                x,z = side*2.203,back*1.614
                B(x,0,z,1.508,2.847,1.489,'b9b2ae',.858)
                B(x,2.596,z,1.593,.388,1.555,CHALK)
                for s in (-1,1):
                    B(x+s*.499,2.939,z,.525,.537,1.352,'bcb6b4')
                B(x,1.45,back*2.314,.176,.618,.122,CEDAR)
        self.archway(0,-2.021,1.071)
        B(0,2.614,.096,3.603,1.296,2.963,LACQUER)
        for s in (-1,1):
            B(0,2.919,1.473*s+.096,3.109,.681,.159,CREAM)
            for u in (-.624,.624):
                B(u,2.804,s*1.557+.096,.222,.917,.157,VERMILION)
        self.roof(0,3.931,.112,4.643,3.887,1.304,INDIGO,count=6)
        self.standard(.066,5.469,.123,1.044)

    def hamlet(self):
        # Stagger the cottages to leave a clear gap between the two ridges.
        for x,z,ang,r in ((-1.606,-.227,-.208,.576),(1.433,.482,.198,.738)):
            start=len(self.p)
            self.cottage(small=True)
            self.move(start,x,0,z,ang,r)
        self.tub(-.707,0,1.432,.186,3.165,CHESTNUT)
        self.puff((-.881,3.067,1.314),(1.283,1.125,1.114),MOSS,12,.842)
        self.puff((-1.543,2.81,1.053),(.846,.849,.91),'8ebd31',10)

    def sack(self,x,y,z,r):
        self.lathe((x,y,z),(r,r*1.803,r),CREAM,
                   [(0,.692),(.14,.986),(.532,1),(.77,.563),(.852,.359),(1,.62)],9)
        self.tub(x,y+1.397*r,z,.57*r,.174*r,VERMILION)

    def roundhouse(self,nomad):
        h = 2.059 if nomad else 2.774
        wall = IVORY if nomad else 'eda144'
        rim = GLAZE if nomad else CHESTNUT
        self.lathe((0,0,0),(2.145,h,2.145),wall,
                   [(0,.909),(.083,1),(.856,.967),(1,.901)],20)
        for q in (.026,.861):
            self.lathe((0,h*q,0),(2.194,.233,2.194),rim,[(0,.971),(.22,1),(.85,1),(1,.97)],20)
        if nomad:
            self.lathe((0,h-.108,0),(2.286,1.663,2.286),IVORY,
                       [(0,.962),(.171,.993),(.509,.869),(.861,.606),(1,.276)],20)
            self.lathe((0,h+.07,0),(2.341,.231,2.341),GLAZE,
                       [(0,.968),(.19,1),(.819,1),(1,.978)],20)
            self.tub(0,h+1.408,0,.962,.254,GLAZE,.711)
            self.standard(0,h+1.549,0,.842,GLAZE)
            self.arch(0,.021,-2.109,.782,.976,.292,GLAZE)
            self.arch(0,.041,-2.214,.611,.893,.203,VERMILION)
            self.handle(.289,.83,-2.406)
        else:
            # A rounded bundle of thatch with a single cap.
            start=len(self.p)
            self.lathe((0,h-.143,0),(2.567,1.764,2.567),STRAW,
                       [(0,.932),(.134,1),(.282,.871),(.951,.207),(1,.136)],32)
            if not self.coarse:
                for i,p in enumerate(self.p[start:]):
                    if i%2==0:
                        p[0]*=1.051
                        p[2]*=1.051
            self.tub(0,h+1.459,0,.495,.213,CHESTNUT,.859)
            self.ball(0,h+1.752,0,.33,'f8b22f')
            self.block(0,.33,-2.078,1.594,1.732,.256,CHESTNUT)
            self.block(0,.911,-2.208,1.664,.169,.161,BRASS)
            for x,z in ((-.981,-2.287),(1.243,-2.091)):
                self.sack(x,0,z,.596)

    def bazaar(self):
        # A small shop and an awning form a single street-facing profile.
        start=len(self.p)
        self.cottage(small=True)
        self.move(start,1.31,0,.701,.134,.841)
        start=len(self.p)
        self.market(stall=True)
        self.move(start,-1.36,0,-.677,-.078,.762)

    def stable(self):
        B=self.block
        B(0,0,.404,4.48,.354,3.535,GRANITE)
        B(0,.244,1.735,4.137,2.475,.341,CHESTNUT)
        for x in (-2,2):
            B(x,.191,-1.196,.341,2.375,.334,CHESTNUT)
            B(x,0,-1.196,.512,.468,.525,CHALK,.936)
        for s in (-1,1):
            B(s*1.97,.224,.285,.35,2.27,3.008,OCHRE)
            B(s,.246,-1.137,2.053,1.056,.201,OCHRE)
        B(0,2.327,.372,4.571,.366,3.256,CEDAR)
        self.roof(0,2.806,.417,5.163,3.789,1.109,'cc6024',hip=.763,
                  edge=CHESTNUT,count=5,rise=.087)
        for s in (-1,1):
            x=s*1.021
            c=CHESTNUT if s>0 else 'f0ad58'
            self.puff((x,1.611,-1.13),(.552,.819,.592),c,10)
            self.puff((x,1.837,-1.669),(.609,.689,.587),c,10)
            self.puff((x,1.534,-2.109),(.529,.322,.424),CREAM,10)
            for sign in (-1,1):
                self.ball(x+sign*.285,1.975,-2.163,.075,BLACK)
                self.ball(x+sign*.171,1.549,-2.506,.046,CEDAR)
                self.band((x+sign*.234,2.18,-1.65),(x+sign*.407,2.708,-1.621),.144,c,.313)
            self.puff((x,2.316,-1.93),(.31,.222,.25),CEDAR)

    def logging(self):
        B=self.block
        for x in (-1.758,1.309):
            for z in (-.802,1.554):
                B(x,0,z,.582,.467,.578,GRANITE)
                B(x,.346,z,.437,2.077,.433,CHESTNUT)
        B(-.223,2.186,.396,3.856,.285,2.996,CEDAR)
        self.roof(-.22,2.543,.384,4.245,3.257,.976,CELADON,
                  count=4,hip=.716,rise=.123)
        self.lumber(-1.296,-1.675,4)
        self.lumber(-.086,-1.675,3)
        # One tall fir labels the log shed at overview scale.
        self.tub(2.322,0,.212,.236,2.756,CHESTNUT)
        for y,r,h,c in ((.981,1.279,2.23,MOSS),(2.549,1.038,2.306,'80bc31')):
            self.lathe((2.322,y,.212),(r,h,r),c,
                       [(0,.859),(.112,1),(.764,.428),(.987,.139),(1,.07)],12)

    def cliff(self,x,z,w,h,c,cap=False):
        profile = [(0,1),(.628,.827),(1,.328)] if self.coarse else [
            (0,.818),(.166,1),(.532,.864),(.888,.615),(1,.314)]
        self.lathe((x,0,z),(w,h,w*.937),c,profile,5 if self.coarse else 9,.724)
        if cap:
            self.puff((x,h*.969,z),(w*.462,w*.334,w*.423),'91a057')

    def rocky_site(self, fort):
        B=self.block
        for x,z,w,h,c in ((-.689,.365,1.698,4.561,'777384'),(1.342,.184,1.401,3.32,'858294'),
                          (-1.957,-.346,1.107,2.861,'9994a2')):
            self.cliff(x,z,w,h,c,fort)
        if fort:
            B(-.211,0,-1.106,2.81,1.952,1.374,CEDAR)
            self.twin_door(-.211,.05,-1.902,1.572,1.614)
            self.roof(-.202,1.957,-1.218,3.245,2.238,.866,GLAZE,hip=.69,rise=.391,
                      thickness=.274,count=6)
            self.standard(-1.571,2.366,-1.421,.991,RUBY)
            for side in (-1,1):
                self.palisade(1.708*side,-1.678,2,1.443)
        else:
            # Mine entrance and two rails leading out to a small iron cart.
            B(0,0,-1.087,2.671,2.732,1.232,BLACK)
            self.band((0,2.293,-1.745),(0,2.293,-.663),1.229,BLACK)
            for side in (-1,1):
                self.band((side*1.438,0,-1.693),(side*1.226,2.964,-1.693),.207,CHESTNUT)
                self.band((side*1.301,1.761,-1.713),(side*.662,2.752,-1.713),.149,OCHRE)
                B(side*.635,0,-2.329,.165,.155,2.611,'63585a')
                if not self.coarse:
                    self.cliff(side*2,-1.566,.651,1.122,'777783')
            B(0,2.623,-1.738,3.429,.435,.491,OCHRE)
            B(.161,.347,-2.566,1.695,.783,1.304,'944923',1.177)
            for j in range(5):
                self.puff((.209+math.cos(j*1.256)*.445,1.141,-2.566+math.sin(j*1.256)*.264),
                          (.409,.476,.39),'427697',7,.784)
            for i in (-1,1):
                self.band((i*.346+.161,.355,-3.339),(i*.346+.161,.355,-3.052),.267,ASH)

    def wharf(self, kind):
        B=self.block
        # Horizontal pier and a separate hull with a curled bow. The gangway
        # and the mooring posts occupy the same footprint at both distances.
        sloop=kind=='Ferry'
        pirate=kind=='Pirates'
        n=3 if self.coarse else 5
        for i in range(n):
            B(0,.172,((i+.5)/n-.5)*2.98+.926,5.068,.443,2.95/n,
              OCHRE if i%3 else 'b66631')
        for sign in (-1,1):
            for z in (-.355,2.176):
                self.tub(sign*2.317,0,z,.225,.987,CHESTNUT)
                self.tub(sign*2.317,.749,z,.242,.152,CREAM)
        if pirate:
            start=len(self.p)
            self.lookout(False)
            self.move(start,-.361,.57,.889,scale=.737)
            self.standard(-1.639,3.014,1.343,1.451,'382637')
            self.palisade(1.702,.441,2,1.861)
        elif sloop:
            for u in (-1.214,1.214):
                for z in (-.063,1.709):
                    B(u,.566,z,.289,1.939,.309,LACQUER)
            B(0,2.236,.849,2.938,.223,2.332,CEDAR)
            self.roof(0,2.496,.849,3.517,2.774,.961,GLAZE,count=5,thickness=.271)
        else:
            for u,z in ((-1.571,1.266),(1.643,1.281)):
                B(u,.593,z,.988,.943,.951,CHESTNUT)
                B(u,1.383,z,1.093,.206,.981,OCHRE)
        # A flat-bottomed boat cut to three coloured strakes.
        for y,h,c,rx in ((.385,.372,WOOD,2.155),(.762,.141,BRASS,2.329),
                         (.937,.101,LACQUER if not sloop else OCHRE,2.352)):
            start=len(self.p)
            self.lathe((0,y,-1.592),(rx,h,.779),c,
                       [(v,1-.813*v**4) for v in np.linspace(-1,1,6 if self.coarse else 13)],
                       8,.476,axis=0)
            for p in self.p[start:]:
                p[1]+=.512*(abs(p[0])/2.36)**3
        if sloop or pirate:
            c=LACQUER if pirate else 'df9b4e'
            self.band((-.88,1.044,-1.592),(.468,1.044,-1.592),.716,c)
            if not self.coarse:
                for u in (-.824,.396):
                    self.band((u-.075,1.044,-1.592),(u+.075,1.044,-1.592),.731,CREAM)
        else:
            self.tub(.218,.982,-1.593,.121,3.792,CEDAR)
            for i in range(3):
                w=2.934-i*.373
                a=len(self.p)
                B(.218,1.307+i*.864,-1.781,w,.849,.244,RUBY if i!=1 else IVORY,.928)
                for p in self.p[a:]:
                    p[2]-=.422*(1-((p[0]-.218)/(w*.5))**2)
                self.band((.218-w*.5,2.153+i*.864,-1.878),
                          (.218+w*.5,2.153+i*.864,-1.878),.065,CHESTNUT)
            self.standard(.218,4.069,-1.59,.747)

    def ruins(self):
        # Broken gateway, with a single fallen column and a tuft of growth.
        B=self.block
        for x,z,h in ((-1.371,.548,3),(1.281,.598,1)):
            for i in range(h):
                B(x,i*.909,z,1.138,.914,1.216,GRANITE if i%2 else CHALK)
            B(x,h*.909,z,1.346,.289,1.456,'777887')
        B(-.697,2.931,.566,2.533,.512,1.359,CHALK)
        B(-.042,0,.564,1.665,.667,.986,GRANITE)
        self.bush(-1.264,-.187,.647)
        a=len(self.p)
        B(0,0,0,2.771,.861,.88,CHALK)
        B(-1.083,0,0,.499,.929,1.044,GRANITE)
        self.move(a,.596,.0,-1.083,-.271)
        self.puff((-1.309,3.401,.677),(.784,.311,.591),MOSS,9)

    def palisade(self,x,z,n,height):
        for i in range(n):
            u=x+(i-(n-1)*.5)*.414
            self.stake((u,0,z),(u,height*(1 if i%2 else 1.109),z),.206)
        self.block(x,height*.386,z-.184,n*.418,.198,.177,CEDAR)

    def fort(self):
        B=self.block
        B(0,0,0,5.25,2.107,3.677,ASH,.849)
        for s in (-1,1):
            self.palisade(1.788*s,-1.767,3,2.737)
            B(s*1.616,1.786,0,.697,.784,3.367,CHESTNUT)
        self.archway(0,-1.864,.805)
        B(0,2.074,0,3.142,1.462,2.48,LACQUER)
        for s in (-1,1):
            B(0,2.661,s*1.223,2.752,.456,.145,CREAM)
            for u in (-.916,0,.916):
                B(u,2.462,s*1.291,.204,.855,.162,CEDAR)
        self.roof(0,3.349,0,4.397,3.304,.979,'49466c',count=6)
        self.standard(-.217,4.391,0,.906,'853434')

    def encampment(self,kind):
        if kind in ('Uprising','Revolt'):
            self.tent('e08226' if kind=='Uprising' else 'b72d33',side_flag=kind=='Uprising')
            if kind=='Uprising':
                self.war_drum(-1.864,-2.114,.971)
                self.sack(1.866,0,-2.036,.544)
            else:
                self.spear_rack(-1.912,-2.103,.966)
                self.palisade(1.926,-2.061,3,1.738)
            return
        if kind=='Refugees':
            # A single covered cart with an open canvas arch.
            self.block(0,.516,0,3.826,.687,4.133,CHESTNUT)
            self.arch(0,1.061,0,1.804,.858,3.955,'ffd27b')
            self.arch(0,1.089,-1.971,1.267,.654,.212,BLACK)
            for side in (-1,1):
                a = len(self.p)
                for j in (-1,1):
                    self.wheel(j*1.129,.913,0,.911)
                self.move(a,side*1.914,0,0,side*math.pi/2)
            self.sack(-.781,0,-2.387,.479)
            self.sack(.054,0,-2.446,.388)
            return
        bandit = kind=='Bandits'
        c = '643952' if bandit else '315a85'
        # Bowed ridge tent with a single dark opening. The lower edge
        # stays planted when the size of the overhang changes.
        height = 3.507 if bandit else 3.061
        for sign in (-1,1):
            a = len(self.p)
            self.block(sign*1.238,0,0,2.481,height,3.698,c)
            for p in self.p[a:]:
                p[1] *= (1-.206*(1-(p[2]/1.852)**2))*max(.044,1-abs(p[0])/2.545)
            for back in (-1,1):
                self.band((sign*2.513,.113,back*1.837),
                          (-sign*.279,height+.307,back*1.837),.159,CHESTNUT)
        self.arch(0,0,-1.854,.896,.785,.165,BLACK)
        if bandit:
            self.standard(-.261,2.642,.028,1.311,'382a3a')
            for s in (-1,1):
                self.palisade(s*1.855,-1.92,3,1.507)
        else:
            self.stonework(2.062,1.935,2,2,z=.578,scale=.718)
            self.band((-1.48,.936,-2.128),(-1.48,.936,-1.686),.914,CHESTNUT)
            self.ring(-1.48,.936,-2.165,.816,.114,GRANITE)
            self.ball(-1.48,.936,-2.17,.284,BRASS)


# Keep the palette of 32 map identities explicit. Both LODs are generated
# by the same recipe and use the same bounds, pivot and cardinal orientation.
RECIPES = {
    'base': House.palace, 'Barracks': House.barracks, 'Village': House.cottage,
    'Farm': House.farm, 'Market': House.market, 'Infirmary': House.shop,
    'Arsenal': House.workshop, 'Rampart': House.rampart, 'Pass': House.gate,
    'Beacon': House.lookout, 'Chevaux': House.chevaux, 'Pitfall': House.pitfall,
    'City': House.city, 'Hamlet': House.hamlet, 'Granary': lambda m:m.roundhouse(False),
    'Bazaar': House.bazaar, 'Checkpoint': lambda m:m.gate(True), 'Stable': House.stable,
    'Mine': lambda m:m.rocky_site(False), 'Lumber': House.logging,
    'Ferry': lambda m:m.wharf('Ferry'), 'Harbor': lambda m:m.wharf('Harbor'),
    'Ruins': House.ruins, 'Mountain': lambda m:m.rocky_site(True),
    'Bandits': lambda m:m.encampment('Bandits'), 'Stronghold': House.fort,
    'Pirates': lambda m:m.wharf('Pirates'), 'Nomads': lambda m:m.roundhouse(True),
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
