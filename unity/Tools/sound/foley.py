"""Zhulu original procedural foley. Python 3.10+, numpy/scipy and ffmpeg/libvorbis.
Run python foley.py [--out DIR] [--wav DIR] [--only grass,dirt].
Original Sound instrument takes and procedural layers. Seeds are per take, so filtering or adding variants is safe.
"""
import argparse,subprocess,hashlib,math
from pathlib import Path
from functools import lru_cache
import numpy as np
from scipy.signal import butter,sosfilt
from scipy.io.wavfile import read,write
from catalog import ITEMS,LOOPS

SR=24000
TAU=2*np.pi
def samples(t):return max(1,round(t*SR))
def time(t):return np.arange(samples(t))/SR
def osc(f):return np.sin(TAU/SR*np.cumsum(f))
def jitter(x=.07):return R(1-x,1+x)
@lru_cache(maxsize=128)
def band(lo,hi):
    return butter(2,[max(30,lo),min(10600,hi)],btype='bandpass',fs=SR,output='sos')
def noise(t,lo,hi):
    x=sosfilt(band(lo,hi),rng.standard_normal(samples(t)))
    return x/max(1e-6,x.std())
def env(t,attack,decay):
    return (1-np.exp(-t/attack))*np.exp(-t/decay)
def spread(t,rate):
    n=max(3,int(t*rate)+2)
    return np.interp(time(t),np.linspace(0,t,n),rng.uniform(.13,1,n))
def mix(s,x):
    a=round(s*SR); b=min(len(Y),a+len(x))
    if b>max(0,a):Y[max(0,a):b]+=x[max(0,-a):b-a]
def tap(s,d,g,lo,hi,attack=.001):
    t=time(d)
    mix(s,noise(d,lo,hi)*env(t,attack,d*.195)*g)
def sweep(s,d,g,lo,hi,r=1):
    t=time(d); e=np.sin(t*np.pi/d).clip(0)**1.6
    mix(s,g*(noise(d,lo,hi)*(1-t/d)+noise(d,lo*r,hi*r)*t/d)*e)
def drone(s,d,g,lo,hi,rate=.8):
    mix(s,noise(d,lo,hi)*g*spread(d,rate))
def note(s,d,g,f,z=1.0,attack=.002):
    t=time(d); a=env(t,attack,d*.23)
    mix(s,g*osc(f*(1+(z-1)*t/d))*a)
def knock(s,g,f,kind='wood',d=.28):
    # Measured-like mode families, scaled and detuned separately per strike.
    scale,ratios,edges={
       'wood':(.65,(1,2.68,4.87,7.15),(400,2900)),
       'hide':(1,(1,1.59,2.18,2.7),(90,1200)),
       'brass':(1.35,(1,2.12,2.91,4.19,5.42),(1800,9100)),
       'rock':(.52,(1,1.46,2.41,3.01),(390,6100)),
       'porcelain':(1.25,(1,1.68,3.4,4.01),(1240,7900))
    }[kind]
    f*=jitter()
    for i,h in enumerate(ratios):
        freq=f*h*jitter(.013)
        if freq>10200:continue
        note(s,d*scale*jitter(.09)/(1+i*.19),g/(1+.61*i),freq,.96 if kind=='hide' else .999,.0006)
    tap(s,.058,g*.36,*edges)
    tap(s,.088,g*.17,86,630)
def grit(s,d,g,n,lo=1400,hi=7500):
    for u in rng.uniform(0,d,n):
        tap(s+u,R(.006,.049),g*R(.12,1)*(1-.52*u/d),lo,hi,.0004)
def bell(s,g,f,d=.8):
    knock(s,g,f,'brass',d)
    note(s,d*.91,g*.2,f*1.006)
def squeak(s,d,g,f,z):
    t=time(d)
    freq=f*(1+(z-1)*t/d)*(1+.036*np.sin(111*t)+.004*noise(d,100,1400))
    mix(s,g*np.sin(t/d*np.pi).clip(0)**1.7*(osc(freq)+.33*osc(freq*2.004)+.17*osc(freq*3.2)))
def smash(s,g,k):
    if k in ('clothhit','groundhit'):
        tap(s,.34,g,65,350);tap(s,.15,g*.55,180,1900)
        if k=='clothhit':sweep(s,.19,g*.19,960,3460,.4)
        else:grit(s,.23,.39*g,27,400,5300)
    elif k=='waterhit':
        tap(s,.63,g,180,1200);tap(s+.02,.41,g*.63,900,8000)
        for _ in range(19): note(s+R(.02,.35),.082,g*R(.1,.38),R(550,2600),2)
    elif k=='metalhit':
        knock(s,g,820,'brass',.6);knock(s+.014,g*.61,430,'brass',.32)
        tap(s,.25,g*.62,260,1600)
    elif k=='shieldhit':
        knock(s,g,159,'hide',.45);knock(s+.009,.57*g,370,'wood',.32)
        knock(s+.015,g*.35,1450,'brass',.18)
    elif k=='woodhit':
        knock(s,g,227);tap(s,.24,.55*g,83,550)
        grit(s+.008,.12,.46*g,17,900,3600)
    elif k=='stonehit':
        knock(s,g,595,'rock');tap(s,.32,g*.62,85,1070)
        for _ in range(9):knock(s+R(.014,.28),g*R(.03,.21),R(710,1460),'rock',.16)
def foot(s,g,k):
    # Two separate loads, heel first and a shorter toe contact/release.
    m={'grass':(660,5300,31),'leaves':(1700,8300,49),'gravel':(850,4900,22),
       'stone':(500,2700,3),'wood':(400,2400,3),'mud':(440,3900,11),
       'dirt':(560,3100,13),'ice':(1300,6800,40)}
    lo,hi,n=m[k]
    toe=R(.057,.113)
    for a,v in [(s,g),(s+toe,g*R(.44,.86))]:
        tap(a,.19,.75*v,64,239,.004)
        note(a,.15,.51*v,132*jitter(.13),.46)
        tap(a,.117,.25*v,lo,hi)
        if k=='stone':knock(a,v*.36,560,'rock',.13)
        elif k=='wood':knock(a,v*.61,208,'wood',.23)
        elif k=='gravel':
            for _ in range(6):knock(a+R(0,.08),v*R(.05,.21),R(500,1450),'rock',.071)
        elif k=='mud':
            for _ in range(4):note(a+R(0,.09),.061,.18*v,R(200,700),2.8)
        elif k=='ice':squeak(a,.095,.16*v,R(390,550),1.34)
    grit(s-.018,.19,.35*g,n,lo,hi)
    sweep(s-.026,.081+toe,g*(.07 if n<10 else .18),lo,hi,.67)
    if k=='mud':sweep(s+toe+.04,.135,.17*g,300,1900,1.7)
def hoof(s,g):
    knock(s,g,307,'wood',.15)
    knock(s+R(.017,.04),.72*g,192,'wood',.23)
    tap(s,.27,.54*g,60,258)
    grit(s,.11,.16*g,5)
def rattle(s,g,n=5):
    for _ in range(n):
        knock(s+R(0,.116),g*R(.25,1),R(1180,2640),'brass',R(.10,.22))
def whinny(s,g,d):
    t=time(d)
    f=np.interp(t/d,[0,.1,.28,.44,.72,1],[330,695,776,621,438,285])*jitter()
    f*=1+.061*np.sin(TAU*(6*t+1.7*t*t))+.012*noise(d,100,300)
    y=sum(osc(f*h)*(1/h**.8) for h in range(1,8))
    mix(s,g*(y+.17*noise(d,780,3650))*np.sin(np.clip(t/d,0,1)*np.pi)**.63*(.74+.26*np.sin(t*55)))
    sweep(s+d*.8,.42,g*.27,190,940,.51)
def birds(s,g):
    f=R(1600,3250)
    for i in range(int(R(2,5))):
        d=R(.07,.16);t=time(d)
        freq=f*(.94+.21*np.sin(t/d*np.pi*R(1.2,1.7))+.065*np.sin(116*t))
        mix(s,g*np.sin(np.pi*t/d).clip(0)**1.85*osc(freq))
        s+=d+R(.04,.12)
def flames(s,d,g):
    drone(s,d,g*.6,80,390,4);drone(s,d,g*.15,1560,7500,7)
    grit(s,d,g*2,int(d*15),840,7500)
    for u in rng.uniform(0,d,int(d*3)):tap(s+u,.06,g*R(.7,2.5),290,1450)
def nature(k,d):
    drone(0,d,.2,60,345,.57);drone(0,d,.085,330,1730,1.64)
    if k in ('forest','farm','plain','dawn','mountain'):
        drone(0,d,.095,1600,6300,2.7)
        for _ in range({'forest':5,'farm':2,'plain':2,'dawn':7,'mountain':1}[k]):
            birds(R(.12,d-.74),R(.09,.29))
        if k=='mountain':drone(0,d,.31,122,250,.36)
        if k=='farm':
            for i in range(4):sweep(1+i*1.63,.52,.094,620,5210,1.9)
    elif k in ('river','stream'):
        drone(0,d,.29,180,1490,1.9);drone(0,d,.13,1400,7900,4)
        for a in rng.uniform(0,d,int(d*(33 if k=='stream' else 13))):
            note(a,R(.04,.17),R(.052,.32),R(420,2390),R(1.1,2.2))
    elif k=='night':
        for a in rng.uniform(0,d,10):
            f=R(3540,4310)
            for j in range(int(R(3,7))):note(a+j*.067,.057,.14,f,1.032,.005)
        drone(0,d,.035,3100,4900,1.4)
    elif k in ('town','camp','bandit'):
        drone(0,d,.21,260,840,2)
        for j in range(18):
            a=R(0,d)
            if k=='town':knock(a,.18,310,'wood')
            elif k=='camp':knock(a,.14,770,'brass')
            else:knock(a,.17,176,'hide')
            tap(a,.22,.23,85,450)
        if k=='town':bell(R(1,d-1),.13,781)
        else:flames(0,d,.14)
    else:flames(0,d,.21)
def weather(k,d):
    if k in ('wind','snow','fog'):
        drone(0,d,.27,60,380,.54)
        drone(0,d,.12,410,1300,.74)
        drone(0,d,.08 if k=='wind' else .025,1500,6150,1)
        if k=='wind':drone(0,d,.103,250,320,.36)
        if k=='snow':grit(0,d,.064,175)
        if k=='fog':drone(0,d,.11,140,182,.68)
    elif k=='thunder':
        tap(.07,1.55,.94,47,490)
        tap(.07,.67,.34,260,1830)
        for _ in range(13):
            a=R(.13,2.82);tap(a,2.2,.66*(1-a/3.5),42,154,.017)
        sweep(.35,d-.45,.43,52,186,.7)
    else:
        strength={'rain':.7,'storm':1.3,'roof':.6,'leafrain':.63,'puddle':.5,'drizzle':.31}[k]
        drone(0,d,.11,140,720,1)
        mix(0,(noise(d,640,8440)*.117+noise(d,320,1300)*.15)*strength)
        for a in rng.uniform(0,d,int(d*70*strength)):
            tap(a,R(.019,.068),R(.071,.34),1160,9160)
            if k=='roof':knock(a,.14,R(510,970),'wood',.071)
            if k=='puddle':note(a,.071,.19,R(640,1840),1.9)
            if k=='leafrain':tap(a,.056,.23,450,2400)
        if k=='storm':drone(0,d,.35,53,350,.61)
def army(k,d):
    if k=='hoof':hoof(.007,1)
    elif k=='armor':rattle(.01,1);sweep(.02,.14,.25,560,2800)
    elif k=='reins':
        sweep(0,.22,.32,210,1950,1.67);squeak(.04,.16,.22,405,1.37);rattle(.09,.3,2)
    elif k=='neigh':whinny(.03,1,R(.91,1.33))
    elif k=='brake':
        hoof(.009,1);hoof(.092,.7);sweep(.075,.47,.46,430,3900,.48);grit(.12,.4,.39,32)
    elif k=='cart':
        drone(0,d,.32,64,240,4)
        for j,s in enumerate(np.arange(.05,d,R(.23,.31))):
            knock(s,.57,148)
            tap(s,.22,.47,135,610);grit(s,.17,.27,10)
            if j%4==1:squeak(s,.27,.19,579,.72)
    elif k=='flag':
        drone(0,d,.16,85,540,2)
        for s in rng.uniform(0,d,16):
            sweep(s,.24,.54,92,950,1.6);tap(s+.101,.085,.81,184,1790)
    elif k in ('charge','march'):
        drone(0,d,.34,53,280,3)
        for _ in range(7):
            phase=R(0,.36);stride=R(.39,.49)
            for s in np.arange(phase,d,stride):
                a=s+R(-.031,.031)
                if k=='charge':
                    hoof(a,.78);hoof(a+.096,.47);hoof(a+.163,.54)
                else:
                    tap(a,.26,.93,72,330);tap(a+.05,.12,.45,550,3260)
                    if R()<.32:rattle(a,.18,3)
def build(k):
    s=.01
    if k=='foundation':
        tap(s,.87,1,48,300);tap(s+.024,.55,.52,220,1500)
        for _ in range(25):knock(s+R(.04,.43),R(.07,.37),R(165,750),'rock')
    elif k=='hammer':
        knock(s,1,225);knock(.034,.31,712,'brass',.14);tap(.011,.17,.39,110,680)
    elif k=='saw':
        for n in range(2):
            a=s+n*.34;t=time(.34)
            mix(a,np.sin(t*np.pi/.34)**.71 *noise(.34,604,3800)*(.55+.38*osc(49+32*np.sin(t*np.pi/.34))))
            squeak(a,.32,.23,520,1.26 if n==0 else .8)
    elif k=='beam':
        knock(s,1,101,'wood',.56);tap(s,.32,.45,80,570);knock(.144,.44,221)
    elif k=='tile':
        for i in range(4):knock(s+.056*i,R(.42,.9),R(784,1360),'porcelain',.21)
    elif k=='built':
        knock(s,1,151,'wood',.57)
        knock(.077,.41,294,'hide',.274)
    elif k=='cancelbuild':
        sweep(0,.34,.46,1400,4400,.19);knock(.22,.96,247);knock(.32,.54,186)
    elif k=='forge':
        knock(s,1.3,504,'brass',.9);tap(.01,.09,.7,520,7110);knock(.09,.22,978,'brass',.3)
    elif k=='mill':
        drone(.01,.58,.35,136,1440,6);grit(.04,.56,.51,85,420,2980)
    elif k=='coin':
        for i in range(3):knock(.009+i*R(.026,.077),R(.5,1),R(1680,2340),'brass',.31)
    elif k=='mortar':
        sweep(.01,.42,.33,450,2210,.5);knock(.38,.7,676,'porcelain',.27)
    elif k=='canvas':
        sweep(0,.29,.37,190,2470,.67);tap(.17,.16,.49,330,3480)
    elif k=='rig':
        squeak(.009,.44,.44,344,1.32);sweep(.01,.42,.31,330,2450);knock(.43,.86,256)
    else:raise KeyError(k)
def labor(k):
    if k in ('harvest','weed'):
        sweep(.001,.25,.42,530,5490,1.4)
        grit(.05,.24,.43,52,1980,8310)
        if k=='harvest':knock(.123,.15,1142,'brass',.19)
        else:tap(.173,.21,.41,210,1360)
    elif k=='grain':
        sweep(.01,.59,.2,440,3930,.6)
        grit(.058,.42,.44,194,980,5420)
        tap(.49,.23,.41,89,681)
    elif k=='haul':
        sweep(0,.4,.21,148,1680,.7);knock(.245,.83,174);tap(.22,.34,.61,64,330)
    elif k=='chop':
        smash(.009,.76,'woodhit');knock(.009,.69,659,'brass',.19);grit(.034,.18,.29,18)
    elif k=='fell':
        squeak(.005,.69,.19,387,.48)
        for a in rng.uniform(.1,.57,14):tap(a,.14,.73,550,2800)
        sweep(.42,.69,.34,466,6320,.65)
        tap(.87,1.06,1.3,58,300);grit(.87,.67,.49,113,340,6700)
    elif k=='mine':
        smash(.007,1,'stonehit');knock(.007,.69,1210,'brass',.4)
    elif k=='rubble':
        tap(.04,.68,.44,60,460)
        for a in rng.uniform(.005,.53,37):knock(a,(.6-a)*R(.37,1.6),R(260,1580),'rock',.16)
    elif k=='workdone':knock(.007,.61,390);bell(.073,.53,880,.49)
    else:raise KeyError(k)
def weapon(k):
    if k in ('blade','lance','pike','rush','arrow'):
        cfg={'blade':(.25,590,3600),'pike':(.2,330,2240),'lance':(.29,149,1650),
             'arrow':(.37,1290,5610),'rush':(.43,96,910)}
        d,lo,hi=cfg[k];d*=jitter(.13)
        sweep(.004,d,.52,lo,hi,.39)
        if k=='blade':squeak(.021,d*.7,.099,1190,.57)
        if k=='arrow':squeak(.004,d,.27,R(1600,2350),.43)
        if k=='lance':rattle(.075,.23,3)
        if k=='pike':sweep(.026,.144,.31,530,3100,1.68)
    elif k=='bow':
        tap(.006,.13,.66,430,3780);note(.006,.21,1,346*jitter(),.61)
        note(.006,.23,.56,708*jitter(),.68);knock(.008,.36,197);sweep(.008,.18,.4,1200,5380,.53)
    elif k=='parry':
        smash(.009,1,'metalhit');knock(.037,.57,1150,'brass',.53);sweep(.009,.18,.18,1170,4960,1.68)
    elif k=='heal':
        sweep(.005,.46,.26,370,1710,1.6);knock(.163,.4,1060,'porcelain');bell(.298,.21,1320,.41)
    elif k=='draw':
        sweep(.012,.42,.28,630,2710,1.28);squeak(.071,.37,.11,430,1.62);grit(.05,.28,.17,13,670,1750)
    else:raise KeyError(k)
def siege(k,d):
    if k=='winch':
        squeak(.03,.76,.26,470,1.36);sweep(0,.83,.23,270,1700)
        for a in np.arange(.009,.82,.127):knock(a,.7,194)
    elif k=='launch':
        knock(.012,1,123,'wood',.48);tap(.016,.34,.57,55,490);note(.015,.46,.78,139,.43)
        sweep(.023,.46,.54,308,2330,.31);rattle(.129,.27,5)
    elif k=='rockfly':
        sweep(0,.91,.46,161,1130,.44);sweep(0,.83,.61,70,270,.55)
    elif k=='ram':
        knock(.011,1.2,105,'hide',.84);smash(.014,.85,'woodhit');tap(.01,.62,.78,51,253);grit(.04,.49,.43,37)
    elif k=='crack':
        knock(.009,.7,261)
        for a in rng.uniform(.035,.28,12):tap(a,R(.06,.16),R(.27,1),240,4130)
    elif k=='collapse':
        sweep(0,1.81,.56,48,500,.63);sweep(.23,1.67,.27,260,3610,.34)
        for a in rng.uniform(.021,1.64,57):
            knock(a,R(.23,.86),R(130,480),rng.choice(['rock','wood']))
            tap(a,.41,R(.1,.61),66,319)
        grit(.31,1.4,.52,131)
    elif k=='fire':flames(0,d,.41)
    elif k=='clash':
        drone(0,d,.21,105,820,5)
        for a in rng.uniform(0,d,int(7*d)):
            smash(a,R(.19,.91),rng.choice(['shieldhit','metalhit','woodhit','clothhit']))
            sweep(a-.17,.2,.26,210,2300)
    else:raise KeyError(k)
def train(k,d):
    if k=='queue':knock(.01,1,301);knock(.084,.68,451)
    elif k=='drill':
        for i,a in enumerate(np.arange(.07,d,.63)):
            sweep(a-.04,.21,.28,440,2260,.52)
            knock(a+.13,.83,185,'hide')
            knock(a+.13,.41,849,'brass',.24)
            if i%2==0:rattle(a+.17,.18,3)
    elif k=='trained':
        knock(.01,.74,220,'hide');bell(.01,.46,523,.48);bell(.137,.49,784,.72)
    elif k=='deploy':
        for i in range(3):foot(.035+.236*i,.74,'dirt')
        rattle(.24,.34)
    elif k=='rider':
        for i in range(4):hoof(.008+.16*i,.77)
        rattle(.11,.28)
    elif k=='gear':
        for i in range(6):knock(.01+.069*i,.5,966,'brass',.14)
        knock(.372,1,182)
    elif k=='shortage':
        knock(.01,1,355,'wood');knock(.139,1,206,'wood');note(.131,.35,.47,196,.83)
    else:raise KeyError(k)
@lru_cache(maxsize=9)
def instrument(name):
    rate,src=read(Path(__file__).with_name("instruments")/(name+".wav"))
    if rate!=SR or src.dtype!=np.int16 or src.ndim!=1 or not .05*SR<len(src)<2*SR:
        raise ValueError("Invalid comic percussion stem: "+name)
    return src.astype(np.float64)/27500

def accent(name,at,gain,speed=1,length=None):
    # Offline instruments only. This never processes spoken dialogue.
    src=instrument(name)
    speed*=jitter(.028)
    end=len(src) if length is None else min(len(src),samples(length)*speed)
    p=np.arange(0,end,speed)
    x=np.interp(p,np.arange(len(src)),src)
    fade=min(len(x)//3,samples(.024))
    x[-fade:]*=.5+.5*np.cos(np.linspace(0,np.pi,fade))
    mix(at,x*gain)

def ui(k,i):
    # The short first transient confirms input. Only infrequent actions
    # get a full answer, leaving room for the next spoken acknowledgement.
    if k=='tap':
        accent('click',.001,.8,1+i*.05,.096)
        knock(.004,.34,425+i*22,'wood',.102)
    elif k=='tab':
        accent('knock',.002,.87,1.33+i*.09,.126)
        note(.008,.11,.19,690,1.18)
    elif k in ('open','close'):
        up=k=='open'
        sweep(.001,.153,.21,310 if up else 720,1610 if up else 2510,2 if up else .42)
        if up:
            accent('knock',.002,.6,1.1,.145)
            accent('click',.085,.65,1.17,.118)
            note(.018,.154,.25,370,1.79)
        else:
            accent('click',.002,.55,1.2,.103)
            accent('knock',.089,.85,.92,.145)
            note(.006,.173,.21,561,.57)
    elif k=='select':
        accent('knock',.002,.86,1+i*.042,.169)
        note(.008,.147,.19,479,1.09)
    elif k=='order':
        accent('double',.002,.91,1.64+i*.09,.241)
        knock(.008,.33,217,'hide',.151)
    elif k=='group':
        accent('clap',.003,.86,1.38,.32)
        knock(.017,.38,256,'hide',.225)
    elif k=='confirm':
        accent('click',.001,.52,1.1,.125)
        accent('knock',.055,.74,1.38,.158)
        note(.067,.18,.28,782,1.04)
    elif k=='reject':
        accent('drop',.004,.86,1.26,.32)
        knock(.012,.23,297,'wood',.15)
    elif k=='alert':
        for j,f in enumerate((392,523,392)):
            s=.006+j*.149
            bell(s,.49,f,.46)
            knock(s,1,171,'hide',.34)
    else:raise KeyError(k)

def comic_details(k,i):
    # Little question/answer gestures for discrete events. Keep sustained
    # ambience, footsteps and rapid exchanges clear of melodic punch lines.
    if k=='built':
        accent('pipa',.043,1.58,1.17,1.12)
    elif k=='workdone':
        accent('scoop',.036,1.2,1.33,.48)
    elif k=='cancelbuild':
        accent('drop',.121,1.15,1.15)
    elif k=='trained':
        accent('roll',.004,1.3,1.38,.31)
        accent('click',.315,.78,1.11,.128)
    elif k=='queue':
        accent('double',.004,1.2,1.64,.253)
    elif k=='shortage':
        accent('drop',.008,1.12,.92)
    elif k=='deploy':
        accent('clap',.15,.77,1.56)
    elif k=='rider':
        accent('click',.006,1.24,.89)
        accent('click',.052,.78,1.26)
    elif k=='gear':
        accent('roll',.011,.94,1.26)
    elif k=='grain':
        accent('knock',.404,.91,.89,.193)
        note(.424,.164,.14,390,1.76)
    elif k=='coin':
        accent('click',.001,.78,1.19)
        note(.029,.19,.34,975,1.47)
    elif k=='heal':
        accent('flutter',.006,.62,1.44,.26)
    elif k=='launch':
        accent('scoop',.027,.83,1.57,.367)
    elif k=='ram':
        accent('knock',.014,1.08,.69,.29)
    elif k=='shieldhit' and i%3==0:
        accent('knock',.033,.7,.72,.21)
    elif k=='foundation':
        accent('roll',.03,.92,.89)
    elif k=='tile':
        accent('double',.062,.8,1.52,.25)
    elif k=='fell':
        accent('drop',.29,.86,.81)
    elif k=='mortar':
        accent('knock',.036,.9,1.26,.158)
    elif k=='brake':
        accent('flutter',.008,.86,.96)
    elif k=='rubble':
        accent('clap',.017,.8,.96)

def synth(cat,k,i):
    global rng,R,Y
    name=k+str(i)
    rng=np.random.default_rng(int(hashlib.sha256(name.encode()).hexdigest()[:16],16))
    R=rng.uniform
    loop=k in LOOPS
    if loop:
        d=R(7.8,10.4) if cat in ('nature','weather') else R(4.43,6.12)
        d=round(d,3)+.73
    else:d=5 if k=='thunder' else 2.25
    Y=np.zeros(samples(d))
    if cat=='step':foot(.03,1,k)
    elif cat=='hit':smash(.007,1,k)
    elif cat=='ui':ui(k,i)
    elif cat in ('labor','weapon','build'):globals()[cat](k)
    else:globals()[cat](k,d)
    if not loop:comic_details(k,i)
    # Low level diffuse early reflections reduce fatigue on repeated impulses.
    if cat not in ('nature','weather','ui'):
        dry=Y.copy()
        for t,g in [(.013,.085),(.024,-.062),(.041,.048),(.066,.024)]:
            mix(t*jitter(.1),dry*g)
    if loop:
        a=samples(.73); w=np.linspace(0,np.pi/2,a)
        Y[:a]=Y[:a]*np.sin(w)+Y[-a:]*np.cos(w)
        Y=Y[:-a]
        # Move Vorbis packet edges into a quiet 20 ms window. The crossfade
        # stays inside the waveform and keeps a constant-power loop.
        w=samples(.020)
        bins=Y[:len(Y)//w*w].reshape(-1,w)
        q=int(np.argmin(np.mean(bins*bins,axis=1)))
        Y=np.roll(Y,-(q*w+w//2))
        edge=np.sin(np.linspace(0,np.pi/2,samples(.002)))**2
        Y[:len(edge)]*=edge
        Y[-len(edge):]*=edge[::-1]
    else:
        end=np.flatnonzero(abs(Y)>Y.max()*.001)
        if end.size==0:raise ValueError('Missing '+name)
        Y=Y[:end[-1]+samples(.01)]
        Y[:18]*=np.linspace(0,1,18);Y[-192:]*=np.linspace(1,0,192)
    peak=np.max(abs(Y))
    if not np.isfinite(Y).all() or peak<.00001:raise ValueError(name)
    goal=.082 if loop else .11
    y=Y*min(.71/peak,goal/np.sqrt(np.mean(Y**2)))
    return y.astype('<f4')
def main():
    p=argparse.ArgumentParser()
    p.add_argument('--out',type=Path,default=Path('out'))
    p.add_argument('--wav',type=Path)
    p.add_argument('--only',default='')
    a=p.parse_args();a.out.mkdir(parents=True,exist_ok=True)
    if a.wav:a.wav.mkdir(parents=True,exist_ok=True)
    count=0
    for cat,k,n in ITEMS:
        if a.only and k not in a.only.split(','):continue
        for i in range(n):
            key=k+str(i);y=synth(cat,k,i)
            target=a.out/(key+'.ogg')
            if a.wav:write(a.wav/(key+'.wav'),SR,y)
            subprocess.run(['ffmpeg','-v','error','-y','-f','f32le','-ar',str(SR),'-ac','1','-i','pipe:0',
                 '-c:a','libvorbis','-q:a','3','-flags:a','+bitexact','-fflags','+bitexact',str(target)],input=y.tobytes(),check=True)
            if target.stat().st_size<1000:raise ValueError('Invalid '+key)
            count+=1
        print(cat,k,count,flush=True)
    if not a.only and count!=416:raise ValueError(count)
if __name__=='__main__':main()
