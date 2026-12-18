"""Procedural Blender materials for the natural-light map review master."""
import bpy
from functools import lru_cache

def connect(t,a,b):
    if hasattr(a,'is_output'):t.links.new(a,b)
    else:b.default_value=a
def make(t,key,x,y):
    node=t.nodes.new('ShaderNode'+key)
    node.location=(x,y)
    return node

@lru_cache(None)
def shader(kind):
    m=bpy.data.materials.new('Landscape · '+kind)
    m.use_nodes=True
    t=m.node_tree
    s=t.nodes['Principled BSDF']
    s.location=(580,260)
    out=t.nodes['Material Output']
    out.location=(920,270)
    a=make(t,'VertexColor',-1250,630)
    a.layer_name='Albedo'
    col=a.outputs['Color']
    geo=make(t,'NewGeometry',-1800,-20)
    pos=geo.outputs['Position']
    def noise(scale,detail,x,y,coords=None,rough=.62,dist=.12):
        n=make(t,'TexNoise',x,y)
        n.inputs['Scale'].default_value=scale
        n.inputs['Detail'].default_value=detail
        n.inputs['Roughness'].default_value=rough
        n.inputs['Distortion'].default_value=dist
        connect(t,pos if coords is None else coords,n.inputs['Vector'])
        return n.outputs['Fac']
    def ramp(value,x,y,*stops):
        n=make(t,'ValToRGB',x,y)
        r=n.color_ramp
        for i,(v,c) in enumerate(stops):
            e=r.elements[i] if i<2 else r.elements.new(v)
            e.position=v
            if type(c) in (float,int):c=[c]*3
            e.color=(*c,1)
        connect(t,value,n.inputs[0])
        return n.outputs[0]
    def mix(key,fac,a,b,x,y):
        n=make(t,'MixRGB',x,y)
        n.blend_type=key
        for i,z in enumerate((fac,a,b)):connect(t,z,n.inputs[i])
        return n.outputs[0]
    def bump(val,strength,distance,x,y,normal=None):
        n=make(t,'Bump',x,y)
        n.inputs['Distance'].default_value=distance
        n.inputs['Strength'].default_value=strength
        connect(t,val,n.inputs['Height'])
        if normal is not None:connect(t,normal,n.inputs['Normal'])
        return n.outputs['Normal']
    def vec(v,scale,x,y):
        n=make(t,'VectorMath',x,y)
        n.operation='MULTIPLY'
        n.inputs[1].default_value=scale
        connect(t,v,n.inputs[0])
        return n.outputs[0]
    s.inputs['Roughness'].default_value=.84
    s.inputs['Specular IOR Level'].default_value=.22
    if kind=='River':
        # The water plane retains the original geometric ripples underneath
        # the finer wind-driven normals. Physical rays reflect trees/bridges.
        v=vec(pos,(.82,2.85,.45),-1500,0)
        ripples=noise(1.9,3.45,-1030,50,v,.53,.57)
        fine=noise(9.8,2.2,-1050,-420,v,.52,.29)
        body=noise(.20,3,-1030,490,rough=.62)
        dim=ramp(body,-760,530,(.23,(.032,.062,.054)),(.77,(.083,.172,.134)))
        col=mix('MIX',.41,col,dim,-390,520)
        n=bump(ripples,.42,.048,-120,-40)
        n=bump(fine,.24,.009,170,-160,n)
        s.inputs['Roughness'].default_value=.112
        s.inputs['Specular IOR Level'].default_value=.65
        s.inputs['Transmission Weight'].default_value=.24
        s.inputs['IOR'].default_value=1.333
        s.inputs['Coat Weight'].default_value=.28
        s.inputs['Coat Roughness'].default_value=.13
        connect(t,n,s.inputs['Coat Normal'])
    elif kind=='Leaves':
        # Warm backlight on thin leaf surfaces, with hue variation between stands.
        info=make(t,'ObjectInfo',-910,260)
        tone=ramp(info.outputs['Random'],-595,290,(.01,(.68,.79,.78)),(.98,(1.19,1.08,.83)))
        col=mix('MULTIPLY',.71,col,tone,-280,500)
        scatter=make(t,'BsdfTranslucent',610,-370)
        connect(t,col,scatter.inputs[0])
        blend=make(t,'MixShader',935,140)
        blend.inputs[0].default_value=.25
        connect(t,s.outputs[0],blend.inputs[1])
        connect(t,scatter.outputs[0],blend.inputs[2])
        out.location=(1170,140)
        connect(t,blend.outputs[0],out.inputs['Surface'])
        n=None
    else:
        rock=kind in ('Rock','Masonry','Bank','Terrain')
        large=kind in ('Terrain','Rock')
        freq={'Terrain':.56,'Rock':.75,'Roads':2.1,'Bank':1.2,'Masonry':2.4,'Timber':4.5}.get(kind,3)
        stretch={'Rock':(1,1,2.4),'Timber':(2,2,.24),'Masonry':(1,1,1.26)}.get(kind,(1,1,1))
        v=vec(pos,stretch,-1520,120)
        q=noise(freq,5.5,-1170,190,v,.67,.33)
        fine=noise(8.2 if large else 13,3.35,-1160,-285,v,.65,.20)
        grit=noise(38 if large else 62,2,-1140,-720,v,.65,.1)
        strength=.78 if large else .56
        tone=ramp(q,-840,300,(.25,(.21,.19,.17)),(.43,(.66,.68,.65)),(.56,(1.07,1.06,1)),(.73,(1.54,1.5,1.38)))
        value=ramp(fine,-830,-76,(.26,.31),(.45,.77),(.61,1.28),(.73,1.7))
        col=mix('MULTIPLY',strength,col,tone,-445,550)
        col=mix('MULTIPLY',.69 if kind in ('Terrain','Roads','Bank') else .48,col,value,-190,560)
        if kind in ('Roads','Bank','Terrain'):
            specks=ramp(grit,-615,-595,(.26,.29),(.48,.92),(.65,1.52),(.79,2.2))
            col=mix('MULTIPLY',.65,col,specks,65,520)
        n=bump(q,.55,.35 if large else .051,-471,115)
        n=bump(fine,.57,.065 if large else .039,-210,-70,n)
        n=bump(grit,.42,.009 if large else .007,89,-215,n)
        s.inputs['Roughness'].default_value=.76 if rock else .83
    if n is not None:connect(t,n,s.inputs['Normal'])
    connect(t,col,s.inputs['Base Color'])
    return m
