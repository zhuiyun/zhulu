"""Outer enclosure of the imperial compound. Blender Z-up, south gate on -Y."""
from math import sin, cos, pi, tau, sqrt
from random import Random
import numpy as np

# Face colour in sRGB, with independent batches for contrasting stonework.
LIME = (71, 74, 73)
SHADOW = (56, 59, 58)
SLATE = (100, 108, 109)
TILE = (110, 117, 116)
GRANITE = (134, 137, 130)
COPE = (164, 163, 148)
IVORY = (191, 182, 154)
WOOD = (117, 39, 25)
LACQUER = (146, 46, 28)
IRON = (52, 43, 36)
BRASS = (174, 126, 62)
GILT = (223, 177, 88)


def _value(rgb, gain):
    return tuple(min(255, max(0, round(c*gain))) for c in rgb)


class _Works:
    def __init__(self, seed):
        self.rng = Random(seed)
        self.verts, self.faces, self.colours = [], [], []
        self.frame(0, 0, 0)

    def frame(self, x, y, angle):
        """Horizontal local X follows the wall, and local -Y faces out."""
        self.x, self.y, self.c, self.s = x, y, cos(angle), sin(angle)

    def tone(self, colour, amount=.095):
        return _value(colour, self.rng.uniform(1-amount, 1+amount))

    def skin(self, rings, colour):
        # Each cross section is CCW as seen from the end of the sweep.
        start = len(self.verts)
        n = len(rings[0])
        for row in rings:
            self.verts.extend((self.x+x*self.c-y*self.s, self.y+x*self.s+y*self.c, z)
                              for x,y,z in row)
        end = start+n*(len(rings)-1)
        for i in range(1,n-1):
            self.faces.extend(((start,start+i+1,start+i),(end,end+i,end+i+1)))
        for m in range(start,end,n):
            for i in range(n):
                a,b = m+i,m+(i+1)%n
                self.faces.extend(((a,b,b+n),(a,b+n,a+n)))
        self.colours.extend([colour]*(len(self.faces)-len(self.colours)))

    def block(self,x,y,z,w,d,h,colour,trim=0):
        def ring(zz,ws,ds):
            u,v = ws/2,ds/2
            return [(x-u,y-v,zz),(x+u,y-v,zz),(x+u,y+v,zz),(x-u,y+v,zz)]
        loops=[ring(z,w,d)]
        if trim:
            loops.extend((ring(z+h-trim,w,d),ring(z+h,w-2*trim,d-2*trim)))
        else:
            loops.append(ring(z+h,w,d))
        self.skin(loops,colour)

    def front(self,xy,near,far,colour):
        # Extrude a convex X/Z contour along the portal depth.
        coords=list(xy)
        area=sum(x0*z1-z0*x1 for (x0,z0),(x1,z1) in zip(coords,coords[1:]+coords[:1]))
        if area<0:
            coords.reverse()
        self.skin([[(x,y,z) for x,z in coords] for y in (far,near)],colour)

    def knob(self,x,y,z,r,colour):
        self.skin([[(x+k*r*cos(i*pi/3),y-j*r,z+k*r*sin(i*pi/3)) for i in range(6)]
                   for k,j in ((1.,0.),(.79,.62),(.42,.86))],colour)

    def lantern(self,x,y,z):
        # A red silk cage hung from the projecting bracket.
        self.block(x,y+.116,z+.169,.052,.285,.051,IRON)
        self.block(x,y,z+.114,.024,.024,.065,BRASS)
        def loop(zz,r):
            return [(x+r*cos(i*pi/6),y+r*sin(i*pi/6),z+zz) for i in range(12)]
        self.skin([loop(t,r) for t,r in ((-.119,.057),(-.092,.10),(-.031,.121),
                                          (.048,.119),(.095,.097),(.117,.06))], (181,49,26))
        for t in (-.137,.11):
            self.skin([loop(t,.073),loop(t+.026,.073)],GILT)
        self.skin([loop(-.25,.03),loop(-.14,.014)],(170,45,25))

    def jointed(self,left,right,edge,z,h,target,colour,depth=.032,joint=.009,odd=False):
        """Broken bond masonry. Changes in depth cast narrow contact shadows."""
        span=right-left
        n=max(1, round(span/target))
        cuts=[left]
        for j in range(1,n+int(odd)):
            cuts.append(left+(j-(.5 if odd else 0)+self.rng.uniform(-.102,.102))*span/n)
        cuts.append(right)
        for a,b in zip(cuts,cuts[1:]):
            d=depth*self.rng.uniform(.86,1.12)
            self.block((a+b)*.5,edge-d*.5+.008,z+(joint*.5),b-a-joint,d,h-joint,self.tone(colour))

    def finish(self,key,mesh):
        return mesh(key,np.asarray(self.verts,dtype=np.float32),
                    np.asarray(self.faces,dtype=np.int32),np.asarray(self.colours,dtype=np.uint8))


def _curtain(w,x,y,angle,length):
    w.frame(x,y,angle)
    block=w.block
    # Seat the curtain in both tower cores, beyond the projecting cornices.
    length+=.168
    a=length*.5
    block(0,0,-.4,length,.92,2.068,LIME)
    # A buried stone plinth, oversailing sill and alternating quarry courses.
    block(0,0,-.40,length,1.,.52,SHADOW)
    for j in range(2):
        w.jointed(-a,a,-.459,.12+j*.144,.144,.64,GRANITE,.038,.012,j%2)
    block(0,0,.405,length,.995,.081,GRANITE,.014)
    for j in range(9):
        w.jointed(-a,a,-.46,.486+.12*j,.12,.365,SLATE,.026,.007,j%2)
    block(0,0,1.565,length,.952,.048,SHADOW)
    block(0,0,1.612,length,.99,.072,GRANITE,.011)
    # Flagstones across the wall walk, with the top at 1.76 m.
    n=round(length/.48)
    for j in range(n):
        block(-a+(j+.5)*length/n,0,1.682,length/n-.004,1.,.078,w.tone(TILE,.065),.008)
    # Inner face with longer header stones and low safety parapet.
    w.frame(x,y,angle+pi)
    for j in range(5):
        w.jointed(-a,a,-.46,.014+j*.31,.31,.715,SLATE,.026,.007,j%2)
    block(0,-.395,1.754,length,.172,.225,SLATE)
    block(0,-.395,1.97,length,.197,.051,GRANITE,.009)
    w.frame(x,y,angle)
    block(0,-.38,1.755,length,.218,.268,SLATE)
    block(0,-.38,2.015,length,.23,.048,TILE,.006)
    # Narrow arrow slit through the middle of every crenel.
    n=max(1,round(length/.69))
    pitch=length/n
    for j in range(n):
        center=-a+(j+.5)*pitch
        width=pitch*.63
        block(center,-.38,2.05,width,.216,.076,w.tone(TILE))
        for sign in (-1,1):
            block(center+sign*(width+.056)*.25,-.38,2.125,(width-.056)*.5,
                  .216,.162,w.tone(SLATE))
        block(center,-.38,2.286,width,.217,.067,w.tone(TILE))
        block(center,-.374,2.351,width+.033,.251,.055,w.tone(GRANITE,.048),.013)


def _corner(w,x,y):
    w.frame(x,y,0)
    block=w.block
    block(0,0,-.4,2.495,2.495,2.406,LIME)
    block(0,0,-.4,2.6,2.6,.54,SHADOW)
    block(0,0,.44,2.584,2.584,.088,GRANITE,.016)
    for j in range(4):
        w.frame(x,y,j*pi/2)
        for k in range(2):
            w.jointed(-1.25,1.25,-1.246,.14+k*.15,.15,.57,GRANITE,.045,.009,k%2)
        for k in range(11):
            z=.528+k*.122
            w.jointed(-1.245,1.245,-1.247,z,.122,.394,SLATE,.026,.007,k%2)
        for k in range(6):
            for sign in (-1,1):
                width=.31 if (sign+k)%2 else .223
                block(sign*(1.286-width*.5),-1.255,.528+k*.226,width,.072,.216,
                      w.tone(GRANITE,.084),.006)
    block(0,0,1.868,2.53,2.53,.052,SHADOW)
    block(0,0,1.92,2.567,2.567,.083,GRANITE,.014)
    block(0,0,2.,2.6,2.6,.12,COPE)


def _arch(w):
    # The gate is an actual barrel vault with dressed voussoirs at both ends.
    # Its interior stays free across the whole 2.50 m sill.
    spring=1.15
    def point(t,offset=0):
        return ((1.25+offset)*cos(t),spring+(.93+offset)*sin(t))
    w.frame(0,-8.3,0)
    block=w.block
    for direction in (-1,1):
        block(2.025*direction,0,-.4,1.55,2.025,2.82,LIME)
    count=29
    for i in range(count):
        a,b=i*pi/count,(i+1)*pi/count
        u,v=point(a),point(b)
        w.front([u,v,(v[0],2.42),(u[0],2.42)],-1.0125,1.0125,w.tone(SLATE,.057))
    for turn in (0,pi):
        w.frame(0,-8.3,turn)
        for j in range(16):
            low=-.04+j*.153
            clr=GRANITE if j in (0,1) else SLATE
            cut=1.025
            if low<spring:
                cut=1.25
            elif low<spring+.93:
                cut=1.25*sqrt(max(0,1-((low-spring)/.93)**2))
            else:
                cut=0.
            if cut:
                for l,r in ((-2.799,-cut),(cut,2.799)):
                    w.jointed(l,r,-1.012,low,.153,.423,clr,.028,.008,j%2)
            else:
                w.jointed(-2.799,2.799,-1.012,low,.153,.423,clr,.028,.008,j%2)
        for sign in (-1,1):
            for j in range(7):
                block(sign*1.371,-1.034,-.006+j*.164,.242,.079,.157,w.tone(COPE,.074))
            block(sign*1.389,-1.036,1.094,.274,.086,.07,IVORY,.008)
            for k in range(10):
                wide=.424 if k%2 else .287
                block(sign*(2.836-wide*.5),-1.034,.041+k*.231,
                      wide,.073,.221,w.tone(GRANITE),.007)
        for i in range(count):
            a,b=i*pi/count+.0028,(i+1)*pi/count-.0028
            key=i==count//2
            w.front([point(a,.003),point(a,.233),point(b,.233),point(b,.003)],
                    -1.089 if key else -1.069,-.99,IVORY if key else w.tone(COPE,.092))
            w.front([point(a,.232),point(a,.284),point(b,.284),point(b,.232)],
                    -1.072,-1.002,w.tone(IVORY,.06))
    # Header, granite cornice, and the 5.70 x 2.15 gatehouse bearing slab.
    w.frame(0,-8.3,0)
    block(0,0,2.384,5.612,2.056,.072,SHADOW)
    block(0,0,2.455,5.656,2.111,.085,GRANITE,.012)
    block(0,0,2.537,5.70,2.15,.113,COPE)
    for sign in (-1,1):
        block(sign*2.795,0,-.40,.08,2.109,.58,GRANITE)
        for j in range(13):
            w.frame(sign*2.8,-8.3,sign*pi/2)
            w.jointed(-1.01,1.01,0,.18+.166*j,.166,.427,SLATE,.036,.009,j%2)
        w.frame(0,-8.3,0)
        for j in range(7):
            # The reveals carry horizontal stone joints through the opening.
            block(sign*1.272,0,.015+j*.16,.044,2.013,.15,w.tone(TILE))
        w.lantern(sign*2.665,-1.25,1.967)


def _doors(w):
    # In use the leaves fold outward against the flanking masonry. Each
    # board follows the round arch of the closed gate, with brass nail heads.
    for sign in (-1,1):
        c,s=cos(.191),sin(.191)
        w.frame(sign*(1.294+.61*c),-8.3-1.099-.61*s,-sign*.191)
        block=w.block
        for j in range(11):
            u,v=j*1.22/11.+.001,(j+1)*1.22/11.-.001
            def top(t):
                return 1.137+.875*sqrt(max(0,1-(1.-t/1.223)**2))
            w.front([(sign*(u-.61),.105),(sign*(v-.61),.105),
                     (sign*(v-.61),top(v)),(sign*(u-.61),top(u))],
                    -.04,.04,w.tone(LACQUER,.072))
        for k in range(4):
            block(0,-.046,.167+.398*k,1.219,.031,.058,IRON)
        for k in range(7):
            x=k*.175-.525
            max_z=1.094+.815*sqrt(max(0.,1.-(.5-x/1.22)**2))
            for j in range(9):
                z=.261+j*.195
                if z>=max_z:continue
                w.knob(sign*x,-.039,z,.027,w.tone(BRASS))
        for k in range(3):
            block(-sign*.559,-.021,.263+k*.412,.058,.134,.126,IRON,.006)
        # Central boss, round pull and lacquered stiles.
        x=sign*.37
        w.knob(x,-.039,1.003,.108,BRASS)
        w.knob(x,-.128,1.003,.054,GILT)
        for i in range(16):
            a,b=i*tau/16,(i+1)*tau/16
            w.front([(x+r*cos(t),.915+r*sin(t)) for t,r in
                     ((a,.069),(a,.087),(b,.087),(b,.069))],-.167,-.146,GILT)
        for j in (-1,1):
            block(j*.586,-.047,.112,.038,.036,1.138 if sign!=j else 1.883,WOOD)


def make_walls(mesh):
    """Return world-space batches with their origins at the capital centre."""
    curtain=_Works(127)
    for side in (-1,1):
        _curtain(curtain,side*4.55,-8.3,0,3.4)
        _curtain(curtain,side*7.55,-1.,side*pi/2,12.)
    _curtain(curtain,0,6.3,pi,12.5)
    towers=_Works(325)
    for x in (-7.55,7.55):
        for y in (-8.3,6.3):
            _corner(towers,x,y)
    gate=_Works(770)
    _arch(gate)
    _doors(gate)
    return {key:part.finish(key,mesh) for key,part in (
        ('RampartCurtains',curtain), ('RampartCorners',towers), ('RampartPortal',gate))}
