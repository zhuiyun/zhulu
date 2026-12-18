"""Rebuild the small-scale atlas dioramas. Run after install_environment.py.
All parts share the existing world palette, tile loader and mesh cache.
"""
import gzip, hashlib, json, random, struct
from functools import lru_cache
from math import sin,cos,pi,tau
from pathlib import Path
import numpy as np
from install_environment import RES,palette

stream=RES/'ZhuluWorld/Stream'
colors=palette()
V=np.array
earth='997048'; clay='b9925e'; oak='79432b'; bark='4a3124'; cut='e9af60'
red='bd3623'; gold='efaf3a'; silk='ffeaac'; blue='285660'; tin='91b9bc'
r=random.Random()
rand=r.uniform
mesh=[]
@lru_cache(None)
def swatch(hexcolor):
    rgb=np.frombuffer(bytes.fromhex(hexcolor),dtype=np.uint8)
    return int(np.argmin(np.sum((colors-rgb)**2,axis=1)))
def tri(a,b,c,color):
    mesh.append((a,b,c,swatch(color)))
def quad(a,b,c,d,color):
    tri(a,b,c,color);tri(a,c,d,color)
def box(x,y,z,w,h,d,color):
    a,b=x-w/2,x+w/2;c,e=z-d/2,z+d/2
    v=[(i,j,k) for j in (y,y+h) for i,k in ((a,c),(a,e),(b,e),(b,c))]
    quad(*v[4:],color)
    for i in range(4):
        j=(i+1)%4
        quad(v[i],v[j],v[j+4],v[i+4],color)
def tube(a,b,radius,color,n=7,end=None,cap=None):
    a=V(a);b=V(b);u=b-a;u=u/np.linalg.norm(u)
    v=np.cross(u,[0,1,0] if abs(u[1])<.96 else [1,0,0])
    v/=np.linalg.norm(v);w=np.cross(u,v)
    ring=[cos(t*tau/n)*v+sin(t*tau/n)*w for t in range(n)]
    p=[a+radius*i for i in ring];q=[b+i*(radius if end==None else end) for i in ring]
    for i in range(n):
        j=i-1
        quad(p[j],p[i],q[i],q[j],color)
        if n>5 or cap:tri(q[j],q[i],b,cap or color);tri(p[i],p[j],a,cap or color)
def post(x,y,z,h,w,c=oak):
    tube((x,y,z),(x,y+h,z),w,c)
def mound(x,y,z,w,h,d,paint,n=9,levels=((0,.72),(.23,1),(.73,.83),(1,.46)),rough=.13):
    base=[rand(1-rough,1+rough) for _ in range(n)]
    for k,(dy,s) in enumerate(levels):
        row=[]
        for i in range(n):
            t=tau*i/n+.18
            v=base[i]*s*rand(1-rough*.5,1+rough*.5)
            row.append((x+w*v*cos(t),y+h*dy*rand(1-rough*.35,1+rough*.35),z-d*v*sin(t)))
        if k:
            for i in range(n):quad(prev[i-1],prev[i],row[i],row[i-1],paint[min(k-1,len(paint)-1)])
        prev=row
    for i in range(n):tri(row[i-1],row[i],(x,y+1.04*h,z),paint[-1])
def verge(x,z,s):
    for i in range(7):
        t=i*tau/7;u=cos(t)*s;v=sin(t)*s
        tri((x-.2*v,0,z+.2*u),(x+.2*v,0,z-.2*u),(x+u,rand(.7,1.7)*s,z+v),r.choice(['58722c','afbd43','729738']))
def ground(c):
    mound(0,0,0,1.42,.095,1.19,[earth,c,c],17,((0,1),(.7,.97),(1,.76)),.09)
    for i in range(15):
        t=tau*i/15
        x,z=1.28*cos(t),1.05*sin(t)
        if i%2:verge(x,z,.12)
        else:mound(x,.01,z,.14,.115,.095,['6d6856','af9f79','cbb88f'],6)
def fence(a,b,y,h,num):
    x,z=a;u,v=b
    for i in range(num+1):
        k=i/num
        post(x+(u-x)*k,y,z+(v-z)*k,h,.046)
    for k in (.3,.8):tube((x,y+h*k,z),(u,y+h*k,v),.026,cut,5)
def flag(x,y,z,h,s):
    post(x,y,z,h,.036*s,bark);post(x,y+h,z,.09*s,.068*s,gold)
    for i in range(5):
        def corner(j,t):
            return (x+j*.15*s,y+h-s*(.06+.44*t+.045*sin(j*1.2)),z+.11*s*sin(j*1.55))
        quad(corner(i,0),corner(i,.92),corner(i+1,.92),corner(i+1,0),red)
        quad(corner(i,.92),corner(i,1),corner(i+1,1),corner(i+1,.92),gold)
def food():
    ground('92773b')
    for j in range(6):
        x=-1.04+j*.37
        box(x,.059,0,.31,.075,1.7,'98652f')
        for k in range(9):
            z=-.74+.185*k
            if j>=4 and k<4: continue
            h=rand(.38,.58)
            for b in range(3):
                u=x+(b-1)*.083;v=z+rand(-.055,.055);a=u+rand(-.04,.09)
                tube((u,.12,v),(a,h,v),.021,'c99828',4,.013)
                tube((a,h-.08,v),(a+.064,h+.09,v+.024),.044,r.choice(['ffd251','ffb132','ffe57e','ef9621']),5,.023)
                tri((u,.2,v),(u+.072,h-.08,v+.06),(u+.01,.22,v+.03),'eaca31')
    for x,z,h in ((.73,-.46,.62),(1.04,-.62,.52)):
        tube((x,.1,z),(x,.1+h,z),.17,'eaaa31',10,.105)
        tube((x,.1+h,z),(x,.26+h,z),.18,'ffd957',10,.025)
        post(x,.17+h*.4,z,.07,.17,oak)
    fence((-1.16,-.89),(.3,-.89),.04,.31,4)
    fence((-1.17,-.83),(-1.17,.84),.04,.33,4)
    post(.69,.1,.68,1.28,.047)
    tube((.31,1.07,.69),(1.08,1.07,.69),.044,oak)
    tube((.69,.68,.68),(.69,1.18,.68),.22,red,8,.127)
    mound(.69,1.16,.68,.14,.24,.14,[cut,silk],8)
    tube((.69,1.32,.68),(.69,1.52,.68),.32,'e3ad47',10,.04)
def pine(x,y,z,h):
    tube((x,y,z),(x,y+h*.84,z),h*.058,oak,7,h*.023)
    for k in range(4):
        w=h*(.28-.047*k)
        u=x+rand(-.025,.025)*h;v=z+rand(-.025,.025)*h
        mound(u,y+h*(.23+.153*k),v,w,.33*h,w,['193f35','28634a','429157','85ad4a'][k:k+1]+['2a7351','468950','669e48','9cbd50'][k:k+1],11,((0,.67),(.12,1),(.59,.55),(1,.085)),.21)
def broad(x,y,z,h):
    tube((x,y,z),(x,y+h*.69,z),h*.058,oak,7,h*.033)
    for i in range(7):
        t=tau*i/6
        s=h*(.17 if i<6 else 0)
        u=x+s*cos(t);v=z+s*sin(t);a=y+h*(rand(.54,.67) if i<6 else .77)
        tube((x,y+h*.32,z),(u,a,v),.038,oak,5)
        w=h*rand(.15,.21)
        mound(u,a-w*.4,v,w,w*1.27,w,[['22583b','2a7242','5b9c45','82b44b'],['356835','568c35','90b542','b4ca52']][i%2],9,rough=.22)
def wood():
    ground('60803d')
    pine(-.72,.06,.41,2.13);broad(.08,.06,.57,2.47);pine(.81,.04,.21,1.88)
    for x,z in ((-.85,-.5),(.96,-.31)):
        tube((x,.05,z),(x,.4,z),.23,oak,10,.18,cut)
        post(x,.4,z,.012,.105,'b47333')
    for y,z in ((.22,-.95),(.22,-.67),(.46,-.81)):
        tube((-.47,y,z),(.61,y,z+.05),.137,'8b4524',10,.14,cut)
        for x in (-.24,.37):tube((x,y,z+.024),(x+.04,y,z+.024),.147,'d79649',9)
    tube((-.9,.4,-.53),(-.64,1.01,-.55),.03,cut)
    box(-.87,.4,-.5,.34,.18,.12,'63757a')
def ore():
    ground('877563')
    for x,z,w,h in ((-.72,.41,.64,1.27),(-.22,.62,.61,1.9),(.32,.5,.69,1.65),(.92,.32,.47,1.15),(-.87,-.11,.47,.95),(.79,-.25,.46,.82)):
        mound(x,.015,z,w,h,w*.8,['363b44','4b5766','758499','a1acb7'],7,rough=.24)
        for _ in range(3):
            v=x+rand(-.26,.26)
            tube((v,h*.63,z-.08),(v+rand(-.23,.23),h*rand(.83,1.19),z-.34),.125,'5888ac',5,.077,'c4e5ee')
    box(0,.05,-.17,.88,.87,.33,'211e22')
    for s in (-1,1):
        tube((s*.46,.05,-.41),(s*.389,1.03,-.41),.098,oak,7,.09,cut)
        tube((s*.4,.54,-.49),(s*.17,.91,-.49),.047,cut,5)
        tube((s*.19,.17,-.35),(s*.19,.13,-1.27),.031,tin,5)
    for j in range(6):box(0,.09,-.44-j*.15,.62,.044,.071,bark)
    box(0,.92,-.44,1.26,.164,.21,'9e5528')
    for j in range(3):box(0,.95+j*.036,-.56,1.25,.012,.012,cut)
    for x in (-.43,.43):
        post(x,.54,-.61,.22,.086,'ffb32b');post(x,.755,-.61,.054,.103,bark)
    for i in range(12):
        x=r.choice([-1,1])*rand(.65,1.05);z=rand(-.89,-.41)
        mound(x,.06,z,.154,rand(.14,.32),.14,['3d4855','62849c','abcbd1'],6)
    flag(.77,.57,.49,1.42,.84)
def roof(x,y,z,w,d,h):
    # Concave slopes, swept corners, ridged ceramic tiles and gold fascias.
    for sign in (-1,1):
        def pt(i,j):
            u=i/10;t=j/5
            return (x+u*w*(.65+.35*t),y+h*((1-t)**1.66+.38*(abs(u)**5)*t*t),z+sign*t*d)
        for i in range(-10,10):
            for j in range(5):
                a,b,c,e=pt(i,j),pt(i+1,j),pt(i+1,j+1),pt(i,j+1)
                quad(*( (a,e,c,b) if sign>0 else (a,b,c,e) ),['25475a','245465','306779'][i%3])
                if i%2==0:tube(a,e,.025*w,'437b83',5)
            a=V(pt(i,5));b=V(pt(i+1,5))
            tube(a,b,.044*w,'183544',5);tube(a-[0,.06*w,0],b-[0,.06*w,0],.018*w,gold,5)
        for i in (-10,10):
            for j in range(5):
                a=pt(i,j);b=pt(i,j+1)
                tube(a,b,.041*w,'c78332',6)
                tri(a,b,(x+i*w/10,y,z),'20404c')
        for i in (-10,10):
            a=pt(i,5);tube(a,(a[0]*1.06,a[1]+.17*w,a[2]),.054*w,gold,6,.012)
    tube((x-w*.73,y+h,z),(x+w*.73,y+h,z),.066*w,'184453')
    for i in (-1,1):
        a=x+i*w*.72
        tube((a,y+h,z),(a+i*.15*w,y+h+.12*w,z),.064*w,gold,6,.023)
def village():
    mound(0,0,0,3.77,.21,3.01,[earth,clay,'b49163'],14,rough=.053)
    for j in range(3):
        box(0,.12+j*.15,.43,4.9-j*.32,.17,3.52-j*.18,['605750','b5aa8f','d6c29f'][j])
        box(0,.15+j*.13,-1.71+j*.17,1.98,.14,1.07,'c2b99d')
    box(0,.5,.51,3.6,1.61,2.22,'eac687')
    for i in range(-2,3):
        x=i*.94
        for z in (-.88,1.73):
            post(x,.55,z,1.72,.101,'a3321f');post(x,.56,z,.24,.154,'585757')
            for j in (1.78,2.04):post(x,j,z,.105,.13,gold)
    for i in (-1,1):
        box(i*.46,.58,-.643,.89,1.35,.13,'803321')
        box(i*1.39,.84,-.634,.61,.91,.12,'493123')
        for j in range(5):
            box(i*(1.15+j*.12),.83,-.708,.039,.91,.05,cut)
            box(i*.47,.81+j*.21,-.723,.72,.036,.035,cut)
        for j in range(3):box(i*1.39,.94+j*.32,-.72,.66,.041,.04,cut)
        x=i*1.78
        post(x,1.09,-1.26,.91,.026,bark)
        mound(x,1.2,-1.26,.18,.48,.18,[red,'ee4823','fa6a26',red],10)
        for j in (1.18,1.67):post(x,j,-1.26,.07,.123,gold)
    box(0,1.92,-.98,4.5,.21,.21,red)
    roof(0,2.32,.38,2.67,1.86,.92)
    box(0,2.81,.4,2.62,.56,1.57,red)
    box(0,3.11,.4,2.71,.095,1.61,gold)
    roof(0,3.42,.4,1.9,1.21,.83)
    for s in (-1,1):
        fence((s*1.41,-2.04),(s*3,-2.04),.11,.74,4)
        fence((s*3,-2.04),(s*3,1.75),.11,.74,7)
        for j in range(5):
            mound(s*rand(2.31,2.84),.13,rand(-1.81,.23),.29,.42,.3,['34513a','597639','9cab4c'],7)
        flag(s*2.88,.15,-1.68,2.53,1.15)
    pine(-2.71,.15,1.21,3.85);broad(2.89,.14,1.24,2.95)
def rocks(name):
    snow=name=='Peak'
    for j in range(14):
        t=j*2.4;dist=(j/14)**.7
        x=dist*cos(t)*3.73;z=dist*sin(t)*2.8
        w=(1.72-dist*.84)*rand(.88,1.15)
        h=rand(.8,1.16)*(6.6-4.7*dist)
        if name=='Crag':h*=1.08
        paint=['494e54','596469','737d7d','8b9490','9fa099']
        if snow and h>3.3:paint[-2:]=['afc6ca','f1f4e7']
        elif j%3==0:paint[-2:]=['586f48','899c58']
        mound(x,0,z,w,h,w*.81,paint,8,((0,.96),(.25,1),(.56,.79),(.66,.83),(.83,.54),(1,.28)),.19)
        if j>7 and name!='Outcrop':
            pine(x*.95,.03,z-.65,rand(1.64,2.97))
            if j%2:pine(x*.95+.44,.02,z-.81,rand(1.16,1.88))
    for i in range(12):
        t=tau*i/12
        mound(3.41*cos(t),0,2.48*sin(t),.65,rand(.33,1.17),.54,['656855','817e70','aaa38a'],6)
def save(name,w,d,h):
    faces=np.array([f[:3] for f in mesh])
    low=faces.min((0,1));high=faces.max((0,1))
    faces=(faces-[(low[0]+high[0])/2,low[1],(low[2]+high[2])/2])*[w,h,d]/(high-low)
    q=np.rint(faces*3600)
    # Match the extremal rock at the original baked exclusion radius.
    # This preserves the seed, scale and neighbour spacing of all 80 tiles.
    if name in ('Crag','Outcrop'):
        x,z,height={'Crag':(-16138,-1655,30811),'Outcrop':(12284,-1884,11016)}[name]
        row=q.reshape(-1,3)
        extremal=row[np.argmin((row[:,0]-x)**2+(row[:,2]-z)**2)].copy()
        row[np.all(row==extremal,axis=1)] = [x,extremal[1],z]
        row[:,1]=np.rint(row[:,1]*height/row[:,1].max())
    assert abs(q).max()<32768
    points,indices=np.unique(q.astype('<i2').reshape(-1,3),axis=0,return_inverse=True)
    indices=indices.reshape(-1,3)
    a,b,c=points[indices].astype(float).transpose(1,0,2)
    ok=np.linalg.norm(np.cross(b-a,c-a),axis=1)>.1
    records=np.column_stack([indices,[f[3] for f in mesh]])[ok].astype('<u2')
    raw=b'ZWM2'+struct.pack('<HB',3600,len(name))+name.encode()+struct.pack('<HH',len(points),len(records))
    packed=gzip.compress(raw+points.tobytes()+records.tobytes(),mtime=0)
    assert len(records)<15000 and len(packed)<131072
    (stream/f'Model_{name}.bytes').write_bytes(packed)
    print(name,len(records),len(packed))
    return len(records),hashlib.sha256(packed).hexdigest()
if __name__=='__main__':
    path=Path(__file__).with_name('environment-v2.json')
    manifest=json.loads(path.read_text())
    for name,dims in dict(Food=(2.88,2.54,1.74),Ore=(2.91,2.65,2.5),Wood=(2.95,2.45,2.94),
                          Village=(8.18,6.46,5.08),Crag=(8.6,5.12,8.52),Peak=(10.77,7,7.08),
                          Mountain=(8.88,7.24,6.84),Outcrop=(5.82,3.96,3.1)).items():
        mesh.clear();r.seed(278+sum(map(ord,name)))
        if name in ('Food','Ore','Wood','Village'):globals()[name.lower()]()
        else:rocks(name)
        count,digest=save(name,*dims)
        manifest['worldTriangles'][name]=count
        manifest['worldSha256'][name]=digest
    path.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
