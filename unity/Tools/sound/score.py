"""逐鹿 · 12 乐章, 16 乐句. Original scores and synthetic instruments, no soundfont.
Requires python >=3.10, numpy, scipy, ffmpeg + libvorbis.
  python score.py                       # render 28 loops/stings into ./out
  python score.py 01 st02 --masters --stems --midi   # lossless, layer masters & editable MIDI
Score notation: 0–9,a = pentatonic steps, dash = hold, dot = rest. One row = four
bars, independent of time signature. Each movement has a source theme and answer.
All samples generated from scratch; the names describe intended timbres.
"""
import argparse, math, os, random, subprocess, struct, wave
from pathlib import Path
import numpy as np
from scipy import signal

# title, total seconds, tonic midi, mode (0 major, 1 minor), beats/bar,
# bars, roots per 8 bars, featured voices, arrangement in four-bar sections, A, B
SCORES=[
('逐鹿天下',210,62,0,4,80,'04312030','horn di hu','iiaabacdbbaaccddBBAo',
 '0--23-5- 7--6563- 2-3-1--2 0---..30','5-7-8765 6--35-2- 1-230-32 3----.23'),
('万里山河',240,60,0,3,104,'03421030','xiao hu di','iiiaabbaaccbbaaddccbbBAAoo',
 '0-2-35 6--5-3 2-1-02 3---..','5-6-75 3--235 6-3-21 0---..'),
('晨曦初照',180,65,0,4,72,'02304310','di zheng hu','iiaabcbaacdbbaABao',
 '.02-32-0 1-3--.12 5--36532 3---.230','..356-75 8-7-56-3 2--30132 0----.02'),
('安居乐业',270,63,0,4,104,'04130340','zheng di hu','iiaabbaaccbbbaaacddbbAcBao',
 '2-32.10- .12-353- 5-326-53 2--10---','6--53567 5-3-.32- 12-310-2 3----...'),
('沃野千里',240,60,0,3,128,'03410430','pipa di zheng','iiaabbcaabbbcdaaaabbdccbbaccBAoo',
 '02-320 1-32-1 0-25-3 2--.10','35-675 3-21-3 212-10 3---..'),
('月照山河',270,62,1,4,64,'03104020','xiao qin hu','iiaabcbacadBbAoo',
 '0----.12 3---21-- .0-4-3-2 0-----..','5---6-85 4---.3-1 2-1--304 0-----..'),
('烟雨江山',210,64,1,3,88,'01430240','hu xiao qin','iiabbaaacbcddcbaabBAoo',
 '.2-31- 0--.04 3-21-3 1---..','5--.67 4-3-21 3--24- 0----.'),
('铁骑出征',210,62,1,4,96,'04310230','pipa horn hu','iiaabbcaabddbbcaadDBBAoo',
 '0-003-43 5--.20-1 3-23.10- 4-32-3--','53-578-7 5--243-1 0-123-43 5---.3-1'),
('烽烟四起',180,65,1,4,96,'01043410','hu pipa di','iiabcaabcdabbcaadbdDBAoo',
 '.00-1243 2-.01-03 45-343-1 2-0--.01','56-87-56 43-2.12- 034-32.1 0--.3-21'),
('金戈铁马',270,60,1,4,152,'03041043','horn hu di','iiaabbcaabdccbbaadbbcdaacbaddbcDDBBAoo',
 '0--30053 7--57543 2-0-3-24 3---.430','5-5578-9 87-54-35 43-2134- 5---.320'),
('兵临城下',240,58,1,4,112,'00431034','horn pipa hu','iiiaabcaabbcaaddbccaaDBBAooo',
 '0-.00-32 1---30-4 3-.34-21 0--.023-','4--558-7 6--543-1 2--030-4 3---.10-'),
('天下归心',120,62,0,4,48,'01342030','di horn hu','iaacbbddBBAo',
 '0-2-3-56 7--58-7- 6-5-3--2 3---.023','5-6-7--8 9-8-753- 2--356-3 5------.')
]
# Composed short event cues, not cut-outs of long tracks.
CUES=[
('启程',62,0,110,'zheng','02-35-7-5---'),('破晓',65,0,88,'di','0-23-56-5---'),
('落日',60,0,76,'xiao','7-53-2-10---'),('夜幕',62,1,72,'qin','5--420--'),
('风雨',64,1,90,'hu','54-321-0---'),('集结',62,1,120,'horn','0-003-5---'),
('出征',62,1,118,'pipa','00345-735---'),('遭遇',65,1,144,'pipa','01-0.34-2---'),
('冲锋',60,1,152,'horn','0055-78-7---'),('攻城',58,1,112,'horn','0--03-4-0---'),
('解围',60,0,92,'hu','3-56-75-3---'),('捷报',62,0,132,'bell','0235-78-5---'),
('败退',62,1,64,'hu','7--54--32-10----'),('失守',58,1,78,'qin','4-31-0----'),
('战后',64,1,74,'xiao','7--54--32-0----'),('凯旋',62,0,100,'horn','0-23-5-78-7-5----')]
GROUPS={'qin':0,'pipa':0,'zheng':0,'bell':0,'hu':1,'di':1,'xiao':1,'horn':1,
        'silk':2,'cello':2,'pluck':2,'da':3,'gu':3,'stick':3,'gong':3,'sha':3}
LAYERS=['plucked','melody','strings','percussion']
PANS={'qin':-.21,'pipa':.32,'zheng':-.32,'bell':.2,'hu':-.08,'di':.13,'xiao':.1,
      'horn':-.13,'silk':-.24,'cello':.12,'stick':.35,'sha':-.45,'gu':-.22}
PERC=['da','gu','stick','gong','sha']
def sequence(key,which):
    events=[]
    rng=random.Random(1298+key)
    def emit(voice,degree,beat,length,strength,pan=None):
        tone=base+12*(degree//5)+steps[degree%5]
        events.append((voice,tone,max(0,beat*sec+rng.uniform(-.010,.010)),length*sec,
            strength*rng.uniform(.91,1.06),PANS.get(voice,0.) if pan is None else pan))
    major=(0,2,4,7,9); minor=(0,3,5,7,10)
    if which:
        name,base,mode,bpm,v,s=CUES[key]
        steps=minor if mode else major
        sec=60/bpm
        martial=5<=key<=9 or key==15
        for j,z in enumerate(s):
            if z in '.-': continue
            n=int(z); sustain=len(s[j+1:])-len(s[j+1:].lstrip('-'))+1
            emit(v,n,j/2,sustain*.47,.68)
            emit('zheng' if v!='zheng' else 'qin',n-5,j/2+.02,sustain/2,.32)
            if martial and (j%2==0 or sustain>=3):emit('da',0,j/2,2,.57)
            if sustain>=3:emit('gong' if martial else 'bell',5,j/2,3,.20)
        emit('silk',-5,0,len(s)*.5,.29)
        emit('silk',-2,0,len(s)*.5,.22)
        return name,len(s)*.5*sec+3.5,sec,events
    name,dur,base,mode,m,bars,roots,voices,form,A,B=SCORES[key]
    assert len(form)*4==bars,(name,len(form)*4,bars)
    sec=dur/(bars*m); steps=minor if mode else major
    battle=key in [7,8,9,10]
    bright=key in [2,3,4]
    dark=key in [5,6]
    voices=voices.split()
    chords=([(0,2,3,5),(1,3,5,6),(2,4,6,7),(3,5,6,8),(4,5,7,9)],
            [(0,1,3,5),(1,3,4,6),(2,4,5,7),(3,5,7,8),(4,6,7,9)])[mode]
    for i in range(bars):
        b=i*m; section=i//4; part=form[section]; ph=part.lower()
        row=i%4; root=int(roots[i%8]); chord=chords[root]
        if i>=bars-2:root=0;chord=chords[0]
        start=ph=='i'; finish=ph=='o'; strong=ph in 'bd'
        lead=voices[{'a':0,'b':1,'c':2,'d':1,'i':2,'o':0}[ph]]
        energy=.45 if start or finish else 1 if strong else .79
        if part.isupper(): energy=1.1
        if i<4:energy*=.62+.10*i
        if i>=bars-4:energy*=.54
        # sustained inner voices with inversions and staggered entrances
        if i%8!=5 or strong:
            for k,n in enumerate(chord[1:3]):
                emit('silk',n-5-(5 if n>=7 else 0),b+.04*k,m+.05,.19*energy**.5,(-.42,.44)[k])
        emit('cello',root-10,b,m*.91,.31*(energy+.22))
        if strong or battle:emit('pluck',root-10,b,m,.30*energy)
        if (strong and m==4) or battle:
            emit('pluck',chord[2]-10,b+2,.9,.22*energy)
        # distinct ostinati, alternating sparse zither answers
        pat=[[0,2,3,1,2,3,2,1],[0,1,2,3,1,2,3,1],[0,2,1,3,2,1,3,2],
             [0,2,3,2,1,3,2,3],[0,1,2,1,3,2,1,3]][key%5]
        for j in range(m*2):
            if j and (j%2==1 and not strong and rng.random()>.32 or j%2==0 and dark and rng.random()<.45):continue
            if (start or finish) and j%2==1:continue
            n=chord[pat[(j if i%2==0 else -j)%8]]-5
            emit('pipa' if battle else 'qin' if dark or i%16<4 else 'zheng',n,b+j/2+.016*(j%2),.78,
                 (.24 if j==0 else .16)*(.67+energy*.44),-.26 if i%2==0 else .22)
        if row==3 and not finish:
            for r in range(5 if bright or strong else 3):
                emit('zheng',root-2+r,b+m-.6+r*.094,.55,.12+.017*r,.4-r*.14)
        # phrasing, articulation and answering voices
        text=(B if ph in 'bd' or ph=='c' and i//4%2 else A).split()[row]
        if ph=='c':text=(B if row<2 else A).split()[(row+2)%4]
        if start and i<4:text='.'*(m*2)
        if finish and i>=bars-2:text='5'+'-'*(m*2-1) if i==bars-2 else '.'*(m*2)
        assert len(text)==2*m
        for j,z in enumerate(text):
            if z in '.-':continue
            n=int(z); count=1+len(text[j+1:])-len(text[j+1:].lstrip('-'))
            at=b+j/2
            if ph=='c' and n>=5:n-=5
            if row==3 and part.isupper() and j==0:n=5
            if ph=='d' and j==0:n=min(n+2,9)
            if start or finish:lead='qin' if dark else 'zheng'
            vol=(.58 if j%2==0 else .50)*(.64+energy*.39)
            if count>=2 and rng.random()<.25 and j>0 and lead!='horn':
                emit(lead,n-1,at-.14,.13,vol*.59)
            emit(lead,n,at,count*.47,vol)
            if (ph=='d' or part.isupper()) and j%2==0:
                emit('hu' if lead!='hu' else 'horn',n-5,at+.024,count*.45,.28)
            if count>=3 and ph not in 'io' and (row%2==1 or strong):
                for k in range(2):
                    emit('pipa' if lead!='pipa' else 'zheng',n+(1 if not k else -1),at+.5+k*.44,.48,.20)
            if lead=='pipa' and count>=3:
                for k in range(1,count*2-1):emit('pipa',n,at+.25*k,.26,vol*.59)
        if row==0 and (strong or start or section%3==0):
            emit('gong' if battle else 'bell',5,b,4,.17 if strong else .10)
        if battle or key in (0,11) or (bright and not start and not finish):
            drum=.69 if battle else .43 if not bright else .19
            if (not start and not finish) or i%2==0:
                emit('da',0,b,2,drum*energy)
            if not start and not finish:
                if m==4:emit('da',0,b+2+(0.5 if i%2 and key%2 else 0),1,drum*.70*energy)
                for j in range(m):
                    emit('sha',0,b+j+.5,.5,.055*energy)
                    if j%2:emit('gu' if battle or key in (0,11) else 'stick',0,b+j,.65,drum*.61*energy)
                if battle:
                    for j in ([1.5,2.75,3.5],[.75,1.5,3.5],[.5,1.75,2.5,3.75],[1.5,2.5])[key-7]:
                        if j< m:emit('gu',0,b+j,.33,drum*.49*energy)
                if row==3 and not bright:
                    for r in range(1,4):
                        emit('gu',0,b+m-1+r*.25,.25,drum*(.24+.16*r))
    return name,dur,sec,events
# Acoustic-inspired synthesis. Separate articulation envelopes per family.
def sample(v,n,sr):
    rng=np.random.default_rng(n+sum(map(ord,v))*72)
    t=np.arange(sr*(2 if v in ('stick','gu','da','sha') else 5),dtype='f')/sr
    f=440*2**((n-69)/12); tau=2*np.pi
    sin=np.sin; exp=np.exp
    noise=rng.standard_normal(len(t),dtype='f')
    def band(a,b):
        z=signal.sosfilt(signal.butter(2,[a,b],'bandpass',fs=sr,output='sos'),noise).astype('f')
        return z/z.std()
    if v in ('da','gu','stick'):
        hz={'da':61,'gu':138,'stick':734}[v]
        dec={'da':.38,'gu':.17,'stick':.045}[v]
        ph=tau*hz*(t-.023*exp(-52*t))
        y=(sin(ph)+.48*sin(ph*1.507)+.34*sin(ph*2.19)+.15*sin(ph*3.39))*exp(-t/dec)
        y+=.24*band(190,2350)*exp(-26*t)
        return (.67*np.tanh(y)*(1-exp(-1100*t))).astype('f')
    if v=='sha':return .42*band(4300,8300)*exp(-19*t)*(1-exp(-130*t))
    if v=='gong':
        y=sum(sin(tau*k*(t*165-1.45*exp(-3*t)))*exp(-t*k*.53)/k**.7
            for k in [1,1.18,1.52,2.52,2.94,3.26,4.81,6.34,8.1,11.02,13.12,15.56])
        return .68*(y+.31*band(2500,8300)*exp(-2*t))*(1-exp(-22*t))
    if v in ('qin','zheng','pipa','bell','pluck'):
        dec,cut,nh,position={'qin':(1.25,.205,11,.23),'zheng':(.97,.12,16,.17),'pipa':(.48,.1,13,.12),
             'bell':(1.8,.045,7,.42),'pluck':(.43,.21,6,.28)}[v]
        y=t*0
        bend=.00026*exp(-36*t)+(.00034*sin(t*32)*(1-exp(-3*t)) if v!='bell' else 0)
        for k in range(1,nh+1):
            h=([1,2,2.68,3.87,4.17,6.12,8.26][k-1] if v=='bell' else k*(1+.000047*k*k))
            if f*h>sr*.44:break
            x=(t-bend)*tau*f*h
            a=math.sin(math.pi*k*position)/k**.93
            y+=a*(sin(x)+.22*sin(x*1.0015))*exp(-t*(1/dec+cut*k**1.34))
        y=y/max(.4,float(np.max(np.abs(y))))
        y+=.06*band(1200,5200)*exp(-t*90)
        return y*(1-exp(-1560*t))
    # fluctuating wind pressure, vibrato, bow and mouthpiece transients
    a,vib,det,br,fl={'di':(.022,.005,0,.023,6.1),'xiao':(.047,.004,0,.026,4.5),
      'horn':(.048,.002,.003,.008,4),'hu':(.052,.010,.0009,.013,5.2),
      'silk':(.149,.003,.006,.004,4.6),'cello':(.082,.004,.003,.012,4.9)}[v]
    harms={'di':[1,.28,.18,.04,.018],'xiao':[1,.14,.081,.044],
    'hu':[.72,.56,.32,.27,.24,.15,.11,.05,.037,.017],
    'horn':[.56,.73,.49,.31,.19,.14,.085,.045,.027,.019],
    'silk':[.55,.35,.28,.18,.14,.10,.093,.07,.04,.029],
    'cello':[.58,.48,.31,.24,.12,.11,.06,.05,.04,.03,.02]}[v]
    shape=1-exp(-t/a)
    w=sin(tau*fl*t+sin(3*t)*.53)
    phase=tau*f*(t+.00074*exp(-30*t)+vib/tau/fl*w*(1-exp(-5*t)))
    y=t*0
    for k,h in enumerate(harms,1):
        if f*k>sr*.44:break
        p=phase*k
        line=sin(p)
        if det:line+=.52*sin(p*(1-det)+.6)+.46*sin(p*(1+det)-.8)
        y+=line*h*(shape if k>=3 else 1)
    y=y/(np.std(y)*2.35)
    y+=band(1150,6400)*br*(1+3*exp(-16*t))
    return y*shape*(.84+.16*exp(-2*t)+.052*w+.054*sin(t*6+n))
def reverb(x,sr,which):
    # Decaying, decorrelated hall reflections. Wrap around the loop seam.
    size=int(1.55*sr)
    t=np.arange(size,dtype='f')/sr
    ir=np.random.default_rng(1219).standard_normal((size,2),dtype='f')
    ir*=((1-np.exp(-32*t))*np.exp(-4.4*t))[:,None]
    ir[:int(.029*sr)]=0
    ir=signal.sosfilt(signal.butter(2,[160,5200],'bandpass',fs=sr,output='sos'),ir,axis=0).astype('f')
    ir*=.24/np.sqrt((ir**2).sum(axis=0))
    for i,delay in enumerate([.043,.064,.077,.103,.142,.19]):
        ir[int(sr*delay),i%2]+=.13-.014*i
    mono=x.mean(axis=1)
    for ch in range(2):
        rev=signal.oaconvolve(mono,ir[:,ch])
        x[:,ch]+=rev[:len(x)]
        if not which:x[:len(rev)-len(x),ch]+=rev[len(x):]
    return x
def render(events,dur,which,sr):
    x=np.zeros((round(dur*sr),2),dtype='f')
    bank={}
    for v,n,t,len_s,vol,p in events:
        if (v,n) not in bank:bank[v,n]=sample(v,n,sr).astype('f')
        raw=bank[v,n]
        if v in ('silk','hu','horn','di','xiao','cello','qin','pipa','zheng','pluck'):
            tail={'silk':.56,'cello':.36,'hu':.17,'horn':.21,'xiao':.29,'di':.18}.get(v,1.1)
            y=raw[:int(sr*(len_s+tail))].copy()
            rel=int(sr*tail)
            y[-rel:]*=.5+.5*np.cos(np.linspace(0,np.pi,rel,dtype='f'))
        else:y=raw
        offset=round(t*sr); size=min(len(y),len(x)-offset)
        if size<=0:continue
        for ch,gain in enumerate((vol*math.sqrt(1-p),vol*math.sqrt(1+p))):
            x[offset:offset+size,ch]+=gain*y[:size]
            if not which and size<len(y):x[:len(y)-size,ch]+=gain*y[size:]
    del bank
    if which:x[-sr:]*=np.linspace(1,0,sr,dtype='f')[:,None]
    return reverb(x,sr,which)
def writewav(p,x,sr):
    with wave.open(str(p),'wb') as f:
        f.setparams((2,3,sr,len(x),'NONE',''))
        for j in range(0,len(x),sr*10):
            f.writeframes((np.clip(x[j:j+sr*10],-1,1)*8388607).astype('<i4').view('u1').reshape(-1,4)[:,:3].tobytes())
def midi(p,events,sec):
    def enc(n):
        a=[n&127];n>>=7
        while n:a.insert(0,128|(n&127));n>>=7
        return bytes(a)
    seq=[(0,b'\xff\x51\x03'+int(sec*1e6).to_bytes(3,'big'))]
    for i,(v,pg) in enumerate(zip(GROUPS,[107,105,107,14,40,72,77,60,48,42,45])):
        c=i if i<9 else i+1
        seq.append((0,bytes([192+c,pg])))
    for v,n,t,l,vol,_ in events:
        i=list(GROUPS).index(v);c=i if i<9 else i+1
        if v in PERC:c=9;n=[36,45,76,52,42][PERC.index(v)]
        seq.append((round(t/sec*480),bytes([144+c,n,min(127,round(vol*155))])))
        seq.append((round((t+l)/sec*480),bytes([128+c,n,0])))
    track=bytearray();prev=0
    for tick,msg in sorted(seq):
        track+=enc(tick-prev)+msg;prev=tick
    track+=b'\x00\xff\x2f\x00'
    p.write_bytes(b'MThd'+struct.pack('>IHHH',6,0,1,480)+b'MTrk'+struct.pack('>I',len(track))+track)
def main():
    a=argparse.ArgumentParser()
    a.add_argument('ids',nargs='*');a.add_argument('--masters',action='store_true')
    a.add_argument('--stems',action='store_true');a.add_argument('--midi',action='store_true')
    a.add_argument('--only-midi',action='store_true');a.add_argument('--out',default='out')
    args=a.parse_args(); path=Path(args.out);path.mkdir(parents=True,exist_ok=True)
    sr=48000 if args.masters or args.stems else 24000
    for track in args.ids or (['%02d'%i for i in range(1,13)]+['st%02d'%i for i in range(1,17)]):
        which=track.startswith('st')
        name,dur,sec,events=sequence(int(track[-2:])-1,which)
        if args.midi or args.only_midi:midi(path/(track+'.mid'),events,sec)
        if args.only_midi:continue
        x=render(events,dur,which,sr)
        rms=float(np.std(x));gain=.122/rms if not which else .103/rms
        x*=gain/.79
        np.tanh(x,out=x);x*=.79
        if args.masters:writewav(path/(track+'.wav'),x,sr)
        cmd=['ffmpeg','-loglevel','error','-y','-f','f32le','-ar',str(sr),'-ac','2','-i','-','-ar','24000',
             '-c:a','libvorbis','-q:a','1','-metadata','title='+name,'-metadata','artist=逐鹿',str(path/(track+'.ogg'))]
        with subprocess.Popen(cmd,stdin=subprocess.PIPE) as proc:
            proc.stdin.write(memoryview(x));proc.stdin.close()
            if proc.wait():raise RuntimeError('ffmpeg')
        print(track,name,round(dur,3),len(events),round(20*math.log10(np.std(x)),2),round(abs(x).max(),3),flush=True)
        del x
        if args.stems:
            for k,l in enumerate(LAYERS):
                y=render([e for e in events if GROUPS[e[0]]==k],dur,which,sr)
                writewav(path/(track+'-'+l+'.wav'),y*gain*.5,sr);del y
if __name__=='__main__':main()
