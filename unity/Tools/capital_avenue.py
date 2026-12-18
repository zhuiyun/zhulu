"""Palace approach with a worn stone crown, storm-water gutters and lanterns.

The paving is sampled in palace-local coordinates including its lower courses.
The gate threshold is at Y=-9.45 and the transverse street at Y=-30.30.
"""
from math import sin, cos, pi, tau, exp
from capital_yard import Yard, shade, BRASS, IRON, BRONZE, GOLD, STONE, BASE

_START, _END = 9.45, 30.30
_HALF, _OUT = 2.365, 2.95


def _ease(t):
    q=max(0.,min(1.,t))
    return q*q*(3.-2.*q)


def _rut(x,d):
    # The two wheel tracks wander together rather than following the seams.
    u=x-.048*sin(.42*d+.17)-.017*sin(1.19*d)
    span=.773+.014*sin(.75*d)
    return exp(-((abs(u)-span)/.081)**2)


def _rise(x,d):
    q=_ease((d-_START)/1.2)
    t=_ease((d-29.18)/1.12)
    crown=.125-.013*(x/_OUT)**2-.024*_rut(x,d)*(.84+.16*sin(d*.8))
    return .035+(crown-.035)*q*(1-t)+.061*q*t


def _block(g,height,lo,hi,near,far,paint,profile,bevel=.016,track=False):
    """One indexed stone. Continuous top and bottom follow the same substrate.

    Build the transverse bevel, wagon rut and the opposing bevel as sampled
    sections. Quads are indexed north/south so there are no duplicate faces
    down the centre of a rut when two slabs share it.
    """
    r=g.gen.uniform
    gap=r(.004,.008)
    x0,x1=lo+gap,hi-gap
    y0,y1=near+gap,far-gap
    b=min(bevel,.19*(x1-x0),.19*(y1-y0))
    if x1-x0<.018 or y1-y0<.018:return
    knots=[x0,x0+b,x1-b,x1]
    if track:
        d=(near+far)*.5
        shift=.048*sin(.42*d+.17)+.017*sin(1.19*d)
        for k in (-1,1):
            u=shift+k*(.773+.014*sin(.75*d))
            for t in (-.165,-.089,-.046,0,.046,.089,.165):
                if x0+b+.012<u+t<x1-b-.012:knots.append(u+t)
    # Additional break lines keep the stonework attached over terrain folds.
    for i in range(1,5):
        x=x0+(x1-x0)*i/5
        if x1-x0>.84 and min(abs(k-x) for k in knots)>.15:knots.append(x)
    xx=sorted(knots)
    yy=[y0,y0+b,y1-b,y1]
    if y1-y0>.8:yy.insert(2,(y1+y0)*.5)
    hue=g.tint(paint,.035)
    height_adjust=r(-.0017,.0016)
    # A small corner nick and edge irregularity prevent identical brick ends.
    chip=(g.gen.randrange(2),g.gen.randrange(2))
    top,base=[],[]
    for j,d in enumerate(yy):
        row,lower=[],[]
        for i,x in enumerate(xx):
            corner=(i in (0,len(xx)-1) and j in (0,len(yy)-1))
            edge=(i in (0,len(xx)-1) or j in (0,len(yy)-1))
            nick=(corner and ((i>0),(j>0))==chip)
            u=x+(1 if i==0 else -1)*b*(.41 if nick else .16) if corner else x
            z=height(u,-d)
            h=profile(u,d)+height_adjust
            loss=(b*r(.63,.94) if edge else 0)+(.004 if nick else 0)
            # The bevel must not expose the earth crown in a wheel groove.
            # Only the short entrance crosses below the regular 95 mm datum.
            if profile is _rise:
                h=max(h-loss,.0352+.0602*_ease((d-_START)/1.2))
            else:
                h-=loss
            row.append(g.add((u,-d,z+h)))
            lower.append(g.add((u,-d,z-.094)))
            if i and j:
                mx=(u+xx[i-1])*.5
                md=(d+yy[j-1])*.5
                shade_factor=1-.152*_rut(mx,md) if track else 1.
                if i in (1,len(xx)-1) or j in (1,len(yy)-1):shade_factor*=.87
                g.quad(top[-1][i-1],row[i-1],row[i],top[-1][i],shade(hue,shade_factor))
                g.quad(base[-1][i-1],base[-1][i],lower[i],lower[i-1],shade(hue,.48))
        top.append(row)
        base.append(lower)
    def edge_ring(grid):
        return (grid[0][::-1]+[a[0] for a in grid[1:-1]]+
                grid[-1]+[a[-1] for a in grid[-2:0:-1]])
    g.bridge(edge_ring(base),edge_ring(top),shade(hue,.61))


def _road(g,height):
    tones=((156,150,135),(147,143,131),(154,153,144),(166,157,138),
           (145,144,138),(163,157,144),(151,147,132),(158,150,130))
    # The first three courses are sized for the threshold blocks. Joints
    # alternate across the central paving and meet the stone edging exactly.
    y=[_START,9.84,10.24,10.65]
    for i in range(1,44):
        y.append(10.65+(29.18-10.65)*i/43+(g.gen.uniform(-.056,.056) if i<43 else 0))
    y.extend((29.52,29.90,_END))
    for j,(near,far) in enumerate(zip(y,y[1:])):
        width=1.25 if j<1 else _HALF
        if width<2.:cuts=(-.48,.48)
        elif j%4==0:cuts=(-1.195,.01,1.214)
        elif j%4==1:cuts=(-1.758,-.505,.501,1.724)
        elif j%4==2:cuts=(-1.312,-.087,1.136)
        else:cuts=(-1.916,-.55,.525,1.681)
        p=[-width]+[x+g.gen.uniform(-.069,.069) for x in cuts]+[width]
        for x0,x1 in zip(p,p[1:]):
            _block(g,height,x0,x1,near,far,g.gen.choice(tones),_rise,
                   g.gen.uniform(.011,.019),True)


def _gutter(g,height):
    # Stone-lined U channels with raised coping stones. There are full
    # carriage-width breaks at both intersecting streets and at the far end.
    for side in (-1,1):
        def span(x1,x2):
            return sorted([x1*side,x2*side])
        def curb(x,d):
            return _rise(x,d)+.062
        def sill(x,d):
            return _rise(x,d)+.017
        def invert(x,d):
            return .061+.011*((abs(x)-2.628)/.136)**2
        for a,b in ((9.84,11.35),(11.35,16.91),(16.91,28.20),(28.20,_END)):
            closed=a==16.91 or a==9.84
            n=max(1,round((b-a)/(.75 if closed else .49)))
            for j in range(n):
                l=a+(b-a)*j/n
                r=a+(b-a)*(j+1)/n
                if not closed:
                    _block(g,height,*span(_HALF,_OUT),l,r,(140,138,127),_rise)
                    continue
                # Short sloped end stones let water discharge at intersections.
                _block(g,height,*span(_HALF,2.507),l,r,(124,125,119),sill,.011)
                _block(g,height,*span(2.507,2.753),l,r,(74,74,67),invert,.009)
                _block(g,height,*span(2.753,_OUT),l,r,(139,136,124),curb,.022)
                if (j%4==0 or j==n-1) and min(abs((l+r)/2-d) for d in (17.8,26.4))>.54:
                    for k in range(6):
                        d=(l+r)/2+(k-2.5)*.078
                        u,v=span(2.476,2.789)
                        g.beam((u,-d,height(u,-d)+.115),(v,-d,height(v,-d)+.116),
                               .037,.028,IRON)
                    for u in (2.538*side,2.718*side):
                        i,t=(l+r)/2-.213,(l+r)/2+.213
                        g.beam((u,-i,height(u,-i)+.095),(u,-t,height(u,-t)+.095),
                               .022,.031,BRONZE)


def _lamp(g,height,x,y):
    """Octagonal, socketed stone lantern with a fretwork brass fire chamber."""
    # A stone socket descends under the gutter, independent of the gradient.
    base=height(x,y)
    z=base+.186
    g.box((x,y,base+.062),(.546,.588,.371),BASE,.018)
    g.box((x,y,z+.075),(.563,.603,.078),STONE,.016)
    def turn(rings,col,n=8):
        g.turn(x,y,[(z+h,r) for h,r in rings],col,n)
    turn(((.108,.254),(.169,.25),(.223,.176),(.302,.136),(.356,.165),
          (.394,.156),(.433,.104),(1.382,.084),(1.431,.141),(1.486,.14)),
         (148,147,137),12)
    for j in range(8):
        a=j*tau/8
        u,v=cos(a),sin(a)
        # Eroded, vertically fluted shaft.
        g.rod((x+u*.098,y+v*.098,z+.442),(x+u*.082,y+v*.082,z+1.373),
              .012,(114,115,108),5,.009)
    for h,r in ((.369,.168),(.475,.118),(1.351,.101),(1.433,.15)):
        turn(((h-.021,r-.014),(h-.012,r),(h+.015,r),(h+.02,r-.014)),BRASS,12)
    turn(((1.467,.135),(1.528,.22),(1.548,.267),(1.589,.267),
          (1.599,.204)),(85,87,77))
    turn(((1.593,.173),(1.954,.173)),(229,171,91))
    for h in (1.612,1.686,1.876,1.943):
        turn(((h-.012,.194),(h+.012,.194)),BRONZE)
    for k in range(8):
        a=tau*k/8
        dx,dy=.182*cos(a),.182*sin(a)
        p=(x+dx,y+dy)
        g.rod((*p,z+1.59),(*p,z+1.979),.02,IRON,5)
        b=a+pi/4
        q=(x+.182*cos(b),y+.182*sin(b))
        g.rod((*p,z+1.69),(*q,z+1.875),.0068,BRONZE,4)
        g.rod((*p,z+1.875),(*q,z+1.69),.0068,BRONZE,4)
    # Swept lattice cap, upturned corners, and raised seams on the eight hips.
    turn(((1.941,.188),(1.987,.303),(2.019,.298),(2.042,.205),
          (2.125,.09),(2.156,.063)),(67,72,68))
    for j in range(8):
        a=j*tau/8
        def tip(r,h):
            return (x+r*cos(a),y+r*sin(a),z+h)
        g.rod(tip(.052,2.164),tip(.207,2.043),.012,BRASS,5)
        g.rod(tip(.207,2.043),tip(.302,2.059),.013,BRASS,5)
    turn(((2.137,.069),(2.161,.074),(2.183,.038),(2.236,.071),
          (2.268,.053),(2.348,.007)),GOLD,10)


def make_avenue(mesh,height):
    stones,drains,lamps=Yard(217),Yard(391),Yard(471)
    _road(stones,height)
    _gutter(drains,height)
    for d in (17.8,26.4):
        for sign in (-1,1):
            _lamp(lamps,height,sign*2.636,-d)
    return {name:g.finish(name,mesh) for name,g in (
        ('AvenuePaving',stones),('AvenueDrains',drains),('AvenueLamps',lamps))}
