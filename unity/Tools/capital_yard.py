"""Imperial courtyard, ceremonial bronzes and a matched pair of tiger standards.

All Blender coordinates are in the palace frame, with the gate facing -Y. The
embroidered marks follow the actual billow of each cloth panel on both sides.
"""
from math import pi, tau, sin, cos, hypot
import numpy as np
from natural_hall import Build, shade, cross, normal, delta, plus

BRASS = (187, 135, 53)
GOLD = (226, 175, 78)
HIGHLIGHT = (247, 211, 126)
RED = (171, 38, 26)
OXBLOOD = (112, 24, 18)
LACQUER = (85, 30, 21)
SILK = (188, 42, 25)
IRON = (58, 52, 44)
BRONZE = (96, 78, 51)
PATINA = (65, 82, 71)
COPPER = (144, 111, 65)
STONE = (146, 144, 134)
BASE = (91, 92, 86)


class Yard(Build):
    def rod(self, a, b, r, c, n=6, end=None):
        direction = normal(delta(b, a))
        side = normal(cross((0, 0, 1) if abs(direction[2])<.9 else (0, 1, 0), direction))
        up = normal(cross(direction, side))
        self.sweep(([plus(plus(p,side,size*cos(tau*i/n)),up,size*sin(tau*i/n))
                     for i in range(n)] for p,size in ((a,r),(b,end if end else r))),c)

    def finish(self,key,mesh):
        v=np.asarray(self.v,dtype=np.float32)
        f=np.asarray(self.f,dtype=np.int32)
        a,b,c=v[f[:,0]],v[f[:,1]],v[f[:,2]]
        use=np.linalg.norm(np.cross(b-a,c-a),axis=1)>1e-8
        indices,remap=np.unique(f[use].ravel(),return_inverse=True)
        assert len(indices)<65536
        return mesh(key,v[indices],remap.reshape(-1,3),np.asarray(self.c,dtype='u1')[use])


def _paving(g):
    # The open court and the passage use one elevation datum. A larger slab
    # occupies the processional axis, leaving silver-grey margins at the gate.
    g.box((0,-1.,-.088),(14.1,13.6,.196),BASE)
    g.box((0,-9.225,-.088),(2.50,2.85,.196),BASE)
    def slab(x0,x1,y0,y1,c):
        d=.007
        z=g.gen.uniform(.029,.0344)
        tone=g.tint(c,.065)
        lo,hi=[],[]
        for x,y,u,v in ((x0,y0,1,1),(x1,y0,-1,1),(x1,y1,-1,-1),(x0,y1,1,-1)):
            lo.append(g.add((x+u*d,y+v*d,.009)))
            hi.append(g.add((x+u*(d+.007),y+v*(d+.007),z)))
        g.bridge(lo,hi,shade(tone,.72))
        g.cap(hi,tone)
    # Twenty-five courses of large kiln-fired grey tiles.
    for j in range(25):
        y=-7.8+j*.544
        for i in range(26):
            x=-7.05+i*14.1/26
            if j==0 and 10<=i<=15:continue
            # Hidden below the central stone terrace.
            if -5.65<x<5.09 and -3.76<y<3.19:continue
            c=(119,125,125) if i in (1,24) or j in (1,23) else (141,145,141)
            if i in (4,21) or j in (4,20):c=(150,151,144)
            slab(x,x+14.1/26,y,y+.544,c)
    for i in (-1,1):
        a,b=sorted((i*1.25,i*(7.05-14.1*10/26)))
        slab(a,b,-7.8,-7.256,STONE)
    for i in range(7):
        a=-10.65+i*(10.65-7.256)/7
        b=-10.65+(i+1)*(10.65-7.256)/7
        cuts=(-1.25,-1.07,-.48,.48,1.07,1.25)
        for j,(x,y) in enumerate(zip(cuts,cuts[1:])):
            slab(x,y,a,b,(111,115,112) if j in (0,4) else (171,166,151) if j==2 else STONE)


def _tripod(g,x,y):
    # Square veined granite dais and a hollow three-legged bronze ding.
    g.box((x,y,.085),(1.47,1.47,.15),BASE,.035)
    g.box((x,y,.182),(1.34,1.34,.095),STONE,.021)
    for i in range(3):
        a=tau*i/3-pi/2
        ca,sa=cos(a),sin(a)
        rings=[]
        for z,d,r in ((.229,.457,.095),(.279,.443,.115),(.324,.436,.072),
                      (.505,.386,.067),(.65,.35,.115),(.76,.334,.122)):
            rings.append([(x+d*ca+r*cos(tau*k/8),y+d*sa+r*sin(tau*k/8),z)
                          for k in range(8)])
        g.sweep(rings,BRONZE)
        g.turn(x+.434*ca,y+.434*sa,((.298,.091),(.323,.091)),COPPER,8)
    profile=((.58,.11),(.611,.237),(.699,.411),(.802,.50),(.914,.535),
             (1.074,.517),(1.12,.491),(1.144,.54),(1.188,.54),
             (1.188,.46),(1.12,.441),(.906,.461),(.79,.403),(.704,.194))
    g.turn(x,y,profile,PATINA,28)
    g.turn(x,y,((.762,.07),(.764,.394)),IRON,20)
    for z,r in ((.855,.529),(.912,.547),(1.039,.54),(1.118,.514),(1.169,.554)):
        # Annular mouldings leave the bowl open when seen from above.
        rings=[[g.add((x+rad*cos(tau*j/24),y+rad*sin(tau*j/24),h))
                for j in range(24)] for h,rad in (
                    (z-.014,r-.033),(z-.007,r),(z+.011,r),
                    (z+.016,r-.028),(z+.016,r-.044),(z-.014,r-.044))]
        for j,ring in enumerate(rings):
            g.bridge(rings[j-1],ring,COPPER if j!=3 else BRASS)
    # A repeating sunburst band of raised lozenges and central bosses.
    for j in range(20):
        a=tau*j/20
        rim=[]
        for u,z in ((a-.126,.977),(a,.921),(a+.126,.977),(a,1.033)):
            rim.append(g.add((x+.543*cos(u),y+.543*sin(u),z)))
        tip=g.add((x+.566*cos(a),y+.566*sin(a),.977))
        for k in range(4):
            g.tri(rim[k-1],rim[k],tip,COPPER if k%2 else BRONZE)
    for k in (-1,1):
        x1=x+k*.468
        for q in (-1,1):
            g.box((x1,y+.14*q,1.311),(.068,.055,.31),BRONZE,.008)
        g.box((x1,y,1.472),(.077,.35,.06),COPPER,.009)
        for q in (-1,1):
            g.box((x1,y+.14*q,1.215),(.08,.08,.052),COPPER)


def _staff(g,x,y,bottom,scale,side,outside):
    def turn(profile,c,n=12):
        g.turn(x,y,[(bottom+h*scale,r*scale) for h,r in profile],c,n)
    def pt(r,d,t):
        return (x+side*r*scale,y+d*scale,bottom+t*scale)
    # Stepped stone socket and bronze ferrule above a fluted plinth.
    g.box(pt(0,0,.092),(.59*scale,.59*scale,.194*scale),BASE,.027*scale)
    g.box(pt(0,0,.226),(.515*scale,.515*scale,.09*scale),STONE,.018*scale)
    turn(((.27,.223),(.32,.232),(.367,.176),(.503,.13),(.563,.165),(.596,.148)),
         STONE,8)
    turn(((.551,.109),(.645,.104),(.682,.074),(4.175,.049)),LACQUER)
    for z,r,h in ((.592,.123,.07),(.676,.099,.047),(1.016,.087,.021),
                  (1.088,.086,.024),(2.034,.079,.044),(3.996,.085,.058),
                  (4.117,.077,.045)):
        turn(((z,r*.9),(z+.01,r),(z+h,r)),BRASS,10)
    turn(((4.13,.045),(4.173,.09),(4.219,.112),(4.269,.077),(4.307,.041)),GOLD)
    # Forged, faceted spearhead.
    g.sweep(([pt(u*r,v*r*.32,t) for u,v in ((1,0),(0,side),(-1,0),(0,-side))]
             for r,t in ((.034,4.26),(.128,4.42),(.06,4.59),(.003,4.80))),GOLD)
    if not outside:
        g.rod(pt(0,0,3.94),pt(0,-.172,3.94),.038*scale,BRASS,6)
        g.rod(pt(-.455,-.142,3.93),pt(.455,-.142,3.93),.045*scale,BRASS,8)
        for s in (-1,1):
            g.rod(pt(.41*s,-.142,3.93),pt(.51*s,-.142,3.93),.071*scale,GOLD,7,.038*scale)
            for j in range(3):
                g.rod(pt(.44*s,-.142,3.91),pt(.48*s-.027*j,-.132-.025*j,3.58-.064*j),
                      .024*scale,OXBLOOD if j%2 else RED,5,.007*scale)
    # Trailing horsehair pendant and gilt silk fastenings.
    for j in range(7):
        a=tau*j/7
        g.rod(pt(.064*cos(a),.064*sin(a),4.151),
              pt(.146*cos(a)-.04,.187*sin(a),3.72+.11*sin(3*a)),
              .037*scale,OXBLOOD if j%2 else RED,5,.007*scale)
    if outside:
        for z in (2.32,2.83,3.386,3.916):
            g.rod(pt(-.024,0,z),pt(.167,.015,z+.012),.027,BRASS,7)
            turn(((z-.04,.079),(z-.031,.088),(z+.031,.088),(z+.04,.079)),COPPER,10)


def _pennant(g,x,y,k):
    # Two narrow indoor banner tails on a horizontal suspending bar.
    def pt(u,v):
        return (x+.56*(u-.5)+.08*sin(5*v)*v,
                y-.105+.027*sin(9*u+3*v)-.056*v,
                .03+k*(3.90-2.34*v+.245*max(0,(v-.88)/.12)*(1-abs(2*u-1))))
    us=(0,.048,.095,.26,.5,.74,.905,.952,1)
    vs=(0,.048,.155,.28,.397,.42,.513,.606,.629,.75,.88,.956,1)
    prior=None
    for j,v in enumerate(vs):
        row=[g.add(pt(u,v)) for u in us]
        if prior:
            for i in range(8):
                c=OXBLOOD if i in (0,7) else RED
                if i in (1,6) or j in (1,12):c=GOLD
                if j in (6,9) and i in (3,4):c=GOLD
                if j in (7,8) and i in (2,5):c=BRASS
                g.quad(prior[i],row[i],row[i+1],prior[i+1],c)
        prior=row


def _standard(g,x,y,side):
    # Cloth hangs from four brass loops. The outer edge is broken into
    # serrated streamers. Positioning the thread with the cloth function
    # keeps the double-sided embroidered disc attached at every fold.
    def fabric(u,v,offset=0):
        t=(7.25*u+1.44*v+.44*side)
        tail=max(0,(u-.925)/.075)
        inset=tail*(.19*(.5-.5*cos(10*pi*v)))
        return (x+side*(.092+1.936*u-inset),
                y+u*(.27*sin(t)+.128*sin(14.8*u-2.94*v)+.19*side)+offset,
                3.916-1.596*v+u*(.147*sin(5.27*u+.41*v)-.047)+
                v*.067*sin(6*u)*u)
    us=[0,.024,.045,.064]+[.087+i*(.872-.087)/24 for i in range(25)]+[.897,.925,1]
    vs=[0,.021,.046,.07]+[.10+i*.05 for i in range(17)]+[.93,.954,.979,1]
    row=None
    for j,v in enumerate(vs):
        old,row=row,[g.add(fabric(u,v)) for u in us]
        if not old:continue
        for i in range(len(us)-1):
            c=g.tint(RED if 3<=j<=len(vs)-3 else SILK,.018)
            if j in (1,len(vs)-1) or i in (0,len(us)-2):c=OXBLOOD
            if i in (1,len(us)-4) or j in (2,len(vs)-2):c=GOLD
            if i==len(us)-2:c=BRASS if j%2 else OXBLOOD
            q=[old[i],row[i],row[i+1],old[i+1]]
            g.quad(*(q if side==1 else q[::-1]),c)
    for sign in (-1,1):
        def draw(u,v,z=0):
            return g.add(fabric(u,v,sign*(.014+.005*z)))
        def mark(u,v,z=0):
            return draw(.477+u*.311,.50-v*.366,z)
        def tri(a,b,c,col):
            if sign*side<0:g.tri(a,b,c,col)
            else:g.tri(c,b,a,col)
        def ribbon(points,width,paint,z=1):
            prev=None
            for j,(u,v) in enumerate(points):
                a,b=points[max(j-1,0)]
                d,e=points[min(j+1,len(points)-1)]
                scale=(width[j] if isinstance(width,tuple) else width)/hypot(d-a,e-b)
                dx,dy=(e-b)*scale,(a-d)*scale
                pair=mark(u+dx,v+dy,z),mark(u-dx,v-dy,z)
                if prev:
                    tri(prev[0],pair[0],pair[1],paint)
                    tri(prev[0],pair[1],prev[1],paint)
                prev=pair
        def ring(r,w,col):
            ribbon([(r*cos(i*tau/54),r*sin(i*tau/54)) for i in range(55)],w,col,0)
        ring(1.01,.032,GOLD)
        ring(.942,.014,HIGHLIGHT)
        # Gold-line tiger with white eyes, a striped forehead, curling brows
        # and three separate whiskers. Deliberately drawn without text.
        for lr in (-1,1):
            def stroke(points,width,col=GOLD,z=2):
                points=[(lr*u,v) for u,v in points]
                ribbon(points,width,col,z)
            stroke([(.02,.619),(.19,.608),(.34,.545),(.526,.722),
                    (.682,.629),(.693,.456),(.595,.316),(.665,.225),
                    (.734,.09),(.78,-.036),(.665,.004),(.71,-.204),
                    (.571,-.126),(.60,-.328),(.489,-.283),(.503,-.489),
                    (.386,-.426),(.291,-.653),(.128,-.748),(0,-.77)],.041)
            stroke([(.473,.469),(.556,.578),(.611,.53),(.56,.411)],.025,BRASS)
            stroke([(.06,.052),(.212,.183),(.418,.25),(.534,.35),(.484,.17),
                    (.322,.064),(.17,.048),(.075,-.16)],(.024,.054,.047,.008,
                    .036,.046,.041,.018))
            stroke([(.209,.104),(.244,.111),(.284,.137)],
                   (.012,.052,.018),HIGHLIGHT,3)
            stroke([(.599,.11),(.498,.012),(.302,-.062)],(.06,.05,.008))
            stroke([(.069,-.22),(.222,-.243),(.301,-.387),(.237,-.491),
                    (.133,-.475),(.0,-.383)],.036,HIGHLIGHT)
            stroke([(.503,-.32),(.414,-.438),(.376,-.596)],(.026,.047,.007))
            for k in range(3):
                stroke([(.26,-.28-k*.041),(.473,-.172-k*.075),(.784,-.158-k*.134)],
                       (.014,.017,.005),GOLD,3)
            stroke([(.067,.34),(.224,.39),(.384,.485)],(.007,.047,.012),GOLD)
        ribbon([(-.115,-.229),(0,-.31),(.115,-.229)],.044,BRASS,3)
        ribbon([(0,-.293),(0,-.394)],.025,GOLD)
        ribbon([(-.181,-.554),(0,-.641),(.181,-.554)],.038,GOLD)
        ribbon([(0,.56),(0,.075)],(.039,.018),GOLD)
        for level,width in ((.491,.167),(.351,.113),(.216,.143)):
            ribbon([(-width,level+.016),(0,level),(width,level+.016)],.026,GOLD)
        for j in range(12):
            a=j*tau/12
            ribbon([(1.059*cos(a-.028),1.059*sin(a-.028)),
                    (1.104*cos(a),1.104*sin(a)),
                    (1.059*cos(a+.028),1.059*sin(a+.028))],.012,GOLD)
        for du in (-1,1):
            for dv in (-1,1):
                ribbon([(du*a,dv*b) for a,b in ((.604,1.066),(.764,.947),
                        (.936,.946),(.936,.765),(1.108,.6),(1.095,1.008),
                        (.997,1.008))],.024,BRASS)
    # Five narrow free tails below the forked edge.
    for j in range(5):
        v=.095+.2*j
        prior=None
        a,b,c=fabric(.912,v)
        for i in range(8):
            t=i/7
            centre=(a+side*(.716+.18*sin(j*3.4))*t,
                    b+.163*sin(5*t+j)*t,c-t*.126+.083*sin(8*t+j*.49)*t)
            w=(1-.94*t)*.064
            pair=[g.add(plus(centre,(0,.32,1),s*w)) for s in (-1,1)]
            if prior:g.quad(prior[0],pair[0],pair[1],prior[1],SILK if i<6 else GOLD)
            prior=pair


def make_yard(mesh):
    """Separate paving, patinated bronzes, red silk and lacquered staffs."""
    paving,bronze,flags,staff=[Yard(862+i) for i in range(4)]
    _paving(paving)
    for side in (-1,1):
        _tripod(bronze,side*3.68,-5.17)
        _staff(staff,side*3.8,-9.63,0,1.,side,True)
        _standard(flags,side*3.8,-9.63,side)
        _staff(staff,side*5.44,-4.65,.03,.758,side,False)
        _pennant(flags,side*5.44,-4.65,.758)
    return {key:g.finish(key,mesh) for key,g in (
        ('YardPaving',paving),('YardSilk',flags),
        ('YardPoles',staff),('YardBronze',bronze))}
