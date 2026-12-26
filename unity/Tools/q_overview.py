"""Rebake the campaign strategy view from game packets. Requires NumPy and Pillow."""
from pathlib import Path
import numpy as np, gzip,struct
root=Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld'
stream=root/'Stream'
def props(i):
 d=gzip.decompress((stream/f'CampaignProps4_{i}.bytes').read_bytes())
 _,_,n,b=struct.unpack_from('<4sBHH',d)
 f=9
 for _ in range(n):
  a=d[f];g=d[f+1:f+1+a].decode();f+=a+1
  a=d[f];k=d[f+1:f+1+a].decode();f+=a+1
  a=struct.unpack_from('<i',d,f)[0];f+=4
  for x,h,z,r,s,t,u in struct.iter_unpack('<7f',d[f:f+28*a]): yield g,k,x,-z,h,r,s,t,u
  f+=28*a
def key(x,y):return round(y*4)*9600+round(x*4)
rows=np.frombuffer((root/'Clearance.bytes').read_bytes(),dtype=[('idx','<i4'),('v','<f4')],offset=480004)


terrain_data=gzip.decompress((root/'LivingPlains.bytes').read_bytes())
delta=np.frombuffer(terrain_data,'<i2',641*961,4).reshape(641,961)/512
def sample(arr,x,y):
 u=np.clip(np.array(x)*.4,0,959.99999);v=np.clip(np.array(y)*.4,0,639.99999)
 i=u.astype(int);j=v.astype(int);u-=i;v-=j
 return np.where(u+v<=1,arr[j,i]*(1-u-v)+arr[j,i+1]*u+arr[j+1,i]*v,arr[j+1,i+1]*(u+v-1)+arr[j+1,i]*(1-u)+arr[j,i+1]*(1-v))
def layers(i):
 d=gzip.decompress((stream/f'Relief4_{i}.bytes').read_bytes())
 off=6+243*163*2
 for j in range(5):
  n,f=struct.unpack_from('<ii',d,off);off+=8
  v=np.frombuffer(d,'<u2',n*3,off).reshape(n,3).astype(float)
  v[:,:2]=(v[:,:2]-2000)/100+[i%4*600,i//4*400]
  v[:,2]=(v[:,2]+32768)%65536/512-64
  off+=6*n
  ix=np.frombuffer(d,dtype=[('f','<u2',3),('c','u1',3)],count=f,offset=off)
  off+=9*f
  yield v,ix['f'],ix['c']
 assert off==len(d)
def terrain():
 a=np.zeros_like(delta)
 for i in range(16):
  d=gzip.decompress((stream/f'Relief4_{i}.bytes').read_bytes());x=i%4*240;y=i//4*160
  a[y:y+161,x:x+241]=np.frombuffer(d,'<i2',243*163,6).reshape(163,243)[1:-1,1:-1]/512
 return a+delta
def hidden():
 # Match RealmState.GroveMask, including neighbours across tile edges.
 trees=set(map(int,rows['idx'][rows['v']>0]))
 bins={}
 for k in trees:
  bins.setdefault((k%9600//32,k//9600//32),[]).append(k)
 hide=trees.copy()
 for (a,b),items in bins.items():
  near=[k for i in range(a-1,a+2) for j in range(b-1,b+2) for k in bins.get((i,j),())]
  for k in items:
   group=[n for n in near if (n%9600-k%9600)**2+(n//9600-k//9600)**2<=576]
   if len(group)>=3: hide.difference_update(group)
 b=rows['idx'][rows['v']<0]
 hide.update(k for k in map(int,b) if ((k*2654435761)&0xffffffff)>>30!=0)
 return hide
def visible(g,k,x,y,mask):
 idx=key(x,y)
 if (g=='Canopy' or k.startswith('Boulder') or g=='Herbs' and not k.startswith('Field')) and idx in mask:return False
 if k.startswith(('Shoal','Shingle','Foreshore')) and ((idx*2654435761)&0xffffffff)>>30!=0:return False
 return True
def overview():
    # Bake a north-up strategy texture directly from world-space height, water,
    # road triangles and vegetation. Never derive it from a zoomed screenshot.
    from PIL import Image,ImageDraw
    scale=1.6
    W,H=3840,2560
    heights=terrain()
    field=np.empty((H,W),dtype=np.float32)
    for y in range(0,H,128):
        field[y:y+128]=sample(heights,np.arange(W)[None,:]/scale,np.arange(y,y+128)[:,None]/scale)
    dy,dx=np.gradient(field)
    shade=np.clip(1+dx*.38+dy*.45,.68,1.21)
    # Use exactly the same graded corner colours and diagonal as WorldSurface.
    pigment=np.empty((641,961,3),'uint8')
    for i in range(16):
        u,v=i%4*240,i//4*160
        tile=np.fromfile(stream/f'CampaignGround4_{i}.bytes','u1').reshape(161,241,3)
        pigment[v:v+161,u:u+241]=tile
    rgb=np.empty((H,W,3),'uint8')
    for y in range(0,H,128):
        sl=slice(y,y+128)
        for channel in range(3):
            base=sample(pigment[:,:,channel],np.arange(W)[None,:]/scale,np.arange(y,y+128)[:,None]/scale)
            rgb[sl,:,channel]=np.clip(base*shade[sl],0,255)
    if terrain_data[:4]!=b'ZLP2':raise ValueError('Run living_plains.py first')
    offset=4+641*961*2
    coverage=np.frombuffer(terrain_data,'u1',1281*1921,offset).reshape(1281,1921)
    travel=np.frombuffer(terrain_data,'u1',2400*1600,offset+coverage.size).reshape(1600,2400)
    # Follow the new riverbed and the road mesh's clipped 1.25 m diagonal.
    # Reusing the original ungraded road triangles would reintroduce gaps.
    for y in range(0,H,128):
        sl=slice(y,y+128)
        x0=np.arange(W)[None,:]/scale
        y0=np.arange(y,y+128)[:,None]/scale
        depth=np.maximum(0,-field[sl])
        water=field[sl]<=0
        bank=np.clip(1-depth*.54,0,1)
        bank*=bank*(3-2*bank)
        ripple=1.8*np.cos(.26*x0+.92*y0)+2.3*np.sin(.084*x0-.29*y0)
        u=x0*.8;v=y0*.8
        a=u.astype(int);b=v.astype(int)
        u-=a;v-=b
        road=np.where(u+v<=1,coverage[b,a]*(1-u-v)+coverage[b,a+1]*u+coverage[b+1,a]*v,
                      coverage[b+1,a+1]*(u+v-1)+coverage[b+1,a]*(1-u)+coverage[b,a+1]*(1-v))
        alpha=np.clip((road-88)/79,0,1)
        center=np.clip((road-119)/96,0,1)
        for ch,(deep,shallows,verge,track) in enumerate(zip((34,152,176),(112,220,209),(203,173,96),(248,213,155))):
            tint=deep+(shallows-deep)*bank+ripple
            value=np.where(water,tint,rgb[sl,:,ch])
            path=(verge+center*(track-verge))*np.clip(shade[sl],.9,1.055)
            rgb[sl,:,ch]=np.clip(value+(path-value)*alpha,0,255)
    image=Image.fromarray(rgb)
    draw=ImageDraw.Draw(image)
    omit=hidden()
    def dot(x,y,r,c):
        draw.ellipse((x-r,y-r,x+r,y+r),c)
    for i in range(16):
        for g,k,x,y,h,yaw,s,t,u in props(i):
            if not visible(g,k,x,y,omit):continue
            if g=='Ridges' and not k.startswith('Boulder') and not (travel[int(y),int(x)]&128):continue
            x,y=x*scale,y*scale
            if g=='Canopy':
                r=max(1,s*3.5)
                dot(x+1,y+1,r,'#638452')
                dot(x,y,r,'#33775a' if k not in ('Maple','Birch') else '#d47070')
                warm=k in ('Maple','Birch')
                dot(x-r*.30,y-r*.15,r*.65,'#69a849' if not warm else '#ff9c97')
                dot(x+r*.24,y-r*.24,r*.54,'#a8d75e' if not warm else '#ffcdc4')
            elif g=='Ridges' and not k.startswith('Boulder'):
                r=max(2,s*(6 if k.startswith('Cliff') else 9))
                for dx,dy,size in [(-.59,-.05,.54),(.56,.03,.64),(0,-.14,.90)]:
                    a,b,q=x+r*dx,y+r*dy,r*size
                    draw.polygon([(a-q,b+q*.39),(a-q*.33,b-q*.65),(a+q*.32,b-q*.53),
                                  (a+q,b+q*.36),(a+q*.13,b+q*.71)],'#437775')
                    draw.polygon([(a-q,b+q*.39),(a-q*.33,b-q*.65),(a+q*.12,b-q*.49),
                                  (a-q*.14,b+q*.47)],'#86b2a0')
                    draw.ellipse((a-q*.46,b-q*.76,a+q*.27,b-q*.31),
                                 '#f7f7ea' if k.startswith('Snow') else '#a4ba61')
            elif k.startswith('Field'):
                draw.rounded_rectangle((x-s*6,y-u*4,x+s*6,y+u*4),2,'#f4c342','#ab712e')
    # Paint the actual measured deck, including curved trestles. The profile
    # carries the full span and tapers into the two bank approaches.
    for i in range(16):
        d=gzip.decompress((stream/f'CampaignProps4_{i}.bytes').read_bytes())
        _,_,n,count=struct.unpack_from('<4sBHH',d)
        at=9
        for _ in range(n):
            for _ in range(2): at+=1+d[at]
            at+=4+28*struct.unpack_from('<I',d,at)[0]
        for _ in range(count):
            n=struct.unpack_from('<H',d,at)[0];at+=2
            profile=list(struct.iter_unpack('<4f',d[at:at+n*16]));at+=n*16
            for extra,c in ((2,'#827960'),(0,'#fff1c9')):
                for start,end in zip(profile,profile[1:]):
                    x,y,_,r=start
                    draw.line((x*scale,y*scale,end[0]*scale,end[1]*scale),c,max(2,round(2*scale*r)+extra))
    target=stream/'CampaignOverview.bytes'
    image.quantize(colors=224,dither=Image.Dither.NONE).save(target,'PNG',optimize=True)
    print(target,target.stat().st_size)


if __name__=='__main__':
    overview()
