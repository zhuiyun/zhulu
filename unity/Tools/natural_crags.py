"""Eroded granite spurs, sediment scarps and water-worn boulders for Blender.

Local units are metres. The XY footprint and Z height match the campaign
stand transforms. The escarpment faces down -Y, with the buried skirt on +Y.
"""
from math import cos, sin, pi, tau
import numpy as np


def _sat(x):
    return np.clip(x, 0., 1.)


def _ease(x):
    w = _sat(x)
    return w*w*(3-2*w)


def _mix(a, b, t):
    return a + (b-a)*t[..., None]


def _noise(x, y):
    """A repeatable 2D value field. The same joints cross neighbouring spurs."""
    i = np.floor(x)
    j = np.floor(y)
    u = _ease(x-i)
    v = _ease(y-j)

    def h(dx,dy):
        r = np.sin((i+dx)*43.33669+(j+dy)*317.7863)*48297.845
        return r-np.floor(r)-.5

    return 2.*((h(0,0)*(1.-u)+h(1,0)*u)*(1.-v) +
               (h(0,1)*(1.-u)+h(1,1)*u)*v)


def _pow(x, a):
    return np.sign(x)*np.power(abs(x),a)


def _bed(x,y,z,seed):
    return z + .33*x - .17*y + .14*np.sin(1.45*x+.85*y+seed) + .074*np.sin(x*.6-y*1.9+seed)


def _channel(x,y,z,seed):
    # Inclined granite clefts. Nearby fractures converge downhill.
    q = .89*x+.37*y+.147*z+.25*np.sin(.49*y-.6*z+seed)
    t = .8*y-.41*x-.086*z+.32*np.cos(.38*x+.23*z-seed)
    p = np.abs(np.sin(2.6*q+seed+.49*np.sin(.41*y+.157*z)))
    f = np.abs(np.sin(3.9*t+seed-.78*np.sin(.62*q)))
    return .64*np.exp(-p*p*15.)+.44*np.exp(-f*f*23.)


class _Stone:
    def __init__(self,key,seed,height,basalt):
        self.seed, self.key, self.height = seed,key,height
        self.ice = key.startswith('Snow')
        self.scarp = key.startswith('Cliff')
        self.water = key.startswith('Shoal')
        self.summit = self.ice or key.startswith('Peak')
        self.random = np.random.default_rng(seed)
        self.r = self.random.uniform
        self.vertices, self.triangles, self.exposure = [], [], []
        self.tone = np.asarray(basalt,float)
        self.start = 0

    def block(self,x0,y0,a,b,h,bearing,n,m,lean,tilt,taper,
              squareness=.64,crack=1.,chamfer=5.,base=-.26,facing=0.):
        """Loft ledges between bedding faults with an eroded, tilted top.
        Varying both section taper and pitch distinguishes the massive
        buttresses from the broken slabs split away from them.
        """
        r=self.r
        seed=self.seed
        phase=r(0,tau)
        row,col=np.indices((m,n),float)
        row=row.ravel()
        col=col.ravel()
        # Place close sections at the crown and on the lip of each cliff.
        s=(row+np.where((row==0)|(row==m-1), 0, r(-.135,.135,col.size)))/(m-1)
        t=1.-(1.-s)**1.45
        theta=(col+r(-.16,.16,col.size)+.24*(row%2))*tau/n + phase
        theta+=.055*np.sin(t*5.+phase)
        u,v=_pow(np.cos(theta),squareness),_pow(np.sin(theta),squareness)
        # Uneven wall thickness from cooling joints, grit and sediment wear.
        lip=(1.-(.989*t)**chamfer)**(1./chamfer)
        w=lip*(1.-taper*t**.88)
        x=u*w*a
        y=v*w*b
        z=h*(base+(1.-base)*t)
        layers=_bed(x+x0,y+y0,z,seed)
        scale=.72/max(.53,min(a,b))
        weather = (_noise(u*2.9+phase,v*3.4+.66*t)*.119 +
                   _noise(u*5.7-.77*t,v*6.41+3.1*t+phase)*.081 +
                   _noise(u*9.28+t*4.3,v*12.7-8.4*t)*.047)
        j=.09*np.sin(5*theta+phase+.6*t)+.064*np.sin(11*theta-1.8*t)
        # Wedge-shaped fractures between buttresses run the length
        # of exposed faces. Opposing slopes have a different strike.
        splines=np.abs(np.sin(5.*theta+2.*phase+.48*t))
        chisel=(_ease(splines*2.4)-.68)
        j+=.28*chisel if self.summit else .125*chisel
        cut=_channel((x+x0)*scale,(y+y0)*scale,z*scale,seed)
        joint=abs(np.sin(layers*2.77+phase*.18))
        bed=.047*np.tanh(np.sin(2.71*layers+phase)*4.1)-.089*np.exp(-joint**2*19)
        split=np.exp(-np.square(np.sin(3*theta+phase+t*.29))*22)
        erosion=(weather+j+bed*(1.57 if self.scarp else .89)-.19*cut-.135*split)*crack
        # The thickness at the root is maximised to bury broken side faces.
        g=(1.+erosion)*(1.+.12*(1.-t)**4)
        x=x*g+a*lean*t
        y=y*g+b*(facing*t+.052*np.sin(t*6.8+phase))
        c,d=cos(bearing),sin(bearing)
        x,y=x0+c*x-d*y,y0+d*x+c*y
        # A warped plane cuts the summit. Its exposed ledges depend on strike.
        def crown(x,y):
            if self.summit:
                # Nearly planar slip surfaces and hanging troughs.
                q=(x-x0)*c+(y-y0)*d
                w=(y-y0)*c-(x-x0)*d
                bedding=1.35*q/a+.21*w/b
                seam=np.sin(2.71*bedding+phase)
                incision=np.abs(q/a-.32)+np.abs(w/b+.21)
                slip=(.024*seam-.022*incision+
                      .011*np.sin(2.75*w/b+phase+.6*bedding))
            else:
                slip=0.
            return (tilt*(x-x0)+.17*(y-y0)+h*slip+
                    (crack*h)*(.034*_noise((x+.77*y)*scale+phase,(y-.43*x)*scale)
                              +.008*_noise(x*scale*4.8,y*scale*4.8+phase)))
        lift=crown(x,y)
        z+=lift*(.12+.88*_ease(t*1.08))
        offset=np.column_stack((x,y,z))
        end=(m*n)
        tipx=x0+c*a*lean-d*b*facing
        tipy=y0+d*a*lean+c*b*facing
        cap=[[x0,y0,h*base+.12*crown(x0,y0)],[tipx,tipy,h*1.027+crown(tipx,tipy)]]
        verts=np.vstack([offset,cap])
        # Extend an underground skirt at the downhill lip, so talus
        # cannot hover where the continuous terrain drops underneath it.
        depth=2.31 if self.scarp else 1.58 if self.summit else .27 if self.water else .67
        verts[:n,2]=np.minimum(verts[:n,2],-depth)
        verts[-2,2]=min(verts[-2,2],verts[:n,2].min()-.01)
        # Triangulation alternates to avoid conspicuous slanting quads.
        i=np.arange(n*(m-1))
        j=i+1-(i%n==n-1)*n
        swap=self.random.random(len(i))>.5
        k=np.where(swap,j+n,i+n)
        first=np.stack((i,j,k),axis=1)
        second=np.stack((i+n,np.where(swap,i,j),j+n),axis=1)
        row=np.arange(n)
        nex=(row+1)%n
        last=end-n
        foot=np.stack((nex,row,np.full(n,end)),axis=1)
        cap=np.stack((row+last,nex+last,np.full(n,end+1)),axis=1)
        f=np.vstack((first,second,foot,cap))
        self.vertices.append(verts)
        self.triangles.append(f+self.start)
        tints=np.r_[erosion,0.,0.]
        self.exposure.append(tints[f].mean(axis=1)*.62+r(-.075,.075))
        self.start+=len(verts)

    def debris(self,x,y,r,h,bearing,coarse=False):
        self.block(x,y,r,r*self.r(.55,1.),h,bearing,
                   8 if coarse else 6,5 if coarse else 3,
                   self.r(-.23,.14),self.r(-.32,.21),self.r(.18,.59),
                   squareness=self.r(.71,.97),crack=.51 if self.water else .72,
                   chamfer=2.05 if self.water else self.r(2.,3.9),base=-.55)

    def finish(self,mesh,extent):
        v=np.vstack(self.vertices)
        f=np.vstack(self.triangles).astype(np.int32)
        spread=np.ptp(v[:,:2],axis=0)
        v[:,:2]-=(np.max(v[:,:2],axis=0)+np.min(v[:,:2],axis=0))*.5
        if isinstance(extent,tuple):
            v[:,:2]*=np.array(extent)/spread
        else:
            v[:,:2]*=extent/np.linalg.norm(v[:,:2],axis=1).max()
        v[:,2]*=self.height/v[:,2].max()
        points=v[f]
        x,y,z=points.mean(axis=1).T
        normals=np.cross(points[:,1]-points[:,0],points[:,2]-points[:,0])
        normals/=np.linalg.norm(normals,axis=1,keepdims=True)
        up=normals[:,2]
        # Diffuse the slope contribution at the scale of the snowpack.
        count=np.bincount(f.ravel(),minlength=len(v))
        w=np.bincount(f.ravel(),weights=np.repeat(up,3),minlength=len(v))
        local=(w/count)[f].mean(axis=1)
        up=.4*up+.6*local
        height=z/self.height
        flank=_channel(x,y,z,self.seed)
        bed=_bed(x,y,z,self.seed)
        # Wet joints and recesses darken. The mineral colour changes as a
        # continuous function of position, independent of triangle order.
        m=_noise(x*.73+y*.36+.45*z,z*1.41-.48*y)
        small=_noise(x*3.7-z*.44,y*2.96+.76*z)
        tone=(.89+np.concatenate(self.exposure)+.15*height+.13*up-.084*flank+
              .067*m+.046*small+.074*np.tanh(np.sin(3.64*bed)*3.1))
        pigment=self.tone*tone[:,None]
        iron=np.array([19.,3.,-8.])
        pigment+=iron*(.52*m+.49*np.sin(bed*1.71)+.34*small)[:,None]
        if self.ice:
            # Snowpack can survive on shelves below the top and is stripped
            # from vertical granite above them. Fractures retain narrow seams.
            trap=.51*up+.50*height+.074*m+.052*small+.068*flank
            snow=_ease((trap-.37)/.39)*_ease((up+.15)/.54)
            frost=np.array([212.,221.,229.])+np.array([24,18,15])*(up+.21*m)[:,None]
            pigment=_mix(pigment,frost,snow)
        elif not self.water:
            moss=_ease((.59*up+.38*m+.25*small+.12*flank-.24)/.53)
            growth=np.array([94,105,68])*(.85+.21*up+.17*m)[:,None]
            pigment=_mix(pigment,growth,moss*(.74 if self.scarp else .62))
        if not self.summit:
            pigment*=(.74+.26*_ease((height+.04)/.25))[:,None]
        rgb=np.rint(np.clip(pigment,18,245)).astype('u1')
        obj=mesh('Rocks.'+self.key,v.astype(np.float32),f,rgb)
        # Round the worn patches but preserve hard splits and bedding faults.
        if hasattr(obj,'set_sharp_from_angle'):
            obj.polygons.foreach_set('use_smooth',np.ones(len(f),dtype=bool))
            obj.set_sharp_from_angle(angle=1.05 if self.water else .83)
            obj.update()
        return obj


def _ridge(mesh,key,seed,h,kind,paint):
    g=_Stone(key,seed,h,paint)
    r=g.r
    # Main spine, gendarmes, detached ribs, and an apron of fallen rock.
    pitch=[.51,-.64,-.82,.68][kind]
    lean=[.38,-.35,-.22,.34][kind]
    g.block(-.69,.34,5.48,4.22,h,.17,46,33,lean,pitch,.56,
            squareness=.65,crack=.89,chamfer=4.48,base=-.22)
    for i,(x,y,a,b,high) in enumerate([
            (-3.33,.34,2.96,3.15,.77),(3.29,.48,3.09,2.73,.81),
            (1.27,-1.84,2.61,3.62,.58),(-1.82,-2.75,2.17,2.53,.68),
            (1.7,2.7,3.19,2.11,.41),(-2.13,2.41,2.14,2.48,.51)]):
        g.block(x,y,a,b,h*high*r(.63,1.02),r(-.52,.52),22,16,
                lean+r(-.24,.13),pitch+r(-.34,.17),r(.46,.75),.64,.94,
                r(3.85,6.7),-.29,-.23)
    for j in range(10):
        t=j*2.399
        a,b=r(.74,1.8),r(.68,1.74)
        g.block(4.85*cos(t),4.16*sin(t),a,b,h*r(.14,.36),t,10,6,
                r(-.48,.02),r(-.2,.46),.53,.83,.85,3.2,-.37)
    for j in range(11):
        t=j*2.399+.21
        g.debris(6.19*cos(t),4.82*sin(t),r(.32,1.07),h*r(.05,.14),t)
    return g.finish(mesh,7.)


def _face(mesh,key,seed,h,paint):
    g=_Stone(key,seed,h,paint)
    r=g.r
    # Three benches dipped in the same direction, with en échelon outward
    # fractures exposing a succession of different strata on the front.
    dip=r(-.28,.23)
    for x,y,rx,ry,k,angle in [(-.72,.35,3.89,2.52,1.,-.08),
                              (3.39,.48,3.21,2.07,.86,.23),
                              (-4.46,.19,2.73,2.18,.83,-.16)]:
        g.block(x,y,rx,ry,h*k*r(.92,1.13),angle,27,20,
                r(-.24,.19),dip,.26,.56,.96,5.81,-.54,.28)
    for i in range(7):
        x=(i-3)*1.98
        g.block(x,r(-2.63,-1.75),r(1.08,2.6),r(.94,1.68),
                h*r(.25,.74),r(-.32,.31),14,11,
                r(-.23,.35),dip,.26,.58,.94,5.,-.78,.34)
    for i in range(8):
        x=(i-3.5)*1.72
        g.block(x,r(-3.2,-2.72),r(.64,1.52),r(.65,1.17),h*r(.23,.48),
                r(-.34,.43),12,7,r(-.19,.12),dip,.42,.63,.91,3.7,-1.23,.44)
    for i in range(18):
        g.debris(r(-6.73,6.84),r(-4.3,-3.3),r(.22,.72),r(.31,1.29),r(-.52,.17))
    return g.finish(mesh,(14.,5.))


def _boulder(mesh,key,seed,h,paint):
    g=_Stone(key,seed,h,paint)
    r=g.r
    a=r(-.44,.37)
    g.block(-.31,.23,2.19,1.94,h,a,24,16,-.24,r(-.5,.5),
            .31,.76,.76,3.41,-.54)
    g.block(1.27,.31,1.19,1.47,h*.74,a+.18,15,12,.22,-.32,
            .38,.69,.79,3.26,-.61)
    g.block(-1.41,-1.08,.89,.93,h*.52,a-.38,14,10,.11,.21,
            .55,.76,.81,2.64,-.69)
    for i in range(8):
        t=i*2.38
        g.debris(2.41*cos(t),1.84*sin(t),r(.31,.89),r(.31,.91),t,i<6)
    return g.finish(mesh,3.15)


def _shore(mesh,key,seed,h,paint):
    g=_Stone(key,seed,h,paint)
    r=g.r
    for i in range(23):
        t=i*2.399
        s=1.62/(1+.229*i)
        d=2.86*(i/23.)**.64
        if i<3:
            g.block(d*cos(t),d*.72*sin(t),s,s*r(.54,.87),s*h/1.62,
                    r(-.49,.43),14,9,r(-.17,.12),r(-.16,.12),.31,.86,.37,2.41,-.57)
        else:
            g.debris(d*cos(t),d*.72*sin(t),s,s*r(.66,1.04),r(-.56,.29),i<12)
    return g.finish(mesh,2.85)


def make_crags(mesh):
    """Twelve closed, indexed rock prototypes for Blender instancing."""
    return {
        'PeakA':_ridge(mesh,'PeakA',28,13.4,0,(119,122,112)),
        'PeakB':_ridge(mesh,'PeakB',49,16.2,1,(118,124,125)),
        'SnowA':_ridge(mesh,'SnowA',55,19.,2,(102,109,121)),
        'SnowB':_ridge(mesh,'SnowB',90,17.,3,(107,114,121)),
        'CliffA':_face(mesh,'CliffA',26,6.3,(145,129,111)),
        'CliffB':_face(mesh,'CliffB',53,5.5,(126,119,107)),
        'CliffC':_face(mesh,'CliffC',72,6.7,(141,135,123)),
        'BoulderA':_boulder(mesh,'BoulderA',25,3.2,(116,121,111)),
        'BoulderB':_boulder(mesh,'BoulderB',53,2.45,(133,127,118)),
        'BoulderC':_boulder(mesh,'BoulderC',82,3.7,(114,120,123)),
        'ShoalA':_shore(mesh,'ShoalA',91,1.23,(111,119,115)),
        'ShoalB':_shore(mesh,'ShoalB',42,1.68,(133,132,122))
    }
