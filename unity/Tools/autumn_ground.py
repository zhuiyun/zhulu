"""Bake spring terrain from the ungraded Blender export (6424866^ in Git).

The historical filename is retained for the map export pipeline. The source
directory should hold all sixteen CampaignGround4_*.bytes files.
"""
from pathlib import Path
import sys
import numpy as np
from q_world import ROOT


def smooth(start, end, values):
    t = np.clip((values-start)/(end-start), 0, 1)
    return (t*t*(3-2*t))[..., None]


def blend(a, b, weight):
    return a*(1-weight) + b*weight


def palette(x, y):
    # Nested strokes run across the valley. Coordinates are global so that
    # even the shared samples on all four corners of a tile are identical.
    u = x + 6*np.sin(.037*y+.024*x) + 2*np.cos(.12*y-.06*x)
    v = y + 5*np.sin(.055*x-.008*y) + 2*np.sin(.123*x+.21*y)
    wave = np.sin(.027*u+.012*v) + .72*np.cos(.039*v-.011*u)
    wash = .51*np.sin(.092*u+.063*v) + .28*np.sin(.087*u-.22*v)
    fleck = np.sin(.21*u+.47*v) * np.cos(.39*v-.17*u)
    shade = smooth(-1.83, 1.86, wave+wash+fleck*.25)
    grass = blend(np.array([140,171,94]), np.array([197,205,111]), shade)
    return blend(grass, np.array([222,209,115]), smooth(.38, 1.23, wash+fleck*.5)*.69)


def bake(source):
    from q_overview import terrain
    if source.resolve()==ROOT.resolve():
        raise ValueError('An ungraded input directory is required')
    h = terrain()
    dy, dx = np.gradient(h, 2.5)
    y,x = np.indices(h.shape)*2.5
    # Use the original brush variation but grade by the actual raised terrain.
    src = np.empty((*h.shape,3), float)
    for i in range(16):
        u,v = (i%4)*240,(i//4)*160
        raw = np.fromfile(source/f'CampaignGround4_{i}.bytes','u1').reshape(161,241,3)
        src[v:v+161,u:u+241] = raw
    brush = np.clip((src[:,:,1:2]-135)*.44, -19, 19)
    pasture = palette(x, y)
    slopes = np.hypot(dx,dy)
    foothill = np.maximum(smooth(5,15,h)*.82, smooth(.08,.49,slopes))
    land = blend(pasture, np.array([123,163,105]), foothill)
    planes = blend(np.array([80,133,132]),np.array([160,190,161]),
                   smooth(-.55,.53,dx*.64+dy*.47+np.cos(x*.077+y*.061)*.25))
    cliff = np.maximum(smooth(.25,.73,slopes), smooth(11,23,h)*.85)
    land = blend(land, planes, cliff)
    sand = np.array([221,191,133])
    land = blend(sand, land, smooth(-.05,.55,h))
    frost = smooth(21,31,h)*smooth(120,192,src[:,:,2])
    out = np.clip(blend(land+brush, np.array([237,245,234]), frost),0,255).astype('u1')
    for i in range(16):
        u,v = (i%4)*240,(i//4)*160
        (ROOT/f'CampaignGround4_{i}.bytes').write_bytes(out[v:v+161,u:u+241].tobytes())


if __name__=='__main__':
    bake(Path(sys.argv[1]))
