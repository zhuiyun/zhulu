"""Reusable, branch-built deciduous, evergreen and riparian Blender assets.

The modeller operates in metres (Z up). The supplied mesh factory creates
the Blender data block and assigns its per-face Albedo attribute.
"""
from functools import lru_cache
from math import cos, sin, tau
from random import Random

import bmesh
from mathutils import Vector as V
import numpy as np

UP = V((0, 0, 1))
O = V((0, 0, 0))


def polar(angle, radius=1., height=0.):
    return V((radius*cos(angle), radius*sin(angle), height))


def tint(c, gain):
    return tuple(min(255, max(0, round(v * gain))) for v in c)


@lru_cache(None)
def cage(detail):
    bm = bmesh.new()
    try:
        bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1.)
        bm.verts.index_update()
        return ([v.co.copy() for v in bm.verts],
                [tuple(v.index for v in face.verts) for face in bm.faces])
    finally:
        bm.free()


class Tree:
    def __init__(self, seed):
        self.rng = Random(seed)
        self.points = []
        self.faces = []
        self.pigments = []

    def point(self, p):
        self.points.append(tuple(p))
        return len(self.points) - 1

    def tri(self, a, b, c, color):
        self.faces.append((a,b,c))
        self.pigments.append(color)

    def stem(self, path, widths, paint, sides=4, cap=False):
        # Transport the section along the branch without twisting its ridges.
        axis = (path[1]-path[0]).normalized().orthogonal().normalized()
        shade = [tint(paint, self.rng.uniform(.79, 1.13)) for _ in range(sides)]
        for j,p in enumerate(path):
            tangent = (path[min(j+1,len(path)-1)]-path[max(0,j-1)]).normalized()
            tangent_y = tangent.cross(axis).normalized()
            axis = tangent_y.cross(tangent)
            ring = [self.point(p + widths[j]*(cos(k*tau/sides)*axis + sin(k*tau/sides)*tangent_y))
                    for k in range(sides)]
            if j:
                for k in range(sides):
                    self.tri(prev[k-1], prev[k], ring[k], shade[k])
                    self.tri(prev[k-1], ring[k], ring[k-1], shade[k])
            elif cap:
                for k in range(2, sides):
                    self.tri(ring[0], ring[k], ring[k-1], shade[k])
            prev = ring
        if cap:
            for k in range(2, sides):
                self.tri(ring[0], ring[k-1], ring[k], shade[k])

    def crown(self, centre, xyz, angle, palette, detail=1, pointed=False):
        # Compress and twist each geodesic crown independently. Flatten lower
        # branches and pull the tops of conifer sprays into uneven leaders.
        vertices, triangles = cage(detail)
        s, c = sin(angle), cos(angle)
        ring, heights = [], []
        for v in vertices:
            p = v*self.rng.uniform(.82, 1.19)
            if pointed:
                flared = (1.13-.46*p.z)
                p.x *= flared
                p.y *= flared
                p.z = p.z * (1.25 if p.z > 0 else .56)
            else:
                p.z += .1*p.x-.18*p.y
            x,y,z = p.x*xyz[0],p.y*xyz[1],p.z*xyz[2]
            ring.append(self.point(centre + V((c*x-s*y, s*x+c*y, z))))
            heights.append(v.z)
        for a,b,d in triangles:
            light = (heights[a]+heights[b]+heights[d])/3
            k = min(len(palette)-1,max(0,int((.5+.59*light)*len(palette))))
            self.tri(ring[a],ring[b],ring[d],tint(palette[k],self.rng.uniform(.95,1.05)))

    def leaf(self, foot, run, half, color, bend=.15):
        # A folded leaf with a midrib; its two unequal planes catch the sun.
        side = UP.cross(run).normalized()*half
        p = foot + run*.49 + UP*(bend*run.length)
        a,b,m,c,d = [self.point(q) for q in (foot,p-side,p+UP*half*.48,p+side,foot+run)]
        self.tri(a,b,m,tint(color,.76))
        self.tri(a,m,c,tint(color,.90))
        self.tri(m,b,d,color)
        self.tri(m,d,c,tint(color,1.1))

    def bole(self, path, widths, color):
        self.stem(path,widths,color,6,True)
        for i in range(5):
            t = i*tau/5+self.rng.uniform(-.2,.2)
            self.stem([UP*.29, polar(t,self.rng.uniform(.48,.81),-.1)],
                      [.168,.039],color,3)

    def broadleaf(self, name):
        # Species differ in bole lean, distribution of branch whorls and leaf
        # colour, not just a tint on a shared crown.
        palette, spread, h, sweep = {
            'Gold': (((135,76,30),(210,121,32),(244,170,41),(255,213,74),(255,231,116)),1.79,5.52,.14),
            'Maple': (((108,38,25),(161,43,27),(207,57,25),(237,94,36),(253,149,47)),1.88,4.42,.44),
            'Green': (((24,76,48),(41,103,50),(66,137,58),(113,167,66),(161,192,76)),1.77,5.02,-.26),
            'Elm': (((41,80,45),(72,113,50),(101,143,56),(146,172,68),(176,191,83)),1.65,5.55,.59),
        }[name]
        wood = (101,63,42)
        spine = [UP*-.17, V((-.09,.02,.65)), V((.14,-.06,h*.36)),
                 V((-.08,.06,h*.57)), V((sweep,.07,h*.81)),V((sweep,.14,h))]
        self.bole(spine,[.38,.23,.21,.16,.104,.047],wood)
        offset = self.rng.uniform(0,tau)
        for j in range(7):
            t = offset + 2.4*j
            p = spine[2 if j<3 else 3 if j<6 else 4]
            length = spread * self.rng.uniform(.72,1.05) * (1-.065*j)
            centre = polar(t,length,h*(.59+j*.059)) + V((sweep*.5,0,0))
            elbow = p.lerp(centre,.53) + polar(t+.9,.21,-.17)
            end = centre + polar(t+.82,.55,-.28)
            self.stem([p,elbow,centre],[.144,.093,.037],wood,3)
            self.stem([elbow,end],[.084,.026],wood,3)
            gain = .86+j*.022
            colours = [tint(rgb,gain) for rgb in palette]
            size = self.rng.uniform(.8,1.12)
            self.crown(centre,(1.27*size,1.03*size,.87*size),t,colours)
            self.crown(end,(.77,.67,.59),t+.7,colours)
            if j == 3:
                self.crown(centre+polar(t-.9,.56,.38),(.71,.74,.56),t-.9,colours)
            # Break up the outer silhouette with leaf sprays on new shoots.
            for k in (-1,1):
                shoot = centre + polar(t+k*.74,.48*size,.16*size)
                self.leaf(shoot,polar(t+k*.97,.73,.61),.168,colours[3])
        self.crown(spine[-1],(1.15,1.06,1.18),offset,palette)

    def pine(self, old):
        wood = (114,66,40)
        palette = ((23,64,57),(25,83,66),(40,111,77),(79,145,75),(123,171,77))
        if old:
            spine = [UP*-.21,V((.17,0,.71)),V((-.4,.07,2.03)),V((.13,.16,3.19)),
                     V((.91,-.03,4.11)),V((.66,-.13,5.39))]
        else:
            spine = [UP*-.14,V((.08,.04,1.0)),V((-.08,.01,2.35)),V((0,.1,3.9)),
                     V((.03,-.08,5.44)), V((.08,.06,6.83))]
        self.bole(spine,[.46,.255,.205,.145,.09,.026],wood)
        for j in range(10):
            t = j*2.4+.52
            p = spine[2+j//4].lerp(spine[3+j//4],(j%4)/4)
            size = 1-j*.05
            length = size*self.rng.uniform(1.0,1.52)
            if old:
                length += .63
            elbow = p + polar(t,length*.72,-.29 if old else -.32)
            crown = p + polar(t+.09,length,.16 if old else -.05)
            self.stem([p,elbow,crown],[.13*size,.09*size,.035],wood,3)
            colours = [tint(rgb,.85+.025*j) for rgb in palette]
            self.crown(crown,(size*1.18,size*.94,.57 if old else .97),t,colours,pointed=not old)
            if j % 2 == 0:
                second = elbow + polar(t-.86,.48,.39)
                self.crown(second,(size*.83,size*.79,.5 if old else .75),t-.7,colours,pointed=not old)
        self.crown(spine[-1]-UP*.13,(1.32 if old else 1.,1.02,.82 if old else 1.04),
                   .7,palette,pointed=not old)

    def willow(self):
        bark=(95,72,43)
        tones=((29,87,64),(47,115,63),(85,145,63),(127,173,69),(169,196,85))
        self.bole([UP*-.19,V((.12,-.03,.8)),V((-.21,0,1.62)),V((.22,.05,2.91)),V((.43,.24,4.2))],
                  [.42,.28,.25,.2,.09],bark)
        self.crown(V((.48,.21,4.47)),(1.6,1.48,1.24),.4,tones)
        for j in range(6):
            t = j*2.4
            root = V((.22,.05,2.91))
            elbow = root + polar(t,.82,.61)
            head = root + polar(t+.1,self.rng.uniform(1.19,1.73),self.rng.uniform(.45,1.21))
            self.stem([root,elbow,head],[.154,.093,.035],bark,3)
            self.crown(head,(1.2,.84,.72),t,tones)
            # Branches split into long drooping leafy streamers with a
            # staggered fringe and brighter shoots.
            for k in range(3):
                a = t+(k-1)*.4
                p = head + polar(a,.72,.08)
                q = p + polar(a,.32,-self.rng.uniform(.45,1.28))
                end = q + polar(a,.08,-self.rng.uniform(.86,1.58))
                self.stem([p,q,end],[.22,.147,.012],tones[1+(j+k)%3],3)
                self.leaf(q,polar(a+.9,.16,-.8),.091,tones[3],.03)

    def bamboo(self):
        for i in range(4):
            a = 2.4*i
            h = self.rng.uniform(4.7,7.1)
            root = polar(a,i*.18,-.15)
            axis = polar(a,.41+i*.15,h)
            chain = [root+axis*(k/5)+polar(a+.5,.17*sin(k*.63)) for k in range(6)]
            self.stem(chain,[.105,.106,.089,.071,.058,.022],(108,151,62),4,True)
            for k in range(1,5):
                p = chain[k]
                r = .121-.01*k
                self.stem([p-UP*.023,p+UP*.03],[r,r],(159,174,77),4)
            for k in range(3,6):
                t = a+k*2.5
                p = chain[k]
                end = p+polar(t,.77,.24 if k!=5 else .14)
                self.stem([p,end],[.048,.013],(84,126,49),3)
                for j in range(4):
                    toe = p.lerp(end,.31+.22*j)
                    self.leaf(toe,polar(t+(.79 if j%2 else -.89),self.rng.uniform(.55,.93),
                                         self.rng.uniform(-.26,.18)),.136,
                              self.rng.choice(((40,115,60),(69,144,60),(122,171,58))),.24)

    def shrub(self, berries):
        tones = ((30,79,59),(45,115,68),(67,146,73),(126,170,69),(170,194,82)) if berries else (
            (80,92,48),(113,126,49),(145,154,59),(177,180,68),(217,197,91))
        for j in range(7):
            a = j*2.4
            p = polar(a,.74-.105*j,.28+.136*j)
            self.crown(p,(.69,.56,.52),a,tones)
            for k in range(2):
                self.leaf(p+polar(a,.22,.27),polar(a+(.42 if k else -.42),.55,.3),
                          .127,self.rng.choice(tones[2:]))
            if berries and j%2==0:
                self.crown(p+polar(a,.45,.35),(.097,.10,.093),a,
                           ((158,47,30),(229,80,31),(250,143,43)))

    def wild(self, reed):
        for j in range(7):
            a = j*2.4
            toe = polar(a,.115*j,-.063)
            h = self.rng.uniform(.9,1.36) if reed else self.rng.uniform(.48,.87)
            head = toe + polar(a+.53,.13,h)
            self.stem([toe,head],[.037,.022],(97,135,56),3)
            for i in range(4):
                t = i*tau/4+a
                rise = self.rng.uniform(.58,1.08)*h if reed else self.rng.uniform(.16,.39)
                self.leaf(toe,polar(t,self.rng.uniform(.32,.56),rise),.093,
                          self.rng.choice(((69,119,59),(106,151,57),(154,177,64))),.22)
            if reed:
                self.stem([head,head+UP*.07,head+polar(a,.024,.36)],
                          [.043,.091,.05],(168,97,43),5,True)
            else:
                paint = self.rng.choice(((253,206,65),(255,235,189),(250,158,32)))
                for k in range(5):
                    self.leaf(head,polar(a+k*tau/5,.228,.072),.081,paint,-.067)
                self.crown(head+UP*.027,(.082,.085,.075),a,((165,73,24),(231,122,29),(254,178,36)))


def make_forest(mesh):
    """Return asset keys mapped to shared native Blender meshes."""
    forest = {}
    for i,key in enumerate(('Pine','OldPine','Bamboo','Gold','Maple','Green','Elm',
                            'Willow','Shrub','Brush','Flowers','Reeds')):
        model = Tree(65141+i)
        if key in ('Pine','OldPine'):
            model.pine(key=='OldPine')
        elif key=='Bamboo':
            model.bamboo()
        elif key=='Willow':
            model.willow()
        elif key in ('Shrub','Brush'):
            model.shrub(key=='Shrub')
        elif key in ('Flowers','Reeds'):
            model.wild(key=='Reeds')
        else:
            model.broadleaf(key)
        forest[key] = mesh('Flora.'+key, np.asarray(model.points,dtype=np.float32),
                           np.asarray(model.faces,dtype=np.int32),
                           np.asarray(model.pigments,dtype=np.uint8))
    return forest
