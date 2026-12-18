"""Blender linked stands, farms, outcrops and riparian vegetation."""
from collections import defaultdict
from random import Random
from math import sqrt, pi, tau, cos, sin, atan2, hypot, floor
import bpy
import numpy as np
from empire_land import sample


def _stand(key, geometry, collection, points):
    # Every stand is editable as a point mesh. Alt-RMB / edit a point or change
    # the source mesh in Object Info to re-dress an entire region.
    source = bpy.data.objects.new('Source.'+key,geometry)
    source.use_fake_user=True
    source['species']=key
    graph=bpy.data.node_groups.new('Scatter.'+key,'GeometryNodeTree')
    graph.interface.new_socket(name='Geometry', in_out='INPUT', socket_type='NodeSocketGeometry')
    graph.interface.new_socket(name='Geometry', in_out='OUTPUT', socket_type='NodeSocketGeometry')
    def node(name,x,y):
        n=graph.nodes.new(name)
        n.location=(x,y)
        return n
    place=node('GeometryNodeInstanceOnPoints',-30,60)
    shape=node('GeometryNodeObjectInfo',-360,-30)
    shape.inputs['Object'].default_value=source
    shape.inputs['As Instance'].default_value=True
    graph.links.new(node('NodeGroupInput',-360,150).outputs['Geometry'],place.inputs['Points'])
    graph.links.new(shape.outputs['Geometry'],place.inputs['Instance'])
    graph.links.new(place.outputs['Instances'],node('NodeGroupOutput',210,60).inputs['Geometry'])
    for k,y in [('Scale',-360),('Rotation',-550)]:
        attr=node('GeometryNodeInputNamedAttribute',-360,y)
        attr.data_type='FLOAT_VECTOR'
        attr.inputs['Name'].default_value=k
        graph.links.new(attr.outputs['Attribute'],place.inputs[k])
    chunks=defaultdict(list)
    for p in points: chunks[min(3,int(p[0]//600))+4*min(3,int(-p[1]//400))].append(p)
    for i,rows in chunks.items():
        name=f'Patch.{key}.{i:02}'
        m=bpy.data.meshes.new(name)
        values=np.array(rows,dtype=np.float32)
        m.vertices.add(len(rows))
        m.vertices.foreach_set('co',values[:,:3].ravel())
        for k,v in [('Scale',values[:,4:]),('Rotation',values[:,[3]]*[0,0,1])]:
            layer=m.attributes.new(k,'FLOAT_VECTOR','POINT')
            layer.data.foreach_set('vector',v.astype(np.float32).ravel())
        m.update()
        o=bpy.data.objects.new(name,m)
        o['species']=key
        collection.objects.link(o)
        o.modifiers.new('Instances','NODES').node_group=graph


def scatter(grid,records,sites,clear,dest,assets):
    rng=Random(90129)
    choose,rand,ran=rng.choice,rng.uniform,rng.random
    stands=defaultdict(list)
    taken=defaultdict(list)
    def place(key,x,y,z,size,angle=None,stretch=1):
        stands[key].append((2*x,-2*y,z,rand(0,tau) if angle is None else angle,size,size,size*stretch))
    def occupied(x,y,r,save=False):
        i,j=int(x//5),int(y//5)
        if save:
            taken[i,j].append((x,y,r))
            return
        return any((x-a)**2+(y-b)**2<(r+d)**2 for u in range(i-1,i+2) for v in range(j-1,j+2) for a,b,d in taken.get((u,v),()))
    # Row crops follow the orientation of each settlement. The land must
    # support its whole footprint. Reject nearby rivers and steep grades.
    for (key,rot,scale),(u,v,*_) in zip(sites,records):
        if key not in ('City','Village','Farm','Stable','Market'):continue
        angle=-rot*pi/180
        a,b=cos(angle),sin(angle)
        for i in range(-3,4):
            for j in range(-4,5):
                if not (2<=abs(i)+abs(j)<=5) or ran()>(.73 if key=='Farm' else .46): continue
                x=u+i*4.1*a+j*2.58*b
                y=v-i*4.1*b+j*2.58*a
                if not (3<x<1197 and 3<y<797) or not clear(x,y,1.73) or occupied(x,y,1.25):continue
                h=[sample(grid,x+s*a+t*b,y-s*b+t*a) for s in (-1.96,0,1.96) for t in (-1.2,0,1.2)]
                if min(h)<.18 or max(h)-min(h)>.46:continue
                crop=choose(['FieldGold','FieldRice','FieldGold','FieldTea','FieldFarm'])
                place(crop,x,y,max(h)-.01,.99,angle)
                occupied(x,y,1.83,True)
    for _ in range(19000):
        x,y=rand(4,1196),rand(4,796)
        h=sample(grid,x,y)
        if h<5.4:continue
        dx=sample(grid,x+1,y)-sample(grid,x-1,y)
        dy=sample(grid,x,y+1)-sample(grid,x,y-1)
        steep=hypot(dx,dy)/4
        if h>22 and steep<.32 and ran()<.82:
            kind=choose(('SnowA','SnowB') if h>32 else ('PeakA','PeakB'))
            s=rand(.55,1.39)
            radius=3.05*s
            angle=None
        elif steep>.31:
            kind=choose(('CliffA','CliffB','CliffC'))
            s=rand(.63,1.39)
            radius=2.85*s
            angle=atan2(-dx,-dy)+rand(-.16,.16)
        else:continue
        if clear(x,y,radius) and not occupied(x,y,radius*.78):
            place(kind,x,y,h-s*.72,s,angle,rand(.86,1.36))
            occupied(x,y,radius*.78,True)
    # Scattered stands follow a continuous density field across tile seams.
    def biome(x,y):
        return (sin(.09*x+.038*y+1.61*sin(y*.12))+.81*sin(y*.154-x*.071)
                +.84*cos(.32*x+.23*y)+.47*cos(.51*x-.45*y)+.62*sin(.025*x+.028*y))
    for _ in range(215000):
        x,y=rand(1,1199),rand(1,799)
        h=sample(grid,x,y)
        if h<.085 or h>34:continue
        humid=h<.88
        high=h>12
        d=biome(x,y)
        if d+ran()*.95 < (.28 if humid else .99 if high else 1.16) and ran()>.045:continue
        s=rand(.48,1.17)
        r=s*.92
        if occupied(x,y,r) or not clear(x,y,r*.72):continue
        kind=choose(('Willow','Bamboo','Willow','Green','Elm') if humid else
                    ('OldPine','Pine','OldPine','Pine','Pine','Gold') if high else
                    ('Bamboo','Elm','Green','Willow','Bamboo') if x>690 and y>415 else
                    ('Maple','Gold','Green','Elm','Maple') if cos(x*.046-y*.031)>.55 else
                    ('Pine','Elm','Green','Bamboo','Green','Gold','OldPine'))
        if ran()<.085:kind=choose(('BoulderA','BoulderB','BoulderC'))
        place(kind,x,y,h-s*(.42 if kind.startswith('Boulder') else .115),s,None,rand(.86,1.22))
        occupied(x,y,r,True)
    # Detail clusters, with small individual offsets and different heights.
    for _ in range(38000):
        a,b=rand(1,1199),rand(1,799)
        h=sample(grid,a,b)
        if h<-.07 or h>26 or (h>.62 and biome(a,b)<.18 and ran()>.24):continue
        for _ in range(rng.randint(2,5)):
            x,y=a+rand(-.97,.97),b+rand(-.97,.97)
            z=sample(grid,x,y)
            if z<-.12 or not clear(x,y,.23) or occupied(x,y,.09):continue
            key=choose(('ShoalA','Reeds','Reeds','ShoalB','Reeds') if z<.33 else
                       ('Shrub','Brush','Flowers','Shrub','Flowers','BoulderA','Brush','ShoalB'))
            s=rand(.45,1) if key.startswith(('Shoal','Boulder')) else rand(.52,1.24)
            place(key,x,y,z-.075*s,s)
            occupied(x,y,.24*s,True)
    # Delineate the outer rim of the home settlement, never plant inside.
    for _ in range(160):
        angle=rand(0,tau)
        d=rand(8.72,14)
        x,y=186+d*sin(angle),450+d*cos(angle)
        if occupied(x,y,.52) or not clear(x,y,.38):continue
        place(choose(('Pine','Green','Maple','Bamboo','Gold','Brush','Shrub')),x,y,sample(grid,x,y)-.10,rand(.49,.87))
        occupied(x,y,.55,True)
    # Fine grass and flowering verge details are separate from mature trees.
    # They stay low enough to leave the whole buildable area usable.
    for _ in range(42000):
        x,y=rand(1,1199),rand(1,799)
        z=sample(grid,x,y)
        if not (.08<z<13) or not clear(x,y,.09):continue
        place('Tuft',x,y,z-.03,rand(.41,1.16))
    for _ in range(520):
        a=rand(0,tau)
        r=sqrt(rand(2.47**2,9.53**2))
        dx,dy=r*cos(a),r*sin(a)
        if abs(dy)<.8 or (dx>0 and abs(dy)<(dx*.7+1.9)):continue
        x,y=186+dx,450+dy
        if ran()<.32 or occupied(x,y,.22):continue
        place(choose(('Tuft','Tuft','Tuft','Flowers')),x,y,sample(grid,x,y)-.018,rand(.24,.67))
        occupied(x,y,.23,True)
    print('INSTANCE GROUPS' ,sum(map(len,stands.values())),{k:len(v) for k,v in stands.items()},flush=True)
    for key,points in stands.items(): _stand(key,assets[key],dest,points)
    return stands


def tuft(mesh):
    v,t,c=[],[],[]
    rng=Random(66)
    for j in range(32):
        a=rng.uniform(0,tau)
        b=rng.uniform(0,tau)
        r=rng.uniform(0,.93)
        x,y=r*cos(b),r*sin(b)
        h=rng.uniform(.21,.52)*(1-r*.42)
        w=rng.uniform(.028,.063)
        k=len(v)
        v.extend([(x+w*cos(a),y+w*sin(a),-.06),(x-w*cos(a),y-w*sin(a),-.06),
                  (x+h*.58*sin(a),y-h*.58*cos(a),h)])
        t.append((k,k+1,k+2))
        c.extend([rng.choice([(132,161,69),(105,146,62),(161,176,76),(185,192,93)])])
    return mesh('Flora.Tuft',np.array(v),np.array(t),np.array(c))
