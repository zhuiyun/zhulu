"""Bake seven contact-timed combat clips into the shipped skinned Han models.

The bake preserves locomotion, portrait and menu clips. Animation time
is normalized. At .55 the weapon connects or the projectile leaves its socket.
Run after pack_han.py. Python standard library only.
"""
from copy import deepcopy
import gzip
import json
import math
from pathlib import Path
import struct

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Resources/Han3D'
SOURCE = {'guard':'Attack', 'pike':'LungeThrust', 'bow':'DrawAndLoose',
          'cavalry':'RideAttack', 'breaker':'Action', 'medic':'GourdTend'}
# Preparation, hold, fast contact, follow-through and recovery in source time.
KEYS = {
    'guard':   [(0,0),(.26,.22),(.40,.27),(.55,.40),(.68,.57),(.82,.73),(1,1)],
    'pike':    [(0,0),(.30,.22),(.43,.31),(.55,.58),(.61,.66),(.78,.8),(1,1)],
    'bow':     [(0,0),(.20,.24),(.39,.43),(.53,.60),(.55,.64),(.65,.77),(1,1)],
    'cavalry': [(0,0),(.25,.21),(.41,.35),(.55,.55),(.70,.70),(1,1)],
    'breaker': [(0,0),(.22,.23),(.39,.32),(.55,.49),(.67,.63),(.84,.80),(1,1)],
    'medic':   [(0,0),(.2,.2),(.55,.54),(.69,.65),(1,1)]
}
FRAMES = 61
IDENTITY = (0,0,0,1)


def add(a,b):return tuple(x+y for x,y in zip(a,b))
def scale(a,s):return tuple(x*s for x in a)
def sub(a,b):return add(a,scale(b,-1))
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def mag(a):return math.sqrt(dot(a,a))
def unit(a):return scale(a,1/max(1e-9,mag(a)))
def cross(a,b):
    x,y,z=a; u,v,w=b
    return y*w-z*v,z*u-x*w,x*v-y*u
def mix(a,b,t):return add(scale(a,1-t),scale(b,t))
def inv(q):return -q[0],-q[1],-q[2],q[3]
def mul(a,b):
    u,v=a[:3],b[:3]
    return (*add(add(scale(u,b[3]),scale(v,a[3])),cross(u,v)),a[3]*b[3]-dot(u,v))
def turn(q,v):return mul(mul(q,(*v,0)),inv(q))[:3]
def axis(x,y,z):
    half=math.radians(mag((x,y,z)))/2
    return (*scale(unit((x,y,z)),math.sin(half)),math.cos(half))
def between(a,b):
    u,v=unit(a),unit(b)
    return unit((*cross(u,v),1+dot(u,v))) if dot(u,v)>-.99999 else axis(180,0,0)
def blend(a,b,t):
    return unit(mix(a,b if dot(a,b)>=0 else scale(b,-1),t))
def smooth(t):
    v=min(1,max(0,t))
    return v*v*(3-2*v)
def curve(points,t):
    for (a,u),(b,v) in zip(points,points[1:]):
        if t<=b:
            amount=smooth((t-a)/(b-a))
            return mix(u,v,amount) if isinstance(u,tuple) else u+(v-u)*amount
    return points[-1][1]


class Skeleton:
    def __init__(self,doc):
        nodes=doc['nodes']
        self.offset={n['name']:tuple(n['translation']) for n in nodes if 'translation' in n}
        self.grips=doc['asset'].get('extras',{}).get('gripCenters',{})
        self.sleeves=doc['asset'].get('extras',{}).get('sleeves',{})
        self.ends=doc['asset'].get('extras',{}).get('bowEnds')
        self.parent={nodes[i]['name']:n['name'] for n in nodes for i in n.get('children',[])}

    def pose(self,name):
        p=self.keys.get((name,'translation'),self.offset[name])
        q=self.keys.get((name,'rotation'),IDENTITY)
        if name not in self.parent:return p,q
        at,rot=self.pose(self.parent[name])
        return add(at,turn(rot,p)),mul(rot,q)

    def orient(self,bone,local,world,weight=1):
        _,parent=self.pose(self.parent[bone])
        _,old=self.pose(bone)
        target=mul(between(turn(old,local),world),old)
        self.keys[bone,'rotation']=mul(inv(parent),blend(old,target,weight))

    def grip(self,side,goal,bend,amount):
        # Fixed-length two-bone IK. Keep the wrists attached even at the apex
        # of the swing. Elbow poles point out and down, away from the chest.
        arm,fore,hand=(s+'_'+side for s in ('UpperArm','LowerArm','Hand'))
        shoulder=self.pose(arm)[0]
        old,orientation=self.pose(hand)
        reach=sub(mix(old,goal,amount),shoulder)
        upper=self.offset[fore]
        lower=self.keys.get((hand,'translation'),self.offset[hand])
        a,b=mag(upper),mag(lower)
        d=min(a+b-.001,max(abs(a-b)+.001,mag(reach)))
        along=unit(reach)
        pole=unit(sub(bend,scale(along,dot(bend,along))))
        h=(d*d+a*a-b*b)/(2*d)
        elbow=add(scale(along,h),scale(pole,math.sqrt(max(0,a*a-h*h))))
        self.orient(arm,upper,elbow,amount)
        self.orient(fore,lower,sub(add(shoulder,scale(along,d)),self.pose(fore)[0]),amount)
        self.keys[hand,'rotation']=mul(inv(self.pose(fore)[1]),orientation)

    def fit_sleeves(self,keys):
        """Drive the two rigid halves of each new sleeve from the actual palm.
        Both halves share one hinge. Parent-space tracks preserve the wrist
        sockets, body motion, foot contacts and the source clip duration.
        """
        if not self.sleeves:return
        self.keys=keys
        spine,rot=self.pose('Spine')
        inv_spine=inv(rot)
        def local(at):return turn(inv_spine,sub(at,spine))
        for side,(a,b,c,grip) in self.sleeves.items():
            palm=local(self.pose(grip)[0])
            old=sub(c,a)
            reach=sub(palm,a)
            direction=unit(reach)
            length=mag(reach)
            # At full extension the joints remain slightly bent. When the
            # hand folds in, use the original elbow to select its bend plane.
            f=max(.37,min(.63,dot(sub(b,a),old)/max(.00001,dot(old,old))))
            bend=sub(sub(b,a),scale(old,f))
            pole=turn(between(old,reach),bend)
            guide=sub(local(self.pose('LowerArm_'+side)[0]),a)
            guide=sub(guide,scale(direction,dot(direction,guide)))
            turn_out=unit(mix(unit(pole),unit(guide),.62))
            if self.ends and side=='R':
                arm=(-1,-.42,-.11)
                turn_out=unit(sub(arm,scale(direction,dot(direction,arm))))
            room=max(0,mag(old)**2-length**2)
            offset=math.sqrt(mag(bend)**2+.23*room)
            phase=smooth(mag(sub(palm,c))/.27)
            if self.ends and side=='R':offset+=.065
            pole=mix(pole,scale(turn_out,min(.24,max(.082,offset))),phase)
            elbow=add(add(a,scale(reach,f)),pole)
            for label,origin,end in [('Sleeve_',a,a),('Cuff_',c,palm)]:
                keys[label+side,'translation']=elbow
                keys[label+side,'rotation']=between(sub(b,origin),sub(elbow,end))

    def strike(self,kind,t,keys):
        self.keys=keys
        ready=smooth((t-.06)/.24)*(1-smooth((t-.75)/.23))
        snap=smooth((t-.38)/.17)*(1-smooth((t-.58)/.24))
        # In the fitted characters, the sockets are at the sculpted palms
        # in the rest pose. Bring the grips to the IK targets during contact.
        settle=smooth((t-.04)/.174)*(1-smooth((t-.76)/.224))
        for socket in self.grips if kind in ('guard','bow','pike','cavalry') else ():
            keys[socket,'translation']=scale(self.offset[socket],1-settle)
        if kind=='guard':
            torso=keys['Spine','rotation']
            keys['Spine','rotation']=mul(axis(5*snap,-9*ready+22*snap,3*ready-6*snap),torso)
            keys['Head','rotation']=mul(axis(-5*snap,8*ready-20*snap,0),keys['Head','rotation'])
            self.grip('L',(.62,1.02,.10),(1,-1,-.4),snap)
            self.orient('Hand_L',(0,0,1),(.46,0,1),snap)
            self.grip('R',curve([(.28,(-.51,1.31,.11)),(.4,(-.50,1.26,.16)),
                                 (.55,(-.31,1.04,.57)),(.70,(-.09,.80,.32)),(.88,(-.41,.74,.2))],t),
                      (-1,-1,-.35),ready)
            direction=curve([(.24,(-.25,.98,-.09)),(.40,(.05,.92,.34)),(.55,(.28,-.08,1)),
                             (.68,(.72,-.59,.36)),(.88,(.54,-.24,.60))],t)
            self.orient('Hand_R',(.50,-.39,.36),direction,ready)
        elif kind=='pike':
            # Level the tip before extending. The forward hand tracks a point
            # on the actual shaft, so the two hands travel together.
            twist=(-28+9*snap)*ready
            keys['Spine','rotation']=mul(axis(7*snap,twist,0),keys['Spine','rotation'])
            keys['Head','rotation']=mul(axis(-4*snap,-.75*twist,0),keys['Head','rotation'])
            self.grip('R',(-.18+.07*snap,.935+.05*snap,.122+.205*snap),(-1,-1,-.2),ready)
            shaft=(-.04,1.48,.06)
            self.orient('Hand_R',shaft,(.33-.20*snap,.19-.15*snap,1),ready)
            rear,angle=self.pose('Hand_R')
            front=add(rear,turn(angle,scale(unit(shaft),.32-.06*snap)))
            self.grip('L',front,(1,-1,.1),ready)
        elif kind=='bow':
            draw=smooth((t-.18)/.27)
            follow=smooth((t-.51)/.1)
            self.grip('L',(.036,1.139,.574),(1,-1,.1),ready)
            self.grip('R',(-.106-.08*follow,1.118+.017*draw,.41-.211*draw-.056*follow),
                      (-1,.15,-1),ready)
            self.orient('Hand_L',(0,1,0),(-.08,1,0),ready)
            grip,q=self.pose('Shield')
            mid=add(grip,turn(q,STRING))
            arrow=unit((.054,.057,1))
            if self.ends:
                high,low=(self.pose(name)[0] for name in BOW_JOINTS[:2])
                mid=mix(high,low,.5)
                # Match the projectile's centre at hand-off in WorldCombatView.
                # The sculpted string sits both above and behind the grip.
                # Carry the wrist and sleeve with the bow for the aiming pose.
                release_point=sub((.029,1.16,.86),scale(arrow,.445))
                shift=scale(sub(release_point,mid),smooth((t-.28)/.16)*(1-smooth((t-.62)/.13)))
                forearm=self.pose('LowerArm_L')[1]
                offset=keys.get(('Hand_L','translation'),self.offset['Hand_L'])
                keys['Hand_L','translation']=add(offset,turn(inv(forearm),shift))
                mid=add(mid,shift)
            anchor=self.pose('Hand_R')[0]
            release=smooth((t-.507)/.043)
            nock=mix(mid,anchor,smooth((t-.105)/.114)*(1-release))
            # Short elastic overshoot and settle after the fingers let go.
            nock=add(nock,(0,0,curve([(.55,0),(.57,.044),(.59,-.026),(.625,.012),(.66,0)],t)))
            for i,name in enumerate(BOW_JOINTS[:2]):
                arm=ARM
                axis_y=(0,2*i-1,0)
                if self.ends:
                    arm=.5*math.dist(*self.ends)
                    axis_y=unit(sub(self.ends[1-i],self.ends[i]))
                local=add(turn(inv(q),sub(nock,mid)),scale(axis_y,arm))
                keys[name,'rotation']=between(axis_y,local)
                tension=mag(local)/arm
                keys[name,'scale']=(tension,)*3 if self.ends else (1,tension,1)
            keys['Nock','translation']=nock
            keys['Nock','rotation']=between((0,1,0),arrow)
            keys['Nock','scale']=(max(.001,smooth((t-.124)/.063)*(t<.55)),)*3
        elif kind=='medic':
            # Keep the forward toe under the embroidered hem in a deep bend.
            # A little fabric gathers above the flexed knee, away from the feet.
            sink=smooth((.59-keys['Hips','translation'][1])/.085)
            x,y,z=keys['Hem','scale']
            keys['Hem','scale']=(x+.065*sink,y,z+.29*sink)
            keys['Hem','translation']=add(self.offset['Hem'],(0,.006*sink,.117*sink))
        elif kind=='cavalry':
            keys['Spine','rotation']=mul(axis(9*snap,-6*ready+9*snap,4*snap),keys['Spine','rotation'])
            self.orient('Hand_R',(-.18,1.55,.55),(.06+.16*snap,.19-.43*snap,1),ready)
        elif kind=='breaker' and t>=.55:
            # Runtime takes over the stone at release to fly to the real,
            # height-corrected defender. Do not let a second stone fly backwards.
            keys['Shot','scale']=(.001,.001,.001) if t<.90 else (max(.001,smooth((t-.9)/.1)),)*3
        return keys

# The packed bow includes a rigid, unbroken thread. Split it into two
# strings attached to the actual grip. Their free ends meet at the nock.
STRING=(-.1262664,0,-.06187055)
ARM=.79134
BOW_JOINTS=('StringHigh','StringLow','Nock')


def channel(clip,node,kind,clock,out):
    clip['channels'].append(dict(sampler=len(clip['samplers']),target=dict(node=node,path=kind)))
    clip['samplers'].append(dict(input=clock,output=out,interpolation='LINEAR'))


def fit_bow(doc,body,extras):
    views,arrays=doc['bufferViews'],doc['accessors']
    def get(index,fmt):
        arr=arrays[index]
        start=views[arr['bufferView']].get('byteOffset',0)+arr.get('byteOffset',0)
        return [struct.unpack_from('<'+fmt,body,start+i*struct.calcsize('<'+fmt)) for i in range(arr['count'])]
    def put(rows,fmt,kind,**metadata):
        at=len(body)
        for row in rows: body.extend(struct.pack('<'+fmt,*row))
        views.append(dict(buffer=0,byteOffset=at,byteLength=len(body)-at))
        body.extend(b'\0'*(-len(body)%4))
        arrays.append(dict(bufferView=len(views)-1,count=len(rows),type=kind,
                           componentType={'H':5123,'B':5121,'f':5126}[fmt[-1]],**metadata))
        return len(arrays)-1
    # Keep enough source references for repeated bakes, without duplicating
    # mesh data in the asset. Existing gameplay and portrait clips keep their
    # original timing and all original tracks.
    skin=doc['skins'][0]
    nodes=doc['nodes']
    shield=next(i for i,n in enumerate(nodes) if n['name']=='Shield')
    primitives=doc['meshes'][0]['primitives']
    data=extras['bow']=dict(bind=skin['inverseBindMatrices'],indices={})
    binds=get(data['bind'],'16f')
    origin=scale(binds[shield][12:15],-1)
    ends=doc['asset'].get('extras',{}).get('bowEnds')
    mid=mix(*ends,.5) if ends else add(origin,STRING)
    # A fitted bow has no static string. Older exports contain a pair
    # of rings in the bow primitive, replaced by the animated cord here.
    for pi,primitive in enumerate(() if ends else primitives):
        a=primitive['attributes']
        verts=get(a['POSITION'],'3f')
        joints=get(a['JOINTS_0'],'4B')
        thread={i for i,v in enumerate(verts) if joints[i][0]==shield and
                abs(abs(v[1]-mid[1])-ARM)<.0001 and math.hypot(v[0]-mid[0],v[2]-mid[2])<.005}
        if not thread:continue
        original=primitive['indices']
        seq=get(original,'H')
        kept=[seq[j:j+3] for j in range(0,len(seq),3) if not all(k in thread for k, in seq[j:j+3])]
        if len(kept)*3==len(seq):continue
        data['indices'][str(pi)]=original
        primitive['indices']=put([v for tri in kept for v in tri],'H','SCALAR')
    assert ends or data['indices'], 'bow thread no longer matches packed geometry'
    first=len(binds)
    for i,name in enumerate(BOW_JOINTS):
        parent=shield if i<2 else 0
        offset=add(STRING,(0,ARM*(1-2*i),0)) if i<2 else (0,.62,0)
        if ends and i<2:offset=sub(ends[i],origin)
        p=add(origin,offset) if i<2 else offset
        nodes.insert(-1,dict(name=name,translation=offset))
        nodes[parent].setdefault('children',[]).append(first+i)
        skin['joints'].append(first+i)
        binds.append((1,0,0,0,0,1,0,0,0,0,1,0,*scale(p,-1),1))
    skin['inverseBindMatrices']=put(binds,'16f','MAT4')
    doc['scenes'][0]['nodes'][-1]=len(binds)
    vertices=[];normals=[];colors=[];joints=[];faces=[]
    def spindle(j,p,h,r1,r2,c,n=7):
        twist=between((0,1,0),sub(ends[0],ends[1])) if ends and j<2 else IDENTITY
        base=len(vertices)
        for y,r in ((0,r1),(h,r2)):
            for i in range(n):
                a=math.tau*i/n
                x,z=math.cos(a),math.sin(a)
                vertices.append(add(p,turn(twist,(r*x,y,r*z))))
                normals.append(turn(twist,unit((x,(r1-r2)/h,z))))
                colors.append((*[round(65535*(k/255)**2.2) for k in bytes.fromhex(c)],65535))
                joints.append((first+j,0,0,0))
        for i in range(n):
            a=base+i; b=base+(i+1)%n
            faces.extend([a,a+n,b,b,a+n,b+n])
    arm=.5*math.dist(*ends) if ends else ARM
    spindle(0,mid,arm,.006,.005,'e2bf83')
    spindle(1,ends[1] if ends else add(mid,(0,-arm,0)),arm,.005,.006,'e2bf83')
    spindle(2,(0,.62,0),.779,.016,.016,'93522d')
    spindle(2,(0,1.35,0),.16,.051,.001,'bfdee0')
    spindle(2,(0,.62,0),.145,.042,.016,'fbd064')
    prim=dict(POSITION=put(vertices,'3f','VEC3',min=list(map(min,zip(*vertices))),max=list(map(max,zip(*vertices)))),
              NORMAL=put(normals,'3f','VEC3'),COLOR_0=put(colors,'4H','VEC4',normalized=True),
              JOINTS_0=put(joints,'4B','VEC4'),WEIGHTS_0=put([(255,0,0,0)]*len(vertices),'4B','VEC4',normalized=True))
    primitives.append(dict(attributes=prim,indices=put([(i,) for i in faces],'H','SCALAR'),material=1))
    # The arrow is only nocked in this action, never in idle or locomotion.
    for anim in doc['animations']:
        clock=anim['samplers'][0]['input']
        channel(anim,first+2,'scale',clock,put([(.001,)*3]*arrays[clock]['count'],'3f','VEC3'))


def reset_bow(doc,old):
    nodes=doc['nodes']
    skin=doc['skins'][0]
    first=len(skin['joints'])-len(BOW_JOINTS)
    del nodes[first:-1]
    for node in nodes:
        if 'children' not in node:continue
        node['children']=[c for c in node['children'] if c<first]
        if not node['children']:del node['children']
    del skin['joints'][first:]
    skin['inverseBindMatrices']=old['bind']
    doc['scenes'][0]['nodes'][-1]=first
    primitives=doc['meshes'][0]['primitives']
    primitives.pop()
    for i,key in old['indices'].items():primitives[int(i)]['indices']=key
    for anim in doc['animations']:
        anim['channels'].pop()
        anim['samplers'].pop()


def authored(kind,raw):
    size=struct.unpack_from('<I',raw,12)[0]
    doc=json.loads(raw[20:20+size])
    body=bytearray(raw[28+size:])
    # Rebuild from the original tracks even on repeated local bakes.
    if doc['animations'][-1]['name']=='FieldStrike':
        prev=doc['animations'].pop()['extras']
        if 'bow' in prev:reset_bow(doc,prev['bow'])
        del body[prev['bytes']:]
        del doc['bufferViews'][prev['views']:]
        del doc['accessors'][prev['accessors']:]
    original=next(a for a in doc['animations'] if a['name']==SOURCE[kind])
    clip=deepcopy(original)
    clip['name']='FieldStrike'
    clip['extras']={'bytes':len(body),'views':len(doc['bufferViews']),'accessors':len(doc['accessors'])}
    if kind=='bow':fit_bow(doc,body,clip['extras'])
    model=Skeleton(doc)
    tracks={}

    def append(frames,keytype):
        start=len(body)
        for key in frames:body.extend(struct.pack('<'+'f'*len(key),*key))
        view=len(doc['bufferViews'])
        doc['bufferViews'].append(dict(buffer=0,byteOffset=start,byteLength=len(body)-start))
        acc=dict(bufferView=view,byteOffset=0,componentType=5126,count=len(frames),type=keytype)
        if keytype=='SCALAR':acc.update(min=[0.0],max=[frames[-1][0]])
        doc['accessors'].append(acc)
        return len(doc['accessors'])-1

    for ch in clip['channels']:
        sampler=clip['samplers'][ch['sampler']]
        acc=doc['accessors'][sampler['output']]
        view=doc['bufferViews'][acc['bufferView']]
        at=view.get('byteOffset',0)+acc.get('byteOffset',0)
        name=doc['nodes'][ch['target']['node']]['name']
        key=name,ch['target']['path']
        width=4 if key[1]=='rotation' else 3
        tracks[key]=[struct.unpack_from('<'+'f'*width,body,at+i*width*4) for i in range(acc['count'])]
    output={k:[] for k in tracks}
    for i in range(FRAMES):
        t=i/(FRAMES-1)
        keys={}
        for k,curve_keys in tracks.items():
            x=curve(KEYS[kind],t)*(len(curve_keys)-1)
            a=int(x);b=min(a+1,len(curve_keys)-1)
            keys[k]=(blend if k[1]=='rotation' else mix)(curve_keys[a],curve_keys[b],x-a)
        model.strike(kind,t,keys)
        model.fit_sleeves(keys)
        for k in keys:
            if k not in output:output[k]=[]
            v=keys[k]
            if k[1]=='rotation' and i and dot(output[k][-1],v)<0:v=scale(v,-1)
            output[k].append(v)
    clock=append([(i/(FRAMES-1)*1.6,) for i in range(FRAMES)],'SCALAR')
    for ch in clip['channels']:
        sampler=clip['samplers'][ch['sampler']]
        key=doc['nodes'][ch['target']['node']]['name'],ch['target']['path']
        sampler['input']=clock
        sampler['output']=append(output[key],'VEC4' if key[1]=='rotation' else 'VEC3')
    ids={v['name']:i for i,v in enumerate(doc['nodes'])}
    for (name,path),frames in output.items():
        if (name,path) not in tracks:
            channel(clip,ids[name],path,clock,append(frames,'VEC4' if path=='rotation' else 'VEC3'))
    doc['animations'].append(clip)
    doc['buffers'][0]['byteLength']=len(body)
    header=json.dumps(doc,ensure_ascii=False,separators=(',',':')).encode('utf8')
    header+=b' '*(-len(header)%4)
    return (struct.pack('<4sIII4s',b'glTF',2,len(header)+len(body)+28,len(header),b'JSON')+
            header+struct.pack('<I4s',len(body),b'BIN\0')+body)


def bake():
    for kind in SOURCE:
        path=ROOT/f'K_{kind}.han3d'
        original=gzip.decompress(path.read_bytes())
        data=authored(kind,original)
        if data!=original:path.write_bytes(gzip.compress(data,compresslevel=6,mtime=0))
        print(kind,len(data))


if __name__=='__main__':
    bake()
