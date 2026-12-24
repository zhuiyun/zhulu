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


delta=np.frombuffer(gzip.decompress((root/'LivingPlains.bytes').read_bytes()),'<i2',641*961,4).reshape(641,961)/512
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
    rgb=np.empty((H,W,3),'uint8')
    for i,colors in enumerate(((30,37,90,217,151,122,104,102,155,243),(135,178,209,197,186,176,158,141,163,246),(181,200,204,128,74,69,73,88,159,245))):
        rgb[:,:,i]=np.clip(np.interp(field,[-3,-.9,0,.2,.8,4,9,15,23,30],colors)*shade,0,255)
    from autumn_ground import palette
    for y in range(0,H,128):
        sl=slice(y,y+128)
        weight=np.clip((field[sl]-.22)*2,0,1)*np.clip((18-field[sl])/9,0,1)*.94
        land=palette(np.arange(W)[None,:]/scale,np.arange(y,y+128)[:,None]/scale)
        rgb[sl]=np.clip(rgb[sl]*(1-weight[...,None])+land*(shade[sl]*weight)[...,None],0,255)
    image=Image.fromarray(rgb)
    draw=ImageDraw.Draw(image)
    for i in range(16):
        for j,(v,f,c) in enumerate(layers(i)):
            if j==1:continue
            if j>2:break
            points=[tuple(q) for q in np.rint(v[:,:2]*scale).astype(int).tolist()]
            for a,b,c in f:
                if j==2:
                    draw.polygon([points[a],points[b],points[c]],'#f8dab0')
                else:
                    draw.polygon([points[a],points[b],points[c]],'#279e98')
    omit=hidden()
    def dot(x,y,r,c):
        draw.ellipse((x-r,y-r,x+r,y+r),c)
    for i in range(16):
        for g,k,x,y,h,yaw,s,t,u in props(i):
            if not visible(g,k,x,y,omit):continue
            if g=='Ridges' and not k.startswith('Boulder') and sample(delta,x,y)<-.125:continue
            x,y=x*scale,y*scale
            if g=='Canopy':
                r=max(1,s*3.5)
                dot(x+1,y+1,r,'#66613c')
                dot(x,y,r,'#437445' if k not in ('Gold','Maple','Birch') else '#cd782d')
                warm=k in ('Gold','Maple','Birch')
                dot(x-r*.30,y-r*.15,r*.65,'#81a23c' if not warm else '#ed9234')
                dot(x+r*.24,y-r*.24,r*.54,'#a2bd4b' if not warm else '#ffc34b')
            elif g=='Ridges' and not k.startswith('Boulder'):
                r=max(2,s*(6 if k.startswith('Cliff') else 9))
                dot(x,y,r,'#847771')
                dot(x-r*.18,y-r*.16,r*.76,'#bfab98')
                dot(x-r*.25,y-r*.25,r*.51,'#f7f7ea' if k.startswith('Snow') else '#96aa4b')
            elif k.startswith('Field'):
                draw.rounded_rectangle((x-s*6,y-u*4,x+s*6,y+u*4),2,'#f4c342','#ab712e')
            elif k in ('ArchBridge','Bridge','BridgeCreek'):
                a=np.deg2rad(yaw)
                dx,dy=np.cos(a)*s*8,np.sin(a)*s*8
                for w,c in [(9,'#927d64'),(6,'#eedbc2' if k=='ArchBridge' else '#e8ac64')]:
                    draw.line((x-dx,y-dy,x+dx,y+dy),c,w)
    target=stream/'CampaignOverview.bytes'
    image.quantize(colors=224,dither=Image.Dither.NONE).save(target,'PNG',optimize=True)
    print(target,target.stat().st_size)


if __name__=='__main__':
    overview()
