"""Double-eaved audience hall. -Y is the ceremonial axis, z=0 the dais."""
from math import sin,cos,pi,tau,sqrt
import numpy as np

from natural_hall import Build, shade, plus, delta

RED=(146,42,28)
CINNABAR=(167,54,36)
DARK=(76,29,22)
WINE=(101,31,22)
BRONZE=(159,91,39)
AMBER=(189,116,47)
RIDGE=(232,164,72)
TERRA=(135,71,33)
GILT=(231,181,94)
INK=(25,47,56)
RIVER=(41,82,97)
JADE=(55,117,105)
LAPIS=(35,61,89)
MARBLE=(186,179,161)
BRASS=(197,147,69)
XS=(-3.635,-2.74,-1.827,-.792,.792,1.827,2.74,3.635)


def bake(g,key,mesh):
    v=np.array(g.v,np.float32)
    f=np.array(g.f,np.int32)
    a,b,c=v[f[:,0]],v[f[:,1]],v[f[:,2]]
    keep=np.linalg.norm(np.cross(b-a,c-a),axis=1)>1.e-8
    used,index=np.unique(f[keep].ravel(),return_inverse=True)
    assert len(used)<65536
    return mesh(key,v[used],index.reshape(-1,3),np.array(g.c,dtype=np.uint8)[keep])


def cornice(g,upper):
    # Constant transverse pitch of the rolls, trimmed at each diagonal ridge.
    if upper:w,d,end,stop,z,h,lift,n,m,count=4.19,2.885,2.19,0,5.81,2.17,.55,50,34,12
    else:w,d,end,stop,z,h,lift,n,m,count=4.919,3.41,2.84,1.574,3.293,1.043,.595,60,42,7
    def point(i,t,r,o=0):
        a=w+(end-w)*r
        b=d+(stop-d)*r
        x,y=((a*t,-b),(a,b*t),(-a*t,b),(-a,-b*t))[i]
        dz=h*(.37*r+.63*r*r)+lift*abs(t)**4*(1-r)**2
        if upper:dz+=.126*(abs(x)/a)**5*r
        return (x,y,z+dz+o)
    for i in range(4):
        N=m if i%2 else n
        width=d if i%2 else w
        top=stop if i%2 else end
        seg=N//2
        for offset,color in ((-.16,DARK),(0,TERRA)):
            last=None
            for k in range(count+1):
                u=k/count
                ring=[g.add(point(i,2*j/seg-1,u,offset)) for j in range(seg+1)]
                if last:
                    if offset:g.bridge(ring,last,color,False)
                    else:g.bridge(last,ring,g.tint(color,.053),False)
                last=ring
        # Longitudinal gilded fascia above a blue-green soffit.
        for dz,a,b,col in ((-.18,.115,.124,RIVER),(-.114,.132,.04,GILT),(-.052,.123,.095,RED)):
            for j in range(seg):
                g.beam(point(i,2*j/seg-1,0,dz),point(i,2*(j+1)/seg-1,0,dz),a,b,col)
        for j in range(N):
            s=width*(2*(j+.5)/N-1)
            finish=min(1,(width-abs(s))/(width-top))
            def base(t,o):
                return point(i,s/(width-t*(width-top)),t,o)
            axis=((1,0,0),(0,1,0),(-1,0,0),(0,-1,0))[i]
            outward=(axis[1],-axis[0],0)
            if finish>.045 and j%2==0:
                g.beam(base(.0,-.205),base(min(finish,.47),-.205),.079,.079,g.tint(JADE,.12))
            last=None
            length=max(1,round(count*finish))
            tint=g.tint(AMBER,.095)
            for k in range(length+1):
                u=finish*k/length
                v=base(u,.01)
                if not k:v=plus(v,outward,.052)
                def arch(p,rad):
                    return [g.add(plus(plus(p,axis,rad*cos(a)),(0,0,1),rad*sin(a))) for a in (pi,2*pi/3,pi/3,0)]
                ring=arch(v,.0555)
                if last:
                    g.bridge(last,ring,g.tint(tint,.092),False)
                    if 0<k<length and (k+j)%2==0:
                        cuff=arch(plus(v,(0,0,.008)),.066)
                        g.bridge(ring,cuff,BRONZE,False)
                        ring=cuff
                else:
                    tip=g.add(plus(plus(v,(0,0,-.061)),outward,.022))
                    for j2 in range(3):g.tri(tip,ring[j2+1],ring[j2],RIDGE)
                last=ring
        # Three rising purlins follow the corners. Their cross sections seat
        # the ends of the fly-rafter pairs directly on the bracket baskets.
        for u,thickness,dz,col in ((.105,.115,-.263,JADE),(.183,.093,-.307,RED),(.31,.125,-.361,INK)):
            for j in range(12):
                a=2*j/12-1
                b=2*(j+1)/12-1
                g.beam(point(i,a,u,dz),point(i,b,u,dz),thickness,thickness,col)
        for j in range(21):
            t=j/10-1
            g.beam(point(i,t,.045,-.227),point(i,t,.38,-.423),.097,.14,
                   JADE if j%2 else RED)
        # Turned roofs, double hip roll, glazed corner crest and animal finials.
        for t,r,col,dz in ((.988,.095,AMBER,.039),(1,.079,RIDGE,.132)):
            g.tube([point(i,t,k/15,dz) for k in range(16)],r,col,8)
        corner=point(i,1,0,.1)
        sx=1 if corner[0]>0 else -1
        sy=1 if corner[1]>0 else -1
        g.tube([plus(corner,(sx*d0,sy*d0,u)) for d0,u in
                ((-.17,-.06),(-.042,.031),(.02,.105),(.063,.245),(.096,.32))],
               [.09,.104,.067,.037,.009],RIDGE,7)
        for j in range(5 if upper else 4):
            a=point(i,1,.073+j*.062,.168)
            g.turn(*a[:2],[(a[2],.052),(a[2]+.05,.068),(a[2]+.122,.041),(a[2]+.153,.014)],RIDGE,6)
            nose=plus(a,(sx*.079,sy*.079,.154))
            g.tube([plus(a,(0,0,.098)),nose],[.044,.018],GILT,5)

    if not upper:return
    # Crown beam and its raised ridge ends. Scales are separate on both faces.
    for i in range(20):
        def at(k):
            return point(0,k/10-1,1,.137)
        p,q=at(i),at(i+1)
        g.beam(p,q,.213,.277,AMBER)
        g.beam(plus(p,(0,0,.107)),plus(q,(0,0,.107)),.26,.057,GILT)
        g.tube([plus(p,(0,0,.172)),plus(q,(0,0,.172))],.091,RIDGE,7)
    for sign in (-1,1):
        # Chiwen silhouette facing inwards, scaled crest and spiral tail.
        def a(x,z,y=0):
            return (sign*x,y,z)
        spine=[(1.882,8.298),(2.083,8.33),(2.262,8.44),(2.343,8.593),
               (2.356,8.752),(2.281,8.917),(2.172,9.08),(2.198,9.214)]
        g.tube([a(x,y)for x,y in spine],[.075,.159,.199,.168,.125,.097,.041,.008],RIDGE,9)
        for x,z in spine[2:6]:
            g.tube([a(x+.079,z),a(x+.238,z+.217),a(x+.29,z+.288)],[.069,.043,.009],GILT,6)
        for s in (-1,1):
            g.tube([a(2.232,8.534,.132*s),a(2.193,8.532,.204*s)],.046,BRONZE,8)
            g.tube([a(2.208,8.534,.172*s),a(2.168,8.532,.207*s)],.023,GILT,8)
            for i in range(4):
                g.tube([a(2.206+i*.043,8.38+i*.073,.165*s),
                        a(2.356+i*.028,8.419+i*.073,.151*s)],[.031,.009],GILT,5)
        for j in range(4):
            x=1.91-j*.136
            g.turn(sign*x,0,[(8.293,.049),(8.408,.071),(8.482+.058*(3-j),.013)],RIDGE,6)
    # Central flaming pearl.
    g.turn(0,0,[(8.244,.214),(8.373,.25),(8.435,.176),(8.49,.106),(8.528,.153)],BRASS,12)
    g.turn(0,0,[(8.519,.115),(8.596,.163),(8.662,.137),(8.73,.052),(8.912,.012)],GILT,12)


def supports(g,upper):
    # In each storey the pillars alternate with separate intercolumn baskets.
    if upper:
        xs=XS[1:-1]
        Y=1.65
        foot=4.158
        z=5.007
        X=2.74
        reach=1.27
        rad=.116
    else:
        xs=XS
        Y=2.29
        foot=0
        z=2.489
        X=3.635
        reach=1.124
        rad=.143
    def column(x,y):
        if not upper:
            g.turn(x,y,[(0,.19),(.071,.19),(.112,.164),(.159,.193),(.218,.143)],MARBLE,14)
        g.turn(x,y,[(foot+(.161 if not upper else 0),rad),(z-.15,rad*.915),(z+.08,rad*.924)],
               g.tint(RED,.075),14)
        for v in ((z-.21,) if upper else (.245,.316,z-.294,z-.251)):
            r=rad*(1.035 if v<1 else .96)
            g.turn(x,y,[(v,r),(v+.028,r)],BRASS if v!=.245 else DARK,12)
        g.box((x,y,z-.073),(.317,.168,.149),WINE)
        g.box((x,y,z+.008),(.332,.236,.07),GILT)
    def bracket(x,y,nx,ny,main):
        def p(v,u,l):
            return (x+nx*v+ny*u,y+ny*v+nx*u,z+l)
        def box(v,u,l,a,b,c,col):
            g.box(p(v,u,l),(a if ny else b,b if ny else a,c),col)
        # Arms step outward each course. The two outer ends of the hua-gong
        # carry the next pair of transverse blocks and a gilded edge.
        if main:g.beam(p(-.022,0,-.166),p(.65,0,.29),.136,.148,RED)
        for k in range(3 if main else 2):
            v=reach*(.191+k*.211)
            l=.084+k*.173
            span=.262+k*.091
            box(v-.126,0,l,.101,.435,.095,JADE)
            box(v,0,l+.036,span,.128,.085,LAPIS)
            box(v+.05,0,l+.066,span+.023,.054,.031,GILT)
            for s in (-1,1):
                box(v,s*.409*span,l+.124,.093,.127,.09,CINNABAR if k<1 else BRASS)
        if main:
            g.beam(p(.109,0,.106),p(.942,0,.532),.097,.08,GILT)
            box(.786,0,.51,.208,.322,.09,JADE)
    for s in (-1,1):
        for j,x in enumerate(xs):
            column(x,s*Y)
            bracket(x,s*Y,0,s,True)
            if j>0:
                m=(x+xs[j-1])*.5
                bracket(m,s*Y,0,s,False)
        for j in range(1,4):
            y=Y*(j*.5-1)
            column(s*X,y)
        for j in range(9):bracket(s*X,Y*(j*.25-1),s,0,j%2==0)
        # Tie beams, painted lintels and attic shadow line.
        for v,h,d,c in [(-.197,.071,.198,RED),(-.105,.146,.214,RIVER),(-.036,.024,.242,GILT),
                        (.022,.079,.227,WINE),(.266,.196,.166,INK),(.36,.056,.217,BRASS),
                        (.468,.147,.201,JADE),(.532,.053,.225,RED)]:
            k=.176 if v>.25 else 0
            g.box((0,s*(Y+k),z+v),(2*X+.43+k*2,d,h),c)
            g.box((s*(X+k),0,z+v),(d,2*Y+.43+k*2,h),c)
        for j in range(len(xs)-1):
            m=.5*(xs[j]+xs[j+1])
            for k in (-1,1):
                g.beam((m,s*(Y+.129),z-.161),(m+k*.176,s*(Y+.129),z-.106),.02,.021,GILT)
                g.beam((m,s*(Y+.129),z-.051),(m+k*.176,s*(Y+.129),z-.106),.02,.021,GILT)
        for k in (-1,1):
            g.beam((s*X,k*Y,z-.126),(s*(X+1.051),k*(Y+.94),z+.814),.196,.223,WINE)
            g.beam((s*X,k*Y,z+.061),(s*(X+1.105),k*(Y+1.),z+.911),.245,.053,GILT)


def infill(g):
    g.box((0,0,1.381),(7.088,3.835,2.756),WINE)
    # Main wall painted bays, with lower vermilion panels and an inset grille.
    for s in (-1,1):
        for j in range(len(XS)-1):
            x=(XS[j]+XS[j+1])*.5
            y=s*1.944
            w=XS[j+1]-XS[j]-.127
            g.box((x,y,1.152),(w,.084,2.195),g.tint(RED,.1))
            g.box((x,y+s*.06,.447),(w*.814,.056,.594),DARK)
            g.box((x,y+s*.091,.447),(w*.725,.031,.505),CINNABAR)
            if s<0 and j in (2,3,4):
                # Three real gate openings. The central pair carries bosses.
                h=2.035 if j==3 else 1.933
                for k in (-1,1):
                    a=x+k*w*.246
                    g.box((a,-2.028,h*.5+.042),(w*.48,.102,h),g.tint(RED,.065))
                    g.box((a,-2.088,.16),(w*.46,.024,.049),BRASS)
                    for v in range(6 if j==3 else 4):
                        for t in range(4 if j==3 else 3):
                            u=a+(.132*(t-1.5) if j==3 else .103*(t-1))
                            g.tube([(u,-2.073,.372+v*.274),(u,-2.113,.372+v*.274)],.026 if j==3 else .022,GILT,6)
                    u=x+k*.109
                    g.box((u,-2.11,1.027),(.091,.063,.152),BRASS)
                    # Continuous bronze ring with chamfered front and rear.
                    rings=[]
                    for t in range(12):
                        a=t*tau/12
                        rings.append([g.add((u+(.066+r)*cos(a),-2.163+y,.974+(.073+r)*sin(a)))
                                      for r,y in ((.011,0),(0,.011),(-.011,0),(0,-.011))])
                    for i in range(12):g.bridge(rings[i-1],rings[i],GILT)
                g.box((x,-2.026,h+.082),(w+.117,.149,.092),GILT)
            else:
                g.box((x,y+.057*s,1.445),(w*.87,.061,1.232),INK)
                g.box((x,y+.093*s,1.456),(w*.792,.026,1.115),(166,133,85))
                for k in range(8):
                    g.box((x+(k-3.5)*w*.105,y+.118*s,1.456),(.027,.037,1.143),RED)
                for v in (.944,1.092,1.452,1.831,1.982):
                    g.box((x,y+.121*s,v),(.771*w,.037,.029),WINE)
        for j in range(4):
            y=(j-1.5)*.941
            g.box((3.55*s,y,1.30),(.067,.865,1.877),DARK)
            g.box((3.59*s,y,1.44),(.047,.749,1.111),(150,115,77))
            for k in range(7):
                g.box((3.625*s,y+(k-3)*.116,1.44),(.033,.029,1.129),RED)
            for h in (.932,1.07,1.48,1.87,2.01):
                g.box((3.629*s,y,h),(.035,.804,.031),WINE)
    # Attic walls are set back behind a line of smaller lacquered columns.
    g.box((0,0,4.415),(5.8,3.235,3.25),DARK)
    g.box((0,0,5.616),(6.156,3.906,.423),WINE)
    g.box((0,0,5.757),(6.441,4.216,.115),RIVER)
    g.box((0,0,3.15),(7.556,4.581,.386),WINE)
    g.box((0,0,3.224),(7.612,4.692,.066),RIVER)
    g.box((0,0,4.313),(5.951,3.48,.143),RIVER)
    g.box((0,0,4.355),(5.961,3.512,.032),BRASS)
    for s in (-1,1):
        for j in range(5):
            x=(XS[j+1]+XS[j+2])*.5
            g.box((x,1.628*s,4.601),(.758,.056,.401),INK)
            for k in range(6):
                g.box((x+(k-2.5)*.129,1.673*s,4.612),(.055,.063,.425),RED)
        for j in range(24):
            g.box((2.919*s,(j-11.5)*.125,4.60),(.058,.056,.51),RED)


def regalia(g):
    g.box((0,-2.573,2.375),(1.709,.116,.553),BRONZE,.029)
    g.box((0,-2.645,2.375),(1.613,.050,.473),GILT,.021)
    g.box((0,-2.672,2.375),(1.548,.039,.418),INK)
    # Hand laid, right-to-left gold strokes reading 承 天 殿.
    cheng=[[(1,1),(8,1),(4.99,3.2),(4.99,8.7),(4.75,9.1),(3.44,8.5)],
           [(0,3.4),(2.63,3.1),(1.98,5.74),(.3,8.04)],
           [(2.73,3.96),(7.61,3.77)],[(2.35,5.21),(7.76,5.08)],[(1.94,6.57),(8.04,6.42)],
           [(6.64,2.34),(7.28,4.45),(8.33,6.9),(9.92,8.3)],[(9.58,2.2),(7.36,3.71)]]
    tian=[[(1.38,1.5),(8.74,1.18)],[(.21,4.2),(9.78,3.82)],
          [(5.17,1.31),(4.91,4.18),(4.49,5.76),(3.65,7.15),(2.34,8.42),(.3,9.05)],
          [(5.12,4.03),(6.12,5.9),(7.51,7.61),(9.78,8.78)]]
    dian=[[(1.12,1.02),(5.61,.92),(5.45,2.73),(1.16,2.82)],[(1.2,.96),(1.,6.31),(.22,8.95)],
          [(1.05,4.35),(5.69,4.18)],[(2.34,3.21),(2.38,6.67)],[(4.23,3.1),(4.26,6.68)],
          [(1.01,6.7),(5.65,6.55)],[(2.66,7.16),(1.22,8.84)],[(3.8,7.15),(5.02,8.28)],
          [(5.98,3.62),(6.74,2.39),(6.81,1.05),(8.63,.95),(8.7,3.12),(9.99,3.31)],
          [(5.93,4.69),(9.46,4.44),(8.69,6.23),(7.59,7.64),(5.49,9.14)],
          [(6.19,4.65),(6.87,6.34),(8.41,7.93),(9.94,8.95)]]
    for x,letter in ((.449,cheng),(0,tian),(-.449,dian)):
        for stroke in letter:
            for (a,b),(u,v) in zip(stroke,stroke[1:]):
                # Raised hand-cut strokes taper slightly at their ends.
                y=-2.705
                p=(x+(a-5)*.034,y,2.378+(5-b)*.034)
                q=(x+(u-5)*.034,y,2.378+(5-v)*.034)
                k=.011/sqrt((a-u)**2+(b-v)**2)
                edge=((v-b)*k,0,(u-a)*k)
                g.sweep([[plus(z,edge,-1),plus(plus(z,edge,-.85),(0,-.018,0)),
                          plus(plus(z,edge,.85),(0,-.018,0)),plus(z,edge,1)] for z in (p,q)],GILT)
    for s in (-1,1):
        for x in (1.025,3.065):
            x*=s
            y=-2.724
            g.turn(x,y,[(2.287,.017),(2.957,.017)],BRASS,6)
            g.turn(x,y,[(1.84,.096),(1.904,.168),(2.104,.191),(2.248,.146),(2.29,.095)],(192,54,24),12)
            for z in (1.844,2.284):
                g.turn(x,y,[(z-.035,.107),(z+.047,.121)],GILT,10)
            for j in range(8):
                r=tau*j/8
                g.tube([(x+cos(r)*a,y+sin(r)*a,h) for a,h in ((.104,1.85),(.192,2.104),(.112,2.285))],.007,BRASS,4)
            g.turn(x,y,[(1.602,.041),(1.803,.028),(1.837,.016)],CINNABAR,6)
        for t in (-1,1):
            x=4.718*s
            y=3.223*t
            g.turn(x,y,[(3.077,.042),(3.181,.04),(3.351,.026),(3.59,.015)],GILT,6)
            g.turn(x,y,[(2.979,.098),(3.081,.053),(3.102,.076),(3.149,.028)],BRASS,9)


def make_palace(mesh):
    result={}
    for i,(key,fn,params) in enumerate((
        ('ImperialGates',infill,()),('ImperialPillars',supports,(False,)),
        ('ImperialGallery',supports,(True,)),('ImperialLowerTiles',cornice,(False,)),
        ('ImperialGoldenCrown',cornice,(True,)),('ImperialInsignia',regalia,()))):
        g=Build(600+i)
        fn(g,*params)
        result[key]=bake(g,key,mesh)
    return result
