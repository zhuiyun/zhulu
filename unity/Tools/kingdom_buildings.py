"""Produce the kingdom's player-built models in the same mesh format as atlas_landmarks."""
from atlas_landmarks import (stream, save, mesh, box, tube, quad, roof as tiled_roof, post, r,
                             tau, sin, cos, pi, tri, V, np)
import hashlib

gold='ffc143'
bronze='b4641b'
red='cf2722'
deep='791725'
dark='282338'
blue='243955'
wood='763b23'
plank='b06633'
slate='505267'
ivory='ffedb0'

def orb(x,y,z,w,h,d,c,n=10):
    for j in range(4):
        def point(i,k):
            a=i*tau/n
            b=(k-2)*pi/4
            return (x+w*cos(b)*cos(a), y+h*sin(b), z-d*cos(b)*sin(a))
        for i in range(n):
            quad(point(i,j),point(i+1,j),point(i+1,j+1),point(i,j+1),c)

def coin(x,y,z,r,c):
    tube((x,y,z+.12),(x,y,z),r,c,12)

def double(a,b,c,d,color):
    quad(a,b,c,d,color)
    quad(d,c,b,a,color)

def banner(x,y,z,sign):
    post(x,y,z,2.53,.052,wood)
    tube((x,y+2.43,z),(x,y+2.95,z),.135,gold,6,.007)
    def at(i,j):
        return (x+sign*i*.21,y+2.4-.86*j+.11*sin(i*1.3),z+.16*sin(i))
    for i in range(6):
        for a,b,c in [(0,.1,gold),(.1,.88,red if i%3 else 'ed3b24'),(.88,1,gold)]:
            double(at(i,a),at(i,b),at(i+1,b),at(i+1,a),c)
    for k in (0,.52):
        double(at(6,k),at(6,k+.41),at(9,k+.25),at(8,k+.11),red)

def stairs(z,w=2.45):
    for i in range(5):
        box(0,0,z+i*.28,w+.15,.14*(i+1),.31,'94847c')
        box(0,.14*(i+1),z+i*.28,w*.62,.026,.32,red)
        for s in [-1,1]:
            box(s*w*.295,.14*(i+1)+.026,z+i*.28,.047,.015,.32,gold)

def lion():
    # Raised tiger mask over the lintel. Face points south and tilts toward the player.
    start=len(mesh)
    for sign in [-1,1]:
        orb(sign*.79,.58,0,.32,.33,.21,gold)
        orb(sign*.79,.58,-.15,.21,.21,.11,deep)
    orb(0,0,0,1.04,.88,.57,'d77c13',16)
    orb(0,0,-.08,.93,.8,.59,gold,16)
    for s in [-1,1]:
        orb(.42*s,-.06,-.60,.31,.16,.1,dark)
        orb(.39*s,-.055,-.68,.145,.105,.08,ivory)
        orb(.38*s,-.04,-.75,.05,.085,.035,dark)
        tube((s*.09,.04,-.69),(s*.78,.37,-.48),.115,dark,7,.04)
        for y in (.01,-.21,-.43):
            tube((s*.97,y+.15,-.25),(s*.6,y,-.55),.10,wood,6,.015)
        orb(.26*s,-.37,-.57,.36,.25,.21,ivory)
        tube((.47*s,-.46,-.68),(.40*s,-.89,-.74),.102,ivory,7,.015)
    orb(0,-.29,-.81,.21,.13,.11,dark)
    tube((0,.19,-.69),(0,.72,-.36),.04,wood,6,.043)
    for i in range(3):
        y=.25+i*.16; z=-.67+.118*i
        tube((-.24,y,z),(.24,y,z),.044,wood,6)
    def lift(p):
        x,y,z=p
        return (1.08*x,3.31+.76*y-.65*z,-1.68+.65*y+.76*z)
    for i in range(start,len(mesh)):
        a,b,c,t=mesh[i];mesh[i]=(lift(a),lift(b),lift(c),t)

def brick(x,y,z,w,h,d,rows,cols):
    box(x,y,z,w,h,d,slate)
    for j in range(rows):
        for i in range(cols):
            box(x+(i-(cols-1)/2)*w/cols,y+j*h/rows,z-d/2,w/cols*.95,.9*h/rows,.067,
                r.choice(['6d747d','84858a','6b6875','898482']))

def drum(x,z):
    for s in [-1,1]:
        tube((x+s*.43,.3,z),(x-s*.43,1.22,z),.07,wood)
    tube((x,1.14,z+.27),(x,1.47,z-.19),.5,red,14)
    tube((x,1.46,z-.17),(x,1.5,z-.23),.52,gold,14)
    tube((x,1.5,z-.23),(x,1.53,z-.27),.43,ivory,14)
    tube((x,1.53,z-.27),(x,1.55,z-.3),.22,red,12)

def roof(*args):
    # Keep ridge silhouettes but omit hidden end caps on contiguous tile ribs.
    start=len(mesh)
    tiled_roof(*args)
    mesh[start:]=[f for f in mesh[start:] if not (
        f[3] in rib_colors and abs(np.cross(V(f[1])-f[0],V(f[2])-f[0])).sum()<.002)]
from atlas_landmarks import swatch
rib_colors=set(map(swatch,('437b83','183544','efaf3a','c78332')))

def barracks():
    box(0,0,0,7.35,.25,5.94,slate)
    box(0,.25,0,7.18,.11,5.77,'ae9174')
    box(0,.36,.90,5.4,2.3,3.3,deep)
    stairs(-3.12)
    box(0,.65,-.82,2.4,1.9,.32,dark)
    for s in [-1,1]:
        x=2.74*s
        brick(x,.32,-.26,1.68,1.66,2.93,4,4)
        box(x,1.97,-.26,1.96,.22,3.15,dark)
        box(x,2.18,-.26,1.94,.09,3.11,gold)
        box(x,2.27,-.26,1.56,.89,2.76,deep)
        for i in [-1,0,1]:
            post(x+i*.67,2.23,-1.61,1.06,.085,red)
            box(x+i*.48,2.48,-1.65,.25,.45,.06,dark)
        roof(x,3.22,-.24,1.19,1.68,.86)
        banner(x,3.53,-.19,s)
        banner(s*1.7,3.38,1.54,s)
        for i in range(6):
            dx=s*(.125+i*.222)
            box(dx,.72,-1.06,.21,1.77,.25,red if i%2 else 'ac2619')
            for y in [1.01,1.59,2.14]:
                coin(dx,y,-1.24,.05,gold)
        coin(.27*s,1.53,-1.33,.16,bronze)
        for i in range(2):
            a=s*(1.37+i*.41)
            post(a,.38,-1.12,2.48,.185,red if i==0 else deep)
            for h in [.43,.67,2.37,2.61]:post(a,h,-1.12,.115,.204,gold)
        drum(s*2.16,-2.27)
        for i in range(3):
            a=s*(2.82+i*.36)
            z=-2.52+.05*i;h=1.69+i*.27
            tube((a,.31,z),(a+s*.16,h,z),.054,wood)
            post(a+s*.16,h-.1,z,.23,.118,red)
            tube((a+s*.16,h+.1,z),(a+s*.2,h+.7,z),.126,ivory,5,.002)
        box(s*3.19,.75,-2.57,1.14,.18,.15,bronze)
        for j in range(5):
            box(s*3.23,.25,1.88+j*.26,.3,1.27,.24,wood)
    for h,w,c in [(2.48,4.4,blue),(2.66,4.58,gold),(2.78,4.67,deep)]:
        box(0,h,-.34,w,.19,2.54,c)
    box(0,2.89,.51,3.65,1.61,2.92,red)
    roof(0,4.19,.57,2.41,2,1.21)
    for h in [3.05,3.89]:box(0,h,-1.03,3.78,.11,.21,gold)
    for s in [-1,1]:
        for i in range(3):
            box(s*(1.22+i*.21),3.19,-1.04,.145,.64,.13,dark)
    lion()

def rampart():
    brick(0,0,0,6,2.45,1.72,5,8)
    box(0,2.45,0,6,.19,1.89,'b0abb1')
    for i in range(6):
        for s in [-1,1]:
            box(i-2.5,2.62,s*.68,.64,.55,.48,'807884')
            box(i-2.5,3.14,s*.68,.68,.09,.51,'b3aba2')
    banner(2.42,2.6,0,-1)

def stakes():
    for x in [-2.4,-1.2,0,1.2,2.4]:
        for s in [-1,1]:
            tube((x,0,s*.86),(x,2.22,-s*.92),.173,wood,8)
            tube((x,2.22,-s*.92),(x,2.88,-s*1.42),.175,'edbe76',8,.001)
        coin(x,1.1,-.41,.19,gold)
    tube((-2.95,1.1,0),(2.95,1.1,0),.28,plank,10)

def pit():
    box(0,0,0,6,.18,4.3,'462920')
    for i in range(6):
        for j in range(4):
            x=i-2.5;z=j-1.5
            tube((x,.18,z),(x+.21,1.52,z-.12),.24,wood,7,.09)
            tube((x+.21,1.52,z-.12),(x+.28,1.86,z-.16),.105,ivory,7,.004)
    for s in [-1,1]:
        box(0,.06,s*2.12,6.31,1.05,.51,'8d5931')
        box(s*2.95,.06,0,.5,1,4.2,'a36c3a')
        for i in range(15):orb((i-7)*.41,1.04,s*2.12,.38,.22,.35,r.choice(['768434','a9af40','57652e']),6)


def hall(clinic):
    brick(0,0,.12,6.1,.7,4.54,2,8)
    box(0,.7,.53,5.6,2.09,3.52,'ffe1a6' if clinic else wood)
    for x in [-2.7,-1,1,2.7]:
        post(x,.68,-1.81,2.05,.142,red if clinic else wood)
        post(x,.64,-1.81,.24,.187,gold)
    for s in [-1,1]:
        box(s*1.87,1.08,-1.26,1.34,1.11,.1,blue)
        for i in range(5):box(s*1.87+(i-2)*.26,1.08,-1.34,.06,1.1,.08,bronze)
    box(0,.66,-1.4,1.71,1.98,.4,dark)
    stairs(-2.88,1.84)
    box(0,2.52,.02,6.34,.22,4.3,deep)
    roof(0,2.76,.02,3.57,2.44,1.27)
    if clinic:
        for s in [-1,1]:
            orb(s*2.82,2.01,-2.18,.4,.56,.41,red)
            post(s*2.82,1.38,-2.18,.17,.24,gold)
            for i in range(5):
                orb(s*(1.31+i*.51),.66,-2.17,.42,.52,.4,'6a993c',7)
        orb(0,3.4,-1.81,1.15,1.1,.72,ivory,16)
        box(0,2.75,-2.47,.46,1.42,.13,'278857')
        box(0,3.21,-2.46,1.41,.47,.14,'278857')
        for y,rad in [(4.47,.45),(5.04,.32)]:
            orb(0,y,0,rad,rad,rad,gold)
        post(0,5.31,0,.24,.12,bronze)
    else:
        brick(2.03,2.85,.96,.94,2.37,1,5,2)
        box(2.03,5.13,.96,1.2,.34,1.19,slate)
        box(2.03,5.47,.96,.76,.04,.75,dark)
        for x,y,z,rad in [(-2,1.45,-2.23,1.24),(1.87,1.21,-2.21,.87)]:
            coin(x,y,z,rad,dark)
            coin(x,y,z-.11,rad*.9,bronze)
            coin(x,y,z-.23,rad*.78,blue)
            for i in range(12):
                a=tau*i/12
                def pt(d,b):return (x+rad*d*cos(b),y+rad*d*sin(b),z-.27)
                tube(pt(.21,a),pt(.95,a),.065,gold,6)
                double(pt(.84,a-.12),pt(1.1,a-.12),pt(1.1,a+.12),pt(.84,a+.12),gold)
            coin(x,y,z-.36,rad*.32,gold)
        for s in [-1,1]:
            tube((1.14*s,2.79,-2.11),(-1.13*s,4.6,-2.09),.104,plank)
            tube((-1.39*s,4.15,-2.08),(-.72*s,4.95,-2.08),.273,slate,6)
        coin(0,3.7,-2.31,.31,gold)

models={'Barracks':(barracks,9,6.7,6.25),'Rampart':(rampart,6,2.2,4.9),
        'Chevaux':(stakes,6,2.91,2.97),'Pitfall':(pit,6,4.62,1.9),
        'Infirmary':(lambda:hall(True),7.15,5.43,5.5),
        'Arsenal':(lambda:hall(False),7.15,5.43,5.5)}

if __name__=='__main__':
    for name,(fn,w,d,h) in models.items():
        r.seed(2031)
        mesh.clear()
        fn()
        save(name,w,d,h)
        meta=stream/f'Model_{name}.bytes.meta'
        if not meta.exists():
            guid=hashlib.sha256(('zhulu/kingdom/'+name).encode()).hexdigest()[:32]
            meta.write_text('fileFormatVersion: 2\nguid: '+guid+'\nTextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
