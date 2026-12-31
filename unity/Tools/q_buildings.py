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


# A common material palette across terraces, market stalls and neutral sites.
# Keep gold in narrow accents. Tile shades progress from a
# dark under-eave to a sunlit lip and a cooler ridge.
INK, NIGHT, SLATE, RAIN = '352430', '293744', '4c6176', '8298a0'
PLUM, CEDAR, CHESTNUT, OCHRE = '59232a', '6d3627', 'a65533', 'ce8044'
BRASS, GILT, CREAM, IVORY = 'd68830', 'ffc552', 'ffdb91', 'ffe8be'
RUBY, VERMILION, CORAL = 'af2927', 'cb3826', 'e45c36'
ASH, GRANITE, CHALK = '686074', '999098', 'd6c7b8'
MOSS, BUD, JADE = '49844d', '9bb343', '267758'
BLUE, LAKE, SEA = '30588c', '58aaa7', '285e72'
CELADON, TEAL, CLAY, WALNUT = '348465', '23757b', 'ce6235', '7f3e29'
STONE = ('bdb2ab','afaaac','cbbdb1','9f9bac','b2a7a0')
TILE = {
    TEAL: ('143749','216372','2a8c87','67beaa'),
    CLAY: ('762f2a','ad4229','ec7834','ffb656'),
    SLATE: ('253142','394c60','6385a2','9dbdc3'),
    NIGHT: ('242737','324458','526580','8b9fb2'),
    CELADON: ('123b3a','1c674e','44a675','a4d886'),
}



def tone(colour, factor):
    return bytes(min(255, round(c * factor)) for c in bytes.fromhex(colour)).hex()


class House(Kit):
    """Local coordinates for an individual model. Y is up and the entry faces -Z."""

    def __init__(self, coarse):
        super().__init__()
        self.coarse = coarse
        self.capital = False
        self.portals = []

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
        profile = [(0, 1), (1, tip)] if self.coarse or (not self.capital and r<.163) else [
            (0, .82), (edge, 1), (1-edge, tip), (1, .82*tip)]
        start = len(self.p)
        if self.coarse:
            sides = 5
        elif r < .163:
            sides = min(sides, 6)
        self.lathe((0,0,0), (r, length, r), c, profile, sides)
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
        self.lathe((x,y,z),(r,1.14*r,r),'ea4c2b',profile,9)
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
        if not self.coarse:
            self.ring(0,1,-.527,.685,.059,BRASS)
            for j in range(10):
                t = math.tau*j/10
                self.pin(.553*math.cos(t),1+.553*math.sin(t),-.547,.046,CHESTNUT)
        self.move(a,x,0,z,.674,size)

    def tub(self,x,y,z,r,h,c,top=1):
        if not self.capital and (r < .231 or h < .207):
            self.lathe((x,y,z),(r,h,r),c,[(0,1),(1,top)],6 if r<.231 else 9)
        else:
            super().tub(x,y,z,r,h,c,top)

    def slat(self,x,y,z,w,h,d,c,taper=1):
        """Timber strips and inlaid motifs have square ends."""
        a = len(self.p)
        self.c.extend([bytes.fromhex(c)]*8)
        for v,scale in ((0,1),(h,taper)):
            for u,t in ((-1,-1),(1,-1),(1,1),(-1,1)):
                self.p.append([x+u*w*.5*scale,y+v,z+t*d*.5*scale])
        self.f.extend(((a,a+1,a+2),(a,a+2,a+3),(a+4,a+6,a+5),(a+4,a+7,a+6)))
        for i in range(4):
            b,d = a+i,a+(i+1)%4
            self.f.extend(((b,b+4,d),(d,b+4,d+4)))

    def block(self,x,y,z,w,h,d,colour,taper=1):
        if self.coarse or min(w,d,h)<.241:
            self.slat(x,y,z,w,h,d,colour,taper)
            return
        # Cut the eight corners of the box without rounding its entire face.
        r = min(w,d,h,.64)*.124
        rings = []
        levels = ((0,r),(r,0),(h-r,0),(h,r))
        if not self.capital and min(w,h,d)<.51:
            levels = ((0,0),(h,0))
        for dy,inset in levels:
            f = 1+(taper-1)*dy/h
            rx,rz = w*.5*f-inset,d*.5*f-inset
            c = min(r,rx*.51,rz*.51)
            rings.append([(x+u,y+dy,z+v) for u,v in (
                (-rx+c,-rz),(rx-c,-rz),(rx,-rz+c),(rx,rz-c),
                (rx-c,rz),(-rx+c,rz),(-rx,rz-c),(-rx,-rz+c))])
        self.ribbon(rings,colour,True)

    def pin(self,x,y,z,r,c):
        self.lathe((x,y,z),(r,r,r),c,[(-.78,.526),(-.24,1),(.35,.779)],6,axis=2)

    def seam(self, path, radius, colour, sides=6):
        """Follow a curled ridge or awning seam without joints at each bend."""
        p = np.asarray(path,float)
        axis = np.gradient(p,axis=0)
        axis /= np.linalg.norm(axis,axis=1)[:,None]
        guide = np.array((0,1,0)) if abs(axis[0,1])<.96 else np.array((0,0,1))
        rows = []
        radii = np.broadcast_to(radius,len(p))
        for k,normal in enumerate(axis):
            edge = np.cross(normal,guide)
            edge /= np.linalg.norm(edge)
            guide = np.cross(edge,normal)
            rows.append([p[k]+radii[k]*(edge*math.cos(v)-guide*math.sin(v))
                         for v in (i*math.tau/sides for i in range(sides))])
        self.ribbon(rows,colour)

    def bake(self,lo=None,hi=None):
        v,f = super().bake(lo,hi)
        # The atlas uses a shared vertex-colour shader. Bake soft occlusion,
        # contact and warm edge light into RGB, with no extra runtime pass.
        p = v['p'].astype(float)
        p = (p-p.min(0))/np.ptp(p,axis=0).max()
        n = v['n'].astype(float)
        tint = np.frombuffer(b''.join(self.c),'u1').reshape(-1,3).astype(float)
        f3 = f.reshape(-1,3)
        # Project the closed solids into a small set of local depth maps.
        # Sample at a density proportional to each triangle's projected span.
        tris = p[f3]
        span = np.ptp(tris,axis=1).max(1)
        samples = [p]
        # Span is in normalized object space. Sample roughly once per texel,
        # and reuse the vertices of triangles smaller than a texel.
        pixels_per_unit = 82
        density = pixels_per_unit + 10
        for step in (2,4,8,16,32,64):
            large = span > .5*step/density
            patch = tris[large & ((span<=step/density) | (step==64))]
            if not len(patch):
                continue
            i,j = np.tril_indices(step+1)
            basis = np.column_stack((step-i,i-j,j))/step
            samples.append((basis @ patch).reshape(-1,3))
        samples = np.vstack(samples)
        weight = np.zeros(len(n))
        occluded = np.zeros(len(n))
        a,b,c = samples.T
        for j in range(10):
            angle = math.tau*j/10
            u = np.array([math.cos(angle),0,math.sin(angle)])
            lift = .87 if j%2 else .37
            sun = np.array([-u[2]*math.cos(lift),math.sin(lift),u[0]*math.cos(lift)])
            t = np.cross(u,sun)
            depth = a*sun[0]+b*sun[1]+c*sun[2]
            # 82*sqrt(3) fits to either side of the origin at (143,143).
            xx = np.rint((a*u[0]+c*u[2])*pixels_per_unit).astype(int)+143
            yy = np.rint((a*t[0]+b*t[1]+c*t[2])*pixels_per_unit).astype(int)+143
            index = xx+288*yy
            buf = np.full(288*288,-3.)
            np.maximum.at(buf,index,depth)
            gap = buf[index[:len(n)]]-depth[:len(n)]
            light = np.maximum(0,n[:,0]*sun[0]+n[:,1]*sun[1]+n[:,2]*sun[2]+.14)
            weight += light
            occluded += light*np.clip((gap-.012)*35,0,1)
        ao = occluded/np.maximum(.1,weight)
        gain = 1.015+.065*n[:,1]-.127*np.exp(-p[:,1]*20)
        shadow = (.22 if self.coarse else .265)*ao
        hue = gain[:,None]-shadow[:,None]*np.array([1.08,1,.78])
        v['c'][:,:3] = np.clip(tint*hue,0,255)
        return v,f

    def turn(self, start, angle, x=0, y=0):
        cs, sn = math.cos(angle), math.sin(angle)
        for p in self.p[start:]:
            u, v = p[0]-x, p[1]-y
            p[0], p[1] = x+cs*u-sn*v, y+sn*u+cs*v

    def disc(self, x, y, z, r, c, d=.085):
        if self.coarse and r>.5:
            self.lathe((x,y,z),(r,r,d),c,[(-.5,1),(.5,1)],8,power=.795,axis=2)
            return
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

    def canopy(self,x,y,z,w,d,h,colour,hip=.5,sweep=.31,trim=None,royal=False):
        """Swept tiled hip roof. The corrugation and scalloped edge share
        vertices with the glazed surface, so seams cannot open on rotation."""
        shades = TILE.get(colour,(tone(colour,.508),tone(colour,.78),
                                 tone(colour,1.08),tone(colour,1.32)))
        if self.coarse:
            ribs = (4,3) if royal else (3,2)
            intervals = 1
        else:
            ribs = (12,8) if royal else (8,5) if w>=4.25 else (6,4)
            intervals = 4 if royal or self.capital else 3
        width = min(h*.178,w*.047)
        def point(side,t,v):
            dx,dz = ((v,-1),(1,v),(-v,1),(-1,-v))[side]
            xx = x+dx*w*.5*(1-t*(1-hip))
            zz = z+dz*d*.5*(1-.946*t)
            corner = (dx*dz)**4
            yy = y+h*(t*(.361+.639*t)+sweep*corner*(1-.693*t))
            return (xx,yy,zz)
        rows, paint = [], []
        levels = [(0,-1), (0,0), (.535,0), (1,0)] if self.coarse else [
            (0,-1.46),(0,-.942),(0,-.27),(0,0),(.069,0),(.274,0),
            (.54,0),(.791,0),(.949,0),(1,0)]
        if not self.capital and not self.coarse:
            levels = [levels[i] for i in (0,1,3,4,6,9)]
        for t,dy in levels:
            row = []
            for side in range(4):
                count = ribs[side%2]
                for i in range(count*intervals):
                    v = i*2/(count*intervals)-1
                    ex,ey,ez = point(side,t,v)
                    if dy<0:
                        scale = .938 if dy<-.989 else 1
                        ex,ez = x+(ex-x)*scale,z+(ez-z)*scale
                    relief = (1.,.35,.17,.34)[i%intervals] if not self.coarse else .39
                    if dy>=-.27:
                        ey += width*(.387*relief-.086)*(1-.474*t)
                    if dy<-.9:
                        c = shades[0]
                    elif dy<0:
                        c = tone(shades[1],1.16)
                    elif t==0:
                        c = shades[2] if self.coarse else shades[3]
                    elif t>.9:
                        c = shades[1]
                    else:
                        c = tone(shades[2],1.02-.144*t)
                    scale = (1,.996,.944,.971,.936,1.021)[(i//intervals)%6]
                    shade = 1 if self.coarse else (.841+.223*relief)*scale
                    paint.append(bytes.fromhex(tone(c,shade)))
                    row.append((ex,ey+dy*width,ez))
            rows.append(row)
        a = len(self.p)
        self.ribbon(rows,colour,True)
        # The end caps occupy the final two vertices.
        self.c[a:-2] = paint
        self.c[-2] = bytes.fromhex(shades[0])
        ridge = trim or shades[0]
        if self.coarse and not (self.capital or colour in (CELADON,TEAL)):
            if colour==CLAY:
                self.slat(x,y+h-.034,z,w*hip*1.046,width*.996,width*1.137,ridge)
            return
        path = [(x+.555*w*hip*v,y+h+(v**4)*h*.125+width*.148,z)
                for v in np.linspace(-1,1,5 if self.coarse else 9)]
        self.seam(path,width*.752,ridge,4 if self.coarse else 8)
        for i in range(4):
            path = []
            for t in np.linspace(0,1,3 if self.coarse else 6):
                px,py,pz = point(i,t,-1)
                path.append((px,py+width*.297,pz))
            self.seam(path,np.linspace(width*.61,width*.456,len(path)),ridge,
                      4 if self.coarse else 5)
            if self.coarse:
                continue
            px,py,pz = path[0]
            sx,sz = (1 if px>x else -1),(1 if pz>z else -1)
            self.seam([(px,py,pz),(px+sx*.47*width,py+.385*width,pz+sz*.47*width),
                       (px+sx*.704*width,py+1.284*width,pz+sz*.704*width)],
                      [width*.69,width*.61,width*.201],GILT if royal else ridge)
        for s in (-1,1):
            x0 = x+s*.53*w*hip
            y0 = y+h+.106*h
            if royal:
                # Upturned chiwen and the small gold collars at the ridge ends.
                path = [(x0+s*u*width,y0+v*width,z) for u,v in (
                    (-.6,-.14),(.5,.318),(1.04,1.321),(.827,2.35),(.193,2.965))]
                self.seam(path,[.79*width,1.006*width,.806*width,.507*width,.122*width],
                          GILT,4 if self.coarse else 9)
                if not self.coarse:
                    self.pin(x0+s*width*.501,y0+.54*width,z-.896*width,width*.602,BRASS)
            elif not self.coarse:
                self.band((x0-s*.371*width,y0,z),(x0+s*.73*width,y0,z),width*.919,
                          BRASS if trim else shades[1])

    def steps(self, x,z,w,h,depth,n=3):
        for i in range(n):
            self.block(x,0,z-depth*(.5+i)/n,w-.184*(n-1-i),
                       h*(n-i)/n,depth/n+.033,CHALK if i%2 else 'e9ded2')

    def panes(self,x,y,z,w,h,cols=2):
        B = self.slat
        B(x,y,z,w,h,.128,CEDAR)
        B(x,y+h*.094,z-.066,w*.867,h*.817,.074,'ffc369')
        if self.coarse:
            return
        for i in range(1,cols):
            B(x+w*.881*(i/cols-.5),y+h*.057,z-.116,.054,h*.878,.062,WALNUT)
        for level in (.344,.714):
            B(x,y+h*level,z-.115,w*.916,.044,.064,WALNUT)
        B(x,y,z-.07,w+.104,.087,.231,BRASS)

    def crest(self,x,y,z,r):
        # A double antler cut out of the brass face, repeated on the command tent.
        self.disc(x,y,z,r,BRASS,.107)
        if self.coarse:
            return
        self.disc(x,y,z-.062,.878*r,TEAL,.065)
        self.ring(x,y,z-.088,.861*r,.099*r,GILT)
        for s in (-1,1):
            self.seam([(x+u*s*r,y+v*r,z-.146) for u,v in
                       ((.017,-.519),(.194,-.181),(.538,.082),(.577,.45))],
                      [.094*r,.124*r,.108*r,.062*r],GILT)
            self.band((x+s*.366*r,y-.063*r,z-.146),(x+s*.242*r,y+.403*r,z-.148),
                      .088*r,GILT,.785,6)
        self.pin(x,y-.158*r,z-.157,r*.157,GILT)

    def portal(self,x,y,z,r,opening=False):
        a = len(self.p)
        self.arch(0,0,0,1.139,.91,.361,'857467')
        self.arch(0,0,-.138,1.007,.917,.252,INK)
        if not opening:
            self.arch(0,.001,-.226,.918,.898,.196,RUBY)
            self.arch(0,.003,-.311,.855,.879,.118,VERMILION)
            self.slat(0,0,-.392,.038,1.711,.058,PLUM)
            if not self.coarse:
                for s in (-1,1):
                    for k in (.28,.6):
                        self.slat(s*k,0,-.372,.027,1.725-k*.54,.031,RUBY)
                    for h in (.339,1.233):
                        for i in (.179,.441,.696):
                            self.pin(s*i,h,-.424,.058,GILT)
                    self.plaque(.252*s,.895,-.409,.25,BRASS)
                    self.ring(.252*s,.776,-.498,.147,.039,GILT)
        self.portals.append((a,len(self.p)))
        if not self.coarse:
            for s in (-1,1):
                for j in range(2):
                    self.block(1.108*s,.447*j,-.152,.299,.438,.321,STONE[2-j])
            for i in range(9):
                theta = (i+.5)*math.pi/9
                b = len(self.p)
                self.block(0,.954,-.174,.375,.306 if i!=4 else .394,.366,STONE[i%3])
                self.turn(b,theta-math.pi/2)
                self.move(b,y=.886)
        self.move(a,x,y,z,scale=r)

    def arcade(self,x,z,w,d,h, *, paint=VERMILION, paper=IVORY, balcony=False):
        B = self.slat
        B(x,0,z,w,.213,d,PLUM)
        B(x,.169,z,w*.95,h-.21,d*.961,paper)
        B(x,h-.252,z,w+.134,.269,d+.145,CEDAR)
        if self.coarse:
            B(x,.206,z-d*.494,w*.698,h*.484,.081,CREAM)
            return
        for face in range(4):
            a = len(self.p)
            b,t = (w,d) if face%2==0 else (d,w)
            self.panes(0,.258,-t*.481,b*.703,h-.526,4 if b>2.2 else 3)
            B(0,h-.288,-t*.503,b,.122,.138,BRASS)
            for s in (-1,1):
                B(s*b*.467,.018,-t*.487,.164,h,.171,paint)
                B(s*b*.338,h-.227,-t*.523,.266,.229,.265,paint)
                B(s*b*.338,h-.133,-t*.584,.434,.153,.245,GILT)
            # The side hips cut through the gallery at the corners.
            if balcony and face%2 == 0:
                B(0,.066,-t*.619,b+.074,.113,.146,paint)
                B(0,.662,-t*.619,b+.074,.098,.146,paint)
                for i in range(7):
                    B((i-3)*b*.163,.063,-t*.619,.084,.73,.091,paint)
            self.move(a,x,0,z,face*math.pi/2)

    def tower(self,x,z,scale):
        a = len(self.p)
        self.arcade(0,0,2.872,2.307,1.679)
        self.canopy(0,1.757,0,4.315,3.679,1.249,SLATE,hip=.484,sweep=.393,trim=NIGHT)
        self.move(a,x,0,z,scale=scale)

    def ashlar(self,x,y,z,w,h,depth,cols,rows):
        # Stagger the courses. Backing stays visible in the recessed mortar joints.
        self.slat(x,y,z,w,h,depth,STONE[1] if self.coarse else '766563')
        if self.coarse:
            return
        for j in range(rows):
            for i in range(cols+j%2):
                lo = max(0,i-.5*(j%2))
                hi = min(cols,i+1-.5*(j%2))
                u = (lo+hi)*.5/cols-.5
                self.block(x+w*u,y+j*h/rows+.015,z-.064,
                           w*(hi-lo)/cols-.031,h/rows-.029,depth,STONE[(i+3*j)%5])

    def palace(self):
        self.capital = True
        # The upper hall and lower gallery are recessed behind the gate. Leave
        # a courtyard on either side and keep both ends clear of the avenue.
        B = self.block
        B(0,0,.012,7.91,.442,6.121,ASH,.953)
        B(0,.351,.012,7.581,1.458,5.8,GRANITE,.923)
        B(0,1.703,.011,7.27,.263,5.712,CHALK)
        B(0,1.935,.123,6.884,.151,5.052,'c79772')
        for side in (-1,1):
            x = side*2.762
            self.ashlar(x,.153,-2.791,2.226,1.684,.373,2,3)
            a = len(self.p)
            self.ashlar(0,.364,-3.598,5.503,1.36,.289,4,3)
            self.move(a,angle=side*math.pi/2)
            B(x,1.809,-2.29,2.328,.281,1.441,CHALK)
            for j in (-1,0,1):
                B(x+j*.722,2.029,-2.681,.478,.469,.49,IVORY)
            if not self.coarse:
                for j in range(4):
                    B(side*3.414,1.912,-1.376+1.073*j,.416,.509,.744,CHALK)
        B(0,0,-2.526,3.584,2.421,1.491,ASH,.934)
        self.portal(0,.311,-3.331,1.181)
        self.steps(0,-3.568,2.607,.441,1.146,4)
        for s in (-1,1):
            a = len(self.p)
            B(s*1.409,0,-4.065,.301,.528,1.324,CHALK)
            for p in self.p[a:]:
                p[1] *= .944+.526*(p[2]+4.065)
            B(s*1.53,.262,-3.388,.372,2.574,.463,VERMILION)
            B(s*1.53,.263,-3.388,.489,.457,.536,CHALK)
        # Gate porch and the bronze-framed fascia.
        B(0,2.743,-2.668,3.967,.207,1.967,PLUM)
        self.canopy(0,2.978,-2.562,4.642,2.901,.884,TEAL,.669,.325,BRASS)
        self.crest(0,2.643,-3.989,.424)
        for s in (-1,1):
            self.lantern(s*1.587,2.171,-3.928,.277)
        a = len(self.p)
        self.arcade(0,.676,4.314,3.221,2.126,paper='f0a053')
        self.move(a,y=2.014)
        self.canopy(0,4.268,.558,6.668,4.96,1.168,TEAL,.477,.382,BRASS)
        a = len(self.p)
        self.arcade(0,.571,3.811,3.193,2.158,paper=RUBY,balcony=True)
        self.move(a,y=4.096)
        self.canopy(0,6.386,.507,5.357,3.941,1.536,TEAL,.501,.405,BRASS,True)
        for s in (-1,1):
            self.slat(s*2.956,.674,-3.049,.637,1.263,.187,RUBY)
            if not self.coarse:
                self.lantern(2.13*s,3.484,-1.531,.298)
                self.slat(s*2.956,1.758,-3.055,.803,.107,.242,GILT)
                self.plaque(s*2.956,1.297,-3.155,.367,GILT)
                self.slat(s*2.137,2.02,-1.118,.363,2.254,.363,VERMILION)

    def blossom(self,x,y,z,scale,green=False):
        a = len(self.p)
        self.band((0,0,0),(-.249,1.681,.12),.197,WALNUT,.67)
        self.band((-.206,1.379,.112),(.346,2.684,.163),.148,CEDAR,.51)
        self.band((-.213,1.141,.114),(-.719,2.052,-.27),.136,CEDAR,.48)
        shades = ('3e7340','74a639','a6c840') if green else ('a94321','ea7726','ffba32')
        for u,v,t,r,k in ((.158,2.451,.112,1.054,0),(-.613,2.148,-.147,.743,1),
                          (.757,2.324,-.113,.693,1),(-.217,3.019,.14,.847,2)):
            self.puff((u,v,t),(r,r*.804,r*.886),shades[k],8)
        if not self.coarse:
            for u,v,t,r in ((.046,2.39,-.76,.567),(.503,2.859,-.439,.53),(-.524,2.683,-.416,.484)):
                self.puff((u,v,t),(r,r*.819,r*.943),shades[1+(u>0)],7)
                for s in (-1,1):
                    self.sprout((u,v+.177,t-.216),(u+s*.398,v+.482,t-.357),.134,shades[2])
        self.move(a,x,y,z,scale=scale)

    def herb_pot(self,x,y,z,scale):
        a = len(self.p)
        self.lathe((0,0,0),(.488,.733,.488),CLAY,
                   [(0,.774),(.313,1),(.712,.958),(.887,.795),(1,.904)],9)
        if not self.coarse:
            self.tub(0,.59,0,.432,.086,BRASS)
        for j in range(3 if self.coarse else 6):
            t = j*2.396
            self.sprout((0,.59,0),(.7*math.cos(t),1.23+.315*math.sin(2*t),.66*math.sin(t)),
                        .214,BUD if j%2 else MOSS)
        self.move(a,x,y,z,scale=scale)

    def timber_door(self,x,y,z,scale,paint):
        a = len(self.p)
        self.block(0,0,0,1.491,1.916,.231,CEDAR)
        for s in (-1,1):
            self.block(.317*s,.029,-.107,.604,1.717,.155,paint)
            if not self.coarse:
                self.slat(.423*s,.074,-.181,.031,1.623,.022,CEDAR)
                self.pin(.197*s,.873,-.226,.099,BRASS)
                self.ring(.197*s,.769,-.261,.119,.034,GILT)
        self.move(a,x,y,z,scale=scale)

    def gable(self,x,z,w,d,h,colour=NIGHT,wing=False):
        a = len(self.p)
        B = self.slat
        self.block(0,0,0,3.381,.413,2.961,GRANITE)
        B(0,.336,0,3.167,2.159,2.774,IVORY)
        B(0,.389,0,3.292,.163,2.903,CHESTNUT)
        B(0,2.231,0,3.662,.261,3.019,CEDAR)
        for s in (-1,1):
            B(s*1.54,.118,-1.379,.222,2.234,.213,CEDAR)
            if not self.coarse:
                B(s*1.54,.06,-1.379,.406,.448,.42,CHALK)
                B(s*1.54,2.118,-1.41,.418,.186,.483,OCHRE)
                b = len(self.p)
                self.panes(0,.873,-1.596,1.655,1.136,3)
                self.move(b,angle=math.pi*.5*s)
        if wing:
            self.panes(0,.768,-1.417,2.119,1.273,4)
        else:
            self.timber_door(-.127,.295,-1.411,1,CHESTNUT)
            self.steps(-.127,-1.439,1.78,.322,.833,2)
            if not self.coarse:
                self.lantern(-1.196,1.75,-1.757,.25)
                self.panes(.997,.961,-1.416,.658,.937)
        self.canopy(0,2.577,0,4.187,3.717,1.217,colour,.754,.194)
        self.move(a,x,0,z,scale=(w/4.22,h/4.09,d/3.817))

    def cottage(self):
        self.gable(-.643,.192,4.42,3.924,4.336,CLAY)
        self.gable(1.711,-.521,2.237,2.786,2.761,CLAY,True)
        self.blossom(1.979,0,1.193,1.028,True)
        self.herb_pot(.597,0,-1.919,.939)
        if not self.coarse:
            self.fence(1.768,-2.025,3,.577)
            self.puff((-2.054,.216,-1.524),(.557,.387,.548),MOSS)
            self.puff((-2.446,.192,-1.728),(.391,.307,.409),BUD)
            self.slat(-.778,2.127,-1.591,.796,.335,.129,RUBY)
            self.plaque(-.778,2.294,-1.673,.215,GILT)

    def shop(self):
        # Two-storey herb dispensary with a suspended calabash and leaf crest.
        B = self.slat
        self.block(.25,0,0,4.401,.384,3.578,ASH)
        self.arcade(.25,0,4.031,3.215,2.813,paint=RUBY)
        self.timber_door(.25,.244,-1.798,1.167,VERMILION)
        self.steps(.25,-1.782,2.141,.282,1.077,2)
        self.canopy(.25,2.876,.038,5.38,4.445,1.216,CELADON,.441,.287,TEAL)
        a = len(self.p)
        self.arcade(.25,.403,2.902,2.103,1.547,paint=RUBY)
        self.move(a,y=2.853)
        self.canopy(.25,4.53,.407,4.117,3.185,1.186,CELADON,.583,.271,BRASS)
        B(.25,1.957,-2.203,1.496,.829,.182,PLUM)
        self.block(.25,2.041,-2.272,1.318,.664,.119,CREAM)
        for s in (-1,1):
            self.sprout((.25,2.189,-2.378),(.25+s*.391,2.492,-2.381),.156,JADE)
        B(-2.004,2.433,-1.974,1.771,.149,.204,CEDAR)
        B(-1.74,2.381,-1.693,.283,.239,.897,CEDAR)
        self.tub(-2.596,1.943,-1.965,.062,.699,RUBY)
        self.puff((-2.596,1.049,-1.965),(.549,.563,.53),GILT,11)
        self.puff((-2.596,1.794,-1.965),(.381,.426,.371),BRASS,11)
        self.tub(-2.596,1.387,-1.965,.366,.151,RUBY)
        self.herb_pot(1.824,.047,-1.939,1.231)
        if not self.coarse:
            self.herb_pot(-1.193,.047,-1.937,.681)
            for i in range(3):
                for j in range(3):
                    B(2.337,.356+.431*j,(i-1)*.663,.177,.392,.63,CHESTNUT)
                    self.pin(2.434,.552+.431*j,(i-1)*.663,.091,GILT)
            self.lantern(2.079,2.221,-2.148,.252)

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
        if not self.coarse:
            for sign in (-1,1):
                for t in (-.92,.92):
                    self.seam([(0,3.476,t),(.781*sign,1.993,t),
                               (2.055*sign,.537,t),(2.394*sign,.122,t)],.064,CREAM,5)
                    self.tub(2.374*sign,0,t,.103,.407,CEDAR)
        self.move(a,x,0,z,scale=scale)

    def barracks(self):
        # Octagonal command marquee. The lower wall bows in slightly above
        # the skirting, and the upper seams follow the sag of the silk.
        profile = [(0,2.684),(.376,2.58),(2.614,2.084),(2.797,2.306),
                   (3.03,2.277),(3.132,2.061),(3.461,1.199),(4.279,.333)]
        if not self.coarse:
            profile[2:2] = [(1.499,2.253),(2.241,2.103)]
            profile[-1:-1] = [(3.792,.722)]
        rows = []
        for h,r in profile:
            row = []
            for j in range(8):
                for u in ([0] if self.coarse else (0,.25,.5,.75)):
                    t = j*math.pi/4
                    sag = 1-(2*u-1)**2
                    px = r*(u*2-1)*.4142
                    pz = -r*(1+.046*sag)
                    row.append((px*math.cos(t)-pz*math.sin(t),h*(1-.027*sag),
                                .219+px*math.sin(t)+pz*math.cos(t)))
            rows.append(row)
        a = len(self.p)
        self.ribbon(rows,BLUE,True)
        for i,(y,_) in enumerate(profile):
            for j in range(len(rows[0])):
                shade = (NIGHT if y<.375 else BRASS if 2.79<y<2.9 else
                         CREAM if 2.99<y<3.1 else '365c8c' if y>3.1 else BLUE)
                self.c[a+i*len(rows[0])+j] = bytes.fromhex(tone(shade,1.108 if (j//4)%2 else .965))
        if self.coarse:
            for j in range(8):
                self.seam([rows[i][j] for i in (0,4,5,-1)],.113,CREAM,4)
        else:
            for j in range(0,len(rows[0]),4):
                self.seam([row[j] for row in rows],.084,CREAM)
                x,_,z = rows[0][j]
                self.tub(x,.036,z,.137,.572,CHESTNUT,.838)
                self.tub(x,.432,z,.141,.125,BRASS)
        self.pennant(0,3.762,.219,2.915,VERMILION)
        self.tub(0,4.04,.219,.499,.291,BRASS,.746)
        self.arch(0,0,-2.412,1.167,.984,.237,INK)
        for s in (-1,1):
            path = [(s*u,v,-2.646+.105*v) for u,v in ((1.035,.04),(.905,.849),
                    (.931,1.035),(.583,1.634),(.096,1.984))]
            self.seam(path,[.361,.168,.204,.329,.338],IVORY,6 if self.coarse else 10)
            self.tub(.905*s,.778,-2.554,.226,.233,RUBY)
        self.block(0,2.016,-2.21,2.661,.821,.614,BLUE)
        self.crest(0,2.502,-2.592,.537)
        self.war_drum(-1.978,-2.343,1.113)
        self.spear_rack(2.196,-2.496,.984)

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
        a = len(self.p)
        self.lathe((0,0,0),(.346,.937,.323),'9fa938',
                   [(0,.678),(.654,1),(.938,.432)],6)
        if self.coarse:
            self.puff((0,1.031,0),(.529,.417,.445),GILT)
        else:
            for j in (-1,0,1):
                self.sprout((.14*j,.097,0),(.541*j,1.142-.187*abs(j),-.372),
                            .176,MOSS if j==-1 else BUD)
                u = j*.297
                top = 1.624-.211*abs(j)
                path = [(u+v,top-h,j*.093) for v,h in
                        ((-.106,1.247),(-.063,.316),(.117,.067),(.291,0),(.534,.111))]
                self.seam(path,[.05,.096,.121,.102,.035],GILT if j else 'ffdc56',5)
                for dv,dh in ((-.035,.357),(.156,.122)):
                    self.pin(u+dv,top-dh,j*.093-.086,.088,'ffdf61')
        self.move(a,x,y,z,.375*math.sin(index),.974+.117*math.sin(2*index))

    def farm(self):
        B = self.slat
        self.block(0,0,0,6.654,.416,4.867,WALNUT,.977)
        B(0,.257,0,6.5,.202,4.714,LAKE)
        for i in range(3):
            z = (i-1)*1.47
            h = .574+.212*i
            x = -1.213-.101*i
            B(x,.217,z,3.929-.198*i,h-.129,1.64,'b57939',.962)
            B(x,h,z,3.836-.181*i,.154,1.513,'949f34')
            for j in range(3):
                self.rice(x+(j-1)*(1.124-.048*i),h+.062,z,i*3+j)
            if not self.coarse:
                # Stagger shorter shoots along the front edge of each terrace.
                for side in (-1,1):
                    start = len(self.p)
                    self.rice(0,0,0,10+i*2+side)
                    self.move(start,x+side*.56,h+.065,z-.49,side*.43,.58)
        for z in (.448,1.547):
            self.band((1.097,.382,z),(1.858,1.737,z),.13,CEDAR)
            self.band((2.689,.382,z),(1.858,1.737,z),.131,CEDAR)
        self.wheel(1.858,1.748,.991,1.314,True)
        # Straw sentry at the point where the channel meets the paddy.
        x,z = 1.198,-1.233
        self.tub(x,.319,z,.112,2.362,WALNUT)
        self.band((x-.876,1.784,z),(x+.876,1.784,z),.103,CHESTNUT)
        self.tub(x,1.186,z,.428,.716,IVORY,.773)
        self.ball(x,2.264,z,.406,CREAM)
        self.tub(x,1.821,z,.377,.192,RUBY)
        self.lathe((x,2.471,z),(.734,.511,.734),BRASS,[(0,.834),(.111,1),(1,.163)],10)
        if not self.coarse:
            for s in (-1,1):
                self.pin(x+s*.176,2.294,z-.365,.061,INK)
                self.band((x+s*.247,1.766,z),(x+s*.647,1.766,z),.197,IVORY)
            self.seam([(x+.279,1.926,z),(x+.564,1.566,z-.231),(x+.813,1.472,z-.272)],
                      [.077,.127,.042],RUBY)
            for i in range(7):
                self.block((i-3)*.942,.172,-2.211,.913,.469,.456,
                           OCHRE if i%3 else CHESTNUT)
            for i in range(3):
                B(2.303-.434*i,.459,-1.732+.558*i,.814,.029,.094,'a7e0be')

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

    def awning(self,x,y,z,w,d,colour):
        # Roll a striped awning over the timber rail and scallop its hem.
        for j in range(7):
            rows = []
            for f in ([-.5,0,.5] if self.coarse else [-.5,-.43,-.312,0,.312,.43,.5]):
                sag = .134*(1-(2*f)**4)
                path = [(0,.279),(-.663,-.364),(-1,-.509),(-1,-.786-sag),
                        (-.937,-.803-sag),(-.923,-.588),(-.59,-.404),(0,.126)]
                rows.append([(x+(j-3+f)*w/7,y+v,z+t*d) for t,v in path])
            self.ribbon(rows,colour if j%2==0 else IVORY,True)

    def market(self):
        B = self.slat
        self.block(0,0,.195,4.679,.294,3.774,GRANITE)
        B(0,.212,1.347,3.968,2.696,.266,CEDAR)
        for s in (-1,1):
            for v in (-.694,1.338):
                B(s*1.972,.203,v,.304,3.026,.304,CHESTNUT)
                self.block(s*1.972,.133,v,.466,.566,.466,CHALK)
            B(s*1.972,3.018,.331,.383,.274,2.674,CEDAR)
            B(s*1.972,1.949,-1.237,.177,.216,1.563,CHESTNUT)
            if not self.coarse:
                self.band((s*1.972,1.314,-.627),(s*1.972,2.031,-1.797),.092,CEDAR)
        self.panes(0,1.198,1.216,3.184,1.537,6)
        self.canopy(0,3.375,.458,5.087,3.176,1.331,NIGHT,.727,.194)
        self.awning(0,3.027,-.854,4.738,1.499,VERMILION)
        self.band((-2.596,2.396,-2.113),(2.596,2.396,-2.113),.121,OCHRE)
        self.block(0,.175,-1.421,3.956,.789,1.226,WALNUT)
        B(0,.831,-1.465,4.213,.176,1.358,OCHRE)
        for i,c in enumerate((RUBY,BUD,'f8941c')):
            self.basket((i-1)*1.281,-1.846,c,.979,.612)
        self.basket(-2.213,-2.136,GILT,r=.512)
        B(2.515,2.776,-.656,1.487,.172,.191,CHESTNUT)
        B(2.799,1.131,-.647,.831,1.741,.112,RUBY)
        B(2.799,1.231,-.658,.624,1.376,.143,BRASS)
        if not self.coarse:
            self.ring(2.799,2.018,-.749,.229,.056,GILT)
            self.plaque(2.799,2.018,-.778,.16,RUBY)
            self.lantern(-2.438,1.829,-2.191,.251)
            for i in range(11):
                B((i-5)*.351,.193,-2.051,.293,.632,.085,CHESTNUT)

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
        # Open smithy. The hoist and suspended ingot cantilever over the
        # timber yard, with a separate coal-fired kiln at the other end.
        B = self.slat
        self.block(0,0,.169,5.458,.336,4.167,GRANITE)
        B(-1.611,.267,.309,1.643,2.74,2.819,'953e29',.906)
        B(-1.611,2.907,.684,1.368,2.125,1.457,CEDAR,.741)
        for y in (3.632,4.848):
            self.block(-1.611,y,.684,1.534,.307,1.54,SLATE)
        B(-1.611,5.129,.684,1.071,.052,1.124,INK)
        self.puff((-1.618,5.379,.644),(.352,.367,.392),'aba5a5')
        self.puff((-1.359,5.996,.627),(.496,.5,.53),'dfd4ce')
        self.portal(-1.615,.194,-1.19,.806,True)
        self.fire(-1.611,.206,-1.446,.512)
        for x in (-.776,2.116):
            for z in (-.716,1.517):
                B(x,.254,z,.317,2.792,.343,CHESTNUT)
                self.block(x,.144,z,.51,.491,.534,CHALK)
            B(x,2.691,.353,.421,.305,2.984,OCHRE)
        B(.671,.291,1.41,2.886,2.431,.236,WALNUT)
        self.canopy(.686,3.09,.387,4.016,3.411,1.174,SLATE,.69,.266)
        self.wheel(.23,1.346,-1.491,1.178)
        for j in range(3):
            x = 1.728+.524*(j-1)
            self.band((x,.51,-1.32),(x,.51,.978),.248,CHESTNUT)
            if not self.coarse:
                self.disc(x,.51,-1.339,.191,OCHRE)
        self.band((1.721,.906,-1.266),(1.721,.906,.968),.247,OCHRE)
        B(2.519,.257,.383,.297,3.517,.358,CEDAR)
        self.band((2.496,2.353,.373),(3.439,3.741,-.723),.126,CHESTNUT)
        self.band((2.422,3.31,.571),(4.057,4.277,-1.278),.19,OCHRE)
        self.band((3.884,4.189,-1.018),(3.884,2.231,-1.018),.067,CREAM)
        self.block(3.884,1.61,-1.018,.839,.662,.839,SLATE,.813)
        for s in (-1,1):
            self.band((3.884,2.661,-1.018),(3.884+s*.333,2.197,-1.018),.065,BRASS)
        if not self.coarse:
            B(3.884,1.602,-1.018,.167,.726,.917,NIGHT)
            for i in range(3):
                B(-1.611,3.153+i*.487,-.032,1.136,.053,.126,PLUM)
            self.lantern(1.952,2.383,-1.027,.261)

    def parapet(self,x,z,w,count):
        for i in range(count):
            u = x+w*((i+.5)/count-.5)
            width = (.667 if self.coarse else .59)*w/count
            self.block(u,0,z,width,.671,.497,CHALK)
            if not self.coarse:
                self.block(u,.529,z,.667*w/count,.158,.567,IVORY)

    def rampart(self):
        # Full six-unit length at both ends. Only the cross-section tapers.
        B = self.block
        B(0,0,0,6,.427,2.144,ASH)
        for side in (-1,1):
            a = len(self.p)
            self.ashlar(0,.103,-.895,6,2.308,.347,4,4)
            for p in self.p[a:]:
                p[2] *= 1-.059*p[1]
            self.move(a,angle=0 if side < 0 else math.pi)
        B(0,.351,0,6,1.903,1.61,ASH)
        B(0,2.306,0,6,.316,2.081,CHALK)
        B(0,2.606,0,6,.049,1.387,GRANITE)
        for s in (-1,1):
            a = len(self.p)
            self.parapet(0,s*.825,6,4)
            self.move(a,y=2.592)
            for u in (-1.581,1.581):
                self.slat(u,1.047,s*1.021,.208,.744,.268,NIGHT)
            self.slat(0,1.091,s*1.134,.81,1.267,.103,RUBY)
            if not self.coarse:
                self.slat(0,2.208,s*1.117,.969,.129,.221,BRASS)
                self.plaque(0,1.724,s*1.209,.382,GILT)

    def gate(self, checkpoint=False):
        # Two padded gate towers frame the central arch. An open checkpoint
        # has a suspended portcullis and a tall pennant instead of gate leaves.
        B = self.block
        for s in (-1,1):
            x = 2.051*s
            B(x,0,0,1.923,2.54,2.837,GRANITE,.937)
            self.ashlar(x,.212,-1.276,1.871,2.264,.318,2,4)
            if not self.coarse:
                a = len(self.p)
                self.ashlar(0,.269,-2.769,2.842,2.12,.322,2,3)
                self.move(a,angle=s*math.pi/2)
            B(x,0,0,2.023,.449,3.169,NIGHT)
            B(x,2.361,0,1.891,.438,3.009,CHALK)
            a = len(self.p)
            self.parapet(x,-1.207,1.927,2)
            self.move(a,y=2.755)
            B(x,.695,-1.521,.768,1.833,.172,JADE if checkpoint else RUBY)
            B(x,2.211,-1.52,.977,.154,.214,GILT)
            if not self.coarse:
                self.plaque(x,1.533,-1.644,.407,IVORY)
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
            a = len(self.p)
            self.arcade(0,0,2.838,2.306,1.469)
            self.move(a,y=2.78)
            self.canopy(0,4.35,0,4.011,3.386,1.138,TEAL,.619,.326,BRASS)
            if not self.coarse:
                for s in (-1,1):
                    for j in (0,1):
                        B(2.566*s,2.723,j*1.022,.511,.644,.644,CHALK)
                        B(2.566*s,3.311,j*1.022,.591,.145,.718,IVORY)

    def brazier(self,x,y,z,r):
        self.tub(x,y,z,r,.372*r,INK,1.276)
        self.tub(x,y+.317*r,z,1.264*r,.188*r,BRASS)
        self.fire(x,y+.398*r,z,r)

    def lookout(self):
        # Open timber bents on four stone shoes. The saddle braces and dark
        # railing keep the negative space under the platform visible.
        B = self.slat
        self.block(0,0,0,3.288,.341,3.172,ASH)
        for face in range(4):
            a = len(self.p)
            self.block(1.212,.194,-1.212,.846,.721,.846,STONE[0],.812)
            self.band((1.213,.687,-1.213),(.96,3.329,-.96),.23,CHESTNUT)
            for s in (-1,1):
                self.band((1.18*s,1.094,-1.183),(-.965*s,2.895,-.996),.131,OCHRE)
            B(0,2.763,-1.054,2.868,.237,.298,CEDAR)
            B(1.104,3.109,-1.104,.263,2.347,.263,RUBY)
            B(0,3.678,-1.541,3.313,.173,.199,OCHRE)
            B(0,5.16,-1.126,2.908,.198,.289,CHESTNUT)
            if not self.coarse:
                for i in range(-2,3):
                    B(i*.646,3.179,-1.554,.145,.549,.149,WALNUT)
                self.tub(1.196,.828,-1.196,.263,.196,BRASS)
                self.pin(0,2.043,-1.198,.132,BRASS)
            self.move(a,angle=face*math.pi/2)
        self.block(0,2.981,0,3.453,.361,3.451,WALNUT)
        self.brazier(0,3.336,-.521,.501)
        self.canopy(0,5.456,0,3.986,3.752,1.426,SLATE,.247,.319,NIGHT)
        self.pennant(.653,5.946,.418,2.451,VERMILION)
        if not self.coarse:
            self.lantern(-1.457,4.67,-1.481,.264)

    def stake(self, a,b,r, steel=False):
        stem = np.add(a,(.61 if steel else .49)*np.subtract(b,a))
        self.band(a,stem,r,CHESTNUT if not steel else CEDAR,.949)
        self.band(stem,b,r*1.039,CREAM if not steel else 'b4c6d8',.06)
        if not self.coarse:
            self.band(np.add(a,(.51 if steel else .37)*np.subtract(b,a)),stem,r*1.048,INK)

    def chevaux(self):
        # Lash crossing pikes in three pairs, with the forward points clear
        # of the transverse bearer. Each foot sits on the same ground plane.
        self.band((-3.056,1.209,0),(3.056,1.209,0),.309,WALNUT)
        for i in (-1,0,1):
            x = 2.143*i
            h = 3.138-.357*abs(i)
            for s in (-1,1):
                self.stake((x+s*.204,.113,1.151*s),(x-s*.252,h,-s*1.16),.247,True)
                if not self.coarse:
                    self.seam([(x+s*.46,1.202,.296),(x+s*.238,1.612,-.013),
                               (x-s*.353,1.054,-.374),(x-s*.423,.921,-.201)],
                              .098,CREAM)
        self.plaque(0,1.269,-.603,1.442,PLUM)
        self.plaque(0,1.269,-.682,1.227,RUBY)
        self.crest(0,1.269,-.774,.434)

    def pitfall(self):
        # An exposed row of hardwood spikes beneath a half-rolled reed cover.
        B = self.slat
        self.block(0,0,0,5.342,.629,4.381,CHESTNUT,.949)
        self.block(0,.486,0,5.233,.352,4.248,MOSS)
        B(0,.81,0,4.226,.079,3.411,INK)
        for j in range(4):
            x = (j-1.5)*1.044
            self.stake((x,.837,-.949),(x+.052,2.021+.146*math.sin(3*j+1),-1.138),.259)
        a = len(self.p)
        for i in range(9):
            x = (i-4)*.484
            self.block(x,0,0,.466,.217,2.367,BRASS if i%3 else OCHRE)
        for t in (-.851,.836):
            B(0,.161,t,4.632,.097,.136,CREAM)
        for p in self.p[a:]:
            p[1] += .692-.414*p[2]
        self.move(a,y=.693,z=.649)
        for s in (-1,1):
            if not self.coarse:
                for j in range(6):
                    self.block((j-2.5)*.833,.566,1.951*s,.816,.419,.441,
                               OCHRE if j%3 else WALNUT)
            for j in range(3):
                self.sprout((s*2.301,.696,-1.288),(s*(1.882+.474*j),1.629-.197*j,-1.633),
                            .24,MOSS if j else BUD)

    def city(self):
        # A round walled town with a tall blue drum hall in the middle.
        self.lathe((0,0,.1),(3.15,1,2.635),SLATE,[(0,1),(1.251,.942)],16)
        self.lathe((0,1.147,.1),(3.151,.254,2.688),CHALK,[(0,.961),(1,1)],16)
        for i in range(10):
            a = len(self.p)
            self.block(0,1.356,-2.387,.762,.487,.447,CHALK)
            self.move(a,z=.1,angle=(i+.5)*math.tau/10)
            for pos in self.p[a:]:
                pos[0] *= 3.15/2.635
        if not self.coarse:
            # Lay the courses on the tangent planes of the tapered drum.
            # Stretch the complete ring into an ellipse after rotating it.
            start = len(self.p)
            radius = 2.635*math.cos(math.pi/16)
            for j in range(16):
                a = len(self.p)
                for i in range(3):
                    y = .041+i*.371
                    width = 2*radius*math.tan(math.pi/16)-.025
                    self.slat(0,y,-radius,width,.339,.129,STONE[(i+j)%5])
                self.move(a,z=.1,angle=(j+.5)*math.tau/16)
            for pos in self.p[start:]:
                taper = 1-.058*pos[1]/1.251
                pos[0] *= taper*3.15/2.635
                pos[2] = .1+(pos[2]-.1)*taper
        self.portal(0,0,-2.389,.894)
        if not self.coarse:
            for s in (-1,1):
                self.lantern(s*1.199,1.166,-2.237,.216)
        for j in range(2):
            a = len(self.p)
            self.tower(0,.135,1.053-.266*j)
            self.move(a,y=1.398+j*2.138)
        self.pennant(-2.515,1.257,-.559,3.132,VERMILION,True)

    def hamlet(self):
        for x,z,size,hue in ((-.535,.923,1,NIGHT),(-1.533,-.859,.709,CLAY),
                             (1.056,-.649,.815,NIGHT)):
            self.gable(x,z,2.916*size,2.583*size,3.283*size,hue,wing=z>0)
        self.blossom(1.921,0,1.147,.942)

    def silo(self,x,z,scale):
        a = len(self.p)
        self.tub(0,0,0,1.314,2.543,'dbab60',.933)
        for y in (.132,1.827):
            self.tub(0,y,0,1.361-.033*y,.174,CHESTNUT)
        self.lathe((0,2.204,0),(1.659,1.433,1.675),'b16a30',
                   [(0,1),(.271,.911),(1,.142)] if self.coarse else
                   [(0,.913),(.122,1),(.271,.911),(1,.142)],16)
        self.tub(0,3.543,0,.276,.328,GILT,.79)
        self.block(0,.229,-1.283,1.02,1.452,.194,CEDAR)
        self.plaque(0,1.129,-1.394,.451,CREAM)
        if not self.coarse:
            for u in (-.36,-.173,0,.173,.36):
                self.slat(u,.283,-1.383,.152,1.344,.055,CHESTNUT)
            for i in range(10):
                b = len(self.p)
                self.seam([(0,2.314,-1.647),(0,2.581,-1.514),
                           (0,3.553,-.241)],.057,'e5a64a',4)
                self.move(b,angle=i*math.tau/10)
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
        self.parasol(-1.396,.186,3.805,1.942,'cd6340')
        self.parasol(1.457,.443,2.956,1.596,'367882')
        for i in (-1,1):
            self.block(i*1.233,0,-.927,2.432,.973,1.521,CHESTNUT)
            self.block(i*1.233,.893,-.927,2.475,.232,1.606,CREAM)
            for j in (-1,1):
                self.basket(i*1.213+j*.569,-.964, RUBY if i==j else BUD,1.112,.549)
        self.lantern(-2.336,2.678,-.904,.283)
        if not self.coarse:
            for s in (-1,1):
                colour = VERMILION if s<0 else JADE
                self.slat(s*1.232,.175,-1.737,2.169,.741,.132,colour)
                self.slat(s*1.232,.211,-1.803,2.169,.069,.073,GILT)
                self.plaque(s*1.232,.579,-1.812,.445,IVORY)
                self.plaque(s*1.232,.579,-1.858,.217,colour)
            self.basket(2.347,-1.812,'ffa827',r=.507)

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
        self.canopy(0,2.693,.454,4.373,2.65,1.077,CLAY,.773,.213,PLUM)
        self.pony(-.311,.091,-.958,1.077)
        if not self.coarse:
            self.lantern(1.451,2.075,-.866,.256)
            for i in range(5):
                self.slat(1.771,.11,-.459+.383*i,.061,2.309,.353,WALNUT)
            for y in (.167,.681):
                self.tub(1.645,y,-1.425,.735+.121*y,.12,BRASS)
        self.fence(-.502,-2.012,4,.818)
        self.tub(1.645,0,-1.425,.676,.904,'b97238',1.17)
        for i in (-1,0,1):
            self.sprout((1.588,.561,-1.43),(1.634+i*.763,2.053-.372*abs(i),-1.633),
                        .319,BUD if not i else MOSS)

    def pine_tree(self,x,z,r):
        self.tub(x,0,z,.22*r,2.48*r,CEDAR)
        for i,c in enumerate(('245953','4a805d','99b351')):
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
            if not self.coarse:
                self.disc(x,y,-1.988,.221,BRASS,.062)
                self.disc(x,y,-2.039,.113,OCHRE,.062)
                self.band((x+.189,y,-1.538),(x+.236,y,-1.436),.584,PLUM)
        self.tub(2.216,0,-.21,.923,.952,CHESTNUT,.82)
        self.tub(2.216,.911,-.21,.716,.059,CREAM)
        a = len(self.p)
        self.block(0,0,0,.204,2.37,.234,CEDAR)
        self.block(-.277,.035,0,1.201,.704,.333,SLATE,.711)
        self.block(-.698,.003,0,.422,.737,.353,CHALK,.754)
        self.turn(a,-.365)
        self.move(a,2.34,.686,-.175)
        if not self.coarse:
            for i in range(4):
                self.sprout((-1.785,.101,-1.246),(-2.478+.349*i,1.268-.173*i,-1.436),
                            .195,MOSS if i%2 else BUD)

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
        if not self.coarse:
            self.puff((.139,3.611 if fort else 3.309,.706),
                      (1.28,.332,1.061),MOSS if fort else RAIN,9,.843)
            for j in range(4):
                self.sprout((2.047,.096,-.903),(1.732+.344*j,.996-.099*j,-1.061),
                            .178,BUD if j%2 else MOSS)
            for j in range(2):
                self.block(1.976,.322+j*.625,-.764,1.193-.232*j,.521,.51,STONE[3-j])
        self.crag(-1.731,.342,1.101,2.421,RAIN)
        self.crag(1.799,-.137,1.118,2.144,GRANITE)
        if not self.coarse:
            self.puff((-1.734,2.393,.199),(.684,.259,.553),MOSS,8)
            self.puff((1.827,2.104,.226),(.573,.229,.511),BUD,7)
            for j in range(3):
                self.slat(-1.583,.39+j*.591,-.576,.781,.118,.213,GRANITE)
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
        # Patinated copper above the timber entrance, ore and lanterns below.
        for i in (-1,0,1):
            a = len(self.p)
            self.lathe((0,0,0),(.649,1,.579),TEAL if i else 'c97830',
                       [(0,.773),(1.228-.36*abs(i),1),(1.797-.41*abs(i),.394)],6)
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
        self.puff((.252,1.405,-2.371),(.469,.569,.51),BRASS,6,.862)
        if not self.coarse:
            for s in (-1,1):
                self.lantern(1.345*s,1.786,-1.811,.218)
                self.slat(.291+.724*s,.397,-3.047,.173,.861,.111,NIGHT)
                self.pin(1.162*s,2.313,-1.861,.086,BRASS)
            self.slat(.293,1.093,-3.032,2.031,.128,.116,OCHRE)
            for i in range(4):
                self.slat(0,.021,-1.306-.617*i,1.866,.103,.204,CEDAR)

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
        if not self.coarse:
            for s in (-1,1):
                x = -.45+1.813*s
                for j in range(3):
                    self.slat(x+.312*j,.296,-2.088+.227*j,.591,.056,.102,'a7dfcb')
                self.disc(2.017*s,.969,-1.431,.149,BRASS,.159)
                if not ferry:
                    for d in (-.364,.364):
                        self.slat(-.302+s*1.333+d,.673,1.618,.117,.895,1.036,CEDAR)
            self.band((-2.186,.918,-1.319),(-2.188,1.988,-1.286),.061,CEDAR)
            self.lantern(-2.18,1.747,-1.406,.208)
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
            if not self.coarse:
                for i in range(3):
                    u = -1.123+.577*i
                    self.band((u,1.28,-.778),(u+.063,1.28,-.778),.909,CEDAR)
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
            if not self.coarse:
                self.band((-.951,4.633,-.816),(-2.34,1.341,-.783),.051,CREAM)
                self.band((-.97,4.961,-.886),(2.548,1.657,-.828),.047,BRASS)
                for j in range(4):
                    self.disc(-1.27+j*.811,.802,-1.607,.196,NIGHT,.256)
                    self.disc(-1.27+j*.811,.802,-1.748,.11,BRASS,.054)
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
        if not self.coarse:
            self.plaque(.062,3.006,-1.475,.66,RUBY)
            for s in (-1,1):
                self.band((.129,5.035,-.64),(s*2.492,1.487,-.742),.052,CREAM)
                self.band((.129,4.799,-.89),(s*1.96,1.562,-1.054),.042,CEDAR)
                for j in range(3):
                    self.pin(s*(.49+.614*j),.714,-1.641+.101*j,.093,GILT)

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
        if not self.coarse:
            self.tub(0,.486,0,.941,.107,'ba904e')
            self.tub(0,1.557,0,.734,.067,'ba904e')
            for i in range(10):
                b = len(self.p)
                self.pin(0,1.183,-.768,.097,BRASS)
                self.move(b,angle=math.tau*i/10)
        self.ring(0,2.196,0,.29,.089,BRASS)
        self.turn(a,-.644)
        self.move(a,-.051,.688,-1.146)
        if not self.coarse:
            for i in range(4):
                self.block(-1.587,.614+.691*i,-.043,1.021,.625,.283,STONE[i])
            self.block(1.587,1.513,.379,1.006,.215,.994,STONE[1])
            self.plaque(-1.574,3.756,-.322,.471,JADE)
            self.seam([(-1.46,4.287,.211),(-1.578,4.159,-.322),(-1.974,3.738,-.438),
                       (-1.696,2.824,-.385),(-1.893,2.413,-.437)],.073,MOSS)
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
        if not self.coarse:
            for j in range(10):
                a = len(self.p)
                self.seam([(0,1.929,-2.597),(0,2.564,-1.874),(0,2.872,-.826)],.059,BRASS,5)
                self.move(a,angle=math.tau*j/10)
            self.tub(0,1.649,0,2.648,.091,RUBY)
            self.tub(0,.314,0,2.646,.103,BRASS)
            self.slat(0,.141,-2.88,.037,1.347,.043,PLUM)
            for s in (-1,1):
                self.pin(.168*s,.833,-2.908,.087,GILT)
                self.plaque(1.391*s,.967,-2.206,.249,GILT)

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
        if not self.coarse:
            for s in (-1,1):
                a = len(self.p)
                self.ashlar(0,.286,-2.176,3.417,1.687,.326,3,3)
                self.move(a,angle=s*math.pi/2)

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
        if not self.coarse:
            for s in (-1,1):
                for i in range(3):
                    self.slat(s*1.646,.716+.201*i,0,.122,.17,3.324,OCHRE)
            self.lantern(-1.223,1.883,-1.757,.244)
            self.slat(0,.742,-1.872,3.347,.176,.444,WALNUT)

    def encampment(self, kind):
        if kind=='Refugees':
            self.wagon()
        elif kind=='Bandits':
            self.field_tent(0,.281,1,'683e3b')
            self.pass_fence(-1.966,-1.707,3,2.202)
            self.pass_fence(1.967,-1.681,3,1.886)
            self.brazier(.294,0,-2.037,.432)
            self.pennant(-2.063,0,.892,4.443,INK,True)
        elif kind=='Uprising':
            self.block(0,0,0,4.233,.464,2.873,PLUM)
            for s in (-1,1):
                self.pennant(1.734*s,.387,.831,5.429-.487*s,'cf722a',s<0)
            a = len(self.p)
            self.war_drum(0,0,2.083)
            self.move(a,y=.439,angle=-.674)
            self.disc(0,2.546,-1.173,.756,VERMILION)
            if not self.coarse:
                self.crest(0,2.546,-1.271,.563)
                for j in range(10):
                    self.slat((j-4.5)*.416,.354,0,.389,.144,2.843,OCHRE)
            for s in (-1,1):
                self.band((s*.872,3.318,.028),(1.468*s,4.139,.019),.127,CEDAR)
                self.ball(1.457*s,4.14,.019,.229,VERMILION)
        elif kind=='Revolt':
            self.field_tent(-.395,0,.839,RUBY)
            self.spear_rack(-1.728,-1.827,.941)
            self.block(1.353,0,-.749,1.876,1.639,1.537,ASH,.836)
            self.brazier(1.353,1.577,-.74,.581)
            if not self.coarse:
                self.ashlar(1.353,.037,-1.261,1.719,1.538,.381,2,3)
                self.slat(1.355,1.423,-.74,1.954,.203,1.675,GRANITE)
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
            if not self.coarse:
                self.ashlar(-.891,.382,-.247,2.812,1.434,.338,3,3)
                for i in range(8):
                    angle = i*math.tau/8
                    self.pin(-.448+.791*math.cos(angle),1.233+.791*math.sin(angle),-1,.094,GILT)
                self.plaque(-.448,1.233,-1.136,.362,RUBY)


# Height in units of footprint width. Keep near and far on one scale.
ASPECT = {
    'base': .959, 'Village': .793, 'Farm': .618, 'Barracks': .907,
    'Market': .824, 'Arsenal': .922, 'Infirmary': .884, 'Pass': .753,
    'Rampart': .618, 'Pitfall': .436, 'Chevaux': .603, 'Beacon': 1.326,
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


# Keep the standard tiers intact. The close camera reuses their fitted bounds
# and the existing streaming packet, including the recessed palace entrance.
CLOSE = ('base', 'Village', 'Farm', 'Market', 'Infirmary', 'Barracks', 'Beacon')


def bake_close():
    from gate_openings import passage, VERTEX
    models = {k:(v,f) for k,v,f in read('base') if not k.endswith('Close')}
    for key in CLOSE:
        positions = models[key][0]['p']
        house = build(key)
        v,f = house.bake(positions.min(0), positions.max(0))
        if key == 'base':
            body = passage(key, list(VERTEX.iter_unpack(v.tobytes())), f.tobytes(), house.portals, recessed=True)
            n,m = struct.unpack_from('<II', body)
            v = np.frombuffer(body, v.dtype, n, 8)
            f = np.frombuffer(body, '<u4', m, 8+n*VERTEX.size)
        assert len(v)<65536 and f.max()<len(v) and np.isfinite(v['n']).all()
        models[key+'Close'] = v,f
    write('base', models)


def bake_all():
    models, distant={},{}
    portals={}
    for k,(lo,hi) in bounds().items():
        # Heights are art direction. The original XZ rectangle and floor
        # belong to the simulation, including rotated sites and wall joins.
        ratio = ASPECT[k]
        hi=hi.copy()
        hi[1]=lo[1]+(hi[0]-lo[0])*ratio
        for coarse in (False,True):
            model=build(k,coarse)
            v,f=model.bake(lo,hi)
            if k in ('base','City','Pass','Checkpoint'):
                portals[k+('Far' if coarse else '')]=model.portals
            assert np.isfinite(v['n']).all() and f.max()<len(v), k
            assert np.allclose(v['p'].min(0),lo,atol=1e-5)
            assert np.allclose(v['p'].max(0),hi,atol=1e-5)
            if coarse: distant[k+'Far']=(v,f)
            else: models[k]=(v,f)
    # Keep the existing Android resource allowlist and GUIDs. Stream the
    # small shared silhouettes first, then upload only visible close-ups.
    write('base',models)
    write('Village',distant)
    # The pass must be open on both sides, including during streaming.
    from gate_openings import open_gates
    open_gates(ROOT/'CampaignModel_base.bytes', portals)
    open_gates(ROOT/'CampaignModel_Village.bytes', portals, ROOT/'CampaignModel_Distant.bytes')
    # Replace only the revised models, after all three tiers have been fitted.
    from q_compact import bake_all as compact_buildings
    compact_buildings(ROOT)
    bake_close()


if __name__=='__main__':
    bake_all()
