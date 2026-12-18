"""Instanced rock formations for Blender, in metres. Ground plane is z = 0."""
from functools import lru_cache
from math import sin, cos, copysign, tau
from random import Random

import bmesh
import numpy as np

# The low, high and lichen tones are chosen to sit between exposed bedrock
# and conifer green. Darker seams are part of the geometry, not decals.
_STONE = {
    'gneiss': ((54,62,65), (169,170,153), (107,133,64)),
    'slate': ((49,61,73), (147,169,171), (95,131,68)),
    'ice': ((47,56,71), (153,168,181), (90,107,88)),
    'rust': ((87,56,48), (218,166,110), (127,145,66)),
    'umber': ((72,54,49), (182,133,99), (111,131,68)),
    'ochre': ((84,65,48), (211,172,119), (136,149,76)),
    'river': ((47,61,63), (159,173,165), (100,133,65)),
    'flint': ((55,58,60), (173,164,146), (149,155,78)),
}


@lru_cache(maxsize=2)
def _cage(detail):
    bm = bmesh.new()
    try:
        bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1)
        bm.verts.index_update()
        return ([tuple(v.co) for v in bm.verts], [tuple(v.index for v in f.verts) for f in bm.faces])
    finally:
        bm.free()


class _Formation:
    def __init__(self, seed, stone, summit):
        self.rng = Random(seed)
        self.low, self.high, self.lichen = np.asarray(_STONE[stone], dtype=float)
        self.snow = stone == 'ice'
        self.summit = summit
        self.vertices, self.faces, self.colors = [], [], []

    def point(self, x, y, z):
        self.vertices.append((x, y, z))
        return len(self.vertices)-1

    def triangle(self, a, b, c, tint, patina):
        # Colour the upper surfaces of ledges preferentially. Warping the
        # snowline lets snow collect in gullies below the main ice cap.
        tri = np.asarray([self.vertices[k] for k in (a,b,c)])
        normal = np.cross(tri[1]-tri[0], tri[2]-tri[0])
        up = normal[2]/np.linalg.norm(normal)
        x, y, z = tri.mean(axis=0)
        alt = z/self.summit
        vein = .5*sin(1.5*x + y*.4) + .32*cos(y*2.1 - x*.66 + z*.23)
        raw = .31 + .38*alt + .22*max(0,up) + .07*vein
        rgb = self.low + (self.high-self.low)*max(.03, min(1,raw))
        if self.snow and alt > .75 + .126*vein - .15*up:
            rgb = np.array([192,211,224]) + np.array([56,39,25])*max(0,up)
        elif patina and up>.34 and vein+.33*up > .02 and alt > .1:
            rgb = rgb*.2 + self.lichen*(.72+.22*up)
        rgb = rgb * tint * self.rng.uniform(.94,1.06)
        self.colors.append(rgb)
        self.faces.append((a,b,c))

    def crag(self, x, y, rx, ry, h, bearing, layers, n, rake, lean, shape=.84, patina=True):
        """Loft a sheared rock spine. Layers give height, radial taper and mineral tint."""
        r = self.rng.uniform
        phase, shift = r(0,tau), r(-.17,.17)
        cp, sp = cos(bearing), sin(bearing)
        shell = []
        for j in range(n):
            theta = phase + (j+r(-.17,.17))*tau/n
            u,v = (copysign(abs(t)**shape,t) for t in (cos(theta),sin(theta)))
            # Adjacent facets share a long, indented fault from base to crest.
            fault = .62 if j in (1, n//2+1) else r(.86,1.13)
            shell.append((u,v,fault, r(-.065,.065), .82 if fault<.7 else r(.94,1.06)))
        foot = self.point(x,y,h*layers[0][0])
        prev = None
        for t, scale, tint in layers:
            row = []
            for u,v,fault,wear,_ in shell:
                width = scale*fault*r(.91,1.085)
                dx = (u*width + max(0,t)*lean)*rx
                dy = (v*width + max(0,t)*shift)*ry
                z = h*(t + max(0,t)*(u*rake + v*.07 + wear))
                row.append(self.point(x+cp*dx-sp*dy, y+sp*dx+cp*dy, z))
            for j in range(n):
                tone = tint * shell[j][-1]
                if prev is None:
                    self.triangle(foot, row[j], row[j-1], tone, False)
                    continue
                a,b,c,d = prev[j-1], prev[j], row[j], row[j-1]
                if j%2:
                    self.triangle(a,b,c,tone,patina)
                    self.triangle(a,c,d,tone,patina)
                else:
                    self.triangle(a,b,d,tone,patina)
                    self.triangle(d,b,c,tone,patina)
            prev = row
        top = self.point(x+cp*rx*lean-sp*ry*shift,y+sp*rx*lean+cp*ry*shift,h)
        for j in range(n):
            self.triangle(row[j-1],row[j],top,1.06,patina)

    def cobble(self, x, y, rx, ry, h, angle, detailed=False):
        cage, triangles = _cage(2 if detailed else 1)
        m = len(self.vertices)
        r = self.rng.uniform
        c,s = cos(angle), sin(angle)
        dip, brightness, rounding = r(-.2,.2), r(.83,1.21), r(.71,1.05)
        for u,v,w in cage:
            k = r(.92,1.07)
            a = rx*(u + dip*w)*k
            b = ry*(v + .11*u)*k
            z = (.29+.71*copysign(abs(w)**rounding,w)+.14*u)*h*k
            self.point(x+c*a-s*b, y+s*a+c*b, z)
        for i,j,k in triangles:
            self.triangle(i+m,j+m,k+m,brightness,False)

    def finish(self, mesh, key, extent):
        xyz = np.asarray(self.vertices,dtype=np.float32)
        low, high = xyz.min(axis=0), xyz.max(axis=0)
        xyz[:,:2] -= (low[:2]+high[:2])*.5
        if isinstance(extent,tuple):
            xyz[:,:2] *= extent/(high[:2]-low[:2])
        else:
            xyz[:,:2] *= extent/np.linalg.norm(xyz[:,:2],axis=1).max()
        xyz[:,2] *= self.summit/high[2]
        faces = np.asarray(self.faces,dtype=np.int32)
        rgb = np.clip(np.rint(self.colors),0,255).astype(np.uint8)
        return mesh('Rocks.'+key,xyz,faces,rgb)


# The narrowing between the two shoulders creates a recessed, shaded bed.
_LEDGE = ((-.36,.96,.74),(.19,1.,.94),(.39,.92,1.),(.47,.77,.66),
          (.53,.89,.97),(.80,.78,1.),(.94,.49,1.08))
_SPUR = ((-.38,.93,.79),(.21,1.,.93),(.51,.73,1.),(.76,.58,.93),(.92,.30,1.06))
_BENCH = ((-.45,.96,.83),(.21,1.,.92),(.75,.83,1.),(.93,.51,1.08))
_HORN = ((-.24,1.04,.77),(.13,.91,.96),(.33,.74,1.09),(.40,.56,.74),
         (.45,.63,1.),(.64,.46,1.),(.75,.39,.89),(.89,.17,1.02))
_NEEDLE = ((-.24,1.,.77),(.14,.88,1.),(.27,.73,.93),(.47,.69,1.05),
           (.62,.49,.86),(.68,.58,1.),(.84,.46,1.02),(.94,.29,1.1))


def _peak(mesh,key,seed,stone,h,lean,wide):
    g = _Formation(seed,stone,h)
    r = g.rng.uniform
    g.crag(-.55,.21,5.4,4.4,h,.27,_HORN if wide else _NEEDLE,14,.09,lean)
    # Separate buttresses fall away from the main summit in a broken arc.
    for j, (x,y,z,dx,dy) in enumerate(((3.2,1.2,.73,3.1,2.5),(-3.2,-.6,.65,2.8,3.0),
                                         (.5,-3.2,.55,2.6,2.),(3.9,-2.3,.31,2.2,1.64))):
        g.crag(x,y,dx,dy,z*h*r(.8,1.16),r(-.85,.85),_SPUR,7,r(-.16,.16),r(-.43,.14))
    for j in range(4):
        t = j*tau/4+.68
        g.cobble(5.1*cos(t),4.4*sin(t),1.48,1.07,h*r(.11,.21),t)
    return g.finish(mesh,key,7.)


def _cliff(mesh,key,seed,stone,h):
    g = _Formation(seed,stone,h)
    r = g.rng.uniform
    for j,(x,y,w,tall) in enumerate(((-.6,.52,3.2,1.), (3.67,.25,2.89,.81),(-4.33,.63,2.23,.72))):
        g.crag(x,y,w,r(1.7,2.4),h*tall,r(-.27,.27),_LEDGE,9,r(-.22,.22),r(-.19,.26),.61)
    for j in range(3):
        g.crag(-4.5+j*3.8,r(-1.93,-1.21),r(1.5,2.3),1.17,h*r(.19,.45),
               r(-.35,.35),_BENCH,6,r(-.22,.22),.16,.69)
    for j in range(4):
        g.cobble(-5+j*3.4,-2.13,r(.51,1.05),r(.51,.78),r(.42,1.31),r(-.37,.37))
    return g.finish(mesh,key,(14.,5.))


def _boulder(mesh,key,seed,stone,h):
    g = _Formation(seed,stone,h)
    r = g.rng.uniform
    tilt = r(-.44,.44)
    g.crag(-.37,.11,2.45,2.04,h,tilt,_LEDGE,11,r(-.25,.25),-.22,.83)
    g.crag(1.58,-.1,1.28,1.33,h*.69,tilt+.62,_SPUR,8,.19,.08)
    g.cobble(-1.29,-1.35,1.22,.95,h*.37,tilt,True)
    for j in range(5):
        angle = j*1.87
        s = r(.34,.81)
        g.cobble(2.48*cos(angle),1.93*sin(angle),s,s*.72,s*r(.61,1.17),angle)
    return g.finish(mesh,key,3.15)


def _shoal(mesh,key,seed,stone,h):
    g = _Formation(seed,stone,h)
    r = g.rng.uniform
    for j in range(10):
        a = j*2.4
        s = 1.38-.11*j
        d = .85*j**.54
        g.cobble(d*cos(a),d*sin(a)*.72,s,s*r(.64,.95),h*s/1.38,r(0,tau),j<4)
    return g.finish(mesh,key,2.85)


def make_crags(mesh):
    """Twelve linked-mesh prototypes. Cliff faces point towards negative Y."""
    return {
        'PeakA': _peak(mesh,'PeakA',28,'gneiss',13.4,.32,False),
        'PeakB': _peak(mesh,'PeakB',49,'slate',16.2,-.31,True),
        'SnowA': _peak(mesh,'SnowA',55,'ice',19.,.24,True),
        'SnowB': _peak(mesh,'SnowB',90,'ice',17.,-.43,False),
        'CliffA': _cliff(mesh,'CliffA',26,'rust',6.3),
        'CliffB': _cliff(mesh,'CliffB',53,'umber',5.5),
        'CliffC': _cliff(mesh,'CliffC',72,'ochre',6.7),
        'BoulderA': _boulder(mesh,'BoulderA',25,'river',3.2),
        'BoulderB': _boulder(mesh,'BoulderB',53,'flint',2.45),
        'BoulderC': _boulder(mesh,'BoulderC',82,'slate',3.7),
        'ShoalA': _shoal(mesh,'ShoalA',91,'river',1.23),
        'ShoalB': _shoal(mesh,'ShoalB',42,'flint',1.68),
    }
