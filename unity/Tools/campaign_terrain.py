"""Grade the connected campaign roads and bake one terrain classification for gameplay.

All computations run on the whole map. Tiles sample the same road coverage and
ground height at their common borders, even if their neighbours have unloaded.
"""
from pathlib import Path
import gzip
from heapq import heappush, heappop
import struct
import numpy as np
from scipy.ndimage import (distance_transform_edt as distance, gaussian_filter,
                           label, maximum_filter, find_objects, binary_dilation, convolve)
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]/'Assets/Resources/ZhuluWorld/Stream'
WIDTH, HEIGHT = 2400, 1600
PLAIN, ROAD, DECK, HILL, BANK, CLIFF = range(6)
CREST = 128


def decks_and_spurs():
    decks, spurs = [], []
    for tile in range(16):
        raw = gzip.decompress((ROOT/f'CampaignProps4_{tile}.bytes').read_bytes())
        _,_,groups,count = struct.unpack_from('<4sBHH',raw)
        off = 9
        for _ in range(groups):
            names=[]
            for _ in range(2):
                n=raw[off]
                names.append(raw[off+1:off+1+n].decode())
                off+=n+1
            n=struct.unpack_from('<I',raw,off)[0]
            off+=4
            if names[0]=='Ridges' and not names[1].startswith('Boulder'):
                for x,_,z,_,sx,_,sz in struct.iter_unpack('<7f',raw[off:off+28*n]):
                    spurs.append((x,-z,max(sx,sz),names[1].startswith('Cliff')))
            off+=n*28
        for _ in range(count):
            n=struct.unpack_from('<H',raw,off)[0]
            off+=2
            decks.append(np.frombuffer(raw,'<f4',4*n,off).reshape(n,4).astype(float))
            off+=n*16
        assert off==len(raw)
    return decks,spurs


def limit_grade(h, step):
    # The lower envelope of cones (Manhattan distance) bounds both components
    # of the gradient. An axis step of .5 per 2.5 m gives a diagonal below 16°.
    for axis in (0,1):
        index=np.arange(h.shape[axis],dtype=float)*step
        if axis==0:
            index=index[:,None]
        h=np.minimum.accumulate(h-index,axis)+index
        h=np.flip(np.minimum.accumulate(np.flip(h+index,axis),axis),axis)-index
    return h


def land_path(source,goal,allowed):
    # Eight-way Dijkstra for the few isolated stretches. The same corner rule
    # as unit routing prevents a single diagonal pixel from becoming a crossing.
    h,w=source.shape
    margin=distance(allowed)
    weight=1+2*np.maximum(0,2.6-margin)
    queue=[]
    costs=np.full((h,w),np.inf)
    parent={}
    for y,x in np.argwhere(source):
        costs[y,x]=0
        heappush(queue,(0,int(y),int(x)))
    while queue:
        cost,y,x=heappop(queue)
        if cost>costs[y,x]:continue
        if goal[y,x]:
            path=np.zeros_like(allowed)
            while not source[y,x]:
                path[y,x]=True
                y,x=parent[y,x]
            path[y,x]=True
            return path
        for dy,dx in ((0,1),(0,-1),(1,0),(-1,0),(-1,1),(1,1),(1,-1),(-1,-1)):
            i,j=y+dy,x+dx
            if not(0<=i<h and 0<=j<w and allowed[i,j] and allowed[i,x] and allowed[y,j]): continue
            advance=cost+weight[i,j]*(1.414 if dx*dy else 1)
            if advance<costs[i,j]:
                costs[i,j]=advance
                parent[i,j]=(y,x)
                heappush(queue,(advance,i,j))
    return None


def thresholds(line):
    # The central three fifths of the deck remain clear of the stone rails.
    for a,b in ((0,1),(-1,-2)):
        x,y,h,r=line[a]
        dx,dy=line[a,:2]-line[b,:2]
        length=np.hypot(dx,dy)
        dx,dy=dx/length,dy/length
        for across in (-.6*r,0,.6*r):
            yield x-across*dy,y+across*dx,h,dx,dy


def triangle(x,y,pitch):
    # Match the two height triangles used for rendering and walking.
    u,v=x/pitch,y/pitch
    i,j=int(u),int(v)
    u-=i
    v-=j
    if u+v<=1:
        return ((j,i,1-u-v),(j,i+1,u),(j+1,i,v))
    return ((j+1,i+1,u+v-1),(j,i+1,1-v),(j+1,i,1-u))


def fit_abutments(bed,decks):
    # Several landings share coarse vertices at different elevations. Adjust
    # their interpolated heights together, keeping the measured decks fixed.
    ends=[(triangle(x,y,2.5),h-.052) for line in decks for x,y,h,_ in line[[0,-1]]]
    for _ in range(32):
        error=0.
        for corners,height in ends:
            diff=height-sum(bed[j,i]*w for j,i,w in corners)
            if abs(diff)<1e-6:continue
            error=max(error,abs(diff))
            shift=diff/sum(w*w for _,_,w in corners)
            for j,i,w in corners:
                bed[j,i]+=w*shift
        if error<1e-6:break
    else:
        raise ValueError('Incompatible bridge abutments',error)


def road_centres(network):
    # Two-pass Zhang-Suen thinning keeps junctions and reveals the cut
    # ends of variable-width brush strokes. Only examine occupied pixels.
    bits=(np.arange(256)[None,:]>>np.arange(8)[:,None])&1
    degree=bits.sum(axis=0)
    transitions=((bits==0)&(np.roll(bits,-1,axis=0)==1)).sum(axis=0)
    n,e,s,w=bits[::2]
    edge=(degree>=2)&(degree<=6)&(transitions==1)
    rules=(edge&(n*e*s==0)&(e*s*w==0),edge&(n*e*w==0)&(n*s*w==0))
    plane=np.pad(network.astype('u1'),1)
    width=plane.shape[1]
    pixels=plane.ravel()
    active=np.flatnonzero(pixels)
    while True:
        before=len(active)
        for drop in rules:
            codes=pixels[active-width].copy()
            for bit,d in enumerate((1-width,1,width+1,width,width-1,-1,-width-1),1):
                codes|=pixels[active+d]<<bit
            delete=drop[codes]
            pixels[active[delete]]=0
            active=active[~delete]
        if len(active)==before:
            return plane[1:-1,1:-1]


def approach_vector(network,y,x,r=8):
    # An uneven edge may produce a short side branch in the skeleton.
    # Ignore it if the actual full-width road goes off in both directions.
    pad=network[y-r:y+r+1,x-r:x+r+1]
    if pad.shape!=(2*r+1,2*r+1):return None
    yy,xx=np.ogrid[-r:r+1,-r:r+1]
    d=xx*xx+yy*yy
    areas,_=label(pad&(d<=r*r),np.ones((3,3)))
    ring=(areas==areas[r,r])&(d>=(r-1.45)**2)
    if not ring.any():return None
    rows,cols=np.nonzero(ring)
    rows,cols=rows-r,cols-r
    lengths=np.hypot(cols,rows)
    dx,dy=-(cols/lengths).mean(),-(rows/lengths).mean()
    if np.hypot(dx,dy)>.8:
        return dx,dy


def bank_connections(lanes,dry,span,destinations,protected):
    # A road cut by water may have an open end on either bank even when
    # both pieces already belong to the same global network.
    # Keep intentional approaches to sites, deposits, and measured decks.
    network=lanes|span
    spine=road_centres(network)
    ends=(spine==1)&(convolve(spine,np.ones((3,3),'u1'),mode='constant')==2)
    ends&=~destinations
    joined=0
    missing=[]
    for y,x in np.argwhere(ends):
        if not ends[y,x]:continue
        vector=approach_vector(network,y,x)
        if vector is None or approach_vector(network,y,x,6) is None:continue
        dx,dy=vector
        # Look along the bank and beyond the origin. Don't join the same
        # approach behind the cut end or create a hairpin beside the river.
        pad=72
        top,left=max(0,y-pad),max(0,x-pad)
        box=np.s_[top:y+pad+1,left:x+pad+1]
        road=lanes[box]
        origin=(y-top,x-left)
        v,u=np.ogrid[-origin[0]:road.shape[0]-origin[0],-origin[1]:road.shape[1]-origin[1]]
        r=np.hypot(u,v)
        forward=dx*u+dy*v
        approach,_=label(road&(r<18),np.ones((3,3)))
        inbound=approach==approach[origin]
        goal=road&~inbound&(r<=pad)
        start=r==0
        extension=None
        # Pair both ends of a severed road around the same headwater.
        # Otherwise the first join can leave a short stub on the other side
        # which then makes a second, nearly parallel return lane.
        opposite=ends[box]&~inbound&(r<=14)
        if opposite.any():
            free=dry[box]&(~protected[box]|road)&(r<=21)
            extension=land_path(start,opposite&free,free)
            if extension is not None and extension.sum()>30:extension=None
        lateral=np.abs(u*dy-v*dx)
        blocked=binary_dilation(inbound,iterations=2)&(r>4)
        for reach,side in ((24,.58),(44,.82),(72,.93),(72,1.)):
            if extension is not None:break
            free=dry[box]&(~protected[box]|road)&(r<=reach)
            free&=(forward>=-r*side-1)
            if side==1.:
                goal=road&(lateral>4.5)&(r>=6)
                free&=~((r>4)&(lateral<3)&(forward<0))
            else:free&=~blocked
            if not (goal&free).any():continue
            extension=land_path(start,goal&free,free)
        if extension is None:
            missing.append((int(x),int(y)))
            continue
        # Round the shoulder around the actual centreline. At each bend
        # keep both axial cells of a diagonal step walkable on dry land.
        shoulder=distance(~extension)<=1.5
        smooth=gaussian_filter((shoulder|road).astype('f'),1.58)>.36
        path=(smooth|shoulder)&binary_dilation(extension,iterations=4)&dry[box]&~protected[box]
        path|=extension
        road|=path
        network[box]|=path
        ends[box]&=~extension
        joined+=1
    return joined,missing


def road_mask(ink,wet,decks,goals,preserve):
    # Compute coverage on the same 1.25-unit lattice as the refined 3D ground.
    # Protect the entire measured bridge span from filling with earth.
    def sample_cells(values):
        rows=np.minimum(HEIGHT-1,np.rint(np.arange(1281)*1.25).astype(int))
        cols=np.minimum(WIDTH-1,np.rint(np.arange(1921)*1.25).astype(int))
        return values[rows[:,None],cols]
    bank=Image.new('L',(WIDTH,HEIGHT))
    draw=ImageDraw.Draw(bank)
    span=Image.new('L',(WIDTH,HEIGHT))
    deck=ImageDraw.Draw(span)
    for line in decks:
        for x,y,_,r in line:
            deck.ellipse((x-r,y-r,x+r,y+r),fill=1)
        for j in (0,-1):
            x,y,h,r=line[j]
            # Extend into the dry approach in line with the actual end planks.
            dx,dy=line[j,:2]-line[1 if j==0 else -2,:2]
            scale=1/np.hypot(dx,dy)
            draw.line((x-dx*scale,y-dy*scale,x+dx*scale*4,y+dy*scale*4),fill=1,width=3)
    source=np.maximum(np.asarray(ink),np.asarray(bank))
    bridges=sample_cells(np.asarray(span))!=0
    water=sample_cells(wet)
    approaches=sample_cells(np.asarray(bank))!=0
    # A sample rounded to the nearest grid point can still miss the clipped
    # road triangle. Overlap the end plank and the first dry step on land.
    for line in decks:
        for x,y,_,dx,dy in thresholds(line):
            for step in (0,.6,1.2):
                for j,i,_ in triangle(x+step*dx,y+step*dy,1.25):
                    if not water[j,i]:
                        approaches[j,i]=True
    bridges&=~approaches
    dry=~water & ~bridges
    lanes=sample_cells(gaussian_filter(source.astype('f'),.67))>.35
    lanes=(lanes|approaches)&dry
    # Some old brush strokes end on two opposite banks. Find a short dry
    # route around the headwater instead of joining them through the river.
    # Never connect an island by drawing an artificial causeway.
    network=lanes|bridges
    components,count=label(network)
    islands,_=label(~water)
    sizes=np.bincount(components.ravel())
    largest={}
    pieces=list(enumerate(find_objects(components),1))
    pieces.sort(key=lambda p:-sizes[p[0]])
    linked=np.zeros_like(lanes)
    for idx,box in pieces:
        part=components[box]==idx
        island=islands[box][part][0]
        if island not in largest:
            largest[island]=idx
            linked[box]|=part
            continue
        # Keep the search local. Extra width lets the path bend inland
        # instead of cutting through a single narrow shoreline pixel.
        for pad in (24,64,128):
            window=tuple(slice(max(0,axis.start-pad),axis.stop+pad) for axis in box)
            goal=linked[window]&(islands[window]==island)
            if not np.any(goal):continue
            stitch=land_path(components[window]==idx,goal,~water[window])
            if stitch is None:continue
            add=binary_dilation(stitch,iterations=2)&dry[window]
            lanes[window]|=add
            linked[window]|=add|(components[window]==idx)
            break
        else:
            if not np.any(part & bridges[box]) and part.sum()<24: lanes[box][part]=False
            else: raise ValueError('Unconnected road',box)
    # Do not retain single-triangle scraps left behind by the vector clipping.
    parts,_=label(lanes|bridges)
    lanes &= np.bincount(parts.ravel())[parts]>=8
    # Recheck after each pass. Joining two cut roads can reveal a much
    # shorter branch of the same fork. Never fill a river with road here.
    destinations=(sample_cells(goals)!=0)|bridges
    protected=sample_cells(preserve)!=0
    original=lanes.copy()
    total=0
    for _ in range(4):
        joined,missing=bank_connections(lanes,dry,bridges,destinations,protected)
        if not joined:break
        total+=joined
    if joined or missing:
        raise ValueError('Unfinished bank connections on road grid',missing)
    assert not np.any((lanes&~original)&(~dry|protected))
    print('Rejoined bank approaches',total,'added samples',int((lanes&~original).sum()))
    # Smooth the signed distance to the shoulder before cutting the terrain
    # triangles. Keep every original inside/outside classification, including
    # one-sample paths and the protected dry approach to each measured deck.
    edge=gaussian_filter(distance(lanes)-distance(~lanes),.74)
    field=127.5+88*np.where(lanes,np.maximum(.195,edge),np.minimum(-.195,edge))
    field[bridges|water]=0
    return np.rint(np.clip(field,0,255)).astype('u1'),np.asarray(span)!=0


def grade_roads(graded,mask,decks):
    # Pin both banks at the real bridge elevation. The road surface is a
    # little above the bed, which also leaves room for the close paving.
    pins=np.full_like(graded,np.inf,dtype=float)
    ceiling=np.full_like(pins,np.inf)
    for line in decks:
        for x,y,h,r in line:
            u,v=int(x/2.5),int(y/2.5)
            box=np.s_[v:v+2,u:u+2]
            ceiling[box]=np.minimum(ceiling[box],max(.085,h-.052))
        for x,y,h,_,_ in thresholds(line):
            for j,i,_ in triangle(x,y,2.5):
                pins[j,i]=min(pins[j,i],max(.085,h-.052))
                ceiling[j,i]=min(ceiling[j,i],pins[j,i])
    near=maximum_filter(mask,5)[::2,::2]>127
    near|=np.isfinite(pins)
    dist=distance(~near)
    # Interpolate dry earth into the crowns of the real road and ramps. Only
    # the inner corridor may touch the crossing; keep open water outside it.
    fit=gaussian_filter(graded.astype(float),1.15)
    target=np.maximum(.14,fit)
    target=.5*(limit_grade(target,.5)-limit_grade(-target,.5))
    bottom=-limit_grade(np.where(np.isfinite(pins),-pins,np.inf),.5)
    # At the river preserve submerged coarse corners beyond the carriageway.
    # Fade from the bridge abutment by the same grade as the road, so a bank
    # constraint cannot force a step in the middle of a ramp.
    shore=(graded<=0)&~(maximum_filter(mask,3)[::2,::2]>127)
    ceiling[shore]=np.minimum(ceiling[shore],np.maximum(-.025,bottom[shore]))
    top=limit_grade(ceiling,.5)
    target=np.minimum(top,np.maximum(target,bottom))
    blend=np.clip((6.0-dist)/4.5,0,1)
    blend*=blend*(3-2*blend)
    # The 5x5 dilation covers both endpoints of every ground edge cut by
    # the road. An additional cell protects the supporting triangle corners.
    bed=graded+(target-graded)*blend
    bed=np.minimum(bed,ceiling)
    bed=np.where((graded<=0)&~near,graded,bed)
    fit_abutments(bed,decks)
    return np.rint(bed*512)/512


def travel_map(height,mask,span,spurs,guard,wet):
    # A unit cell is shared by local commands, AI, and observation. The high
    # bit identifies a retained outcrop without using a second lookup map.
    dy,dx=np.gradient(height)
    slope=np.hypot(dx,dy)
    area=np.zeros(height.shape,'u1')
    area[(slope>.24)|(height>11)]=HILL
    area[height<.55]=BANK
    area[slope>.78]=CLIFF
    road=mask[np.rint(np.arange(HEIGHT)*.8).astype(int)[:,None],np.rint(np.arange(WIDTH)*.8).astype(int)]>127
    area[road & ~wet]=ROAD
    area[span]=DECK
    free=distance(~(guard.astype(bool)|wet|road|span))
    # Only unoccupied mountain shoulders can receive rock meshes. Previously
    # the entire set was removed whenever even a tiny grade change occurred.
    for x,y,size,cliff in spurs:
        u,v=int(x),int(y)
        if free[v,u]<max(4.2,size*5.4) or height[v,u]<2.6: continue
        r=max(1.6,size*(2.3 if cliff else 3.9))
        k=int(np.ceil(r))
        dy,dx=np.ogrid[-k:k+1,-k:k+1]
        patch=area[v-k:v+k+1,u-k:u+k+1]
        if patch.shape!=(2*k+1,2*k+1): continue
        keep=(dx*dx+dy*dy)<=r*r
        patch[keep]=(patch[keep]&CREST)|CLIFF
        area[v,u]|=CREST
    print('Ground classes',np.bincount((area&127).ravel()),'summits',np.count_nonzero(area&CREST))
    return area
