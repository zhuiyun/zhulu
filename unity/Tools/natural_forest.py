"""Procedural North China woodland for the Blender campaign.

All leaves, culms, bark, roots, needles and catkins are mesh geometry. Units are
metres, Z is up. Each species has one local-space master for instancing. The mesh
callback receives triangular topology and sRGB colours per face.
"""
from math import tau, sin, cos, pi, sqrt
from random import Random

import numpy as np
from mathutils import Vector as V


Z = V((0, 0, 1))
GOLDEN = 2.39996323


def polar(t, d=1., z=0.):
    return V((d*cos(t), d*sin(t), z))


def tone(col, k):
    return tuple(max(0, min(255, round(q*k))) for q in col)


# Normalised by hand for a palette under neutral sunlight. The tree-specific
# variation is amplified at the tips, and bark remains cool in the understory.
DECIDUOUS = {
    'Maple':  (5.7, 2.65, .32, ((91,49,30),(127,53,31),(159,64,32),(183,82,35),(174,105,46))),
    'Gold':   (6.8, 2.44, .11, ((98,94,42),(136,116,40),(159,128,46),(180,138,54),(196,161,66))),
    'Green':  (6.1, 2.73,-.29, ((48,69,39),(61,83,45),(75,100,52),(89,110,49),(99,118,54))),
    'Elm':    (6.8, 2.57, .47, ((59,73,38),(71,86,41),(91,106,48),(114,119,53),(129,128,63))),
    'Birch':  (7.5, 1.84,-.34, ((69,88,42),(88,105,50),(111,119,48),(143,138,66),(163,145,76))),
    'Sapling':(3.8, 1.45, .23, ((52,80,42),(62,90,49),(72,99,47),(91,113,58),(123,130,59)))
}
PINE = ((34,58,44),(38,66,48),(47,76,52),(59,88,57),(72,94,62))
WILLOW = ((61,83,50),(78,102,55),(95,115,62),(108,130,71),(122,141,74))
BAMBOO = ((44,72,44),(55,83,44),(70,95,49),(85,112,55),(104,121,61))
FLAX = ((79,92,42),(99,110,54),(113,124,68),(139,136,76),(157,148,89))


class Plant:
    def __init__(self, key, seed):
        self.key = key
        self.rng = Random(seed)
        self.r = self.rng.uniform
        self.pick = self.rng.choice
        self.v, self.f, self.c = [], [], []

    def point(self, p):
        self.v.append(tuple(p))
        return len(self.v)-1

    def tri(self, a,b,c, paint):
        self.f.append((a,b,c))
        self.c.append(paint)

    def wood(self, path, radii, col, n=3, cap=False, knurl=.10):
        # Parallel transport avoids inversions when a shoot crosses vertical.
        start = (path[1]-path[0]).normalized()
        x = start.orthogonal().normalized()
        sides = [tone(col,self.r(.82,1.16)) for _ in range(n)]
        for i,p in enumerate(path):
            t = (path[min(len(path)-1,i+1)]-path[max(0,i-1)]).normalized()
            y = t.cross(x).normalized()
            x = y.cross(t)
            ring = []
            for j in range(n):
                a = tau*j/n
                radius = radii[i]*(1+self.r(-knurl,knurl))
                ring.append(self.point(p+(x*cos(a)+y*sin(a))*radius))
            if i:
                for j in range(n):
                    c = sides[j]
                    if self.key == 'Birch' and n>4 and self.rng.random()<.065:
                        c = (97,89,80)
                    self.tri(old[j-1],old[j],ring[j],c)
                    self.tri(old[j-1],ring[j],ring[j-1],tone(c,self.r(.94,1.07)))
            elif cap:
                for j in range(2,n):
                    self.tri(ring[0],ring[j],ring[j-1],col)
            old = ring
        if cap:
            for j in range(2,n):
                self.tri(old[0],old[j-1],old[j],col)

    def trunk(self, path, radius, col):
        n = len(path)
        self.wood(path,[radius*(1.9 if i==0 else 1.17 if i==1 else
                     (1-i/(n-.42))**.76) for i in range(n)],col,9,True,.16)
        for j in range(6):
            a = j*GOLDEN+self.r(-.18,.18)
            r = radius*self.r(2.6,4.3)
            self.wood([path[0].lerp(path[1],.8), polar(a,r*.59,.052),
                       polar(a+.19,r,-.14)],[radius*.72,radius*.54,.014],col,4)

    def leaf(self, base, a, length, tilt, width, col, fold=.13):
        # Two inclined planes share the midrib. Roll, pitch, tip angle and
        # asymmetry differ even within one spray.
        h = length*cos(tilt)
        run = polar(a,h,length*sin(tilt))
        rib = base+run*self.r(.39,.63)
        side = polar(a+pi/2,width*.5,width*self.r(-.42,.42))
        camber = Z*(fold*length)
        l,r = rib-side+camber,rib+side*self.r(.75,1.17)+camber
        i,j,k,m = (self.point(p) for p in (base,l,base+run,r))
        self.tri(i,j,k,col)
        self.tri(i,k,m,tone(col,self.r(.82,1.17)))

    def fan(self, pos, t, scale, palette, light, count=6, slender=False):
        offset = self.r(-.35,.35)
        tone_id = self.rng.randrange(1,4)
        for k in range(count):
            a = t+offset+k*GOLDEN+self.r(-.21,.21)
            length = self.r(.21,.37)*scale
            tilt = self.r(-.61,.71)-(.19 if slender else 0)
            width = length*self.r(.20,.31) if slender else length*self.r(.48,.74)
            shade = max(0,min(4,tone_id+self.pick((-1,0,0,1))))
            c = tone(palette[shade],light*self.r(.87,1.17))
            self.leaf(pos,a,length,tilt,width,c,self.r(-.085,.16))

    def deciduous(self):
        h, width, sweep, palette = DECIDUOUS[self.key]
        young = self.key == 'Sapling'
        birch = self.key == 'Birch'
        strength = .51 if young else .75 if birch else 1
        r = self.r
        bark = (182,175,155) if birch else (82,67,52)
        twig = (104,91,70) if birch else (79,67,47)
        spine = [Z*-.21,polar(.3,.043,.43)]
        for i in range(2,11):
            u = i/11
            spine.append(V((sweep*u+.07*sin(i*.98),.074*sin(i*1.9),u*h)))
        self.trunk(spine,.198*strength,bark)
        n = 9 if young else 11
        turn = r(0,tau)
        elbows = []
        for j in range(n):
            u = (j+.35)/n
            angle = turn+j*GOLDEN+r(-.29,.29)
            root = spine[3+int(6.75*u)]
            reach = width*(.37+.40*sin(1.1+u*2.2))*r(.81,1.08)
            tip = polar(angle,reach,h*(.48+.44*u+r(-.044,.03)))+V((u*sweep,0,0))
            elbow = root.lerp(tip,r(.35,.64))+polar(angle+.76,.17,-r(.17,.48))
            elbows.append((root,elbow,angle,u))
            thick = strength*(1-u*.55)
            self.wood([root,elbow,tip],[.105*thick,.063*thick,.019*thick],bark,4)
            gain = (.79+.25*u)*r(.92,1.1)
            for i in range(4):
                p = elbow.lerp(tip,.1+.30*i)
                a = angle+(-1 if i%2 else 1)*r(.36,1.57)
                side = r(.33,.63)*strength**.65
                end = p+polar(a,side,r(.12,.57)*strength)
                knee = p.lerp(end,.54)+polar(a+.63,side*.17,r(-.1,.07))
                self.wood([p,knee,end],[.034*thick,.023*thick,.008*thick],twig)
                for k in range(4):
                    node = knee.lerp(end,.08+k*.30)
                    direction = a+k*GOLDEN+r(-.24,.24)
                    shoot = node+polar(direction,r(.26,.58)*strength**.66,
                                     r(-.24,.53)*strength)
                    self.wood([node,shoot],[.013*strength,.0038*strength],twig)
                    light = gain*r(.93,1.11)
                    for m in range(3):
                        pnt = node.lerp(shoot,.23+.38*m)
                        self.fan(pnt,direction,strength**.61,palette,light*(.88+.08*m))

        # Shorter second-flush shoots grow upwards from the scaffold bends.
        # Stagger them to retain gaps between the major crown lobes.
        for j,(root,knee,t,u) in enumerate(elbows):
            base = root.lerp(knee, r(.58,.98))
            angle = t + (-1 if j%2 else 1)*r(.82,1.43)
            top = base+polar(angle,r(.38,.71)*strength,r(.42,.92)*strength)
            self.wood([base,top],[.023*strength,.006*strength],twig)
            for side in (-1,1):
                q = top + polar(angle+side*.93,r(.19,.36)*strength,r(.04,.28)*strength)
                self.wood([top,q],[.01*strength,.004*strength],twig)
                for n in range(3):
                    self.fan(top.lerp(q,.28+.35*n),angle+side*.7,
                             strength**.58*.9,palette,r(.79,.96)+.09*u)

    def pine(self):
        # Upright and wind-trained pines form tiers of irregular bent limbs,
        # each carrying lateral shoots with upturned needle fascicles.
        old = self.key=='OldPine'
        fir = self.key=='Evergreen'
        r = self.r
        bark = (93,65,45) if old else (82,61,45)
        tip_bark = (79,71,48)
        h = 5.86 if old else 7.93 if fir else 7.43
        axis = [Z*-.21,polar(-.23,.064,.48)]
        for i in range(2,15):
            u = i/14
            x = (.52*sin(8.47*u+.41)*min(1.,u*2.62)+u*.62) if old else .09*sin(7.78*u)
            axis.append(V((x,.103*sin(.8*i),u*h)))
        self.trunk(axis,.239 if old else .155,bark)
        n = 24
        turn = r(0,tau)
        for i in range(n):
            u = i/n
            a = i*GOLDEN+turn+r(-.32,.32)
            node = int((5 if old else 2 if fir else 4)+(9 if old else 12 if fir else 10)*u)
            base = axis[node].lerp(axis[node+1],r(0,.65))
            width = (1-u**1.6)**.78
            length = r(1.36,1.94)*width
            if old: length += .27
            elbow = base+polar(a,length*.55,r(-.40,-.03) if not old else r(-.17,.15))
            end = base+polar(a+r(-.21,.21),length,r(.06,.37) if old else r(-.22,.15)+.24*u)
            self.wood([base,elbow,end],[.069*width+.01,.047*width+.008,.009],bark,4)
            glow = r(.93,1.08)*(.82+.26*u)
            for j in range(6):
                f = j/5
                p = base.lerp(elbow,.38+.295*j) if j<3 else elbow.lerp(end,.34*(j-2))
                d = a+(-1 if j%2 else 1)*(1-.42*f)*r(.73,1.35)
                branch = (1-.36*f)*r(.46,.79)*(.51+.49*width)
                q = p+polar(d,branch,r(.05,.34))
                self.wood([p,q],[.024,.004],tip_bark)
                for k in range(7):
                    stem = p.lerp(q,.08+.15*k)
                    colour = self.pick(PINE)
                    spray_size = r(.75,1.19)*(.89+.15*width)
                    for m in range(6):
                        t = d+(m-2.5)*.66+r(-.2,.2)
                        s = spray_size*r(.23,.45)
                        pitch = r(.14,1.02) - (.19 if fir else 0)
                        needle = polar(t,s*cos(pitch),s*sin(pitch))
                        delta = polar(t+pi/2,s*r(.073,.19),s*r(-.13,.13))
                        tip = self.point(stem+needle)
                        l = self.point(stem-delta)
                        b = self.point(stem+delta)
                        self.tri(l,tip,b,tone(colour,glow*r(.8,1.22)))

    def willow(self):
        r = self.r
        trunk = [Z*-.19,V((.06,-.09,.42)),V((-.12,.02,1.37)),V((-.27,.07,2.06)),
                 V((.18,.21,2.75)),V((.32,.27,3.34)),V((.31,.07,4.21)),V((.08,.24,4.94))]
        bark = (82,68,48)
        self.trunk(trunk,.281,bark)
        crests = []
        for j in range(11):
            t = GOLDEN*j+r(-.14,.14)
            p = trunk[3+j//3]
            knee = p+polar(t,.63,r(.55,1.16))
            q = polar(t,(1.84-.098*j)*r(.85,1.16),r(3.62,4.24)+j*.124)
            self.wood([p,knee,q],[.135,.074,.025],bark,5)
            for k in range(4):
                a = t+(-1 if k%2 else 1)*r(.32,1.18)
                joint = knee.lerp(q,k*.325)
                head = joint+polar(a,r(.38,.85),r(.13,.49))
                self.wood([joint,head],[.033,.012],bark)
                crests.append((joint, head, a))
                self.fan(head,a,1.16,WILLOW,1.)
                for side in (-1,1):
                    d = a+side*.63
                    length = r(1.3,3.1)
                    chain = [head,head+polar(d,.31,-.13),head+polar(d,.41,-length*.47),
                             head+polar(d,.47,-length)]
                    self.wood(chain,[.016,.012,.009,.003],(104,108,54))
                    light = r(.82,1.12)
                    for n in range(12):
                        u = n*.25
                        base = chain[int(u)].lerp(chain[int(u)+1],u%1)
                        for i in (-1,1):
                            angle = d+i*r(.55,2.)
                            self.leaf(base,angle,r(.32,.57),r(-1.31,-.53),r(.046,.105),
                                      tone(self.pick(WILLOW),light),.067)

        for joint,head,a in crests:
            tip = head + polar(a+r(-1.3,1.3),r(.19,.43),r(.06,.28))
            self.wood([head,tip],[.013,.004],bark)
            for p in (joint.lerp(head,.68),head.lerp(tip,.43),tip):
                self.fan(p,a,1.41,WILLOW,r(.84,1.04),6,True)

    def bamboo(self):
        r = self.r
        for i in range(6):
            t = GOLDEN*i
            h = r(4.9,7.24)
            toe = polar(t,i*.106,-.19)
            arc = r(.53,1.23)
            axis = [toe+polar(t,arc*(k/10)**1.6,h*k/10) for k in range(11)]
            widths = [.074-.0047*k for k in range(11)]
            self.wood(axis,widths,(91,106,52),6,True,.025)
            for k in range(1,11):
                stem = axis[k]
                w = widths[k]+.009
                self.wood([stem-Z*.016,stem+Z*.018],[w,w],(140,142,83),6,False,.025)
                if k<5: continue
                angle = t+k*GOLDEN
                for j in (-1,1):
                    a = angle+j*1.05
                    p = stem+polar(a,r(.28,.5),r(.19,.43))
                    self.wood([stem,p],[.021,.012],(108,117,58))
                    for b in (-1,0,1):
                        d = a+b*.72
                        q = p+polar(d,r(.47,.66),r(-.22,.32))
                        self.wood([p,q],[.013,.003],(91,115,61))
                        for n in range(7):
                            v = p.lerp(q,.15+n*.137)
                            for sign in (-1,1):
                                u = d+sign*r(.37,1.12)
                                self.leaf(v,u,r(.31,.59),r(-.97,.31),r(.063,.119),
                                          tone(self.pick(BAMBOO),.8+k*.028),.114)

    def shrub(self):
        r = self.r
        berries = self.key=='Shrub'
        pal = BAMBOO if berries else FLAX
        for j in range(8):
            t = j*GOLDEN+r(-.35,.35)
            base = polar(t,.13,-.12)
            elbow = polar(t,.47,.38)
            end = polar(t,.96-.083*j,r(.74,.97)+.068*j)
            self.wood([base,elbow,end],[.039,.024,.01],(91,74,50))
            for k in range(4):
                p = elbow.lerp(end,.09+.29*k)
                d = t+k*GOLDEN
                q = p+polar(d,r(.22,.39),r(-.09,.36))
                self.wood([p,q],[.013,.004],(99,84,56))
                for n in range(3):
                    self.fan(p.lerp(q,.33*(n+1)),d,.83,pal,.91+k*.038,5)
                if berries and k==2:
                    for i in range(3):
                        p = q+polar(t+i*2.1,.039,-.03)
                        ring = [self.point(p+polar(k*tau/3,.036)) for k in range(3)]
                        head,base = self.point(p+Z*.038),self.point(p-Z*.041)
                        for a in range(3):
                            self.tri(head,ring[a-1],ring[a],(150,63,37))
                            self.tri(base,ring[a],ring[a-1],(108,45,27))

    def meadow(self):
        r = self.r
        reed = self.key=='Reeds'
        for j in range(13):
            d = j*GOLDEN+r(-.18,.18)
            p = polar(d,sqrt(j)*.204,-.078)
            h = r(.84,1.58) if reed else r(.36,.78)
            q = p+polar(d,.16,h)
            self.wood([p,p.lerp(q,.7)-polar(d,.085),q],[.018,.014,.007],(97,110,59))
            for n in range(7):
                a = d+n*GOLDEN
                root = p+Z*r(0,.13)
                self.leaf(root,a,r(.58,1.01)*h,r(.46,1.12),r(.025,.069),self.pick(FLAX),.21)
            if reed:
                self.wood([q,q+Z*.053,q+polar(d,.04,.34),q+polar(d,.047,.38)],
                          [.018,.059,.054,.006],(136,96,54),5)
            else:
                flower = self.pick(((203,185,130),(198,155,66),(174,117,53),(218,207,174)))
                for m in range(7):
                    self.leaf(q,d+m*tau/7,r(.083,.133),r(.08,.47),.067,flower,-.13)
                self.wood([q,q+Z*.035],[.036,.023],(173,104,38),5,True)

    def build(self, factory):
        if self.key in DECIDUOUS:
            self.deciduous()
        elif self.key in ('Pine','OldPine','Evergreen'):
            self.pine()
        elif self.key == 'Willow':
            self.willow()
        elif self.key == 'Bamboo':
            self.bamboo()
        elif self.key in ('Shrub','Brush'):
            self.shrub()
        else:
            self.meadow()
        return factory('Flora.'+self.key, np.asarray(self.v,dtype=np.float32),
                       np.asarray(self.f,dtype=np.int32),np.asarray(self.c,dtype=np.uint8))


def make_forest(mesh):
    return {key:Plant(key,344640+i).build(mesh) for i,key in enumerate((
        'Pine','OldPine','Bamboo','Gold','Maple','Green','Elm','Willow',
        'Shrub','Brush','Flowers','Reeds'))}


def make_extra(mesh):
    return {key:Plant(key,60278+i).build(mesh) for i,key in enumerate((
        'Evergreen','Sapling','Birch'))}
