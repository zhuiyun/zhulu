"""Timber gatehouse and square corner tower for the capital enceinte.

The origin is on the centre of the wall walk, Z up, ceremonial front toward -Y.
The gatehouse sign face is at (0, -1.110, 1.455), with a 1.32 x .34 clear field.
"""
from math import cos, sin, tau
from random import Random
import numpy as np
from mathutils import Vector as V

UP = V((0,0,1))
RED=(139,45,31)
DARK=(73,35,26)
SCARLET=(177,60,35)
WOOD=(106,53,34)
PAINT=(48,95,89)
BLUE=(39,67,77)
GOLD=(201,144,56)
GLINT=(239,194,99)
BRONZE=(152,96,35)
STONE=(162,151,124)
TILE=(53,74,86)
BATTEN=(77,96,100)
SHADE=(27,41,44)


def tint(c,gain):
    return tuple(min(255,round(x*gain)) for x in c)


def xyz(x,y,z):
    return V((x,y,z))


class Pavilion:
    def __init__(self, gate):
        self.gate=gate
        self.random=Random(783 if gate else 492)
        self.v,self.f,self.rgb=[],[],[]
        self.side=0

    def vert(self,p):
        x,y,z=p
        self.v.append(((x,y,z),(-y,x,z),(-x,-y,z),(y,-x,z))[self.side])
        return len(self.v)-1

    def tri(self,a,b,c,color):
        self.f.append((a,b,c))
        self.rgb.append(color)

    def quad(self,a,b,c,d,color):
        self.tri(a,b,c,color)
        self.tri(a,c,d,color)

    def block(self,x,y,z,w,d,h,color):
        x0,x1=x-.5*w,x+.5*w
        y0,y1=y-.5*d,y+.5*d
        a,b,c,e,f,g,i,j=[self.vert((u,v,z+t)) for t in (-h*.5,h*.5)
                         for u,v in ((x0,y0),(x1,y0),(x1,y1),(x0,y1))]
        self.quad(a,e,c,b,tint(color,.63))
        self.quad(f,g,i,j,tint(color,1.08))
        self.quad(a,b,g,f,color)
        self.quad(b,c,i,g,tint(color,.91))
        self.quad(c,e,j,i,color)
        self.quad(e,a,f,j,tint(color,.91))

    def round(self,path,radii,color,n=7,cap=True):
        old=None
        vector=(path[1]-path[0]).normalized()
        axis=vector.orthogonal().normalized()
        for j,p in enumerate(path):
            tangent=(path[min(j+1,len(path)-1)]-path[max(0,j-1)]).normalized()
            v=tangent.cross(axis).normalized()
            axis=v.cross(tangent)
            ring=[self.vert(p+(axis*cos(i*tau/n)+v*sin(i*tau/n))*radii[j]) for i in range(n)]
            if old:
                for i in range(n):
                    self.quad(old[i-1],old[i],ring[i],ring[i-1],color)
            elif cap:
                for i in range(2,n):
                    self.tri(ring[0],ring[i],ring[i-1],color)
            old=ring
        if cap:
            for i in range(2,n):
                self.tri(ring[0],ring[i-1],ring[i],color)

    def lathe(self,x,y,profile,color,n=8):
        self.round([xyz(x,y,h) for h,r in profile],[r for h,r in profile],color,n)

    def post(self,x,y):
        self.lathe(x,y,[(.085,.114),(.163,.114),(.192,.092),(.242,.092)],STONE)
        self.lathe(x,y,[(.224,.074),(.54,.078),(1.402,.067)],RED,10)
        for h,r in ((.26,.078),(1.318,.072)):
            self.lathe(x,y,[(h-.017,r),(h+.017,r)],GOLD)
        self.block(x,y,1.396,.185,.185,.096,SCARLET)
        self.block(x,y,1.480,.264,.216,.089,BLUE)
        # Stop the centre cantilevers behind the ceremonial plaque.
        central=self.gate and self.side==0 and abs(x)<.65
        self.block(x,y-.08,1.565,.154,.351 if central else .468,.092,RED)
        self.block(x,y-.20,1.656,.402,.143,.091,PAINT)
        self.block(x,y-.33,1.692,.132,.372,.083,RED)
        self.block(x,y-.496,1.692,.133,.052,.085,GOLD)
        self.block(x,y-.394,1.754,.315,.156,.08,BLUE)
        for sign in (-1,1):
            self.block(x+sign*.123,y-.335,1.72,.078,.205,.059,GLINT)
            self.block(x+sign*.181,y-.195,1.618,.079,.168,.055,GOLD)

    def screen(self,half,depth,bays):
        # Dark central timber room, with pairs of lattice screens per bay.
        y=-depth
        self.block(0,y, .775,half*2,.064,1.347,DARK)
        self.block(0,y-.044,.426,half*2,.045,.598,RED)
        self.block(0,y-.069,.723,half*2,.078,.061,GOLD)
        self.block(0,y-.065,1.26,half*2,.062,.078,WOOD)
        for j in range(bays):
            w=half*2/bays
            x=-half+w*(j+.5)
            self.block(x,y-.052,.983,w-.054,.025,.457,SHADE)
            self.block(x,y-.071,.963,.025,.021,.487,SCARLET)
            self.block(x,y-.074,.966,w-.053,.025,.024,SCARLET)
            for sign in (-1,1):
                self.block(x+sign*w*.247,y-.071,.971,.022,.018,.461,WOOD)
                self.block(x,y-.077,.987+sign*.169,w-.054,.024,.023,RED)
            self.block(x,y-.073,.42,w-.112,.026,.364,WOOD)
            self.block(x,y-.092,.42,w-.151,.018,.307,RED)
        for j in range(bays+1):
            self.block(-half+2*half*j/bays,y-.070,.718,.06,.059,1.201,SCARLET)

    def gallery(self,half,depth,bays):
        y=-depth
        self.block(0,y,1.341,half*2+.129,.126,.102,RED)
        self.block(0,y-.017,1.468,half*2+.21,.154,.168,BLUE)
        self.block(0,y-.025,1.556,half*2+.22,.174,.034,GOLD)
        self.block(0,y-.221,1.679,half*2+.52,.115,.162,RED)
        self.block(0,y-.307,1.712,half*2+.53,.059,.042,BRONZE)
        for j in range(bays):
            w=half*2/bays
            x=-half+w*(j+.5)
            self.block(x,y-.104,1.466,w-.281,.021,.074,PAINT)
            self.block(x,y-.117,1.465,.079,.026,.067,GOLD)
            for sign in (-1,1):
                self.block(x+sign*w*.225,y-.117,1.465,.072,.024,.024,GOLD)
        # Each corner post belongs to just one gallery, plus a transverse corbel.
        for j in range(bays):
            self.post(-half+2*half*j/bays,y)
        self.block(half,y-.348,1.683,.125,.462,.111,SCARLET)
        self.block(half,y-.548,1.686,.149,.059,.102,GOLD)
        y-=.097
        self.block(0,y,.199,half*2+.161,.071,.069,DARK)
        self.block(0,y,.495,half*2+.182,.069,.058,RED)
        self.block(0,y,.536,half*2+.182,.073,.024,GOLD)
        count=round(half*2/.145)
        for i in range(count+1):
            x=-half+2*half*i/count
            self.block(x,y,.347,.034,.041,.263,SCARLET)
        for i in range(bays+1):
            x=-half+2*half*i/bays
            self.block(x,y,.367,.082,.078,.439,RED)
            self.block(x,y,.589,.096,.092,.055,GOLD)

    def roofpoint(self,u,t):
        # u is measured along an eave. t follows the tiled pitch towards the
        # ridge. The returns curl upwards only near the tips of the four hips.
        if self.gate:
            a=3.222
            b=1.604
            f=.60
            z=1.876+.274*t+.866*t*t
            if self.side%2:
                y=a-min(t,f)*b
                x=b*(1-t)
            else:
                x=a-min(t,f)*b
                y=b*(1-t)
            lift=.245*(max(0,1-t/f)**2)*(abs(u)**4)
        else:
            x=y=1.607*(1-t)+.036
            z=1.842+.335*t+.659*t*t
            lift=.303*((1-t)**2)*(abs(u)**4)
        return xyz(x*u,-y,z+lift)

    def roof_face(self):
        gable=self.gate and self.side%2
        n=36 if self.gate and not gable else 19
        steps=6 if gable else 10
        def tile(i,j):
            return self.roofpoint(2*i/n-1,j*.10)
        # Overlapping ceramic courses, each with a short downward tile lip.
        for i in range(n):
            base=tile(i,0)
            next_pt=tile(i+1,0)
            cap=[self.vert(p-UP*delta) for delta in (0,.107) for p in (base,next_pt)]
            self.quad(cap[2],cap[3],cap[1],cap[0],RED)
            f=[self.vert(p-UP*delta+xyz(0,-.006,0)) for delta in (.065,.084) for p in (base,next_pt)]
            self.quad(f[2],f[3],f[1],f[0],GOLD)
            shade=self.random.uniform(.91,1.09)
            for j in range(steps):
                col=tint(TILE,shade*self.random.uniform(.92,1.12))
                a,b=tile(i,j),tile(i+1,j)
                c,d=tile(i+1,j+1),tile(i,j+1)
                top=[self.vert(q+UP*w) for q,w in ((a,.013),(b,.013),(c,0),(d,0))]
                self.quad(*top,col)
                self.quad(self.vert(a),self.vert(b),top[1],top[0],tint(col,.63))
            # Hollow glazed roll tiles lie on each pan seam. Shared strips
            # keep curved profiles continuous over the pitch.
            if i:
                prev=None
                col=tint(BATTEN,self.random.uniform(.89,1.11))
                for j in range(steps+1):
                    q=tile(i,j)
                    w=min(.033,(tile(i+1,j)-q).length*.33)
                    t=[self.vert(q+xyz(sign*w,0,.006)) for sign in (-1,1)]
                    p=self.vert(q+UP*(.015+w*.82))
                    if prev:
                        l,m,r=prev
                        self.quad(l,m,p,t[0],col)
                        self.quad(m,r,t[1],p,tint(col,.90))
                    prev=t[0],p,t[1]
                self.round([base+xyz(0,-.046,.006),base+xyz(0,.057,.006)],
                           [.036,.034],BATTEN,5)
        # A timber soffit closes the underside between the rafters.
        for j in range(steps):
            for k in range(6):
                self.quad(*[self.vert(self.roofpoint(2*u/6-1,t*.10)-UP*.104)
                            for u,t in ((k,j),(k,j+1),(k+1,j+1),(k+1,j))],DARK)
        # Sculpted ridges sit above the hip seams. Their ends carry small
        # upward swept bronze finials and glazed guardians.
        path=[self.roofpoint(-1,.10*k)+UP*.041 for k in range(7 if self.gate else 11)]
        self.round(path,[.075]*len(path),BRONZE,6)
        self.round([p+UP*.067 for p in path],[.029]*len(path),GLINT,5)
        tip=path[0]
        self.round([path[1],tip,tip+xyz(-.072,-.072,.107),tip+xyz(-.092,-.092,.228)],
                   [.056,.075,.047,.009],GOLD,7)
        for j in (1,2):
            x,y,z=path[j]
            self.lathe(x,y,[(z+.072,.047),(z+.123,.054),(z+.160,.023)],GOLD,5)
        if gable:
            # Exposed triangular upper end below the recessed gable line.
            for k in range(6,10):
                p=tile(0,k)
                q=tile(0,k+1)

                ll=self.vert(xyz(-p.x,p.y,p.z))
                lr=self.vert(xyz(p.x,p.y,p.z))
                ul=self.vert(xyz(-q.x,q.y,q.z))
                ur=self.vert(xyz(q.x,q.y,q.z))
                self.tri(lr,ll,ul,RED)
                if k<9:
                    self.tri(lr,ul,ur,RED)
                self.block(0,p.y-.011,p.z,.071,.075,.21,PAINT)
                self.block(0,p.y-.015,p.z,abs(p.x)*2,.052,.043,GOLD)
            for sign in (-1,1):
                g=[xyz(sign*abs(p.x),p.y-.026,p.z+.046) for p in
                   (tile(0,k) for k in range(6,11))]
                self.round(g,[.067]*5,BRONZE,6)
                self.round([p+UP*.054 for p in g],[.033]*5,GLINT,5)

    def finish(self):
        self.side=0
        if self.gate:
            self.round([xyz(x,0,2.994) for x in (-2.33,2.33)],[.114,.114],GOLD,8)
            self.round([xyz(x,0,3.101) for x in (-2.26,2.26)],[.041,.041],GLINT,7)
            for sign in (-1,1):
                self.round([xyz(sign*x,0,z) for x,z in
                            ((2.,3.042),(2.25,3.107),(2.36,3.272),(2.31,3.378),(2.184,3.36))],
                           [.062,.127,.088,.043,.011],GOLD,8)
                self.lathe(sign*2.211,0,[(3.096,.096),(3.194,.071),(3.228,.021)],GLINT)
            self.lathe(0,0,[(3.065,.106),(3.157,.104),(3.254,.031)],GOLD)
            # Raised lacquer frame. Text belongs on the dark field, facing
            # south. Its entire 1.32 x .34 inscription area is unobstructed.
            self.block(0,-1.041,1.455,1.574,.134,.488,DARK)
            self.block(0,-1.105,1.455,1.357,.010,.365,(24,35,35))
            for sign in (-1,1):
                self.block(0,-1.110,1.455+sign*.201,1.518,.032,.048,GOLD)
                self.block(sign*.719,-1.110,1.455,.082,.032,.406,GOLD)
                self.block(sign*.716,-1.129,1.455,.028,.012,.259,GLINT)
        else:
            self.lathe(0,0,[(2.723,.201),(2.802,.222),(2.867,.167),
                             (2.935,.207),(2.977,.142)],GOLD,12)
            self.lathe(0,0,[(2.956,.069),(3.015,.12),(3.099,.147),
                             (3.175,.121),(3.252,.052),(3.404,.009)],GLINT,12)

    def build(self,mesh):
        w,d=(5.40,1.88) if self.gate else (2.10,2.10)
        self.block(0,0,.056,w,d,.112,WOOD)
        self.block(0,0,.094,w+.026,d+.026,.044,RED)
        for face in range(4):
            self.side=face
            x,y=(d,w) if face%2 else (w,d)
            self.screen(x*.5-.336,y*.5-.336,8 if x>3 else 3)
            self.gallery(x*.5-.111,y*.5-.111,5 if x>3 else 3)
            self.roof_face()
        self.finish()
        return mesh('Capital.'+('Gatehouse' if self.gate else 'Turret'),
                    np.array(self.v,dtype=np.float32),np.array(self.f,dtype=np.int32),
                    np.array(self.rgb,dtype=np.uint8))


def make_towers(mesh):
    return {'Turret':Pavilion(False).build(mesh),'Gatehouse':Pavilion(True).build(mesh)}
