"""Bake two bit planes from shipped campaign packets. Requires NumPy, SciPy and Pillow."""
import gzip
import sys
import struct
from pathlib import Path
import numpy as np
from scipy.ndimage import maximum_filter, minimum_filter
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld'
W, H = 2400, 1600
grid = np.zeros((641,961), dtype='f')
blocked = Image.new('L',(W,H))
ink = ImageDraw.Draw(blocked)
roads = Image.new('L',(W*2,H*2))
road = ImageDraw.Draw(roads)

def disk(x,y,r):
    ink.ellipse((round(x-r),round(y-r),round(x+r),round(y+r)),fill=1)

objects={}
hard=Image.new('L',(W,H))
for i in range(16):
    x,y = i%4*240,i//4*160
    data = gzip.decompress((root/f'Stream/Relief4_{i}.bytes').read_bytes())
    assert data[:6]==b'ZBL1'+bytes([4,i])
    grid[y:y+161,x:x+241]=np.frombuffer(data,'<i2',243*163,6).reshape(163,243)[1:-1,1:-1]/512.
    off=6+243*163*2
    for layer in range(3):
        n,f=struct.unpack_from('<ii',data,off)
        off+=8
        if layer==2:
            pts=np.frombuffer(data,'<u2',n*3,off).reshape(n,3)[:,:2].astype(float)
            pts=np.rint((pts-2000)/50+[x*5,y*5]).astype(int).tolist()
            for a,b,c,*_ in struct.iter_unpack('<HHHBBB',data[off+6*n:off+6*n+9*f]):
                road.polygon([tuple(pts[a]),tuple(pts[b]),tuple(pts[c])],fill=1)
        off+=6*n+9*f
    data=gzip.decompress((root/f'Stream/CampaignProps4_{i}.bytes').read_bytes())
    magic,tile,groups,bridges=struct.unpack_from('<4sBHH',data)
    assert magic==b'ZCP1' and tile==i
    off=9
    for _ in range(groups):
        pack,key='',''
        for j in range(2):
            length=data[off]
            name=data[off+1:off+1+length].decode()
            off+=1+length
            if j==0: pack=name
            else: key=name
        n,=struct.unpack_from('<i',data,off)
        off+=4
        if pack=='Herbs' and key in ('Fescue','Tuft','WildOat','Yarrow','Shrub','Brush','Bracken','Sedge'):
            for px,h,pz,*_ in struct.iter_unpack('<7f',data[off:off+n*28]):
                tx,ty=round(px*4),round(-pz*4)
                if 0<=tx<4*W and 0<=ty<4*H:
                    objects.setdefault(ty*4*W+tx,(0.,True))
        if pack in ('Canopy','Ridges') or key.startswith('Field'):
            for px,h,pz,yaw,sx,sy,sz in struct.iter_unpack('<7f',data[off:off+n*28]):
                if pack!='Canopy' and not key.startswith('Boulder'):
                    r=max(sx,sz)*1.42
                    ImageDraw.Draw(hard).ellipse((px-r,-pz-r,px+r,-pz+r),fill=1)
                else:
                    # Use quarter-cell keys shared by renderer and saves.
                    tx,ty=round(px*4),round(-pz*4)
                    if 0<=tx<4*W and 0<=ty<4*H:
                        objects[ty*4*W+tx]=(max(sx,sz)*(2 if 'Boulder' in key else 1.42),pack=='Canopy')
                disk(px,-pz,max(sx,sz)*(2 if 'Boulder' in key else 1.42))
        off+=n*28
    for _ in range(bridges):
        count,=struct.unpack_from('<H',data,off)
        off+=2
        for px,py,h,r in struct.iter_unpack('<4f',data[off:off+count*16]):
            disk(px,py,r)
            ImageDraw.Draw(hard).ellipse((px-r,py-r,px+r,py+r),fill=1)
        off+=count*16
    assert off==len(data)

data=(root/'Map4.bytes').read_bytes()
magic,world,radius,starts,towns,sites=struct.unpack_from('<4sBBHHH',data)
assert magic==b'ZLW1' and world==4
off=12
for i in range(towns+sites):
    x,y,_,kind,length=struct.unpack_from('<HHfBB',data,off)
    off+=10+length
    off+=1+2*data[off]
    if i<towns:
        disk(x,y,5)
        ImageDraw.Draw(hard).ellipse((x-5,y-5,x+5,y+5),fill=1)
    else:
        for u,v in struct.iter_unpack('<HH',data[off:off+12]):
            disk(u,v,3)
            ImageDraw.Draw(hard).ellipse((u-3,v-3,u+3,v+3),fill=1)
        off+=12+4*(2*radius+1)
assert off+starts*12*2==len(data)
# Sample the identical two triangles per cell, with no interpolation across the diagonal.
u,v=np.arange(W,dtype='f')[None,:]/2.5,np.arange(H,dtype='f')[:,None]/2.5
x,y=u.astype(int),v.astype(int)
u,v=u-x,v-y
a,b,c,d=grid[y,x],grid[y,x+1],grid[y+1,x],grid[y+1,x+1]
z=np.where(u+v<=1,a*(1-u-v)+b*u+c*v,d*(u+v-1)+b*(1-v)+c*(1-u)).astype('f')
busy=np.asarray(blocked)|maximum_filter(np.asarray(roads),size=4)[::2,::2]
def clear(height,size,tolerance):
    return ((maximum_filter(busy,size,mode='constant',cval=1)==0)&
            (minimum_filter(z,size)>height)&(maximum_filter(z,size)-minimum_filter(z,size)<=tolerance))
town=clear(.13,3,.45)
busy=np.asarray(hard)|maximum_filter(np.asarray(roads),size=4)[::2,::2]
safe=clear(.13,3,.45)
land=bytearray(b'ZCL1'+np.packbits(safe,bitorder='little').tobytes())
for key,(radius,tree) in sorted(objects.items()):
    land.extend(struct.pack('<if',key,radius if tree else -radius))
print('Clearance',len(objects),safe.sum(),max(objects.values()))
(root/'Clearance.bytes').write_bytes(land)
# Walls are offset one cell south. Reserve the gate exit as well.
# Existing palace rendering covers paths beneath its courtyard. Keep the
# anchor off the road, and retain the physical obstacles across all walls.
busy=np.asarray(hard)
palace=np.roll(clear(.13,21,.65),-1,axis=0) & ~np.asarray(roads)[::2,::2].astype(bool)
palace &= np.roll(clear(.13,(5,7),.48),-13,axis=0)
palace[-16:]=False
assert palace.any() and town.any()
payload=b'ZOP1'+b''.join(np.packbits(m,bitorder='little').tobytes() for m in (palace,town))
assert len(payload)==960004
print('palace, town',palace.sum(),town.sum())
# Keep only retired bits, sorted for binary search when checking old saves.
# Pass the prior OpenPlots.bytes as an argument on the first rebake.
dest=root/'OpenPlots.bytes'
previous=Path(sys.argv[1]) if len(sys.argv)>1 else dest
if previous.exists():
    raw=previous.read_bytes()
    assert raw[:4] in (b'ZOP1',b'ZOP2') and len(raw)>=len(payload)
    old=np.unpackbits(np.frombuffer(raw,'u1',960000,4),bitorder='little')
    if raw[:4]==b'ZOP2':
        old[np.frombuffer(raw,'<u4',offset=960008)]=1
    retired=np.flatnonzero((old==1)&(np.unpackbits(np.frombuffer(payload,'u1',offset=4),bitorder='little')==0))
    payload=b'ZOP2'+payload[4:]+struct.pack('<I',len(retired))+retired.astype('<u4').tobytes()
    print('Legacy plots',len(retired))
dest.write_bytes(payload)
