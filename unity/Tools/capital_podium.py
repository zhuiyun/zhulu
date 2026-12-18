"""Two palace terraces, carved imperial stairway and a pair of gate lions.

All four meshes have their origin under the centre of the hall. The floor lies
at 2.20 and the axis of the processional stair points along negative Y.
"""
from math import sqrt, pi, cos, sin, tau
from natural_bridges import Mason, shade

ASHLAR = (122, 122, 113)
SMOKE = (102, 104, 99)
MORTAR = (78, 79, 74)
CURB = (146, 145, 134)
FLOOR = (150, 146, 134)
JADE = (179, 178, 163)
PALE = (188, 185, 169)
IVORY = (196, 192, 177)
CARVING = (165, 160, 143)
GUARD = (132, 130, 114)
DARK = (78, 75, 65)
GILT = (166, 126, 64)


class Terrace(Mason):
    def slab(self,x,y,z,w,d,h,c,r=0):
        self.block(x-w/2,x+w/2,y-d/2,y+d/2,z,z,z+h,z+h,c,r)

    def plinth(self, x, y, z, w, d, profile, col):
        rings=[]
        for dz,s in profile:
            u,v=w*.5*s,d*.5*s
            rings.append([(x-u,y-v,z+dz),(x+u,y-v,z+dz),(x+u,y+v,z+dz),(x-u,y+v,z+dz)])
        self.sweep(rings,col)

    def oval(self,p,rx,ry,rz,color,n=8,m=5):
        x,y,z=p
        loops=[]
        for k in range(m):
            t=pi*((k+.22)/(m-.56)-.5)
            loops.append([(x+rx*cos(t)*cos(i*tau/n),y+ry*cos(t)*sin(i*tau/n),
                           z+rz*sin(t)) for i in range(n)])
        self.sweep(loops,color)

    def rope(self,ps,r,c,n=5):
        for i,(a,b) in enumerate(zip(ps,ps[1:])):
            self.rod(a,b,r[i] if isinstance(r,list) else r,c,n,r[i+1] if isinstance(r,list) else r)

    def deck(self,xa,xb,ya,yb,z1,z2,h,c):
        # Sloped slab swept orthogonally across the stair, with level ends.
        self.sweep([[(x,ya,z1-h),(x,yb,z2-h),(x,yb,z2),(x,ya,z1)] for x in (xa,xb)],c)


def terrace_layer(m,width,depth,base,top):
    # Battered base, dressed stone skirt and shadow reveal below the coping.
    m.plinth(0,0,base,width,depth,[(0,.985),(.093,.985),(.125,.969),(.172,.969),
                                  (.206,.957)],SMOKE)
    m.slab(0,0,base+.165,width-.49,depth-.49,top-base-.339,MORTAR)
    m.plinth(0,0,top,width,depth,[(-.273,.963),(-.234,.968),(-.204,.968),
                                 (-.187,.978),(-.147,.978)],CURB)
    m.slab(0,0,top-.154,width-.06,depth-.06,.14,SMOKE)
    # Running-bond courses with individual lengths, stone hue and bedding.
    for row in range(3):
        h=(top-base-.401)/3
        z=base+.185+row*h
        for side in (-1,1):
            for along in (True,False):
                span=(width-.32 if along else depth-.52)*.5
                x=-span
                while x<span-.005:
                    length=m.rand.uniform(.525,.82)*( .49 if row%2 and x==-span else 1.)
                    if x+length>span-.31:length=span-x
                    t=x+length*.5
                    c=m.aged(ASHLAR,.104)
                    inset=m.rand.uniform(-.007,.007)
                    if along:
                        if side>0 or abs(t)>2.02:
                            m.slab(t,side*(depth/2-.216+inset),z,length-.009,.121,h-.008,c,.009)
                    else:
                        m.slab(side*(width/2-.216+inset),t,z,.121,length-.009,h-.008,c)
                    x+=length
    # Individual coping stones. The smaller upper table leaves a paved walk.
    for sign in (-1,1):
        for j in range(15):
            w=width/15
            m.slab((j-7)*w,sign*(depth/2-.21),top-.135,w-.008,.42,.135,m.aged(CURB,.057),.013)
        for j in range(10):
            d=(depth-.84)/10
            m.slab(sign*(width/2-.22),(j-4.5)*d,top-.135,.44,d-.008,.135,m.aged(CURB,.063),.013)
    if top<2:
        m.slab(0,0,top-.086,width-.89,depth-.85,.086,FLOOR)
    else:
        # The original pier grid seats directly on the floor, without z-offset.
        for row in range(11):
            y=(row-5)*(depth-.84)/11
            for col in range(12):
                x=(col-5.5)*(width-.88)/12
                m.slab(x,y,top-.067,(width-.88)/12-.007,(depth-.84)/11-.007,.067,m.aged(FLOOR,.054))
    # Buttress pilasters and recessed relief diamonds on the exposed fronts.
    for sign in (-1,1):
        for x in (-width*.5+.36,-width*.31,width*.31,width*.5-.36):
            y=sign*(depth*.5-.147)
            height=top-base-.364
            m.plinth(x,y,base+.174,.34,.194,[(0,1.),(.085,1.),(.139,.787),(height-.089,.787),
                                             (height-.056,.978),(height,.978)],m.aged(CURB,.08))
            m.rod((x,y+sign*.074,base+.17+.52*height),
                  (x,y+sign*.102,base+.17+.52*height),.117,PALE,4)


def rail_post(m,x,y,z,s=1.,gate=False):
    c=m.aged(PALE,.04)
    m.post(x,y,z,[(h*s,r*s) for h,r in [(-.023,.165),(.093,.165),(.144,.122),
                    (.62,.122),(.669,.146),(.707,.146),(.75,.109)]],c,4,pi*.25)
    # Lotus bud crown sitting in a receding lotus cup.
    m.post(x,y,z,[(h*s,r*s) for h,r in [(.745,.071),(.795,.101),(.847,.078),
                            (.923,.023),(.945,.013)]],m.aged(IVORY,.034),8,pi/8)
    if gate:
        for i in range(8):
            a=i*tau/8
            m.rod((x+.056*cos(a),y+.056*sin(a),z+.734*s),
                  (x+.11*cos(a),y+.11*sin(a),z+.824*s),.043,JADE,5,.008)


def rail_panel(m,A,B,s=1.):
    # Local coordinates preserve the rake of the staircase, but keep all posts plumb.
    x,y,z=A
    dx,dy,dz=B[0]-x,B[1]-y,B[2]-z
    def pt(t,h):return (x+dx*t,y+dy*t,z+dz*t+h*s)
    for h,w,c in ((.071,.084,JADE),(.428,.038,PALE),(.561,.058,IVORY)):
        m.rod(pt(0,h),pt(1,h),w*s,m.aged(c,.026),4,angle=pi*.25)
    # Pierced central window flanked by low stepped stone panels.
    for t in (.20,.80):
        m.rod(pt(t,.094),pt(t,.557),.039*s,JADE,4,angle=pi*.25)
    q=[pt(t,h) for t,h in ((.29,.278),(.5,.127),(.71,.278),(.5,.43),(.29,.278))]
    m.rope(q,.034*s,PALE,4)
    m.rod(pt(.48,.278),pt(.52,.278),.059*s,CURB,6)


def surround(m):
    for halfx,halfy,z,s,nx,ny,nf in ((5.67,3.806,1.085,.684,10,7,3),(5.057,3.282,2.20,1.,9,6,3)):
        # Start at the stair and walk the entire parapet. Shared corner posts.
        nodes=[(2.207,-halfy)]
        for end,count in (((halfx,-halfy),nf),((halfx,halfy),ny),((-halfx,halfy),nx),
                          ((-halfx,-halfy),ny),((-2.207,-halfy),nf)):
            x,y=nodes[-1]
            for j in range(1,count+1):
                nodes.append((x+(end[0]-x)*j/count,y+(end[1]-y)*j/count))
        points=[(x,y,z) for x,y in nodes]
        for j,(x,y,h) in enumerate(points):
            # The ground-tier parapet meets the stair cheek just below tread 13.
            rail_post(m,x,y,h,s,z>2 and j in (0,len(points)-1))
        for a,b in zip(points,points[1:]):rail_panel(m,a,b,s)


Y0,Y1=-7.10,-3.46


def ramp(y):
    return (y-Y0)*2.20/(Y1-Y0)


def stairs(m):
    # Narrower rubble core behind the dressed cheek stones.
    m.deck(-2.288,2.288,Y0,Y1,.00,2.20,.237,SMOKE)
    cuts=[Y0+i*(Y1-Y0)/14 for i in range(15)]
    for i,(ya,yb) in enumerate(zip(cuts,cuts[1:])):
        za,zb=ramp(ya),ramp(yb)
        m.slab(0,(ya+yb)*.5,-.35,4.434,yb-ya,za+.31,SMOKE)
        for sign in (-1,1):
            x=sign*1.473
            # Both flights are assembled from separate treads and rounded noses.
            for t in (-.323,.323):
                m.slab(x+t,(ya+.032+yb)*.5,za-.061,.643,yb-ya-.032,.061+zb-za-.001,m.aged(CURB,.053),.008)
            m.slab(x,ya+.033,zb-.036,1.286,.060,.04,m.aged(PALE,.032),.008)
            for j in range(i+1):
                z=j*.1571-.168
                if j==i:continue
                m.slab(sign*2.157,(ya+yb)*.5,z,.208,yb-ya-.006,.152,m.aged(ASHLAR,.066))
    for sign in (-1,1):
        x=sign*2.205
        m.deck(x-.098,x+.098,Y0,Y1,.12,2.32,.269,CURB)
        m.deck(sign*.777-.064,sign*.777+.064,Y0,Y1,.086,2.286,.156,PALE)
        ends=[]
        for j in range(5):
            y=Y0+.116+(Y1-Y0-.135)*j/4
            p=(x,y,ramp(y)+.117)
            ends.append(p)
            # Topmost post is shared with the upper balustrade.
            if j<4:rail_post(m,*p,.92,j==0)
        for a,b in zip(ends,ends[1:]):rail_panel(m,a,b,.92)
    # Grey inset bed and fine raised stone frame of the imperial way.
    m.deck(-.72,.72,Y0,Y1,.045,2.245,.151,CARVING)
    for sign in (-1,1):
        x=.675*sign
        m.deck(x-.025,x+.025,Y0,Y1,.07,2.27,.043,IVORY)
        x=.624*sign
        m.deck(x-.012,x+.012,Y0,Y1,.066,2.266,.031,JADE)
    for y in (Y0+.102,Y1-.102):
        m.deck(-.665,.665,y-.021,y+.021,ramp(y-.021)+.067,ramp(y+.021)+.067,.07,PALE)
    dragon(m)


def dragon(m):
    # Bas-relief is drawn in x, height along the ramp, relief above its surface.
    def p(x,t,z=.066):
        y=Y0+t
        return x,y,ramp(y)+z

    # A sinuous, tapering body. The carved back is higher than its flank fins.
    count=68
    path=[]
    radii=[]
    for i in range(count):
        t=i/(count-1)
        x=.357*sin(2.56*pi*t-1.05)*(.66+.34*sin(pi*t))
        r=.012+.086*(min(1,t*2)**.76)
        path.append(p(x,.26+2.48*t,.058))
        radii.append(r)
        if i%2==1:
            m.oval(p(x,.26+2.48*t,.062+r*.65),r*.76,r*.36,r*.58,IVORY,6,3)
    m.rope(path,radii,PALE,7)
    x,y,_=path[-1]
    t=y-Y0
    m.oval(p(x,t+.068,.102),.133,.136,.091,IVORY)
    m.oval(p(x-.05,t+.222,.115),.108,.099,.065,PALE)
    for side in (-1,1):
        m.oval(p(x+side*.072,t+.121,.194),.033,.031,.031,SMOKE,6,4)
        for j in range(3):
            m.rope([p(x+.094*side,t+.087-.027*j,.12),p(x+(.184+.032*j)*side,t+.113-.047*j,.118),
                    p(x+(.212+.04*j)*side,t+.042-.057*j,.091)],[.029,.019,.004],PALE)
        m.rope([p(x+.083*side,t+.068,.121),p(x+.19*side,t-.073,.127),
                p(x+.203*side,t-.235,.102)],[.042,.031,.009],IVORY,6)
        m.rope([p(x+.07*side,t+.213,.113),p(x+.202*side,t+.268,.109),
                p(x+.307*side,t+.342,.093),p(x+.327*side,t+.251,.084)],
               [.019,.016,.011,.006],PALE,5)
    for side,i in ((1,13),(-1,14),(1,50),(-1,48)):
        x,y,_=path[i]
        t=y-Y0
        u=side*min(.433,.284+abs(x)*.9)
        m.rope([p(x,t,.1),p(.66*u+.34*x,t-.028,.093),p(u,t+.164,.083)],[.059,.048,.031],IVORY)
        for j in (-1,0,1):
            m.rod(p(u,t+.164,.083),p(u+.063*j,t+.264,.095),.024,PALE,5,.007)
    for side in (-1,1):
        m.rope([p(-.181,.303,.075),p(-.218+side*.075,.224,.088),
                p(-.21+side*.145,.304,.067)],[.032,.026,.007],IVORY)
    m.oval(p(.062,3.225,.111),.115,.107,.106,IVORY,10,5)
    # Small auspicious cloud spirals and a double wave at the foot of the ramp.
    for side in (-1,1):
        for j in range(6):
            t=.437+.524*j+(side==1)*.075
            x=.482*side
            pts=[p(x+side*.095*cos(k*.621)*(1-k/16),t+.106*sin(k*.621)*(1-k/16),.057)
                 for k in range(14)]
            m.rope(pts,.016,PALE,4)
    for i in (0,1):
        m.rope([p(k*.045,.174+.055*i+.026*cos(k*.92),.059) for k in range(-13,14)],.014,PALE,4)


def guardian(m,side):
    # Seated lion on a square Sumeru base. The inside forepaw rests on an
    # embroidered ball on one side, a crouching cub on the other.
    x,y=side*2.772,-6.633
    def p(u,v,z):return (x+side*u,y+v,z)
    def form(u,v,z,w,d,h,c=GUARD,n=8,k=5):
        m.oval(p(u,v,z),w,d,h,m.aged(c,.052),n,k)
    m.plinth(x,y,-.35,.874,.934,[(0,1.),(.418,1.),(.465,.93),(.50,.93),
                                 (.538,.814),(.677,.814),(.731,.946),(.777,.946),
                                 (.807,1.),(.861,1.),(.89,.937)],m.aged(CURB))
    m.slab(x,y,.539,.723,.796,.052,PALE,.013)
    for j in range(5):
        u=(j-2)*.12
        m.rod(p(u,-.377,.267),p(u,-.395,.267),.045,PALE,4)
    # Haunches, barrel chest, hind legs and upcurled tail.
    form(0,.143,.796,.243,.239,.238)
    form(0,-.044,.943,.211,.222,.317)
    m.rope([p(.0,.285,.69),p(.164,.322,.794),p(.227,.301,.941),
            p(.183,.257,1.038),p(.124,.241,1.043)],[.041,.039,.041,.047,.021],GUARD,7)
    for sign in (-1,1):
        form(.163*sign,.115,.758,.12,.165,.144)
        form(.198*sign,.067,.657,.083,.132,.073)
        form(.199*sign,-.023,.629,.078,.106,.047,CARVING)
        lift=.166 if sign<0 else 0
        m.rod(p(.121*sign,-.108,1.015),p(.123*sign,-.227,.685+lift),.084,GUARD,9,.061)
        form(.135*sign,-.24,.656+lift,.083,.099,.055,CARVING)
        for j in (-1,0,1):
            form(.135*sign+.042*j,-.305,.637+lift,.025,.045,.029,GUARD,6,4)
    if side==1:
        form(-.128,-.245,.709,.119,.117,.109,CARVING,12,7)
        for k in range(8):
            a=k*tau/8
            m.rod(p(-.128+.118*cos(a),-.245+.118*sin(a),.711),
                  p(-.128+.118*cos(a+.7854),-.245+.118*sin(a+.7854),.711),.012,IVORY,5)
    else:
        form(-.129,-.233,.685,.088,.117,.095)
        form(-.115,-.328,.714,.071,.074,.073,CARVING)
        for sign in (-1,1):
            form(-.115+sign*.047,-.34,.767,.023,.024,.023)
            form(-.115+sign*.024,-.391,.728,.014,.01,.012,DARK,6,3)
    # Collar, hanging medallion, cheek tufts and deeply cut jawline.
    m.post(x,y-.079,1.014,[(0,.206),(.047,.214),(.082,.206)],SMOKE,12)
    m.rod(p(0,-.283,1.004),p(0,-.321,1.004),.06,CARVING,9,.045)
    form(0,-.327,1.004,.027,.016,.027,GILT,6,4)
    form(0,-.107,1.288,.226,.198,.222,GUARD,12,7)
    form(0,-.23,1.162,.139,.113,.086)
    form(0,-.294,1.193,.107,.079,.033,DARK)
    form(0,-.285,1.276,.069,.084,.074)
    form(0,-.362,1.278,.069,.048,.031,DARK)
    for sign in (-1,1):
        form(.166*sign,-.123,1.444,.084,.071,.088)
        form(.081*sign,-.287,1.335,.063,.028,.042,SMOKE)
        form(.077*sign,-.312,1.331,.028,.016,.026,DARK,7,4)
        form(.08*sign,-.268,1.381,.088,.047,.036,CARVING)
        form(.056*sign,-.303,1.236,.084,.074,.044,CARVING)
        form(.139*sign,-.238,1.231,.071,.077,.082,GUARD)
        m.rod(p(.083*sign,-.34,1.228),p(.075*sign,-.357,1.174),.019,PALE,7,.005)
        for j in range(4):
            form(sign*(.153-.023*j),-.231,1.154-.029*j,.048,.047,.039,GUARD,7,4)
    # Concentric mane curls circumscribe the face without crossing the eyes.
    for j in range(3):
        for k in range(13):
            a=-.49+(pi+.98)*k/12+.14*(j%2)
            u=.216*cos(a)
            v=-.203+.103*j
            z=1.302+.21*sin(a)
            form(u,v,z,.06,.063,.061,GUARD,7,4)
            if j==0:
                form(u,v-.049,z,.032,.027,.033,CARVING,6,3)
    for i in range(5):
        form((i-2)*.031,-.276,1.128,.023,.058,.063,GUARD,7,4)


def make_podium(mesh):
    stone,rail,stair,animals=(Terrace(i) for i in range(140,144))
    terrace_layer(stone,11.8,8.,-.35,1.085)
    terrace_layer(stone,10.44,6.92,1.02,2.20)
    surround(rail)
    stairs(stair)
    guardian(animals,-1)
    guardian(animals,1)
    return {key:mm.build(mesh,key) for key,mm in (
        ('PodiumStone',stone),('PodiumRailing',rail),
        ('PodiumStairs',stair),('PodiumGuardians',animals))}
