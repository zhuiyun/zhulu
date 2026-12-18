"""Rebuild after export_campaign_land, then run bake_open_plots.py.
Input is the pristine Blender Stream directory. Only the shared colour field
and the road layer change. Centimetres and 1/512 vertical units match ZBL1.
"""
import argparse
import gzip
import struct
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter, map_coordinates

DEST = Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld/Stream'
FACE=np.dtype([('v','<3H'),('c','3B')])
HEADER=6+243*163*2


def sample(grid,xy):
    x,y=xy.T/250
    i,j=np.minimum(x.astype(int),239),np.minimum(y.astype(int),159)
    u,v=x-i,y-j
    a,b,c,d=grid[j,i],grid[j,i+1],grid[j+1,i],grid[j+1,i+1]
    return np.where(u+v<=1,a*(1-u-v)+b*u+c*v,d*(u+v-1)+b*(1-v)+c*(1-u))


def winding(pts,f):
    a,b,c=pts[f].transpose(1,0,2)
    u,v=b-a,c-a
    return u[:,0]*v[:,1]-u[:,1]*v[:,0]


def soften_verges(grid,q,vertices,result):
    # Recover open boundaries, excluding tile cuts. Add a buried outer edge
    # to the road section so the bank fades into the underlying grass.
    f=result['v'].astype('i')
    e=np.vstack([f[:,[i,(i+1)%3]] for i in range(3)])
    _,first,count=np.unique(np.sort(e,axis=1),axis=0,return_index=True,return_counts=True)
    a,b=e[first[count==1]].T
    v=q[b]-q[a]
    length=np.linalg.norm(v,axis=1)
    outward=np.stack([-v[:,1],v[:,0]],axis=1)/length[:,None]
    sides=np.zeros_like(q)
    for at in (a,b):np.add.at(sides,at,outward)
    sides/=np.maximum(.0001,np.linalg.norm(sides,axis=1,keepdims=True))
    # Smaller trail ends get a rounded cap. Larger through-roads have
    # irregular grass shoulders and no abrupt change in their centre line.
    width=27+8*np.sin(q[:,0]*.026+q[:,1]*.037)+6*np.sin(q[:,0]*.067-q[:,1]*.031)
    outer=np.rint(q+sides*width[:,None])
    both=np.vstack([q,outer])
    n=len(q)
    pinned=np.any((outer<0)|(outer>[60000,40000])|(q==0)|(q==[60000,40000]),axis=1)
    tri=np.stack([np.stack([b,a,a+n],1),np.stack([b,a+n,b+n],1)],1)
    good=(~pinned[a])&(~pinned[b])&(winding(both,tri.reshape(-1,3)).reshape(-1,2)<-8).all(1)
    # Quantised cells can be thinner than the near-vertical end-cap triangles.
    # Fit the ZBL1 budget by keeping the shorter trail and junction edges first.
    idx=np.flatnonzero(good)
    order=idx[np.argsort(length[idx],kind='stable')]
    stop=min(len(order),(119000-len(f))//2)
    while stop>0:
        sel=order[:stop]
        ids=np.unique(np.r_[a[sel],b[sel]])
        if len(ids)+n<65535:break
        stop-=max(1,n+len(ids)-65534)
    if stop<1:return vertices,result
    remap=np.arange(2*n)
    remap[ids+n]=n+np.arange(len(ids))
    xy=outer[ids]
    h=sample(grid,xy)
    edge=np.column_stack([xy+2000,np.rint(h-8)]).astype('<u2')
    extra=np.empty(2*stop,FACE)
    extra['v']=remap[tri[sel].reshape(-1,3)]
    extra['c'][::2]=[173,143,85]
    extra['c'][1::2]=[146,149,73]
    return np.vstack([vertices,edge]),np.concatenate([result,extra])


def roads(grid,pts,faces):
    f=faces['v'].astype('i')
    rgb=faces['c']
    xy=pts[:,:2].astype(float)-2000
    z=pts[:,2].copy().view('<i2').astype(float)
    rise=z-sample(grid,xy)
    # A single shared midpoint per edge prevents T-junctions. Spend the
    # budget on long spans first. Pin the borders and short ramp triangles.
    edges,rev=np.unique(np.sort(np.vstack([f[:,[i,(i+1)%3]] for i in range(3)]),axis=1),
                        axis=0,return_inverse=True)
    a,b=edges.T
    vec=xy[b]-xy[a]
    length=np.linalg.norm(vec,axis=1)
    tangent=vec/length[:,None]
    along=length>125
    tensor=np.zeros((len(xy),2,2))
    outer=tangent[:,:,None]*tangent[:,None,:]
    for at in (a,b): np.add.at(tensor,at[along],outer[along])
    axis=np.linalg.eigh(tensor)[1][:,:,1]
    # Estimate a longitudinal tangent from both adjoining road segments.
    total=np.zeros_like(xy)
    count=np.zeros(len(xy))
    for at in (a,b):
        dot=(tangent*axis[at]).sum(1)
        good=along & (abs(dot)>.90)
        np.add.at(total,at[good],tangent[good]*np.sign(dot[good,None]))
        np.add.at(count,at[good],1)
    total/=np.maximum(count[:,None],1)
    # Do not bisect quantized slivers at intersections and tile cuts.
    incident=rev.reshape(3,-1).T
    fragile=-winding(xy,f)<length[incident].max(1)*9
    usable=np.ones(len(edges),bool)
    usable[incident[fragile]]=False
    eligible=np.where(usable&(length>290)&(np.abs((axis[a]*tangent).sum(1))>.92)&
                      (np.abs((axis[b]*tangent).sum(1))>.92))[0]
    limit=min(64000-len(xy),(115000-len(f))//2)
    chosen=eligible[np.argsort(-length[eligible],kind='stable')[:limit]]
    ids=np.full(len(edges),-1,dtype='i')
    ids[chosen]=np.arange(len(chosen))+len(xy)
    def derivative(i):
        t=total[i]
        return t*np.sign((t*tangent).sum(1))[:,None]
    offset=(derivative(a)-derivative(b))*length[:,None]/8
    offset*=np.minimum(1,17/np.maximum(.001,np.linalg.norm(offset,axis=1)))[:,None]
    delta=offset[chosen]
    mid=(xy[a[chosen]]+xy[b[chosen]])*.5
    delta[np.any((mid<18)|(mid>[59982,39982]),axis=1)]=0
    # Keep source winding for all eight combinations of split edges.
    split=ids[rev.reshape(3,-1).T]
    out=[]; colors=[]
    for mask in range(8):
        sel=((split>=0)@[1,2,4])==mask
        if not sel.any():continue
        k={1:0,2:1,4:2,3:0,6:1,5:2}.get(mask,0)
        i,j,l=np.roll(f[sel],-k,axis=1).T
        u,v,w=np.roll(split[sel],-k,axis=1).T
        if mask==0: parts=[(i,j,l)]
        elif mask==7: parts=[(i,u,w),(j,v,u),(l,w,v),(u,v,w)]
        elif mask in (1,2,4): parts=[(i,u,l),(u,j,l)]
        else: parts=[(i,u,l),(u,v,l),(u,j,v)]
        for triangle in parts:
            out.append(np.stack(triangle,axis=1));colors.append(rgb[sel])
    tri=np.vstack(out)
    # Thin clipped triangles may leave no room for curvature after rounding.
    # Roll back the whole connected edge, never only one of its incident faces.
    for _ in range(24):
        q=np.vstack([xy,np.rint(mid+delta)])
        bad=winding(q,tri)>=0
        if not bad.any():break
        idx=np.unique(tri[bad]);idx=idx[idx>=len(xy)]-len(xy)
        delta[idx]=0
    if bad.any(): raise ValueError('degenerate road')
    h=sample(grid,q[len(xy):])+.5*(rise[a[chosen]]+rise[b[chosen]])
    vertices=np.column_stack([q+2000,np.r_[z,np.rint(h)]]).astype('<u2')
    result=np.empty(len(tri),FACE)
    result['v']=tri
    tint=np.vstack(colors).astype(float)
    centre=q[tri].mean(1)/100
    var=np.sin(centre[:,0]*1.44+centre[:,1]*.78)*.028
    # Golden ochre shoulders, lighter dust at the crest. Do not erase the ruts.
    result['c']=np.clip(tint*[1.045,1.015,.95]*(1+var[:,None]),0,255)
    vertices,result=soften_verges(grid,q,vertices,result)
    return struct.pack('<ii',len(vertices),len(result))+vertices.tobytes()+result.tobytes(),len(chosen)


def granite(src):
    """Layer exposed stone, soften fragmented faces and add moss at ledges."""
    name='CampaignModel_Ridges.bytes'
    data=bytearray(gzip.decompress((src/name).read_bytes()))
    off=6
    for _ in range(data[4]):
        size=data[off]
        key=data[off+1:off+1+size].decode()
        off+=size+1
        n,m=struct.unpack_from('<ii',data,off);off+=8
        v=np.frombuffer(data,'<f4',n*7,off).reshape(n,7)
        paint=np.frombuffer(data,'u1',n*28,off).reshape(n,28)[:,24:27]
        f=np.frombuffer(data,'<u4',m,off+n*28).reshape(-1,3)
        p=v[:,:3].astype(float)
        lo=p.min(0); span=np.maximum(.001,np.ptp(p,axis=0))
        x,z,y=((p-lo)/span).T
        # Displace coincident corners identically. Pin each bound for LOD swaps.
        veins=np.sin(31*z+2*x+np.sin(y*11))*np.sin(z*12+x*4)
        for k,t in enumerate((x,z,y)):
            v[:,k]+=span[k]*(t*(1-t))*.043*veins
        p=v[:,:3].astype(float)
        _,inv=np.unique(p,axis=0,return_inverse=True)
        inv=inv.ravel()
        accum=np.zeros_like(p)
        a,b,c=p[f].transpose(1,0,2)
        normals=np.cross(b-a,c-a)
        for j in range(3):
            np.add.at(accum,inv[f[:,j]],normals)
        avg=accum[inv]
        avg/=np.maximum(np.linalg.norm(avg,axis=1,keepdims=True),1e-8)
        old=v[:,3:6]
        good=(avg*old).sum(1)>.67
        old[good]=old[good]*.68+avg[good]*.32
        old/=np.linalg.norm(old,axis=1,keepdims=True)
        ledge=np.clip((old[:,1]-.28)*1.8,0,1)*np.clip((.71-z)*2.3,0,1)
        tint=paint.astype(float)
        tint=tint*(.91+.13*z+.045*veins)[:,None]*[1.04,1.025,1.008]
        mix=(.47*ledge)[:,None]
        paint[:]=np.clip(tint*(1-mix)+np.array([128,152,73])*mix,0,255)
        off+=n*28+m*4
    assert off==len(data)
    (DEST/name).write_bytes(gzip.compress(data,6,mtime=0))


def gardens(src,h):
    """Break up the empty circles around the 215 clearings with small perennials."""
    rng=np.random.default_rng(31173)
    data=(src.parent/'Map4.bytes').read_bytes()
    off=12
    patches=[{} for _ in range(16)]
    for i in range(719):
        x,y,_,_,length=struct.unpack_from('<HHfBB',data,off)
        off+=10+length;off+=1+2*data[off]
        if i<504:continue
        deposits=np.frombuffer(data,'<u2',6,off).reshape(3,2)
        off+=128
        for j in range(16):
            angle=rng.uniform(0,6.283)
            radius=rng.uniform(10.8,16.8)
            a=x+radius*np.cos(angle);b=y+radius*np.sin(angle)
            if not(3<a<2397 and 3<b<1597) or np.min(np.linalg.norm(deposits-[a,b],axis=1))<3:continue
            if abs(a-372)<10 and 891<b<912:continue
            u,v=int(a/2.5),int(b/2.5)
            ground=h[v:v+2,u:u+2]
            if ground.min()<.28 or np.ptp(ground)>.34:continue
            altitude=sample(ground,np.array([[a*100-u*250,b*100-v*250]]))[0]
            key=rng.choice(['WildOat','Fescue','Flowers','Shrub','Yarrow','Tuft'])
            size=rng.uniform(.5,.93)
            tile=int(a//600)+int(b//400)*4
            patches[tile].setdefault(key,[]).append((a,altitude-.018,-b,rng.uniform(0,360),size,size,size))
    for i,extra in enumerate(patches):
        name=f'CampaignProps4_{i}.bytes'
        srcdata=gzip.decompress((src/name).read_bytes())
        packet=bytearray(srcdata[:9]);off=9
        road_data=gzip.decompress((DEST/f'Relief4_{i}.bytes').read_bytes())
        pos=HEADER
        for _ in range(2):
            n,m=struct.unpack_from('<ii',road_data,pos);pos+=8+6*n+9*m
        n,m=struct.unpack_from('<ii',road_data,pos)
        pts=(np.frombuffer(road_data,'<u2',3*n,pos+8).reshape(n,3)[:,:2].astype(float)-2000)/100+[i%4*600,i//4*400]
        tri=pts[np.frombuffer(road_data,FACE,m,pos+8+n*6)['v']]
        # Scatter in short groups on the actual zero-depth contour. Avoid long
        # solid rows, and keep the approaches to the bridges open.
        nv=struct.unpack_from('<I',road_data,HEADER)[0]
        water=(np.frombuffer(road_data,'<u2',nv*3,HEADER+8).reshape(nv,3)[:,:2].astype(float)-2000)/100
        sheet=h[i//4*160:i//4*160+161,i%4*240:i%4*240+241]
        contour=water[np.abs(sample(sheet,water*100))<.055]
        for a,b in contour[::7]:
            if not (3<a<597 and 3<b<397):continue
            px,py=a+i%4*600,b+i//4*400
            key=rng.choice(['Reedbed','Shingle','Sedge','Cattail','Foreshore'])
            size=rng.uniform(.72,1.16)
            extra.setdefault(key,[]).append((px,-.018,-py,rng.uniform(0,360),size,size,size))
        low=tri.min(1)-.32;high=tri.max(1)+.32
        for _ in range(struct.unpack_from('<H',srcdata,5)[0]):
            start=off
            for k in range(2):
                size=srcdata[off];key=srcdata[off+1:off+size+1].decode();off+=size+1
            count=struct.unpack_from('<I',srcdata,off)[0]
            add=[]
            for row in extra.get(key,[]):
                centre=[row[0],-row[2]]
                if not np.any((low[:,0]<centre[0])&(low[:,1]<centre[1])&
                              (high[:,0]>centre[0])&(high[:,1]>centre[1])):add.append(row)
            packet+=srcdata[start:off]+struct.pack('<I',count+len(add))
            off+=4
            packet+=srcdata[off:off+28*count]+np.array(add,dtype='<f4').tobytes()
            off+=28*count
        packet+=srcdata[off:]
        (DEST/name).write_bytes(gzip.compress(packet,6,mtime=0))


def bake(src):
    h=np.zeros((641,961));color=np.zeros((641,961,3))
    shade=np.zeros_like(h)
    total=0
    for i in range(16):
        name=f'Relief4_{i}.bytes'
        b=gzip.decompress((src/name).read_bytes())
        assert b[:6]==b'ZBL1'+bytes([4,i])
        g=np.frombuffer(b,'<i2',243*163,6).reshape(163,243)[1:-1,1:-1].astype(float)
        x,y=i%4*240,i//4*160
        h[y:y+161,x:x+241]=g/512
        color[y:y+161,x:x+241]=np.fromfile(src/f'CampaignGround4_{i}.bytes','u1').reshape(161,241,3)
        at=HEADER
        b=bytearray(b)
        for layer in range(2):
            n,m=struct.unpack_from('<II',b,at)
            if layer==1:
                # Warm dry sand above the high water line and cool wet gravel below.
                pts=np.frombuffer(b,'<i2',n*3,at+8).reshape(n,3)
                bank=np.frombuffer(b,FACE,m,at+8+6*n)
                level=pts[bank['v'],2].mean(1)/512
                t=np.clip((level+.05)*6,0,1)[:,None]
                rgb=bank['c'].astype(float)
                bank['c']=np.clip(rgb*.30+.70*((1-t)*[114,143,122]+t*[208,177,112]),0,255)

            at+=8+n*6+m*9
        n,m=struct.unpack_from('<II',b,at)
        p=np.frombuffer(b,'<u2',n*3,at+8).reshape(n,3)
        faces=np.frombuffer(b,FACE,m,at+8+6*n)
        packet,added=roads(g,p,faces)
        total+=added
        (DEST/name).write_bytes(gzip.compress(b[:at]+packet+b[at+8+n*6+m*9:],6,mtime=0))
        # Accumulate soft, directional contact colour across chunk borders.
        data=gzip.decompress((src/f'CampaignProps4_{i}.bytes').read_bytes())
        off=9
        for _ in range(struct.unpack_from('<H',data,5)[0]):
            names=[]
            for j in range(2):
                size=data[off];off+=1
                names.append(data[off:off+size].decode());off+=size
            size=struct.unpack_from('<i',data,off)[0];off+=4
            tr=np.frombuffer(data,'<f4',size*7,off).reshape(-1,7);off+=size*28
            if names[0] not in ('Canopy','Ridges'):continue
            u=(tr[:,0]+.55*tr[:,4])/2.5
            v=(-tr[:,2]-.35*tr[:,4])/2.5
            for dx in (0,1):
                for dy in (0,1):
                    xx=u.astype(int)+dx;yy=v.astype(int)+dy
                    np.add.at(shade,(yy.clip(0,640),xx.clip(0,960)),
                              (1-abs(u-xx))*(1-abs(v-yy))*np.minimum(tr[:,4],2))
    print('New road vertices:',total)
    granite(src)
    gardens(src,h)
    # One continuous pigment field avoids per-tile random seams.
    y,x=np.indices(h.shape)
    rng=np.random.default_rng(1972)
    def field(step):
        return map_coordinates(rng.standard_normal((643//step+4,963//step+4)),[y/step,x/step],order=3)
    macro=field(7)*.68+field(3)*.32
    speck=field(1)
    dz,dx=np.gradient(h,2.5)
    slope=np.hypot(dx,dz)
    def mix(a,b,f):
        return a+(b-a)*np.clip(f,0,1)[...,None]
    sun=np.clip((color.mean(2)-118)/90,-.42,.45)
    green=mix(np.array([120.,163.,68.]),np.array([184.,184.,85.]),.38+macro*.47)
    green+=sun[...,None]*52+speck[...,None]*4
    meadow=np.clip((color[:,:,1]-color[:,:,2]-8)/26,0,1)*np.clip(1.35-slope*2,0,1)
    rgb=mix(color,green,meadow*.78)
    rgb=mix(rgb,np.array([134,131,105.])+speck[...,None]*10,.51*np.clip(slope-.24,0,1))
    # Cool the chalky unvegetated shoulders without darkening snowcaps.
    rgb=mix(rgb,np.array([134,142,91.])+macro[...,None]*14,
            .42*np.clip((149-color.mean(2))/40,0,1)*(1-meadow))
    rgb=mix(rgb,np.array([205.,183.,121.])+macro[...,None]*12,.82-h*1.6)
    rgb=mix(rgb,np.array([94.,139.,118.]),.65-abs(h)*3.7)
    shadow=np.minimum(.30,gaussian_filter(shade,.77)*.87)
    rgb*=1-shadow[...,None]*[1.1,.94,.66]
    rgb=np.clip(np.rint(rgb),0,255).astype('u1')
    for i in range(16):
        x,y=i%4*240,i//4*160
        (DEST/f'CampaignGround4_{i}.bytes').write_bytes(rgb[y:y+161,x:x+241].tobytes())


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('original_stream',type=Path)
    src=parser.parse_args().original_stream.resolve()
    if src==DEST:parser.error('Use a separate pristine Stream folder')
    bake(src)
