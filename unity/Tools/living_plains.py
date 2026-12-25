"""Bake a terrain delta against the shipped Blender meshes. Old campaigns retain the original terrain."""
from pathlib import Path
import gzip,struct
import numpy as np
from scipy.ndimage import distance_transform_edt as distance, maximum_filter,minimum_filter,gaussian_filter
from PIL import Image, ImageDraw

root=Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld'
W,H=2400,1600
grid=np.zeros((641,961),dtype='f')
reserve=Image.new('L',(W,H))
ink=ImageDraw.Draw(reserve)
tracks=Image.new('L',(W,H))
pave=ImageDraw.Draw(tracks)
bridges=Image.new('L',(W,H))
decks=ImageDraw.Draw(bridges)
peaks=Image.new('L',(W,H))
rock=ImageDraw.Draw(peaks)
goals=Image.new('L',(W,H))
goal=ImageDraw.Draw(goals)
preserve=Image.new('L',(W,H))
keep=ImageDraw.Draw(preserve)
def disk(draw,x,y,r):
    draw.ellipse((x-r,y-r,x+r,y+r),fill=1)
for i in range(16):
    x,y=i%4*240,i//4*160
    data=gzip.decompress((root/f'Stream/Relief4_{i}.bytes').read_bytes())
    grid[y:y+161,x:x+241]=np.frombuffer(data,'<i2',243*163,6).reshape(163,243)[1:-1,1:-1]/512.
    off=6+243*163*2
    for layer in range(3):
        n,f=struct.unpack_from('<ii',data,off)
        off+=8
        if layer==2:
            pts=np.frombuffer(data,'<u2',n*3,off).reshape(n,3)[:,:2].astype(float)
            pts=np.rint((pts-2000)/100+[x*2.5,y*2.5]).astype(int).tolist()
            for a,b,c,*_ in struct.iter_unpack('<HHHBBB',data[off+6*n:off+6*n+9*f]):
                face=[tuple(pts[a]),tuple(pts[b]),tuple(pts[c])]
                ink.polygon(face,fill=1)
                pave.polygon(face,fill=1)
        off+=6*n+9*f
    data=gzip.decompress((root/f'Stream/CampaignProps4_{i}.bytes').read_bytes())
    _,_,groups,nb=struct.unpack_from('<4sBHH',data)
    off=9
    for _ in range(groups):
        names=[]
        for j in range(2):
            n=data[off]; names.append(data[off+1:off+n+1].decode());off+=1+n
        pack,key=names
        n,=struct.unpack_from('<i',data,off);off+=4
        if key.startswith('Field') or pack=='Ridges' and not key.startswith('Boulder'):
            for px,h,pz,yaw,sx,sy,sz in struct.iter_unpack('<7f',data[off:off+n*28]):
                disk(rock if pack=='Ridges' else ink,px,-pz,max(sx,sz)*1.55)
                if key.startswith('Field'):disk(keep,px,-pz,max(sx,sz)*1.55)
        off+=n*28
    for _ in range(nb):
        n,=struct.unpack_from('<H',data,off);off+=2
        for px,py,h,r in struct.iter_unpack('<4f',data[off:off+n*16]):
            disk(ink,px,py,r+3);disk(decks,px,py,r+.6)
        off+=n*16
data=(root/'Map4.bytes').read_bytes()
_,_,radius,starts,towns,sites=struct.unpack_from('<4sBBHHH',data)
off=12
for i in range(towns+sites):
    x,y,h,k,n=struct.unpack_from('<HHfBB',data,off)
    off+=10+n;off+=1+data[off]*2
    disk(ink,x,y,6 if i<towns else 18)
    disk(goal,x,y,8)
    disk(keep,x,y,4.2)
    if i>=towns:
        for u,v in struct.iter_unpack('<HH',data[off:off+12]):
            disk(ink,u,v,4)
            disk(goal,u,v,8)
            disk(keep,u,v,2)
        off+=12+4*(2*radius+1)
assert off+starts*24==len(data)
# Protect roads, bridges, camps and a wide transition strip. Retain the coast and main channels.
busy=maximum_filter(np.asarray(reserve),7)
yy,xx=np.ogrid[:641,:961]
free=distance(busy[np.minimum(H-1,np.rint(yy*2.5).astype(int)),np.minimum(W-1,np.rint(xx*2.5).astype(int))]==0)
weight=np.clip((free-1)/6,0,1)
weight*=weight*(3-2*weight)
wet=grid<=0
river=distance(wet)>3
tributary=(distance(~river)>5)&(grid<.5)
soft=gaussian_filter(grid,4)
plain=2+np.maximum(soft-2,0)*.16
target=np.where(grid>2,np.minimum(grid,plain),grid)
target=np.where(tributary,np.maximum(target,.52),target)
graded=np.round((grid+(target-grid)*weight)*512)/512
delta=np.rint((graded-grid)*512).astype('<i2')
def sample(g):
    u,v=np.arange(W,dtype='f')[None,:]/2.5,np.arange(H,dtype='f')[:,None]/2.5
    x,y=u.astype(int),v.astype(int)
    u,v=u-x,v-y
    a,b,c,d=g[y,x],g[y,x+1],g[y+1,x],g[y+1,x+1]
    return np.where(u+v<=1,a*(1-u-v)+b*u+c*v,d*(u+v-1)+b*(1-v)+c*(1-u)).astype('f')
z=sample(graded)
ridge=(np.asarray(peaks)>0)&(sample(delta)>-64)
safe=(maximum_filter(busy|ridge,5)==0)&(minimum_filter(z,5)>.2)&(maximum_filter(z,5)-minimum_filter(z,5)<.45)
safe[:8]=safe[-8:]=False;safe[:,:8]=safe[:,-8:]=False
old=np.unpackbits(np.frombuffer((root/'Clearance.bytes').read_bytes(),'u1',480000,4),bitorder='little').reshape(H,W)
wet=(z<=0)&(np.asarray(bridges)==0)
extra=safe&(old==0)
assert extra.sum()>10000 and (graded<=0).sum()<(grid<=0).sum()
# Reintroduce folded spurs inside the mountain belt. The original grading
# above determines the build and water masks, including old saved locations.
# Reserve a full interpolation cell around those masks and the road corridors.
plots=np.unpackbits(np.fromfile(root/'OpenPlots.bytes',dtype='u1',count=960000,offset=4),
                    bitorder='little').reshape(2,H,W)
guard=busy|old|extra|plots.max(0)|wet
guard[:6]=guard[-6:]=1
guard[:,:6]=guard[:,-6:]=1
clearance=distance(guard==0)
margin=clearance[np.minimum(H-1,np.rint(yy*2.5).astype(int)),
                 np.minimum(W-1,np.rint(xx*2.5).astype(int))]
# Follow the authored ridges. Reduce the lift at irregular intervals so that
# the silhouette reads as successive peaks rather than a continuous parapet.
fold=1.4+.24*np.cos(xx*.62+yy*.35)+.19*np.sin(yy*.79-xx*.41)
lift=np.minimum(np.maximum(grid-graded,0),np.clip((margin-5.5)*fold,0,9))
# Bound each new rise to under 1.4 per map unit. Never steepen an already
# steeper edge. Clip outwards from the protected low points in both axes.
for _ in range(6):
    for axis in (0,1):
        for step in (-1,1):
            border=np.roll(lift,step,axis)
            cap=np.maximum(0,3.4-graded+np.roll(graded,step,axis))
            lift=np.minimum(lift,border+cap)
graded=np.rint((graded+lift)*512)/512
delta=np.rint((graded-grid)*512).astype('<i2')
restored=sample(graded)
assert np.array_equal(z[guard!=0],restored[guard!=0])
assert np.array_equal(restored<=0,z<=0)
print('Restored mountain grid points',int((lift>.01).sum()))
print('Wet including coast',int((grid<=0).sum()),int((graded<=0).sum()),'highland',int((grid>16).sum()),int((graded>16).sum()),'new plots',extra.sum())
from campaign_terrain import decks_and_spurs, road_mask, grade_roads, travel_map
profiles,spurs=decks_and_spurs()
for pts in profiles:
    for x,y,_,_ in pts[[0,-1]]:disk(goal,x,y,7.5)
for x,y,scale,cliff in spurs:disk(keep,x,y,max(3.6,scale*4.8))
road,span=road_mask(tracks,wet,profiles,np.asarray(goals),np.asarray(preserve))
graded=grade_roads(graded,road,profiles)
delta=np.rint((graded-grid)*512).astype('<i2')
assert np.array_equal(grid+delta/512.,graded)
costs=travel_map(sample(graded),road,span,spurs,guard,wet)
payload=(b'ZLP2'+delta.tobytes()+road.tobytes()+costs.tobytes()+
         np.packbits(extra,bitorder='little').tobytes()+np.packbits(wet,bitorder='little').tobytes())
(root/'LivingPlains.bytes').write_bytes(gzip.compress(payload,compresslevel=9,mtime=0))
