"""Generate Wanli Shanhe buildings. Run after the Blender export, or via q_world.py.
Front is -Z. Keep source AABBs for picking, paving, placement and wall joins.
"""
import gzip
import struct
import numpy as np
from q_world import Shape, ROOT, read, write

GOLD, HONEY, RED, CORAL = 'ffc349','e68429','ba4231','f36646'
TEAL, JADE, BLUE, INK = '27758a','40ac86','34639d','283953'
STONE, ROCK, MILK, SAND = 'b4bec1','718196','fff0c2','e6b77c'
WOOD, OAK, DARK, LEAF = '9b5133','d69247','522e30','86b943'
ROSE, PLUM = 'd94d67','74508e'

# The plot and the strategic settlement deliberately use different silhouettes.
PLOTS = ('base','Barracks','Village','Farm','Market','Infirmary','Arsenal',
         'Rampart','Pass','Beacon','Chevaux','Pitfall')
SITES = ('City','Hamlet','Granary','Bazaar','Checkpoint','Stable','Mine','Lumber',
         'Ferry','Harbor','Ruins','Mountain','Bandits','Stronghold','Pirates',
         'Nomads','Refugees','Uprising','Revolt','Remnants')
ALIAS = dict(Hamlet='Village', Granary='Farm', Bazaar='Market', Checkpoint='Pass')


class Kit(Shape):
    def box(self,x,y,z,w,h,d,c):
        self.beam((x,y,z),(w/2,h/2,d/2),c,roundness=.15)

    def ball(self,x,y,z,r,c):
        self.puff((x,y,z),(r,r,r),c)

    def tub(self,x,y,z,r,h,c,top=1):
        self.lathe((x,y,z),(r,h,r),c,[(0,.9),(.09,1),(.91,top),(1,top*.92)],10)

    def roof(self,x,y,z,w,d,h,c):
        # Wide rounded eaves, kicked corners, deep soffit and one gilded ridge.
        for off,scale,col,curve in [
                (-.16,.97,DARK,[(0,.94),(.13,1)]),
                (-.07,1,HONEY,[(0,1),(.13,1)]),
                (.02,1,c,[(0,1),(.14,.98),(.44,.70),(.96,.38),(1,.34)])]:
            self.lathe((x,y+off*h,z),(w*.5*scale,h,d*.5*scale),col,
                       curve,16,.26,upturn=.36)
        self.box(x,y+h,z,w*.58,h*.19,.32,GOLD if c!=GOLD else RED)
        for sign in (-1,1):
            self.ball(x+sign*w*.28,y+h*1.09,z,.14,GOLD)

    def hall(self,x,y,z,w,d,h,c,wall=MILK):
        B=self.box
        B(x,y+h*.5,z,w,h,d,wall)
        B(x,y+.12,z,w+.22,.24,d+.24,WOOD)
        for sign in (-1,1):
            for side in (-1,1):
                B(x+sign*w*.47,y+h*.5,z+side*d*.47,.25,h,.25,RED)
            B(x+sign*w*.32,y+h*.56,z-d*.51,w*.16,h*.36,.13,DARK)
            B(x+sign*w*.32,y+h*.56,z-d*.51-.06,w*.115,h*.26,.1,GOLD)
            B(x+sign*w*.51,y+h*.57,z,.13,h*.38,d*.48,WOOD)
        B(x,y+h*.4,z-d*.51,w*.31,h*.8,.24,DARK)
        B(x,y+h*.37,z-d*.51-.1,w*.23,h*.71,.13,RED)
        B(x,y+.08,z-d*.56,w*.45,.16,.59,STONE)
        self.roof(x,y+h,z,w*1.34,d*1.38,w*.31,c)

    def flag(self,x,y,z,h,c):
        self.tub(x,y,z,.09,h,WOOD)
        self.ball(x,y+h,z,.16,GOLD)
        self.box(x+.55,y+h-.58,z,1.1,.92,.12,c)
        self.box(x+.52,y+h-.58,z-.07,.32,.36,.09,MILK)

    def pine(self,x,y,z,h):
        self.tub(x,y,z,.15,h*.56,WOOD)
        for i,col in enumerate(('378568',LEAF)):
            self.tub(x,y+h*(.23+.28*i),z,h*(.32-.07*i),h*.49,col,.24)

    def drum(self,x,y,z,r,c):
        self.lathe((x,y,z),(r,r,.19),c,[(-1,.88),(-.72,1),(.72,1),(1,.88)],12,axis=2)

    def spikes(self,x,z,n,h):
        for i in range(n):
            a=x+i*.46
            self.tub(a,0,z,.24,h,WOOD)
            self.tub(a,h,z,.24,.48,SAND,.08)
        self.box(x+.23*(n-1),h*.55,z-.2,n*.46,.21,.2,DARK)

    def tent(self,x,z,r,c):
        self.lathe((x,0,z),(r,r,r*.84),c,[(0,.99),(.16,1),(.94,.32),(1,.12)],12,.65)
        self.lathe((x,0,z),(r,r,r*.84),DARK,[(.08,1.02),(.2,1)],12,.65)
        self.box(x,r*.28,z-r*.695,r*.57,r*.56,r*.36,DARK)
        self.ball(x,r,z,.17,GOLD)

    def wheel(self,x,y,z,r):
        self.drum(x,y,z,r,DARK)
        self.drum(x,y,z-.09,r*.84,OAK)
        for a,b in ((1,0),(0,1),(.71,.71),(.71,-.71)):
            self.link((x-a*r*.76,y-b*r*.76,z-.31),(x+a*r*.76,y+b*r*.76,z-.31),.075,WOOD)
        self.ball(x,y,z-.35,.16,GOLD)

    def wall(self,x,y,z,w,h,d):
        self.box(x,y+h/2,z,w,h,d,ROCK)
        self.box(x,y+h-.14,z,w,.32,d+.1,STONE)
        n=max(2,round(w/1.24))
        for i in range(n):
            self.box(x+w*((i+.5)/n-.5),y+h+.2,z,w*.63/n,.53,d,STONE)
        for i in range(n-1):
            self.box(x+w*((i+1)/n-.5),y+h*.45,z-d*.5,.55,.32,.09,STONE)


def build(k):
    m=Kit()
    B,T,H,F=m.box,m.tub,m.hall,m.flag
    if k in ('base','baseFar','City','Stronghold'):
        royal=k.startswith('base')
        fort=k=='Stronghold'
        c=GOLD if royal else PLUM if fort else TEAL
        B(0,.21,0,8,.42,6.6,ROCK)
        H(0,.4,.69,4.35,3.25,2.24,c,RED if royal else SAND)
        H(0,3.38,.69,2.88,2.28,1.25,c)
        for s in (-1,1):
            m.wall(2.52*s,.34,-2.32,2.92,1.37,1.08)
            B(3.45*s,1,0,1,1.62,5.5,STONE)
            if k!='baseFar':
                H(s*3.25,1.65,-1.98,1.45,1.43,1.15,c)
                F(s*3.42,1.77,1.84,2.13,RED if not fort else PLUM)
        B(0,1.19,-2.42,2.64,1.92,1.25,RED)
        B(0,.99,-3.05,1.42,1.65,.17,DARK)
        m.roof(0,2.11,-2.39,3.39,2.1,.84,c)
        for i in range(3):
            B(0,.1+i*.13,-3.84+i*.29,2.02,.2+i*.13,.51,STONE)
        if k=='base':
            for i in range(-4,5):
                m.link((i*.162,4.67,.18),(i*.37,4.02,-.82),.058,HONEY)
            for s in (-1,1):
                m.ball(s*.98,1.67,-3.18,.22,CORAL)
        if fort:
            m.spikes(-3.6,-3.24,5,1.05)
            m.spikes(1.76,-3.24,5,1.05)
    elif k in ('Village','Infirmary','Barracks','Arsenal','Stable','Lumber','Beacon'):
        c=dict(Village=BLUE,Infirmary=JADE,Barracks=RED,Arsenal=INK,
               Stable=HONEY,Lumber=LEAF,Beacon=TEAL)[k]
        if k=='Beacon':
            B(0,.35,0,3.66,.7,3.24,ROCK)
            for x in (-1.19,1.19):
                for z in (-1,1):
                    B(x,2,z,.39,3.26,.39,WOOD)
                m.link((x,.58,-1),(x,3.42,1),.14,OAK)
                m.link((x,.58,1),(x,3.42,-1),.14,OAK)
                m.link((x,.58,-1),(-x,3.42,-1),.14,OAK)
            B(0,3.54,0,3.99,.4,3.55,RED)
            H(0,3.72,0,3.1,2.66,1.86,c,WOOD)
            F(-.55,6.45,0,1.46,RED)
            for x in (-.8,0,.8):
                B(x,4.74,-1.46,.36,.88,.13,INK)
        else:
            H(0,0,.28,4.32,3.25,2.59,c)
        if k=='Village':
            m.pine(-2.64,0,-.7,2.49)
            T(2.22,0,-1.64,.48,.72,OAK)
            m.ball(2.22,.82,-1.64,.53,LEAF)
        if k=='Infirmary':
            m.drum(0,2.84,-1.98,.79,MILK)
            for w,h in ((1.08,.34),(.34,1.08)):
                B(0,2.84,-2.18,w,h,.12,RED)
            for x in (-1.72,1.72):
                T(x,0,-1.83,.49,.89,JADE,.78)
                T(x,.88,-1.83,.39,.18,OAK)
        if k=='Barracks':
            for s in (-1,1):
                F(s*2.64,0,.44,4.26,RED)
                m.ball(s*.77,3.89,-1.94,.37,HONEY)
            m.drum(0,3.19,-1.88,1.11,GOLD)
            for s in (-1,1):
                m.ball(s*.36,3.18,-2.09,.135,INK)
                m.ball(s*.24,2.83,-2.08,.29,MILK)
                m.link((s*.67,3.65,-2.09),(s*.28,3.47,-2.09),.092,DARK)
            m.ball(0,2.96,-2.36,.135,DARK)
            B(0,3.86,-2.09,.19,.55,.12,DARK)
        if k=='Arsenal':
            B(1.49,2.51,.59,.96,4.96,.96,ROCK)
            B(1.49,4.89,.59,1.24,.48,1.24,STONE)
            m.wheel(-1.45,1.12,-1.79,1.1)
            B(1.55,.65,-1.78,1.34,1.3,1.05,INK)
            B(1.55,.63,-2.33,.91,.7,.14,CORAL)
            m.ball(1.55,.54,-2.42,.26,GOLD)
        if k=='Lumber':
            for x,y in ((-1.99,.49),(-.92,.49),(-1.45,1.34)):
                m.lathe((x,y,-1.96),(.52,.52,1.14),WOOD,[(-1,1),(1,1)],10,axis=2)
                m.drum(x,y,-2.96,.4,SAND)
            m.pine(2.47,0,-1.47,3.26)
        if k=='Stable':
            for x in (-1.48,1.48):
                m.puff((x,1.39,-1.78),(.53,.78,.48),OAK)
                m.puff((x,1.13,-2.16),(.46,.32,.4),SAND)
                for s in (-1,1):
                    T(x+s*.28,1.93,-1.76,.16,.54,WOOD,.36)
                    m.ball(x+s*.22,1.63,-2.18,.085,INK)
            B(0,.52,-2.29,5.45,.26,.27,WOOD)
    elif k in ('Rampart','Pass','Checkpoint'):
        if k=='Rampart':
            m.wall(0,0,0,6,3.5,2)
            B(0,.29,0,6,.58,2.21,STONE)
            B(0,2.92,0,6,.18,2.16,INK)
        else:
            for s in (-1,1):
                m.wall(s*2.68,0,0,3.08,2.54,2.48)
                if k=='Checkpoint':
                    m.pine(s*3.88,0,.56,4.07)
                    F(s*2.76,2.62,0,1.65,PLUM)
            B(0,2.51,0,3.38,.58,2.57,RED)
            for x in (-1.29,1.29):
                B(x,1.15,-1.23,.36,2.3,.38,RED)
                m.ball(x,2.36,-1.55,.29,GOLD)
            H(0,2.76,0,3.62,2.37,1.23,RED if k=='Pass' else TEAL)
    elif k=='Chevaux':
        for x in (-2.37,-.79,.79,2.37):
            for s in (-1,1):
                m.link((x-s*.34,0,s*1.14),(x+s*.34,2.56,-s*1.14),.25,WOOD)
                m.link((x+s*.32,2.45,-s*1.05),(x+s*.42,2.81,-s*1.38),.22,SAND)
        m.link((-3,1.32,0),(3,1.32,0),.27,OAK)
    elif k=='Pitfall':
        B(0,.09,0,5.6,.18,4.25,DARK)
        for i in range(5):
            for j in range(3):
                T((i-2)*.99,.12,(j-1)*1.18,.32,1.43 if j==1 else 1.1,SAND,.05)
        for s in (-1,1):
            B(0,.28,s*2.02,5.75,.55,.43,OAK)
            B(s*2.7,.28,0,.42,.55,4.17,OAK)
    elif k in ('Farm','Granary'):
        B(0,.17,0,6.5,.34,4.84,WOOD)
        for j in range(3):
            B(0,.36,(j-1)*1.56,6.16,.23,1.36,LEAF)
            for i in range(6):
                if j==2 and i<4: continue
                x=(i-2.5)*.97
                z=(j-1)*1.56
                h=1.08+.18*(i%2)
                T(x,.44,z,.38,.68,HONEY,.65)
                for sign in (-1,1):
                    m.link((x,.83,z),(x+sign*.26,h+.17,z),.135,GOLD)
                    m.link((x,.51,z-.15),(x+sign*.38,.86,z-.16),.11,LEAF)
                m.puff((x,h+.17,z),(.16,.35,.17),'ffdd68',6)
        if k=='Farm':
            H(-1.13,.3,1.52,2.41,1.53,1.35,TEAL)
        else:
            T(-1.13,.3,1.52,1.38,1.77,SAND)
            T(-1.13,1.99,1.52,1.8,.96,HONEY,.16)
            B(-1.13,1.35,.15,.67,.74,.2,WOOD)
    elif k in ('Market','Bazaar'):
        for x in (-2.49,2.49):
            for z in (-1.57,1.57):
                T(x,0,z,.16,2.73,WOOD)
        for i in range(7):
            col=MILK if i%2 else (CORAL if k=='Market' else PLUM)
            x=(i-3)*.88
            for s in (-1,1):
                a=len(m.p)
                B(x,2.76,s*1.02,.94,.36,2.2,col)
                for p in m.p[a:]: p[1]+=.37*(1.02-abs(p[2]))
            B(x,2.15,-2.02,.91,.67,.32,col)
        B(0,.53,-1.54,5.6,1.06,1.19,OAK)
        for i in range(6):
            m.ball((i-2.5)*.87,1.12,-1.82,.39,[LEAF,GOLD,CORAL][i//2])
        if k=='Bazaar': F(-2.69,2,.18,2.27,PLUM)
        else: m.drum(0,2.91,-2.04,.53,GOLD)
    elif k=='Hamlet':
        for x,z,c in [(-1.57,1,TEAL),(1.57,1,CORAL),(0,-1.45,HONEY)]:
            H(x,0,z,2.18,1.93,1.53,c)
        m.pine(-2.36,0,-1.27,2.73)
    elif k in ('Ferry','Harbor','Pirates'):
        for i in range(7):
            B(0,.27,(i-3)*.78,6.9,.48,.77,OAK)
        for x in (-3.16,3.16):
            for z in (-2.47,2.47): T(x,0,z,.24,1.16,WOOD)
        H(-1.52,.45,1.02,2.27,2,1.75,TEAL if k!='Pirates' else INK)
        B(.66,.76,-1.51,4.38,.61,1.31,WOOD)
        for s in (-1,1):
            B(.66+s*1.99,1.12,-1.51,.57,.59,1.32,RED)
        T(.64,.9,-1.54,.1,3.61,WOOD)
        for i in range(3):
            B(1.46,1.94+i*.82,-1.58,2.23-i*.31,.83,.39,
              {'Ferry':MILK,'Harbor':CORAL,'Pirates':INK}[k])
        if k=='Pirates':
            m.drum(1.47,2.8,-1.78,.52,MILK)
            for x in (1.26,1.68): m.ball(x,2.82,-1.96,.136,DARK)
        if k=='Harbor':
            T(-2.69,.46,-.64,.65,3.86,STONE,.75)
            T(-2.69,4.32,-.64,.57,.72,GOLD)
            m.roof(-2.69,5.04,-.64,1.78,1.78,.59,RED)
    elif k in ('Mine','Mountain','Ruins'):
        for x,z,h in [(-2,.6,2.84),(.25,1.24,4.67),(2.05,.16,2.41)]:
            if k=='Ruins':
                m.wall(x,0,z,1.65,h*.64,1.5)
            else:
                T(x,0,z,1.81,h,ROCK,.39)
                T(x,h*.85,z,.92,h*.21,LEAF if k=='Mountain' else STONE,.61)
        if k=='Mine':
            B(0,1,-1.14,2.57,2,.42,INK)
            for s in (-1,1):
                B(s*1.32,1.21,-1.46,.42,2.42,.48,WOOD)
                B(s*.66,.09,-2.52,.19,.18,2.36,ROCK)
            B(0,2.33,-1.46,3.5,.48,.55,OAK)
            B(0,.69,-2.62,1.76,.82,1.03,WOOD)
            for x in (-.5,.11,.58): m.ball(x,1.11,-2.61,.39,GOLD)
        elif k=='Mountain':
            H(0,.08,-1.13,2.85,2.26,1.87,RED)
            m.pine(-2.61,0,-1.36,2.53)
        else:
            for i in range(5):
                B(i-2,.3,-1.36+.37*(i%2),.94,.6,.83,STONE)
            m.pine(2.36,0,-1.64,1.91)
    elif k in ('Bandits','Nomads','Refugees','Uprising','Revolt','Remnants'):
        c=dict(Bandits=INK,Nomads=MILK,Refugees=SAND,Uprising=HONEY,
               Revolt=RED,Remnants=BLUE)[k]
        if k=='Nomads':
            T(0,0,0,2.58,1.74,MILK)
            T(0,1.48,0,2.68,.31,TEAL)
            T(0,1.77,0,2.63,1.32,MILK,.34)
            T(0,3,0,.91,.24,CORAL)
            B(0,.92,-2.48,1.28,1.84,.34,RED)
            m.wheel(2.4,.8,-1.7,.78)
        else:
            m.tent(-.95,.41,2.16,c)
            m.tent(1.79,.6,1.53,SAND if k!='Revolt' else RED)
            if k=='Refugees':
                B(.82,.74,-1.53,2.12,.97,1.24,OAK)
                m.wheel(.82,.68,-2.12,.66)
            else:
                F(-1.04,1.82,.41,2.04,c if k!='Bandits' else RED)
                if k in ('Revolt','Bandits'):
                    for x in (-3,1.17): m.spikes(x,-1.75,5,1.16 if k=='Revolt' else .69)
                if k=='Remnants':
                    m.wall(1.25,0,-1.54,3.05,1.13,1.13)
                    m.wheel(-2.27,.82,-1.21,.82)
                if k=='Uprising':
                    for x in (-2.69,2.25): F(x,0,-1.24,3.29,GOLD)
            if k in ('Bandits','Uprising','Revolt'):
                T(0,0,-2.12,.55,.39,ROCK)
                T(0,.35,-2.12,.39,.86,CORAL,.06)
                T(0,.36,-2.34,.26,.58,GOLD,.08)
    else:
        raise KeyError(k)
    return m


def bounds():
    sizes={}
    for key,v,_ in read('Village'):
        if key in ('Village','baseFar'):
            sizes[key]=(v['p'].min(0),v['p'].max(0))
    if 'baseFar' not in sizes:
        _,v,_=next(read('base'))
        sizes['baseFar']=(v['p'].min(0),v['p'].max(0))
    sizes['base']=sizes['baseFar']
    for key in PLOTS+SITES:
        if key in sizes: continue
        if key in ALIAS:
            sizes[key]=sizes[ALIAS[key]]
            continue
        with gzip.open(ROOT/f'Model_{key}.bytes','rb') as f:
            magic,unit,n=struct.unpack('<4sHB',f.read(7))
            assert magic==b'ZWM2' and f.read(n).decode()==key
            count,_=struct.unpack('<HH',f.read(4))
            p=np.frombuffer(f.read(count*6),'<i2').reshape(-1,3)/unit
            sizes[key]=(p.min(0),p.max(0))
    return sizes


def bake_all():
    models={}
    for k,(lo,hi) in bounds().items():
        v,f=build(k).bake(lo,hi)
        assert np.isfinite(v['n']).all() and f.max()<len(v)
        assert np.allclose(v['p'].min(0),lo,atol=1e-5)
        assert np.allclose(v['p'].max(0),hi,atol=1e-5)
        models[k]=(v,f)
    write('base',{'base':models.pop('base')})
    write('Village',models)


if __name__=='__main__':
    bake_all()
