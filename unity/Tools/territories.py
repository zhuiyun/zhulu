"""Bake only geography. RealmState supplies every ownership change at runtime."""
from pathlib import Path
import gzip,struct
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from scipy.ndimage import map_coordinates

ROOT=Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld'
W,H=1200,800

def sites():
    data=(ROOT/'Map4.bytes').read_bytes()
    magic,world,radius,_,towns,places=struct.unpack_from('<4sBBHHH',data)
    assert magic==b'ZLW1' and world==4
    i=12
    for k in range(towns+places):
        x,y=struct.unpack_from('<HH',data,i)
        yield x//2,y//2
        i+=10+data[i+9]
        i+=1+2*data[i]
        if k>=towns:i+=12+4*(radius*2+1)

def bake():
    heights=np.zeros((641,961),np.float32)
    for tile in range(16):
        a=gzip.decompress((ROOT/f'Stream/Relief4_{tile}.bytes').read_bytes())
        x,y=tile%4*240,tile//4*160
        heights[y:y+161,x:x+241]=np.frombuffer(a,'<i2',243*163,6).reshape(163,243)[1:-1,1:-1]
    plains=gzip.decompress((ROOT/'LivingPlains.bytes').read_bytes())
    heights+=np.frombuffer(plains,'<i2',heights.size,4).reshape(heights.shape)
    z=map_coordinates(heights/512,(np.indices((H,W))*2+1)/2.5,order=1)
    sea=np.unpackbits(np.frombuffer(plains[-480000:],np.uint8),bitorder='little').reshape(H*2,W*2)[1::2,1::2].copy()
    anchors=list(sites())
    seeds=np.array([y*W+x for x,y in anchors],np.int32)
    assert len(set(seeds))==len(seeds)<1023
    sea.flat[seeds]=0
    ids=np.arange(H*W,dtype=np.int32).reshape(H,W)
    edges=[]
    for dx,dy in [(1,0),(0,1),(1,1),(-1,1)]:
        a=ids[:H-dy,max(0,-dx):W-max(0,dx)].ravel()
        b=a+dy*W+dx
        cost=1+np.minimum(8,np.abs(z.flat[a]-z.flat[b])*1.6)+12*(sea.flat[a]+sea.flat[b])
        edges.append((a,b,cost*np.hypot(dx,dy)))
    a,b,c=(np.concatenate(g) for g in zip(*edges))
    graph=coo_matrix((c,(a,b)),shape=(W*H,W*H)).tocsr()
    _,_,src=dijkstra(graph,directed=False,indices=seeds,min_only=True,return_predecessors=True)
    index=np.zeros(W*H,dtype='<u2')
    index[seeds]=np.arange(1,len(seeds)+1)
    pixels=index[src].reshape(H,W)
    pixels[sea!=0]=0
    # Store one adjacent district only on the inner edge. Same-owner edges vanish at runtime.
    other=pixels.copy()
    for a,b in [(pixels[1:],other[:-1]),(pixels[:-1],other[1:]),(pixels[:,1:],other[:,:-1]),(pixels[:,:-1],other[:,1:])]:
        mask=(a!=0)&(a!=b)
        b[mask]=a[mask]
    payload=struct.pack('<4sHHH',b'ZTR1',W,H,len(anchors))+np.stack([pixels,other],axis=-1).astype('<u2').tobytes()
    (ROOT/'Territories.bytes').write_bytes(gzip.compress(payload,9,mtime=0))

if __name__=='__main__':bake()
