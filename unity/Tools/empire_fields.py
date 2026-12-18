"""Small Jiangnan farm plots in Z-up coordinates. Shared by the Blender atlas and tile export."""
from math import cos, sin, tau
from random import Random

import numpy as np

DARK, WOOD, CUT = '573b2a', '925235', 'ce9350'
STRAW, SUN, ROPE = 'e7ac42', 'ffdc75', '8b512c'
RED, TILE, JADE = 'bf4731', '263e43', '487275'


def _colour(s):
    return tuple(bytes.fromhex(s))


class _Plot:
    def __init__(self, seed):
        self.rng = Random(seed)
        self.vertices, self.faces, self.rgb = [], [], []

    def ring(self, points):
        start = len(self.vertices)
        self.vertices.extend(points)
        return list(range(start, len(self.vertices)))

    def face(self, poly, colour):
        for i in range(1, len(poly) - 1):
            self.faces.append((poly[0], poly[i], poly[i + 1]))
            self.rgb.append(_colour(colour))

    def belt(self, lower, upper, colours, loop=True):
        if isinstance(colours, str):
            colours = [colours]
        for i in range(0 if loop else 1, len(lower)):
            self.face([lower[i-1], lower[i], upper[i], upper[i-1]], colours[i % len(colours)])

    def pole(self, a, b, radius, colour=WOOD, end=None, sides=4, cap=CUT):
        a, b = np.asarray(a), np.asarray(b)
        axis = (b-a) / np.linalg.norm(b-a)
        x = np.cross(axis, (0, 1, 0) if abs(axis[1]) < .9 else (1, 0, 0))
        x /= np.linalg.norm(x)
        y = np.cross(axis, x)
        offsets = np.array([x*cos(t) + y*sin(t) for t in (tau*(i+.5)/sides for i in range(sides))])
        lo = self.ring(a + radius*offsets)
        hi = self.ring(b + (radius if end is None else end)*offsets)
        self.belt(lo, hi, colour)
        self.face(hi, cap)
        self.face(lo[::-1], colour)

    def bundle(self, x, y, z, profile, colours, n=7, squash=1):
        # Lathed straw stacks, wicker baskets, dressed stone and hats.
        phase = self.rng.uniform(-.28, .28)
        ring = [(cos(phase+tau*i/n), squash*sin(phase+tau*i/n)) for i in range(n)]
        for j, (dz, r) in enumerate(profile):
            row = self.ring([(x+r*u, y+r*v, z+dz) for u, v in ring])
            if j:
                self.belt(prev, row, colours[j-1])
            prev = row
        self.face(row, colours[-1] if isinstance(colours[-1], str) else colours[-1][0])

    def base(self, top, wet=False):
        # A chamfered rammed-earth plinth, with a narrow grassy lip sloping
        # down to the seed bed. The clipped corners keep neighbouring plots distinct.
        for j, (w, h, chamfer, z, colour) in enumerate([
                (4, 2.5, .31, -.65, None), (4, 2.5, .31, .04, '7f5136'),
                (3.88, 2.38, .23, .235, 'ab7848'), (3.72, 2.22, .21, .25, 'b4ac53'),
                (3.59, 2.09, .17, .10, '626a42' if wet else '8c6438')]):
            row = self.ring([(x, y, z) for x, y in [
                (-w+chamfer, -h), (w-chamfer, -h), (w, -h+chamfer), (w, h-chamfer),
                (w-chamfer, h), (-w+chamfer, h), (-w, h-chamfer), (-w, -h+chamfer)]])
            if j:
                self.belt(prev, row, colour)
            else:
                self.face(row[::-1], '644128')
            prev = row
        self.face(row, top)

    def ridge(self, x0, x1, y, r=.25, h=.245, tone='b17a42'):
        for j, x in enumerate((x0, x0+.13, x1-.13, x1)):
            z = h if j in (1, 2) else .09
            row = self.ring([(x, y-r, .08), (x, y-r*.52, z), (x, y+r*.52, z), (x, y+r, .08)])
            if j:
                self.belt(row, prev, ('875134', '966136', tone, '916035'), loop=False)
            prev = row

    def fence(self, a, b, posts):
        u, v = a
        for j in range(posts):
            t = j/(posts-1)
            x, y = u+(b[0]-u)*t, v+(b[1]-v)*t
            self.pole((x, y, .11), (x+self.rng.uniform(-.055, .055), y, self.rng.uniform(.7, .84)), .066)
        for z in (.4, .66):
            self.pole((*a, z), (*b, z+.025), .043, CUT)

    def stones(self, x, y, count, step=.45):
        for j in range(count):
            self.bundle(x+self.rng.uniform(-.075, .075), y+j*step, .068,
                        [(0,.28),(.086,.27),(.142,.225)], ['76624d', self.rng.choice(('bea779','ad9976','c3ab87'))], 5, .68)

    def hay(self, x, y, scale):
        self.bundle(x, y, .075, [(a*scale,b*scale) for a,b in
                    [(0,.52),(.19,.61),(.73,.49),(.8,.50),(.86,.59),(1.42,.14),(1.46,.05)]],
                    ['ac6828', ('dc9733','f2b549','dda030'), ROPE, 'b87928', (SUN, STRAW, 'f7c35a'), ROPE], 6)

    def bake(self, name, mesh):
        assert len(self.faces) <= 1500, (name, len(self.faces))
        return mesh(name, np.asarray(self.vertices, dtype=np.float32), np.asarray(self.faces, dtype=np.int32),
                    np.asarray(self.rgb, dtype=np.uint8))


def _gold(p):
    p.base('89552b')
    rng = p.rng
    for j in range(6):
        y = (j-2.5)*.665
        limit = 12 if j < 2 else 16
        p.ridge(-3.53, 3.54 if limit==16 else 1.91, y, .298, tone='bf8331')
        for k in range(limit):
            x = -3.25+k*.43+rng.uniform(-.04,.04)
            v = y+rng.uniform(-.08,.08)
            h = .78+.082*sin(1.81*x+j)+rng.uniform(-.07,.07)
            # Folded fan of ochre blades, with a drooping diamond-shaped seed head.
            for i in range(3):
                a = tau*i/3+rng.uniform(-.43,.43)
                u, w = cos(a), sin(a)
                leaf = p.ring([(x-.06*w,v+.06*u,.224), (x+.06*w,v-.06*u,.224),
                               (x+.17*u+.09*w,v+.17*w-.09*u,h-.17),
                               (x+.27*u,v+.27*w,h+.023)])
                p.face(leaf, rng.choice(('f8ba32','eaa02a','ecbd3a','f5cd49','e3982c')))
            stem = p.ring([(x-.061,v-.03,.22), (x+.057,v+.043,.22), (x+.03,v,h+.016)])
            p.face(stem, 'b47b16')
            ear = p.ring([(x-.02,v,h-.12), (x+.16,v-.083,h+.068), (x+.23,v+.012,h+.16),
                          (x+.096,v+.076,h+.084), (x+.073,v+.008,h+.144)])
            for i,c in enumerate((STRAW,'ffdc66','ffed9a','ffd048')):
                p.face([ear[i-1 if i else 3],ear[i],ear[4]],c)
    p.fence((-3.56,-2.3), (.48,-2.3), 4)
    p.hay(3.08,-1.42,.81)
    # Straw guardian in a red tunic with a wide woven bamboo hat.
    x,y=2.47,-.9
    p.pole((x,y,.07),(x,y,1.61),.054,DARK)
    p.pole((x-.56,y,1.09),(x+.56,y,1.16),.036)
    p.bundle(x,y,.61,[(0,.27),(.32,.17),(.5,.26),(.62,.1)],[RED,'952d28',RED],6)
    p.bundle(x,y,1.18,[(0,.13),(.22,.16),(.28,.09)],[STRAW,SUN],6)
    p.bundle(x,y,1.39,[(0,.37),(.052,.39),(.27,.047)],[ROPE,(SUN,STRAW)],8)
    for sign in (-1,1):
        p.pole((x+sign*.13,y,1.12),(x+sign*.404,y,1.12+sign*.031),.105,RED,.141)


def _rice(p):
    p.base('6ba49a', wet=True)
    p.ridge(-3.72,3.72,0,.142,.216,'a6914e')
    rng=p.rng
    for j in range(8):
        v=(j-3.5)*.484+(.06 if j>=4 else -.06)
        for i in range(14):
            if i<4 and j<4:
                continue
            x=-3.25+i*.50+rng.uniform(-.056,.056)
            y=v+rng.uniform(-.05,.05)
            phase=rng.random()*tau
            for k in range(4):
                a=phase+tau*k/4
                u,w=cos(a),sin(a)
                h=rng.uniform(.38,.59)
                leaf=p.ring([(x,y,.08),(x+.095*u+.061*w,y+.095*w-.061*u,h*.61),
                             (x+.2*u+.045,y+.2*w,h),(x+.095*u-.061*w,y+.095*w+.061*u,h*.61)])
                p.face([leaf[0],leaf[1],leaf[3]],'467234')
                p.face([leaf[1],leaf[2],leaf[3]],rng.choice(('90ce51','c0df55','74bc4b','b2d451')))
    for i in range(24):
        x,y=rng.uniform(-3.25,3.23),rng.uniform(-1.95,1.95)
        if abs(y)<.18: continue
        p.face(p.ring([(x-.2,y,.108),(x,y-.026,.108),(x+.26,y+.022,.108),(x,y+.026,.108)]),'add9bb')
    # Counterweighted wooden shaduf and suspended water bucket.
    p.stones(-3.18,-1.76,4)
    for sign in (-1,1):
        p.pole((-2.74,-1.08+sign*.28,.06),(-2.74,-1.08+sign*.071,1.49),.078)
    p.pole((-2.74,-1.28,1.40),(-2.74,-.88,1.40),.064,CUT)
    p.pole((-3.57,-1.08,1.08),(-1.78,-1.08,1.77),.082,DARK,.047)
    p.bundle(-3.42,-1.08,.87,[(0,.12),(.19,.21),(.35,.15)],['63513f','8c806c'],6)
    p.pole((-1.84,-1.08,1.72),(-1.84,-1.08,.66),.018,ROPE, sides=3)
    for sign in (-1,1):
        p.pole((-1.84,-1.08,.69),(-1.84+sign*.162,-1.08,.51),.018,ROPE,sides=3)
    p.bundle(-1.84,-1.08,.24,[(0,.126),(.2,.175),(.245,.18),(.266,.14),(.202,.123)],
             [(WOOD,CUT),DARK,STRAW,'49362a'],7)
    p.fence((.68,2.30),(3.43,2.30), 4)


def _tea(p):
    p.base('997149')
    rng=p.rng
    for j in range(4):
        # Curving hedges have a shaded skirt and paired folded highlights on
        # the clipped crown. A gap at the end leaves a narrow picking path.
        y=(j-1.5)*.982
        for i in range(14):
            x=-3.49+.408*i
            v=y+.114*sin(1.62*x+j*.45)
            z=.72+.065*sin(2.9*x-j)+rng.uniform(-.027,.055)
            w=.425+rng.uniform(-.028,.026)
            if i in (0,13):
                w*=.71
                z*=.75
            row=p.ring([(x,v+w*u,.085+(z-.085)*h) for u,h in
                        [(-.67,0),(-1,.55),(-.7,.91),(.11,1),(.81,.86),(1,.44),(.72,0)]])
            if i:
                p.belt(row,prev, ('24472d','255631','43803e',rng.choice(('80ae46','91be46')),
                                  '5d9b42','356e39','1f5131'),loop=False)
            if i in (0,13):
                p.face(row if i==0 else row[::-1], '3c783e')
            prev=row
            if i in (0,13): continue
            u=x+rng.uniform(-.15,.15)
            a=v+rng.uniform(-.18,.18)
            for sign in (-1,1):
                p.face(p.ring([(u,a,z-.075),(u+sign*.17,a-.052*sign,z+.055),
                               (u+.068*sign,a+.08*sign,z+.085)]), rng.choice(('93c957','bad861','87ad48')))
    p.stones(2.37,-1.74,9,.44)
    p.fence((-3.79,-1.7),(-3.79,1.75),5)
    # Bamboo drying trays, upright basket with a darkened, recessed mouth.
    for y in (.33,1.32):
        for sign in (-1,1):
            p.pole((3.08,y+sign*.29,.08),(3.08,y+sign*.29,.66),.066)
        p.bundle(3.08,y,.593,[(0,.37),(.082,.44),(.124,.39),(.085,.365)],
                 [WOOD,STRAW,('558443','749d41')],8)
        for i in range(10):
            a=tau*i/10
            x,v=3.08+.242*cos(a),y+.242*sin(a)
            p.face(p.ring([(x,v,.674),(x+.086,v+.07,.733),(x-.105,v+.059,.70)]),'9ebe43')
    for x,y in [(3.06,-1.44),(3.19,-.68)]:
        p.bundle(x,y,.088,[(0,.208),(.14,.242),(.18,.252),(.42,.298),(.48,.306),(.49,.25),(.39,.217)],
                 [(CUT,'cc8a3c'),WOOD,(STRAW,'cc8a3c'),WOOD,SUN,'644531'],7)


def _farm(p):
    p.base('b18a51')
    p.stones(-1.85,-1.82,5)
    # Open-sided threshing shelter, plaster rear wall and timber lattice.
    for x in (-3.07,-.54):
        for y in (.27,1.69):
            p.bundle(x,y,.067,[(0,.143),(.21,.138),(.274,.11)],['75614a','c7b18a'],4)
            p.pole((x,y,.22),(x,y,1.59),.114,WOOD)
            p.pole((x,y,1.39),(x,y,1.49),.161,RED)
        p.pole((x,.13,1.472),(x,1.83,1.472),.094,DARK)
    for y in (.27,1.69):
        p.pole((-3.33,y,1.4),(-.29,y,1.4),.102,WOOD)
    p.face(p.ring([(-3.08,1.69,.093),(-.54,1.69,.093),(-.54,1.69,1.42),(-3.08,1.69,1.42)]),'f3dcaa')
    for x in (-2.3,-1.36):
        p.pole((x,1.62,.1),(x,1.62,1.43),.055,WOOD)
    for j in range(6):
        p.pole((-3.08,.49+j*.2,.15),(-3.08,.49+j*.2,1.45),.057,CUT)
    # Concave roof sections, lifted eaves and alternating bands of glazed tile.
    for i in range(17):
        x=-3.64+i*.23
        lift=.26*(abs(i-8)/8)**5
        row=p.ring([(x,.98+y,z+lift*k) for y,z,k in
                    [(-1.09,1.39,1),(-1.09,1.48,1),(-.54,1.67,.6),(0,2.12,.4),
                     (.54,1.67,.6),(1.09,1.48,1),(1.09,1.39,1)]])
        if i:
            p.belt(row,prev,('462b1e',DARK,JADE if i%2 else '355967',
                             '395861' if i%2 else TILE,'345561' if i%2 else TILE,JADE,DARK),loop=False)
        if i in (0,16):
            side=p.ring([(x,.98,1.455)])
            for j in range(6):
                edge=[row[j],row[j+1],side[0]]
                p.face(edge if i==0 else edge[::-1], 'ebc282' if j in (2,3) else WOOD)
        prev=row
    p.pole((-3.69,.98,2.13),(.08,.98,2.13),.115,JADE)
    for x in (-3.59,-.01):
        p.bundle(x,.98,2.136,[(0,.152),(.15,.094),(.26,.047)],[JADE,TILE],5)
    p.hay(-2.64,.89,.74)
    p.hay(-1.34,1.07,.87)
    # Long-handled hoe and a three-tine fork leaned against the beam.
    for x in (-.83,-.48):
        p.pole((x,-.21,.128),(x,.35,1.45),.031,CUT)
    p.pole((-.985,-.19,.147),(-.68,-.19,.147),.096,'516165')
    p.pole((-.61,-.156,.22),(-.35,-.156,.22),.026,DARK)
    for x in (-.604,-.48,-.356):
        p.pole((x,-.155,.224),(x,-.306,.116),.018,DARK,.01,3)
    p.fence((-3.73,-1.96),(-3.73,-.26),3)
    p.fence((.49,-2.3),(3.36,-2.3),4)
    # Rosettes of leafy greens, varied across five ridges.
    for j in range(5):
        y=-1.61+.8*j
        p.ridge(.28,3.49,y,.307,.212)
        for k in range(5):
            x=.613+k*.63
            z=p.rng.uniform(.36,.55)
            for i in range(4):
                a=tau*(i+.17*j+p.rng.random()*.146)/4
                u,v=cos(a),sin(a)
                leaf=p.ring([(x,y,.18),(x+.15*u+.128*v,y+.15*v-.128*u,z),
                             (x+.275*u,y+.275*v,z+.075),(x+.15*u-.128*v,y+.15*v+.128*u,z)])
                p.face([leaf[0],leaf[1],leaf[3]],'447032')
                p.face([leaf[1],leaf[2],leaf[3]],p.rng.choice(('aaca51','80af45','5f973e')))
    p.hay(-2.96,-1.31,.883)


def make_fields(mesh):
    fields={}
    for i, (name,build) in enumerate((('FieldGold',_gold), ('FieldRice',_rice),
                                      ('FieldTea',_tea), ('FieldFarm',_farm))):
        plot=_Plot(1987+i)
        build(plot)
        fields[name]=plot.bake(name,mesh)
    return fields
