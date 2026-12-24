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
BRASS, GILT, GOLDEN = 'f8ac32', 'ffca55', 'ffe5a0'
LACQUER, VERMILION, RUBY = 'a63425', 'ce4028', 'e33c24'
CEDAR, CHESTNUT, OCHRE = '733818', 'a95324', 'c77632'
GLAZE, INDIGO, CELADON = '246173', '34547d', '318476'
CREAM, IVORY, BLACK = 'ffdb99', 'fff0cb', '412124'
ASH, GRANITE, CHALK = '908788', 'b1a8a0', 'd2c3af'
MOSS, BUD, STRAW = '75972a', 'adc83c', 'ffbf33'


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

    def band(self, a, b, r, c, tip=1, sides=10):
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

    def roof(self, x, y, z, w, d, h, colour, *, count=7, hip=.53, rise=.27,
             edge=BRASS, thickness=.34, ends=True):
        # Each roll is a single swept volume, with a round nose, flat belly
        # and a shallow crown. The four faces share the same hip curve.
        gable = hip == 1
        cap = thickness / 2

        def surface(face, t, u, lift=0):
            a = .5*w*(1-(1-hip)*t)
            b = .5*d*(1-t)
            xx, zz = ((u*a,-b),(a,u*b),(-u*a,b),(-a,-u*b))[face]
            ridge = (.12 if not gable else .015)*t*t
            curl = rise * (1-t)**2 + ridge
            yy = h * (.33*t+.67*t*t+curl*u**4)
            return (x+xx, y+yy+lift, z+zz)

        for face in ([0,2] if gable else range(4)):
            side = face % 2 == 1
            n = max(3, round(count*d/w*.86)) if side else count
            if self.coarse:
                # One continuous shell per face at distance. The diagonal
                # trim and raised corners remain readable even at 20 px.
                strips = 3 if side else 5
                for i in range(strips):
                    u = i*2/strips-1
                    v = (i+1)*2/strips-1
                    self.ribbon([[surface(face,t,u,-cap),surface(face,t,v,-cap),
                                  surface(face,t,v,cap),surface(face,t,u,cap)]
                                 for t in (0,.52,.976 if side else 1)], colour)
                continue
            section = [(-.82,-1),(.82,-1),(.975,-.74),(1,.4),(.91,.84),(.64,1),
                       (0,1.085),(-.64,1),(-.91,.84),(-1,.4),(-.975,-.74)]
            for i in range(n):
                rows = []
                # Recede at the ends of the splay to avoid clipping the hip.
                for t, f in ((-.018,.64),(-.011,.89),(.016,1),(.18,1),
                             (.4,1),(.63,1),(.82,1),(.978 if side else 1,.99)):
                    row = []
                    for u, v in section:
                        s = (2*i+1+u*f*1.005)/n-1
                        row.append(surface(face,t,s,cap*v*f))
                    rows.append(row)
                self.ribbon(rows, tone(colour, (1,.955,1.045,.987)[i%4]))
        end = w*hip*.5
        radius = cap*1.25
        # A bowed ridge with two broad, rounded end-stops.
        mark = len(self.p)
        self.band((x-end-.06,y+h+cap*.43,z),(x+end+.06,y+h+cap*.43,z),
                  radius,edge,sides=14)
        if not gable:
            for p in self.p[mark:]:
                p[1] += ((p[0]-x)/end)**2 * .115*h
        for sign in (-1,1):
            if ends:
                if gable:
                    self.band((x+sign*(end-.42),y+h+.07,z),(x+sign*(end+.045),y+h+.07,z),
                              thickness*.98,edge, sides=16)
                else:
                    self.block(x+sign*end,y+h*.99-.085,z,.43,.56,.56,edge)
            if gable:
                continue
            for face in (0,2):
                rows = []
                # Upturned gilded tile over the junction of two slopes.
                for t, r, curve in ([(-.02,1,0),(.43,1,0),(1,1,0)] if self.coarse else
                        [(-.062,.63,.115),(-.052,.94,.085),(-.03,1.06,.04),
                         (.02,1,0),(.16,1,0),(.34,1,0),(.55,1,0),(.76,1,0),(.98,1,0)]):
                    xx, yy, zz = surface(face,t,sign,curve*h+.025)
                    # Horizontal tangent perpendicular to the line of tiles.
                    # Rotate both axes on the back slope to keep the normals outwards.
                    direction = 1 if face == 0 else -1
                    dx = direction*d
                    dz = direction*sign*w*(1-hip)
                    length = math.hypot(dx,dz)
                    ring = []
                    samples = 5 if self.coarse else 12
                    for i in range(samples):
                        a = math.tau*i/samples
                        along = math.cos(a)*cap*1.12*r/length
                        ring.append((xx+dx*along,yy+math.sin(a)*cap*1.36*r,zz+dz*along))
                    rows.append(ring)
                self.ribbon(rows,edge)

    def handle(self, x, y, z, r=.15):
        if not self.coarse:
            self.ball(x,y+r*.87,z,.58*r,GILT)
        self.ring(x,y,z-.043,r,r*.29,BRASS)

    def window(self, x, y, z, w, h, side=False):
        a = len(self.p)
        self.block(0,0,0,w,h,.19,CEDAR)
        self.block(0,h*.14,-.075,.75*w,h*.72,.08,'ffb832')
        if not self.coarse:
            self.block(0,h*.09,-.12,.115*w,h*.82,.075,CHESTNUT)
            self.block(0,h*.438,-.13,.82*w,.124*h,.075,CHESTNUT)
        self.move(a,x,y,z,math.pi/2 if side else 0)

    def emblem(self,x,y,z,r):
        # Embossed antlers on a single circular plaque.
        self.band((x,y,z+.07),(x,y,z-.10),r,BRASS,sides=24)
        if self.coarse:
            return
        self.band((x,y,z-.10),(x,y,z-.125),r*.82,CEDAR,sides=24)
        self.ring(x,y,z-.11,r*.865,r*.093,GILT)
        for s in (-1,1):
            line = [(0,-.44),(.14,-.16),(.42,.12),(.49,.41)]
            for (u,v),(q,t) in zip(line,line[1:]):
                self.band((x+s*u*r,y+v*r,z-.15),(x+s*q*r,y+t*r,z-.15),.09*r,GOLDEN)
            self.band((x+s*.32*r,y+.012*r,z-.15),(x+s*.22*r,y+.36*r,z-.15),r*.09,GOLDEN)
        self.ball(x,y-r*.36,z-.15,r*.17,GILT)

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


    def palace(self):
        # A continuous terrace with a recessed, flared staircase and a
        # central timber hall. No towers in front of the doorway.
        B = self.block
        B(0,0,.04,5.3,.87,4.32,GRANITE,.951)
        for s in (-1,1):
            for back in (-1,1):
                x, z = s*2.13,back*1.85
                B(x,0,z,1.21,1.05,1.18,CHALK,.82)
                B(x,.98,z,.77,.44,.76,BRASS)
                B(x,1.35,z,.53,1.57,.53,VERMILION)
                if not self.coarse:
                    B(x,2.65,z,.68,.28,.69,LACQUER)
            for j in range(3):
                B(s*2.19,0,(j-1)*.92,1.15,.89,.907,GRANITE if j==1 else 'c2b7ac',.9)
            B(s*2.3,.85,0,.68,.9,3.52,LACQUER)
            B(s*2.3,1.68,0,.76,.16,3.52,BRASS)
            for z in (-.82,.82):
                B(s*2.38,.84,z,.71,1.04,.48,VERMILION)
                B(s*2.38,1.76,z,.79,.25,.61,BRASS)
            # Broad sloped stone cheeks on either side of the steps.
            start = len(self.p)
            B(s*1.22,0,-2.48,.42,.92,1.49,CHALK)
            for p in self.p[start:]:
                p[1] *= .27+.73*max(0,(p[2]+3.225)/1.49)
        steps = 2 if self.coarse else 5
        for i in range(steps):
            B(0,0,-3.10+1.15*i/steps+.605/steps,2.17,.9*(i+1)/steps,1.22/steps,CHALK)
        B(0,.84,.04,4.16,2.05,3.56,IVORY)
        B(0,1.86,.04,4.27,.15,3.71,VERMILION)
        B(0,2.54,.04,4.59,.39,4.07,LACQUER)
        B(0,.84,.04,4.35,.19,3.71,VERMILION)
        self.twin_door(0,.89,-1.79,1.8,1.64)
        for side in (-1,1):
            B(side*1.15,.86,-1.86,.33,1.99,.45,LACQUER)
            B(side*1.15,.88,-1.87,.46,.34,.55,BRASS)
            if not self.coarse:
                B(side*1.15,2.36,-1.88,.42,.28,.53,BRASS)
                self.window(side*2.068,1.95,.04,1.09,.71,True)
        self.roof(0,2.95,0,5.47,4.94,1.13,GLAZE,hip=.56,rise=.375,count=9)
        B(0,3.55,0,3.78,1.12,3.12,LACQUER)
        for s in (-1,1):
            B(0,4.04,s*1.525,3.44,.39,.14,'ffc464')
            B(s*1.87,4.04,0,.14,.39,2.9,'ffc464')
            for t in (-1,1):
                B(s*1.7,3.69,t*1.47,.46,.97,.45,VERMILION)
                if not self.coarse:
                    B(s*.85,3.95,t*1.63,.16,.67,.18,VERMILION)
                    B(s*1.92,3.95,t*.59,.17,.67,.18,VERMILION)
                    B(s*1.93,4.22,t*.72,.14,.064,1.32,CHESTNUT)
        B(0,4.36,0,4.33,.23,3.68,LACQUER)
        self.roof(0,4.59,0,4.51,4.07,1.09,GLAZE,hip=.57,rise=.37,count=7)
        self.emblem(0,4.39,-2.12,.52)

    def pot(self,x,z,size=1,y=0):
        a = len(self.p)
        self.lathe((0,0,0),(.45,.73,.45),'b65721',
                   [(0,.67),(.13,.85),(.52,1),(.82,.86),(1,.74)],12)
        self.tub(0,.611,0,.399,.142,OCHRE)
        for j in range(3 if self.coarse else 7):
            t = j*2.399
            self.sprout((0,.67,0),(.57*math.cos(t),1.11+.255*(j%2),.57*math.sin(t)),.18,
                        BUD if j%2 else MOSS)
        self.move(a,x,y,z,scale=size)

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

    def cottage(self):
        B = self.block
        B(0,0,0,4.02,.54,3.41,GRANITE,.93)
        B(0,.36,0,3.68,2.1,3.08,IVORY)
        for s in (-1,1):
            for t in (-1,1):
                B(s*1.75,0,t*1.49,.66,.57,.68,CHALK,.9)
                B(s*1.75,.52,t*1.49,.32,1.89,.31,CHESTNUT)
            self.window(s*1.85,1.01,.03,1.13,1.03,True)
        B(0,2.10,0,3.98,.31,3.42,CEDAR)
        # Plastered gable between the two banks of fired clay tiles.
        for s in (-1,1):
            a=len(self.p)
            B(0,2.26,s*.72,3.73,1.23,1.47,CREAM)
            for p in self.p[a:]:
                p[1]=2.26+(p[1]-2.26)*(1-abs(p[2])*.61)
        B(0,2.32,0,3.92,1.26,.25,CHESTNUT)
        B(-.4,.12,-1.61,1.76,1.83,.25,CEDAR)
        B(-.4,.13,-1.73,1.37,1.55,.19,'c77032')
        if not self.coarse:
            for i in range(3):
                B(-.4+(i-1)*.435,.15,-1.816,.427,1.51,.052,'c6702c' if i==1 else 'd47c32')
        self.handle(-.03,.94,-1.92,.151)
        B(-.4,0,-1.9,1.53,.24,.58,CHALK)
        self.roof(0,2.47,0,4.43,3.92,1.35,'e9762e',count=6,hip=1,rise=.045,
                  edge='c55a21',thickness=.49)
        self.pot(1.14,-1.89)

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
        self.band((0,1,-.49),(0,1,.49),.722,RUBY,sides=20)
        for s in (-1,1):
            self.band((0,1,s*.29),(0,1,s*.524),.75,CREAM,sides=20)
            if not self.coarse:
                for j in range(8):
                    t=j*math.pi/4
                    self.ball(.746*math.cos(t),1+.746*math.sin(t),s*.33,.055,BRASS)
        self.move(a,x,0,z,1.093,size)

    def tent(self,colour):
        # An octagonal command tent with a taut peak, open fly and gathered silk.
        panels = [(-1.58,-1.78),(1.58,-1.78),(2.35,-.82),(2.35,.82),
                  (1.58,1.78),(-1.58,1.78),(-2.35,.82),(-2.35,-.82)]
        for i,(u,v) in enumerate(panels):
            q,t=panels[(i+1)%8]
            for lower in (True,False):
                rows=[]
                top = [(0,1.16),(.11,1.155),(1.29,1.04),(2.35,.92)] if lower else [
                    (2.26,.965),(2.46,.965),(2.63,.704),(3.17,.16)]
                if self.coarse:
                    # Preserve the upright canvas edge under the gold cord.
                    top = [top[0],top[-1]] if lower else [top[0],top[1],top[-1]]
                for h,r in top:
                    rows.append([(xx*f,h,zz*f) for f,xx,zz in
                                 ((r,u,v),(r,q,t),(r-.045,q,t),(r-.045,u,v))])
                self.ribbon(rows,'592914' if lower and i==0 else tone(colour,1 if i%2 else 1.07),True)
            self.band((u*.96,2.405,v*.96),(q*.96,2.405,t*.96),.098,CREAM)
            if i in (0,1,4,5):
                self.band((u*1.16,.015,v*1.16),(u*.96,2.42,v*.96),.067,CREAM)
                self.block(u*.96,2.235,v*.96,.27,.32,.27,BRASS)
        a=len(self.p)
        self.block(0,1.40,-1.84,3.03,.946,.18,colour)
        for p in self.p[a:]:
            p[2] += (p[1]-1.40)*.165
        for s in (-1,1):
            self.band((s*1.237,0,-2.1),(s*1.2,.565,-2.066),.345,IVORY,.62)
            first = len(self.p)
            self.band((s*1.22,.53,-2.107),(s*.726,1.538,-2.021),.206,IVORY,3)
            for p in self.p[first:]:
                p[2] = -2.03 + .49*(p[2]+2.03)
                p[1] = min(p[1], 1.477-.013*abs(p[0]))
            self.tub(s*1.223,.43,-2.084,.257,.192,LACQUER)
        self.tub(0,3.098,0,.443,.178,BRASS,.73)
        self.standard(0,3.18,0,.95)
        self.emblem(0,1.884,-1.886,.407)

    def barracks(self):
        self.tent(INDIGO)
        self.war_drum(-1.62,-2.32,1.09)
        self.spear_rack(2.13,-2.28,.929)


    def shop(self):
        B = self.block
        # The apothecary has a single curled jade roof, framed herb sign
        # and a suspended double gourd, leaving the ridge clear.
        B(0,0,0,4.07,.5,3.44,GRANITE,.94)
        B(0,.41,0,3.77,2.6,3.11,IVORY)
        B(0,2.63,0,4.28,.39,3.77,CEDAR)
        for s in (-1,1):
            for v in (-1,1):
                B(s*1.83,0,v*1.52,.71,.6,.73,CHALK,.89)
                B(s*1.83,.48,v*1.52,.414,2.41,.414,LACQUER)
            B(s*1.91,2.31,0,.168,.19,2.98,CHESTNUT)
            if not self.coarse:
                for u in (-.71,.47):
                    self.tub(s*2.005,1.985,u,.061,.455,CEDAR)
                    self.tub(s*2.005,1.909,u,.134,.226,MOSS)
                    for j in (-1,0,1):
                        self.sprout((s*2.02,1.944,u),(s*2.26,1.087+abs(j)*.14,u+j*.346),
                                    .199,MOSS if j else BUD)
        self.twin_door(0,.21,-1.569,2.014,2.06,False)
        B(0,0,-1.78,2.4,.259,.538,CHALK)
        B(0,1.733,-1.94,1.821,.945,.167,CREAM)
        if not self.coarse:
            B(0,1.76,-2.027,.049,.855,.024,CHESTNUT)
        for i in (-1,0,1):
            self.sprout((0,1.851,-2.063),(.546*i,2.42-.222*abs(i),-2.067),.133,MOSS)
        self.roof(0,2.984,0,4.808,4.16,1.072,CELADON,hip=.72,rise=.385,thickness=.39)
        self.band((-1.688,2.56,-1.69),(-1.688,2.56,-2.932),.128,CHESTNUT)
        self.tub(-1.688,1.654,-2.660,.065,.925,RUBY)
        # Two plump unequal lobes in one lathed profile.
        self.lathe((-1.688,1.34,-2.66),(.586,.706,.586),'f6a823',
                   [(-1,.58),(-.82,.93),(-.43,1),(-.18,.89),(.036,.56),(.29,.71),
                    (.64,.704),(.951,.44),(1,.18)],16)
        self.tub(-1.688,2.015,-2.66,.112,.146,BRASS)

    def produce(self,x,z,col,scale=1):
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
        self.move(a,x,.676,z,scale=scale)

    def market(self):
        B=self.block
        B(0,0,0,3.94,.54,3.16,CHESTNUT)
        B(0,.46,-.14,4.21,.289,3.38,OCHRE)
        for s in (-1,1):
            for t in (-1,1):
                B(s*1.87,0,t*1.284,.674,.487,.657,GRANITE,.84)
                B(s*1.87,.379,t*1.284,.411,2.31,.411,CHESTNUT)
            self.band((-2.347,2.381,s*1.34),(2.347,2.381,s*1.34),.222,OCHRE)
            B(s*1.854,2.441,0,.34,.275,2.97,CHESTNUT)
            self.band((s*1.881,2.59,1.382),(s*1.881,3.376,.89),.154,CHESTNUT)
        B(0,2.99,.93,4.22,.348,1.041,CHESTNUT)
        self.band((-2.076,3.46,.856),(2.076,3.46,.856),.183,OCHRE)
        for s in (-1,1):
            self.band((s*1.84,3.46,.856),(s*2.194,3.46,.856),.278,CHESTNUT)
        # Five broad cloth panels, continuous from ridge to scalloped hem.
        for i in range(5):
            c=RUBY if i%2==0 else CREAM
            rows=[]
            for u in ([0,.29,.39,1] if self.coarse else
                      [0,.055,.21,.27,.325,.374,.435,.609,.803,1]):
                if u<.325:
                    h=1.984+u*1.993
                    z=-1.851+.091*(u/.325)**3
                else:
                    t=(u-.325)/.675
                    h=2.631+.243*t+.60*t*t
                    z=-1.76+t*2.616
                section=((-1,-1),(1,-1),(1,1),(-1,1)) if self.coarse else [
                    (-.92,-1),(.92,-1),(1,-.47),(1,.47),(.9,1),(0,1),(-.9,1),(-1,.47),(-1,-.47)]
                rows.append([((i-2)*.856+v*.429,h+.113*v**4*max(0,1-u*4)+b*.078*min(1,u*3.08),
                              z-b*.071*max(0,1-u*2.7)) for v,b in section])
            self.ribbon(rows,c)
        self.produce(-.826,-1.194,'e43324')
        self.produce(.753,-1.194,'ffb425')
        self.band((1.871,2.393,-.644),(3.128,2.393,-.644),.12,CHESTNUT)
        B(2.605,1.044,-.644,.892,1.352,.117,RUBY)
        B(2.605,1.338,-.719,.553,.968,.066,GILT)
        for side in (-1,1):
            self.band((2.605+side*.27,2.393,-.644),(2.605+side*.43,2.393,-.644),.159,BRASS)

    def wheel(self,x,y,z,r):
        for j in range(4):
            a=j*math.pi/4
            u,v=.848*r*math.cos(a),.848*r*math.sin(a)
            self.band((x-u,y-v,z),(x+u,y+v,z),r*.099,CHESTNUT,sides=7)
        # Blocks of the felloe with rounded outside edges and separate spokes.
        for j in range(10):
            rows=[]
            for t in ([0,1] if self.coarse else [0,.07,.34,.68,.93,1]):
                a=(j+t*.995)*math.tau/10
                section=[(.738,-.178),(1,-.178),(1,.178),(.738,.178)]
                if not self.coarse:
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
        B=self.block
        for s in (-1,1):
            for t in (-1,1):
                B(s*1.556,0,t*1.263,.659,.49,.657,GRANITE,.879)
                B(s*1.556,.345,t*1.263,.411,2.328,.411,CHESTNUT)
                self.band((s*1.556,1.653,t*1.266),(s*.706,2.518,t*1.266),.15,CHESTNUT)
            self.band((-2.033,2.433,s*1.476),(2.03,2.433,s*1.476),.214,OCHRE)
            B(s*1.616,2.36,0,.32,.33,3.09,CHESTNUT)
        self.roof(-.26,2.602,0,3.377,3.638,.915,'435f7d',count=5,
                  hip=1,edge=CHESTNUT,rise=.01,thickness=.416,ends=False)
        self.wheel(-.284,1.26,-1.64,1.265)
        mark=len(self.p)
        self.lumber(0,0,5)
        self.move(mark,2.426,0,-.74,math.pi/2,.934)
        B(1.54,2.443,0,.467,1.745,.465,OCHRE)
        self.band((1.542,3.081,0),(2.728,4.175,0),.152,CHESTNUT)
        self.band((1.526,3.841,0),(3.63,4.575,0),.217,OCHRE)
        self.band((3.526,4.503,-.33),(3.526,4.503,.33),.318,CHESTNUT)
        self.band((3.526,4.503,-.372),(3.526,4.503,-.274),.178,BRASS)
        self.tub(3.522,2.92,0,.075,1.616,'eeaa48')
        self.tub(3.522,2.99,0,.14,.198,BRASS)
        for s in (-1,1):
            self.band((3.522,3.05,0),(3.522+s*.304,2.6,0),.046,CEDAR)
            for i in range(2):
                B(3.522+s*.22,1.944+.341*i,0,.438,.34,.694,'79737a')


    def stonework(self, x, width, n, merlons, *, z=0, scale=1):
        B=self.block
        mark=len(self.p)
        B(0,.015,0,width-.04,2.976,1.581,ASH)
        for row in range(4):
            if self.coarse and row in (1,2): continue
            count=n if row%2==0 else max(1,n-1)
            stride=width/count
            for i in range(count):
                c=['c5bdb4','afa9a7','bab4ae','cbc0b6'][(i*3+row*7)%4]
                B((i+.5-count/2)*stride,row*.728,0,stride-.009,.73,
                  2.04 if row==0 else 1.712,c,.963 if row==0 else 1)
        B(0,2.835,0,width,.51,1.978,CHALK)
        for j in range(merlons):
            B((j+.5-merlons/2)*width/merlons,3.287,-.106,width/merlons*.555,.712,1.416,'b6b1b0',.939)
        self.move(mark,x,0,z,scale=scale)

    def rampart(self):
        self.stonework(0,6,5,4)

    def archway(self, x, z, radius):
        a=len(self.p)
        B=self.block
        r=1.36
        B(0,0,0,2.92,1.658,.383,LACQUER)
        self.band((0,1.55,-.183),(0,1.55,.183),r,LACQUER,sides=26)
        splits = 2 if self.coarse else 6
        for j in range(splits):
            u = r*(2*(j+.5)/splits-1)
            height=1.579+math.sqrt(max(0,r*r-u*u))
            B(u,0,-.216,2*r/splits-.003,height,.197,VERMILION if j%2 else 'b9331f')
        for sign in (-1,1):
            for j in range(2):
                B(sign*1.603,j*.805,-.149,.529,.803,.754,CHALK)
            B(sign*1.628,0,-.128,.729,.717,.966,'c4b4a8',.916)
            self.handle(sign*.31,1.157,-.405,.181)
            if not self.coarse:
                for h in (.546,1.973):
                    for u in (.28,.899):
                        self.ball(sign*u,h,-.318,.071,BRASS)
        # Separate bevelled voussoirs with an oversized central keystone.
        for j in range(7):
            rows=[]
            outer = 1.996 if j==3 else 1.864
            for t in ([0,1] if self.coarse else [0,.085,.45,.915,1]):
                q=(j+.004+t*.992)*math.pi/7
                lip=.044 if t in (0,1) else 0
                sec = [(1.336,-.544),(outer,-.544),(outer,.239),(1.336,.239)]
                if not self.coarse:
                    sec=[(1.376,-.544+lip),(outer-.046,-.544+lip),(outer-lip,-.49),
                         (outer-lip,.163),(outer-.045,.22),(1.382,.22),(1.325+lip,.162),(1.325+lip,-.49)]
                rows.append([(u*math.cos(q),1.583+u*math.sin(q),v-(.068 if j==3 else 0)) for u,v in sec])
            self.ribbon(rows,'dfcbb1' if j==3 else CHALK,True)
        self.move(a,x,0,z,scale=radius/r)

    def gate(self, checkpoint=False):
        B=self.block
        for sign in (-1,1):
            self.stonework(2.647*sign,2.076,2,2,scale=1)
        B(0,0,0,3.926,3.687,1.89,GRANITE)
        self.archway(0,-.996,1.344)
        B(0,3.514,0,4.21,.29,2.207,CEDAR)
        B(0,3.741,0,3.593,.737,1.845,IVORY)
        for s in (-1,1):
            B(0,3.748,s*.915,3.786,.17,.233,LACQUER)
            for u in (-1.688,-.585,.585,1.688):
                B(u,3.722,s*.94,.196,.777,.214,VERMILION)
            if checkpoint:
                self.standard(s*2.81,3.323,-.25,1.065,'873443')
        B(0,4.224,0,3.846,.29,2.106,LACQUER)
        self.roof(0,4.544,0,4.626,2.664,.987,INDIGO if checkpoint else GLAZE,
                  hip=.581,rise=.34,count=7,thickness=.365)
        if checkpoint:
            self.emblem(0,4.257,-1.356,.402)

    def lookout(self, flag=True):
        B=self.block
        B(0,0,0,3.46,.694,3.018,GRANITE,.889)
        for s in (-1,1):
            for t in (-1,1):
                x,z=s*1.258,t*1.079
                B(x,0,z,.983,.865,.921,CHALK,.824)
                a=len(self.p)
                B(x,.765,z,.511,1.839,.524,CHESTNUT)
                for p in self.p[a:]:
                    p[0]-=s*(p[1]-.762)*.109
                    p[2]-=t*(p[1]-.762)*.107
                B(x,.82,z,.609,.225,.609,BRASS)
                B(s*1.14,2.453,t*.986,.291,1.764,.326,CHESTNUT)
                self.band((x,.954,t*.885),(-s*1.038,2.36,t*.885),.154,OCHRE)
                if not self.coarse:
                    self.band((s*1.067,.935,z),(s*1.067,2.317,-t*.947),.133,CHESTNUT)
            B(0,2.478,s*1.361,3.461,.624,.185,CHESTNUT)
            B(s*1.575,2.478,0,.185,.624,2.724,CHESTNUT)
            B(0,3.263,s*1.378,3.521,.214,.266,OCHRE)
            B(s*1.609,3.263,0,.279,.214,2.784,OCHRE)
            if not self.coarse:
                for j in range(3):
                    B((j-1)*1.346,2.737,s*1.36,.147,.594,.218,OCHRE)
                    B(s*1.61,2.735,(j-1)*1.144,.173,.584,.155,OCHRE)
        B(0,2.302,0,3.531,.368,2.969,CEDAR)
        B(0,3.958,0,3.132,.293,2.559,CEDAR)
        self.roof(0,4.209,0,4.311,3.611,1.073,'395e82',hip=.154,count=6,
                  rise=.104,edge='395e82',thickness=.367,ends=False)
        self.tub(0,5.479,0,.408,.209,BRASS)
        self.ball(0,5.901,0,.281,GILT)
        if flag:
            self.standard(.706,4.783,.28,.816)


    def crop(self,x,z,s,angle):
        # Bowed rice stalk, two golden rows of kernels and three long blades.
        first=len(self.p)
        if self.coarse:
            self.band((0,0,0),(.19,1.456,0),.197,MOSS,.55)
            self.band((.14,1.34,0),(.91,1.81,0),.234,STRAW,.47)
            self.band((0,0,0),(-.509,1.26,0),.147,BUD,.16)
        else:
            for i in range(4):
                u = 1.872*i
                self.sprout((0,0,0),(.657*math.cos(u),1.13+i*.117,.521*math.sin(u)),
                            .146,'afbc28' if i%2 else '82a021')
            self.band((0,0,0),(.125,1.203,0),.081,'b0ba1f',.731)
            self.band((.125,1.176,0),(.47,1.719,0),.062,'dcc030',.68)
            for i in range(5):
                u=i*.245
                for side in (-1,1):
                    ax=.245+.72*u
                    ay=1.307+.51*math.sin(u*2.364)
                    self.band((ax,ay,0),(ax+.197,ay+.24-.222*u,side*.128),
                              .128,'ffdb43' if side>0 else STRAW,.647,7)
        self.move(first,x,.312,z,angle,s)

    def farmer(self,x,z):
        a=len(self.p)
        self.tub(0,0,0,.102,1.882,CHESTNUT)
        self.band((-.906,1.997,0),(.906,1.997,0),.113,CHESTNUT)
        self.tub(0,1.355,0,.432,.946,IVORY,.727)
        for s in (-1,1):
            self.band((s*.196,1.996,0),(s*.634,1.996,0),.185,CREAM,1.22)
            self.band((s*.042,2.138,-.345),(s*.113,1.813,-.413),.075,RUBY,.61)
            if not self.coarse:
                self.ball(s*.143,2.568,-.401,.046,BLACK)
        self.tub(0,2.088,0,.375,.161,RUBY)
        self.ball(0,2.645,0,.436,'c57632')
        self.lathe((0,2.817,0),(.891,.641,.891),'ec9d2b',
                   [(0,.972),(.112,1),(.816,.383),(.96,.229),(1,.109)],16)
        self.move(a,x,.304,z,scale=.904)

    def farm(self):
        B=self.block
        B(0,0,0,5.55,.351,4.573,'88431d')
        for s in (-1,1):
            if self.coarse:
                B(0,0,s*2.09,5.78,.48,.535,WOOD)
                B(s*2.606,0,0,.54,.48,4.104,WOOD)
            else:
                for i in range(9):
                    B((i-4)*.636,0,s*2.09,.63,.485,.539,
                      ['b0612a','a65725','b76a30'][i%3])
                for i in range(6):
                    B(s*2.611,0,(i-2.5)*.613,.549,.489,.613,
                      'b2602b' if i%3 else 'b76a30')
        self.farmer(1.79,1.274)
        for i in range(4):
            for j in range(3):
                if j==2 and i==3:
                    continue
                if self.coarse and j==1 and i==1:
                    continue
                self.crop((i-1.5)*1.154-.196,(j-1)*1.247,
                          .941+.113*((i*5+j*7)%4),.48*math.sin(i*3+j))

    def stake(self,a,b,r):
        v=np.subtract(b,a)
        shoulder=np.add(a,.778*v)
        self.band(a,shoulder,r,'ad5926',.982,9)
        self.band(shoulder,b,r,'edaa55',.091,9)

    def chevaux(self):
        self.band((-3.032,1.285,0),(3.032,1.285,0),.353,CHESTNUT,1,12)
        for x in (-1.927,0,1.927):
            for s in (-1,1):
                u=x+s*.271
                self.stake((u,.158,s*1.235),(u,2.962,-s*1.412),.294)
                # A broad crossed binding over the beam, visible from both sides.
                for side in (-1,1):
                    self.band((x-.513,1.242+s*.371,side*.429),
                              (x+.52,1.242-s*.371,side*.429),.132,'ffcb66',1,8)
            if not self.coarse:
                for u,h in ((-.477,1.583),(.477,.997)):
                    self.band((x+u,h,.422),(x+u,h,-.422),.117,'fabe57',1,8)

    def pitfall(self):
        B=self.block
        # Keep the soil and mouth above ground without changing the land mesh.
        B(0,0,0,4.94,.243,3.887,'462015')
        B(0,0,1.622,5.1,1.264,.841,CHESTNUT,.858)
        for s in (-1,1):
            start=len(self.p)
            B(s*2.126,0,0,.879,1.163,4.014,'a55b2b')
            for p in self.p[start:]:
                p[1]*=.72+.221*p[2]
            for t in (-1,1):
                for i in (-1,0,1):
                    self.sprout((s*2.125,.21 if t<0 else 1.013,t*1.35),
                                (s*2.132+.53*i,1.327+t*.485-abs(i)*.174,t*1.55),.169,MOSS if i else BUD)
        for i in range(5):
            self.stake(((i-2)*.713,.121,-1.204),((i-2)*.713,1.133,-1.204),.179)
        for i in range(7):
            B((i-3)*.643,1.221,.617,.635,.236,2.797,STRAW if i%3 else 'eda234')
        for z in (-.38,1.529):
            self.band((-2.29,1.461,z),(2.29,1.461,z),.086,'b6742c')
        if not self.coarse:
            for i in range(6):
                B((i-2.5)*.847,0,-1.961,.841,.317,.48,'bd7033')


    def city(self):
        # A civic gate on a broad podium and a smaller, enclosed upper hall.
        B=self.block
        B(0,0,0,5.133,2.531,3.783,GRANITE,.94)
        B(0,2.336,0,5.13,.354,3.901,CHALK)
        for side in (-1,1):
            for back in (-1,1):
                B(side*2.062,0,back*1.639,1.352,2.83,1.107,'b9ad9d',.973)
                B(side*2.062,2.711,back*1.639,1.372,.55,1.194,LACQUER)
                if self.coarse:
                    B(side*2.062,3.26,back*1.639,1.68,.542,1.513,INDIGO,.434)
                    B(side*2.062,3.752,back*1.639,.769,.108,.182,BRASS)
                else:
                    self.roof(side*2.062,3.261,back*1.639,1.605,1.438,.48,INDIGO,
                              hip=.456,rise=.24,thickness=.226,count=3,ends=False)
                    for u in (-.295,.295):
                        B(side*2.062+u,1.706,back*2.157,.114,.546,.107,BLACK)
            for j in range(3):
                B(side*2.448,2.619,(j-1)*.617,.461,.498,.362,CHALK)
        self.archway(0,-1.94,.992)
        B(0,2.563,0,3.171,1.186,2.782,LACQUER)
        for side in (-1,1):
            B(0,2.861,side*1.361,2.988,.448,.128,CREAM)
            for j in (-1.284,-.418,.418,1.284):
                B(j,2.705,side*1.427,.21,.852,.208,VERMILION)
        self.roof(0,3.674,0,4.18,3.563,1.172,INDIGO,count=6)
        self.standard(.314,4.829,0,.781)

    def hamlet(self):
        for x,z,ang,r in ((-1.322,-.181,-.13,.638),(1.188,.257,.176,.757)):
            start=len(self.p)
            self.cottage()
            self.move(start,x,0,z,ang,r)
        self.tub(-.734,.01,1.174,.224,2.935,CHESTNUT)
        for x,y,c in ((-.73,3.534,MOSS),(-1.487,3.142,BUD),(.035,3.173,'9db833')):
            self.puff((x,y,1.174),(.962,.937,.942),c,10,.815)
        if not self.coarse:
            for i in range(4):
                self.block((i-1.5)*.401,0,-1.926,.195,.742,.153,OCHRE)
            self.block(0,.37,-2.036,1.628,.179,.114,CHESTNUT)

    def sack(self,x,y,z,r):
        self.lathe((x,y,z),(r,r*1.803,r),CREAM,
                   [(0,.692),(.14,.986),(.532,1),(.77,.563),(.852,.359),(1,.62)],9)
        self.tub(x,y+1.397*r,z,.57*r,.174*r,VERMILION)

    def roundhouse(self,nomad):
        h=2.242 if nomad else 3.26
        wall=IVORY if nomad else 'efaf53'
        colour=INDIGO if nomad else CEDAR
        self.tub(0,0,0,2.092,h,wall)
        for q in (.036,.88):
            self.tub(0,h*q,0,2.153,.208,colour)
        for j in range(10):
            a=math.tau*(j+.5)/10
            if j not in (0,9):
                self.tub(2.026*math.sin(a),.074,-2.026*math.cos(a),.092,h-.174,colour)
        if nomad:
            self.lathe((0,h,0),(2.282,1.592,2.282),IVORY,
                       [(0,.96),(.11,.996),(.446,.862),(.804,.617),(.974,.313),(1,.132)],22)
            self.tub(0,h-.061,0,2.284,.226,GLAZE)
            self.tub(0,h+1.464,0,.878,.221,GLAZE,.716)
            self.ball(0,h+1.733,0,.205,RUBY)
            self.twin_door(0,.041,-2.04,1.197,1.728,False)
            self.standard(-1.968,1.773,-1.001,1.456,GLAZE)
            self.wheel(1.482,.866,-1.684,.877)
        else:
            # Radiating sheaves with a single bound cap.
            if self.coarse:
                self.lathe((0,h,0),(2.49,1.697,2.49),STRAW,[(0,.97),(.164,1),(.95,.143)],12)
            else:
                for j in range(20):
                    a=j*math.tau/20
                    self.band((.31*math.cos(a),h+1.524,.31*math.sin(a)),
                              (2.241*math.cos(a),h+.132,2.241*math.sin(a)),.103,
                              'f4aa36' if j%2 else 'ffbf48',3.69,10)
            self.tub(0,h+1.413,0,.47,.342,CHESTNUT,.636)
            self.ball(0,h+1.773,0,.239,BRASS)
            self.block(0,.366,-2.047,1.552,1.907,.239,CHESTNUT)
            self.block(0,1.051,-2.152,1.62,.169,.179,BRASS)
            for x,z in ((-.943,-2.326),(-1.744,-1.852),(1.298,-2.149)):
                self.sack(x,0,z,.524)

    def bazaar(self):
        # Open trading court with cloth counter and a separate roofed stall.
        i=len(self.p)
        self.market()
        self.move(i,-1.075,0,-.416,-.102,.798)
        i=len(self.p)
        self.cottage()
        self.move(i,1.47,0,.526,.174,.765)
        for j in range(2):
            self.lathe((1.148+j*.772,0,-1.71),(.404,1.07-.304*j,.404),
                       '348889' if j==0 else 'd6783b',[(0,.71),(.521,1),(.85,.52),(1,.608)],10)

    def stable(self):
        B=self.block
        B(0,0,.404,4.48,.354,3.535,GRANITE)
        B(0,.244,1.735,4.137,2.475,.341,CHESTNUT)
        for x in (-2,0,2):
            B(x,.191,-1.196,.341,2.375,.334,CHESTNUT)
            B(x,0,-1.196,.512,.468,.525,CHALK,.936)
        for s in (-1,1):
            B(s*1.97,.224,.285,.35,2.27,3.008,OCHRE)
            B(s,.246,-1.137,1.672,1.056,.201,OCHRE)
        B(0,2.289,.346,4.678,.302,3.47,CEDAR)
        self.roof(0,2.641,.381,5.163,3.989,1.047,'c15d27',hip=1,
                  edge=CEDAR,count=7,rise=.051)
        for s in (-1,1):
            x=s*1.021
            c=CHESTNUT if s>0 else 'f0ad58'
            self.puff((x,1.611,-1.13),(.552,.819,.592),c,10)
            self.puff((x,1.856,-1.669),(.513,.646,.517),c,10)
            self.puff((x,1.559,-2.013),(.472,.303,.42),CREAM,10)
            for sign in (-1,1):
                self.ball(x+sign*.252,1.998,-2.061,.072,BLACK)
                self.ball(x+sign*.171,1.569,-2.39,.046,CEDAR)
                self.band((x+sign*.234,2.18,-1.65),(x+sign*.407,2.708,-1.621),.144,c,.313)
            self.puff((x,2.316,-1.93),(.31,.222,.25),CEDAR)
        B(0,.726,-1.877,4.231,.227,.239,CHESTNUT)
        for s in (-1,1):
            B(s*1.92,0,-1.872,.31,1.165,.317,CHESTNUT)

    def logging(self):
        B=self.block
        for x in (-1.758,1.309):
            for z in (-.802,1.554):
                B(x,0,z,.582,.467,.578,GRANITE)
                B(x,.346,z,.437,2.077,.433,CHESTNUT)
        B(-.223,2.186,.396,3.856,.285,2.996,CEDAR)
        self.roof(-.22,2.543,.384,4.245,3.257,.976,CELADON,
                  count=5,hip=1,rise=.069,edge=CHESTNUT)
        self.lumber(-1.253,-1.746,6)
        self.lumber(-.043,-1.61,5)
        self.pine(2.261,.01,.834,4.69)
        self.tub(1.862,0,-1.236,.596,.705,CHESTNUT)
        self.tub(1.862,.664,-1.236,.575,.09,CREAM)
        self.band((1.594,.787,-1.236),(2.768,1.653,-1.236),.091,OCHRE)
        B(1.713,.737,-1.236,.65,.413,.221,'84858c',.7)


    def cliff(self,x,z,w,h,c,cap=False):
        profile = [(0,1),(.628,.827),(1,.328)] if self.coarse else [
            (0,.818),(.166,1),(.532,.864),(.888,.615),(1,.314)]
        self.lathe((x,0,z),(w,h,w*.937),c,profile,5 if self.coarse else 9,.724)
        if cap:
            self.puff((x,h*.969,z),(w*.462,w*.334,w*.423),'91a057')

    def rocky_site(self, fort):
        B=self.block
        for x,z,w,h,c in ((-.821,.325,1.54,4.886,'877a73'),(1.398,.249,1.302,3.412,'a29180'),
                          (-2.087,-.455,.931,2.944,'b09c87'),(2.118,-.573,.922,1.893,'998677')):
            self.cliff(x,z,w,h,c,fort)
        if fort:
            B(-.211,0,-1.106,2.81,1.952,1.374,CEDAR)
            self.twin_door(-.211,.05,-1.902,1.572,1.614)
            self.roof(-.202,1.957,-1.218,3.245,2.238,.866,GLAZE,hip=.69,rise=.391,
                      thickness=.274,count=6)
            self.standard(-1.571,2.366,-1.421,.991,RUBY)
            for side in (-1,1):
                self.palisade(1.867*side,-1.678,3,1.617)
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
            for i in (-1,0,1):
                self.band((i*.323,3.043,-1.667),(i*.519,4.148-abs(i)*.376,-1.507),
                          .238,'5e91ac',.356,6)
            B(.161,.347,-2.566,1.473,.732,1.167,'7c4430',1.139)
            for j in range(5):
                self.puff((.209+math.cos(j*1.256)*.445,1.141,-2.566+math.sin(j*1.256)*.264),
                          (.363,.382,.311),'687689',7,.784)
            for i in (-1,1):
                self.band((i*.346+.161,.355,-3.339),(i*.346+.161,.355,-3.052),.267,ASH)

    def wharf(self, kind):
        B=self.block
        # Horizontal pier and a separate hull with a curled bow. The gangway
        # and the mooring posts occupy the same footprint at both distances.
        sloop=kind=='Ferry'
        pirate=kind=='Pirates'
        n=4 if self.coarse else 9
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
            self.palisade(1.777,.161,3,1.816)
        elif sloop:
            for u in (-1.214,1.214):
                for z in (-.063,1.709):
                    B(u,.566,z,.289,1.939,.309,LACQUER)
            B(0,2.236,.849,2.938,.223,2.332,CEDAR)
            self.roof(0,2.496,.849,3.517,2.774,.961,GLAZE,count=5,thickness=.271)
        else:
            for u,z in ((-1.322,.258),(-1.462,1.378),(1.373,1.571)):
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
                for u in (-.824,-.174,.396):
                    self.band((u-.075,1.044,-1.592),(u+.075,1.044,-1.592),.731,CREAM)
        else:
            self.tub(.218,.982,-1.593,.121,3.792,CEDAR)
            for i in range(4):
                w=2.683-i*.246
                a=len(self.p)
                B(.218,1.284+i*.694,-1.58,w,.684,.173,RUBY if i in (0,3) else IVORY)
                for p in self.p[a:]:
                    p[2]-=.33*(1-((p[0]-.218)/(w*.5))**2)
                self.band((.218-w*.5,1.954+i*.694,-1.561),(.218+w*.5,1.954+i*.694,-1.561),.063,CHESTNUT)
            self.standard(.218,4.069,-1.59,.747)

    def ruins(self):
        B=self.block
        for x,z,h in ((-1.852,.744,4),(1.724,.732,2),(-1.411,-.936,1),(1.689,-1.124,1)):
            for i in range(h):
                B(x,i*.774,z,1.299,.768,1.304,GRANITE if i%2 else CHALK)
            B(x,h*.774,z,1.316,.216,1.352,ASH)
        self.block(-.137,0,.826,2.963,1.571,1.177,GRANITE)
        self.block(-.751,1.476,.826,1.437,.659,1.175,CHALK)
        a=len(self.p)
        self.roof(0,.09,0,2.947,1.863,.606,GLAZE,count=5,thickness=.233)
        self.move(a,-.622,.043,-1.394,-.254)
        for x,y,z in ((-2.275,3.212,.844),(.882,0,-1.166),(2.19,0,.005)):
            self.puff((x,y+.169,z),(.484,.49,.448),MOSS)
        self.tub(-1.826,3.24,.708,.219,.747,LACQUER)
        self.tub(-1.826,3.824,.708,.251,.164,BRASS)

    def palisade(self,x,z,n,height):
        for i in range(n):
            u=x+(i-(n-1)*.5)*.414
            self.stake((u,0,z),(u,height*(1 if i%2 else 1.109),z),.206)
        self.block(x,height*.386,z-.184,n*.418,.198,.177,CEDAR)

    def fort(self):
        B=self.block
        B(0,0,0,5.25,2.107,3.677,ASH,.849)
        for s in (-1,1):
            self.palisade(1.873*s,-1.767,4,2.677)
            B(s*1.616,1.786,0,.697,.784,3.367,CHESTNUT)
        self.archway(0,-1.864,.805)
        B(0,2.074,0,3.142,1.462,2.48,LACQUER)
        for s in (-1,1):
            B(0,2.661,s*1.223,2.752,.456,.145,CREAM)
            for u in (-.916,0,.916):
                B(u,2.462,s*1.291,.204,.855,.162,CEDAR)
        self.roof(0,3.349,0,4.397,3.304,.979,'49466c',count=6)
        self.standard(-.33,4.227,0,1.043,'ad3433')
        self.emblem(0,3.142,-1.742,.344)

    def encampment(self,kind):
        B=self.block
        if kind in ('Uprising','Revolt'):
            self.tent('ce7822' if kind=='Uprising' else 'a8312d')
            if kind=='Uprising':
                self.war_drum(-1.515,-2.179,1.032)
                for j in range(3):
                    self.sack(1.205+j*.59,0,-1.887,.343)
            else:
                self.spear_rack(-1.874,-2.237,.962)
                self.palisade(1.996,-2.039,4,1.706)
            return
        c={'Bandits':'593849','Refugees':'eab963','Remnants':INDIGO}[kind]
        # Simple ridge tent with solid canvas returns and timber stretchers.
        for s in (-1,1):
            a=len(self.p)
            B(s*1.275,0,0,2.55,3.322,3.828,c)
            for p in self.p[a:]:
                p[1]*=max(.026,1-abs(p[0])/2.58)
            self.band((s*2.59,.139,-1.944),(-s*.309,3.598,-1.944),.137,CHESTNUT)
            self.band((s*2.59,.139,1.947),(-s*.309,3.598,1.947),.137,CHESTNUT)
        self.band((0,3.27,-2.236),(0,3.27,2.236),.173,OCHRE)
        a=len(self.p)
        B(0,0,-1.936,2.251,2.193,.123,BLACK,.117)
        for p in self.p[a:]:
            p[0]*=1.027 if p[1]<.1 else 1
        if kind=='Refugees':
            self.wheel(1.508,.701,-2.073,.707)
            for i in range(3):
                self.sack(-1.837+i*.652,0,-2.139,.447)
            B(-1.126,.033,-2.383,1.846,.389,.438,OCHRE)
        elif kind=='Bandits':
            self.standard(-.379,2.978,0,1.216,'383344')
            for s in (-1,1):
                self.palisade(s*1.854,-1.987,3,1.335)
                self.band((s*.443,1.881,-2.079),(-s*.526,2.821,-2.079),.099,CHALK,.515)
        else:
            self.stonework(2.42,1.774,2,2,z=.24,scale=.812)
            self.standard(-.328,3.051,.606,.977,INDIGO)
            self.band((-1.697,.908,-2.147),(-1.697,.908,-1.83),.857,CHESTNUT)
            self.ring(-1.697,.908,-2.157,.765,.094,ASH)
            self.ball(-1.697,.908,-2.183,.234,BRASS)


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
