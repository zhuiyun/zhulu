"""Individual stones, joinery and bank details for the two Empire crossings.

Local Blender axes are X along the carriageway, Y across, Z up.
"""
from math import sin, cos, pi, sqrt, tau
from random import Random

import numpy as np

STONE = (143, 142, 130)
LIME = (163, 161, 147)
BASALT = (105, 109, 103)
MOSS = (92, 100, 60)
OAK = (116, 82, 56)
PLANK = (142, 109, 78)
IRON = (56, 53, 46)
LASH = (159, 126, 81)
TEAK = (89, 57, 38)


def shade(color, factor):
    return tuple(min(255, max(0, int(v * factor + .5))) for v in color)


def _add(v, w):
    return tuple(a + b for a, b in zip(v, w))


def _mul(v, s):
    return tuple(a * s for a in v)


def _cross(a, b):
    return a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0]


def _unit(v):
    return _mul(v, 1/sqrt(sum(k*k for k in v)))


class Mason:
    def __init__(self, seed):
        self.rand = Random(seed)
        self.xyz = []
        self.tri = []
        self.rgb = []

    def aged(self, color, factor=.12):
        hue = self.rand.uniform(-.03, .03)
        level = self.rand.uniform(1-factor, 1+factor)
        r,g,b = color
        return shade((r*(1+hue),g,b*(1-hue)), level)

    def face(self, a, b, c, color):
        self.tri.append((a,b,c))
        self.rgb.append(color)

    def sweep(self, rings, color, levels=(), end=None):
        # Rings are counterclockwise when viewed from the far end.
        base = len(self.xyz)
        n = len(rings[0])
        for loop in rings:
            self.xyz.extend(loop)
        for j in range(len(rings)-1):
            a = base+j*n
            tint = levels[j] if levels else color
            for i in range(n):
                u, v = a+i, a+(i+1)%n
                c = shade(tint, self.rand.uniform(.974,1.026))
                self.face(u, v, v+n, c)
                self.face(u, v+n, u+n, c)
        far = base+(len(rings)-1)*n
        for i in range(2,n):
            self.face(base,base+i,base+i-1,end or color)
            self.face(far,far+i-1,far+i,end or color)

    def block(self, x0, x1, y0, y1, z0, z1, cap0, cap1, color, chamfer=0):
        # Interpolating both faces independently fits arch stones and ramp boards.
        p = [(x0,z0),(x0,cap0),(x1,cap1),(x1,z1)]
        self.prism(p,y0,y1,color,chamfer)

    def prism(self, p, y0, y1, color, chamfer=0):
        def loop(y, cut=0):
            return [(x + cut*(p[(i-1)%4][0]+p[(i+1)%4][0]-2*x),
                     y, z + cut*(p[(i-1)%4][1]+p[(i+1)%4][1]-2*z))
                    for i,(x,z) in enumerate(p)]
        if chamfer:
            r = min(chamfer,.3*(y1-y0))
            self.sweep([loop(y0,.037), loop(y0+r), loop(y1-r), loop(y1,.037)],color,
                       [shade(color,1.09),color,shade(color,1.09)])
        else:
            self.sweep([loop(y0),loop(y1)],color)

    def post(self,x,y,z,profile,color,n=8,angle=0):
        rings = [[(x+r*cos(angle+tau*i/n),y+r*sin(angle+tau*i/n),z+h) for i in range(n)] for h,r in profile]
        self.sweep(rings,color)

    def rod(self, p, q, radius, color, sides=6, r2=None, angle=0):
        direction = _unit(_add(q, _mul(p,-1)))
        a = _unit(_cross(direction, (0,0,1) if abs(direction[2]) < .93 else (0,1,0)))
        b = _cross(direction, a)
        loop = [_add(_mul(a,cos(angle+tau*i/sides)),_mul(b,sin(angle+tau*i/sides))) for i in range(sides)]
        self.sweep([[_add(center,_mul(v,r)) for v in loop] for center,r in
                    ((p,radius),(q,r2 if r2 is not None else radius))],color)

    def verge(self, x, y, z, scale):
        # Mossy stones, curved blades, small flowering stems and grass.
        ru = self.rand.uniform
        for i in range(4):
            sx, sy, sz = ru(.06,.17), ru(.055,.19), ru(.054,.16)
            rings = []
            u,v = x+ru(-.17,.17),y+ru(-.052,.052)
            for d,w in ((-.42,.84),(.48,1.),(.98,.51)):
                rings.append([(u+sx*scale*w*ru(.79,1.12)*cos(a*tau/7),
                               v+sy*scale*w*ru(.74,1.13)*sin(a*tau/7),
                               z+sz*scale*d*ru(.84,1.14)) for a in range(7)])
            self.sweep(rings,self.aged(BASALT),[shade(BASALT,.73),self.aged(BASALT)],self.aged(MOSS))
        for j in range(28):
            angle = j*2.4
            h = ru(.11,.35)*scale
            u, v = x+ru(-.16,.16),y+ru(-.067,.067)
            dx,dy = h*cos(angle),h*sin(angle)
            base = len(self.xyz)
            self.xyz.extend([(u-dy*.09,v+dx*.09,z-.021),(u+dy*.09,v-dx*.09,z-.021),
                             (u+.31*dx,v+.31*dy,z+h*.74),(u+.83*dx,v+.83*dy,z+h)])
            c = self.aged((102,123,62),.27)
            self.face(base,base+1,base+2,c)
            self.face(base+1,base+3,base+2,shade(c,1.21))
            if j%8==0:
                self.post(u+.83*dx,v+.83*dy,z+h,[(-.012,.008),(.008,.028),(.018,.01)],(219,184,104),5)

    def build(self, mesh, key):
        v = np.asarray(self.xyz,'f')
        t = np.asarray(self.tri,dtype='i')
        c = np.asarray(self.rgb,dtype='u1')
        assert len(v)<65536 and t.max()<len(v) and len(c)==len(t)
        return mesh(key,v,t,c)


def _curve(x, values):
    u = min(10,abs(x)*2)
    k = min(9,int(u))
    return values[k] + (values[k+1]-values[k])*(u-k)


def _arch(x):
    return _curve(x,(2.262,2.230,2.159,2.048,1.894,1.694,1.454,1.179,.867,.516,.082))


def _road(x):
    return _curve(x,(.882,.882,.882,.882,.882,.882,.882,.823,.590,.351,.112))


def stone_bridge(mesh):
    m = Mason(277)
    # Continuous hidden backing behind individual voussoirs and spandrel blocks.
    def soffit(x):
        return 1.86*sqrt(max(0,1-(x/3.82)**2))-.49
    for i in range(64):
        a,b = i/6.4-5,(i+1)/6.4-5
        m.block(a,b,-1.29,1.29,soffit(a),soffit(b),_arch(a)-.145,_arch(b)-.145,shade(BASALT,.59))
    # The radial orientation of each stone follows the arch thrust line.
    count = 43
    def pt(t,d):
        return (-(3.82+.295*d)*cos(t), (1.86+.32*d)*sin(t)-.49)
    for i in range(count):
        a,b = (i+.009)*pi/count,(i+.991)*pi/count
        cap = 1.26 if i==count//2 else 1
        profile = [pt(a,-.02),pt(a,cap),pt(b,cap),pt(b,-.02)]
        tone = m.aged(LIME if i>4 and i<count-5 else BASALT)
        for lo,hi in ((-1.424,-1.21),(-1.21,1.21),(1.21,1.424)):
            m.prism(profile,lo,hi,shade(tone,.72 if lo==-1.21 else 1),.012)
    for sign in (-1,1):
        # Slightly recessed masonry between arch ring and sloping street.
        for j in range(2):
            for i in range(25):
                x0,x1 = i*.2+.003,(i+1)*.2-.003
                def course(x,t):
                    low = 2.18*sqrt(max(0,1-(x/4.115)**2))-.49
                    return low+(_arch(x)-.157-low)*t
                p=[(x0,course(x0,j*.5+.016)),(x0,course(x0,(j+1)*.5-.016)),
                   (x1,course(x1,(j+1)*.5-.016)),(x1,course(x1,j*.5+.016))]
                if min(p[1][1]-p[0][1],p[2][1]-p[3][1])<.021:continue
                if sign<0:p=[(-x,z) for x,z in p[::-1]]
                m.prism(p,-1.347,1.347,m.aged(BASALT if x0>3.8 else STONE),.008)
        # Wider toe stones resist undercutting at the ends.
        for j in range(2):
            for i in range(4):
                x=sign*(4.173+i*.221)
                z=-.56+.235*j
                m.block(x-.108,x+.108,-1.52,1.52,z,z,z+.227,z+.227,m.aged((87,91,79)),.018)
        # Dark damp seams and low moss clumps tucked around the springers.
        for i in range(14):
            x=sign*(3.82+.083*i)
            z=-.134+m.rand.uniform(-.042,.065)
            for side in (-1,1):
                m.post(x,side*1.451,z,[(-.104,.055),(.013,.064),(.059,.038)],m.aged(MOSS,.23),5)
    # Broken longitudinal joints in the weathered bluestone flagging.
    for i in range(40):
        a,b=i*.25-5+.002,(i+1)*.25-5-.002
        d = .18 if i%2==0 else -.18
        edges=(-1.427,-1.115,-.40+d,.40+d,1.115,1.427)
        for k,(lo,hi) in enumerate(zip(edges,edges[1:])):
            z0,z1=_arch(a),_arch(b)
            c=m.aged(STONE if k not in (0,4) else LIME,.092)
            m.block(a,b,lo+.004,hi-.004,z0-.166,z1-.166,z0,z1,c,.013)
    for side in (-1,1):
        y=side*1.263
        # Square railing piers, carved stepped capitals and lotus finials.
        for i in range(13):
            x=-4.829+9.658*i/12
            z=_arch(x)
            c=m.aged(LIME,.075)
            m.post(x,y,z,[(-.072,.173),(.105,.173),(.152,.124),(.734,.124),(.762,.152),
                          (.822,.152),(.851,.126)],c,4,pi/4)
            m.post(x,y,z,[(.846,.077),(.916,.105),(.968,.092),(1.049,.031),(1.068,.014)],
                   m.aged(LIME),8,pi/8)
            if i==12:continue
            b=x+9.658/12
            z1=_arch(b)
            for lift,r,h in ((.043,.106,.117),(.503,.063,.09),(.643,.082,.105)):
                m.block(x,b,y-r,y+r,z+lift,z1+lift,z+lift+h,z1+lift+h,c,.013)
            for t in (.255,.745):
                u,v=x+(b-x)*t,z+(z1-z)*t
                m.block(u-.029,u+.029,y-.042,y+.042,v+.124,v+.124,v+.548,v+.548,m.aged(STONE))
            # Punched lozenge in the balustrade.
            u,v=(x+b)*.5,(z+z1)*.5+.335
            points=[(u+.114,y,v),(u,y,v+.19),(u-.114,y,v),(u,y,v-.19)]
            for a,b in zip(points,points[1:]+points[:1]):
                m.rod(a,b,.028,c,4,angle=pi/4)
        for sign in (-1,1):
            m.verge(sign*4.619,side*1.368,.011,.76)
    return m.build(mesh,'ArchBridge')


def timber_bridge(mesh):
    m=Mason(901)
    # Understructure, weather-darkened piling feet and diagonal braces.
    for i,x in enumerate((-4.41,-3.2,-1.60,0,1.6,3.2,4.41)):
        h=_road(x)-.214
        m.rod((x,-1.42,h),(x,1.42,h),.141,m.aged(OAK),4,angle=pi/4)
        for sign in (-1,1):
            y=sign*.992
            m.post(x,y,-.57,[(0,.115),(.43,.117),(.53,.112),(h+.57,.092)],m.aged(TEAK),9)
            for j in range(3):
                m.rod((x,y,h-j*.036-.072),(x,y,h-j*.036-.098),.114,m.aged(LASH),10)
            if 1<=i<=4:
                m.rod((x,y,-.085),(x+1.60,y,h-.017),.055,m.aged(OAK))
                m.rod((x,y,h-.017),(x+1.60,y,-.085),.055,m.aged(OAK))
    for y in (-1.06,-.36,.36,1.06):
        for a,b in zip((-5,-3.4,0,3.4),(-3.4,0,3.4,5)):
            m.block(a,b,y-.084,y+.084,_road(a)-.275,_road(b)-.275,_road(a)-.075,_road(b)-.075,
                    m.aged(TEAK),.011)
    # A dark recessed tongue fills the thin expansion joints between boards,
    # keeping the full width of the crossing continuous underfoot.
    for i in range(20):
        a,b=i*.5-5,(i+1)*.5-5
        m.block(a,b,-1.21,1.21,_road(a)-.104,_road(b)-.104,
                _road(a)-.033,_road(b)-.033,shade(TEAK,.72))
    # Individual planks are hewn to slightly different widths. Grain follows Y.
    for i in range(54):
        a,b=10*i/54-4.996,10*(i+1)/54-5.004
        lo,hi=-1.259-m.rand.uniform(0,.068),1.259+m.rand.uniform(0,.068)
        wear=m.rand.uniform(-.006,.005)
        za,zb=_road(a)+wear,_road(b)+wear
        c=m.aged(PLANK,.146)
        m.block(a,b,lo,hi,za-.095,zb-.095,za,zb,c,.013)
        for j in range(6):
            w=m.rand.uniform(.012,.156)
            x=a+w
            z=za+(zb-za)*w/(b-a)+.0017
            u=m.rand.uniform(-1.24,.68)
            v=min(1.25,u+m.rand.uniform(.21,1.43))
            k=len(m.xyz)
            m.xyz.extend([(x-.004,u,z),(x+.004,u,z),(x+m.rand.uniform(-.012,.012),v,z)])
            m.face(k,k+1,k+2,shade(c,m.rand.uniform(.67,.96)))
        for side in (-1,1):
            m.post((a+b)*.5,side*1.035,(za+zb)*.5,[(-.011,.019),(.008,.017)],IRON,6)
    for side in (-1,1):
        y=1.188*side
        for i in range(13):
            x=-4.86+.81*i
            z=_road(x)
            c=m.aged(OAK,.10)
            m.post(x,y,z,[(-.238,.118),(.983,.118),(1.021,.091)],c,4,pi/4)
            for j in (.03,.881):
                m.post(x,y,z,[(j,.125),(j+.053,.125)],m.aged(IRON),4,pi/4)
            for j in range(4):
                zz=z+.631+j*.03
                m.post(x,y,zz,[(0,.125),(.023,.125)],m.aged(LASH,.092),4,pi/4)
            if i==12:continue
            b=x+.81
            h=_road(b)
            for lift,r in ((.18,.04),(.75,.061)):
                m.block(x,b,y-r,y+r,z+lift,h+lift,z+lift+2*r,h+lift+2*r,m.aged(OAK),.01)
            # Knotted side ropes between posts.
            for k in range(6):
                a0=k/6
                a1=a0+1/6
                def node(t): return (x+.81*t,y,(1-t)*z+t*h+.521-.11*sin(pi*t))
                m.rod(node(a0),node(a1),.018,m.aged(LASH),5)
        for sign in (-1,1):
            m.verge(sign*4.614,1.251*side,.031,.69)
            # Pegged upright and a small silk lamp with a dark iron cage.
            x=sign*3.24
            z=_road(x)
            m.rod((x,y,z+.93),(x,y,z+1.994),.056,m.aged(TEAK),8)
            m.rod((x-.27,y,z+1.83),(x+.27,y,z+1.83),.051,m.aged(OAK))
            u=x-sign*.19
            m.rod((u,y,z+1.86),(u,y,z+1.58),.014,IRON)
            m.post(u,y,z,[(1.235,.081),(1.268,.126),(1.481,.129),(1.532,.085)],(152,63,37),10)
            for t in (1.217,1.526):
                m.post(u,y,z,[(t,.109),(t+.038,.109)],IRON,10)
            for j in range(6):
                a=j*tau/6
                m.rod((u+.127*cos(a),y+.127*sin(a),z+1.267),
                      (u+.127*cos(a),y+.127*sin(a),z+1.482),.005,(75,41,31),4)
            m.rod((u,y,z+1.24),(u,y,z+1.043),.018,(143,55,32),5,.037)
    return m.build(mesh,'Bridge')


def make_bridges(mesh):
    return {'ArchBridge':stone_bridge(mesh),'Bridge':timber_bridge(mesh)}
