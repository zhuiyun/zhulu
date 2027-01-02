Shader "Zhulu/URP/WorldMap"
{
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _MapScale("Map coordinate scale", Float) = 1
        _LightAmount("Relief", Range(0,1)) = 1
        _GroundDetail("Surface mode", Range(0,4)) = 0
        _SurfaceKind("Rock, timber or masonry", Float) = 0
        _GroundAtlas("Ground atlas", 2D) = "white" {}
        _DetailScale("Ground scale", Float) = 1
        _Soil("Ground grain", 2D) = "gray" {}
        _Meadow("Vertex albedo", Float) = 0
        _KeepFootprint("Capital X, south Y, active, avenue length", Vector) = (0,0,0,0)
        _QSurface("Campaign overview, grass, path, model or horizon", Float) = 0
        _Provinces("Province pairs", 2D) = "black" {}
        _Heraldry("Faction colours", 2D) = "black" {}
        _MapFog("Map fog", Float) = 0
        _Territory("Territory opacity", Float) = 0
        _Water("Water", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        // Paper banners, reeds and cloth can be viewed from either side.
        Cull Off
        ZWrite On
        Pass
        {
            Name "WorldMap"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex AtlasVertex
            #pragma fragment AtlasFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_GroundAtlas);
            SAMPLER(sampler_GroundAtlas);
            TEXTURE2D(_Soil);
            SAMPLER(sampler_Soil);
            TEXTURE2D(_Provinces);
            SAMPLER(sampler_Provinces);
            TEXTURE2D(_Heraldry);
            SAMPLER(sampler_Heraldry);
            CBUFFER_START(UnityPerMaterial)
                half _Territory, _MapFog;
                float4 _KeepFootprint;
                half4 _BaseColor;
                half _LightAmount;
                half _GroundDetail;
                float _DetailScale;
                float _MapScale;
                half _Water;
                half _Meadow;
                half _QSurface;
                half _SurfaceKind;
            CBUFFER_END
            #include "WorldHorizon.hlsl"

            struct Input
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 depth : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half3 shade : TEXCOORD1;
                float3 surface : TEXCOORD2;
                half4 normalGlaze : TEXCOORD3;
            };

            Pixel AtlasVertex(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Pixel p;
                float3 world = TransformObjectToWorld(v.positionOS);
                float profile=v.positionOS.y;
                if (_Water>.5h)
                {
                    // Same phase on both sides of a streaming boundary. All
                    // displacements vanish at the clipped edge of the mesh.
                    float lift,slope;
                    sincos(world.x*.74+world.z*.48+_Time.y*1.45,lift,slope);
                    float fade=saturate(v.depth.x*1.4);
                    world.y+=lift*.032*fade;
                    profile=clamp(dot(v.normalOS.xz,float2(-11,8))+.32*slope*fade,-1,1);
                }
                p.positionCS = TransformWorldToHClip(world);
                // Keep map coordinates in float, including at the far edge of the atlas.
                // Vertex-painted models have no albedo UV. Keep the grain fixed
                // to the local deck when the bridge spans a diagonal river.
                p.uv = float4(_SurfaceKind>.5h ? v.positionOS.xz : v.uv,world.x,-world.z);
                half3 n = TransformObjectToWorldNormal(v.normalOS);
                p.normalGlaze=half4(n,0);
                half light = saturate(dot(n, half3(-.46h,.77h,-.44h)));
                half3 shade = half3(.64h,.69h,.70h) + light * half3(.64h,.56h,.43h);
                if (_GroundDetail>2.5h)
                {
                    // Warm directional light and cooler skylight on the Blender meshes.
                    half sky=saturate(.5h+.5h*n.y);
                    half sun=saturate(dot(n,half3(-.519h,.580h,-.629h)));
                    shade=lerp(half3(.32h,.28h,.23h),half3(.38h,.43h,.51h),sky)
                          +sun*half3(1.15h,.98h,.79h);
                }
                if (_QSurface>3.5h && _QSurface<4.5h)
                {
                    // A broad key plus cool skylight keeps the shapes readable
                    // as the atlas rotates. Use the orthographic view direction.
                    half3 key=half3(-.48h,.78h,-.40h);
                    half soft=saturate(dot(n,key)*.72h+.28h);
                    half sky=saturate(n.y*.5h+.5h);
                    shade=lerp(half3(.24h,.21h,.26h),half3(.55h,.63h,.75h),sky)
                           +soft*half3(.98h,.84h,.57h);
                    half3 eye=UNITY_MATRIX_V[2].xyz;
                    half facing=saturate(dot(n,eye));
                    // A warm yellow or cool ceramic finish. Red timber stays matte.
                    half gold=saturate((v.color.g-v.color.b-.11h)*4)*saturate((v.color.r-v.color.g+.04h)*6);
                    half tile=saturate((v.color.b-v.color.r-.07h)*5)*saturate(v.color.g*3);
                    p.normalGlaze.w=_SurfaceKind>.5h ? 0 : max(gold,tile*.64h);
                    shade+=half3(.16h,.16h,.12h)*(1-facing)*(1-facing)*sky;
                }
                p.shade = lerp(half3(1,1,1),shade,_LightAmount);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    p.shade=sqrt(p.shade);
                #endif
                if (_Meadow>.5h)
                {
                    // Color32 stores the original sRGB bytes, independent of project color space.
                    half3 pigment=v.color.rgb;
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                        pigment=SRGBToLinear(pigment);
                    #endif
                    // Spring ground, granite, pale banks and road shoulders
                    // share the baked vertex pigments with the strategy map.
                    // A uniform tint here would erase those regional colours.
                    if (_QSurface>3.5h)
                    {
                        half luma=dot(pigment,half3(.23h,.65h,.12h));
                        pigment=saturate(lerp(luma.xxx,pigment,1.035h)*1.015h);
                    }
                    p.shade*=pigment;
                }
                p.surface=float3(profile,v.depth.x,n.y);
                return p;
            }

            float WaterNoise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float4 h=frac(dot(i,float2(.1031,.11369))+float4(0,.1031,.11369,.21679));
                h=frac(h*(h+27.19)*(h+9.47));
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }

            // Close terrain is vertex painted. Match the atlas mip sampled by
            // WorldHorizon where its plane meets the raised land or water.
            half3 CampaignEdge(half3 colour,float2 ground,float height)
            {
                float2 extent=float2(1200,800)*_MapScale;
                float2 edge=min(ground,extent-ground);
                float3 eye=UNITY_MATRIX_V[2].xyz;
                float2 planePoint=ground-float2(eye.x,-eye.z)*((height+.22)/max(.01,eye.y));
                // The mesh ends at the physical rim. Metal also clips at the
                // projected rim of the backdrop. Both move as the view turns.
                edge=min(edge,min(planePoint,extent-planePoint));
                UNITY_BRANCH if(min(edge.x,edge.y)<11.0)
                {
                    float2 weight=smoothstep(float2(0,0),float2(11,11),edge);
                    float inside=weight.x*weight.y;
                    float2 uv=saturate(planePoint/extent);
                    uv.y=1.0-uv.y;
                    // Widen the filter into the detail tiles so the baked
                    // roads do not double up with the actual road meshes.
                    half3 rim=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,uv,1.9+2.6*inside).rgb;
                    colour=lerp(rim,colour,inside);
                }
                return colour;
            }

            half4 AtlasFragment(Pixel p) : SV_Target
            {
                float2 ground=p.uv.zw;
                UNITY_BRANCH if (_QSurface>4.5h)return WorldHorizon(ground);
                // Only the dirt-road material receives a nonzero footprint. Preserve the
                // road shoulders at the gate and the junction at the end of the paving.
                if (_Meadow>.5h && _GroundDetail>3.5h && _KeepFootprint.z>.5)
                {
                    float2 delta=ground-_KeepFootprint.xy;
                    float across=abs(delta.x);
                    if ((across<4.48 && delta.y>-3.64 && delta.y<4.76) ||
                        (across<1.32 && delta.y>5.54 && delta.y<_KeepFootprint.w-.35))
                        discard;
                }
                half3 rgb=_BaseColor.rgb;
                bool campaignWater=_Water>.5h && _MapScale>1.5;
                if (_Meadow<.5h && !campaignWater)
                    rgb*=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.uv.xy).rgb;
                if (_GroundDetail>2.5h)
                {
                    // The same world-space, mipmapped grain crosses cell and tile edges.
                    // Project height onto both axes so vertical stonework keeps its grain.
                    float2 uv=ground+float2(1.13,-.74)*p.surface.x;
                    half mottling=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,uv*.0046).r-.5h;
                    half grit=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,uv*.024).r-.5h;
                    half detail;
                    if (_GroundDetail<3.5h)
                    {
                        // Mode 3. Broad grass and rock colors are authored on the terrain.
                        half patchiness=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,uv*.00084).r-.5h;
                        half wet=1-smoothstep(.03,.65,p.surface.x);
                        // Mips filter the blade and pebble strokes when zooming out.
                        half3 marks=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,float2(uv.x+uv.y*.47,uv.y-uv.x*.47)*.068).rgb;
                        half blades=marks.r-.5h;
                        half meadow=smoothstep(.76h,.96h,p.surface.z)*(1-smoothstep(3,6,p.surface.x));
                        half green=meadow*smoothstep(-.18h,.15h,patchiness+mottling*.65h);
                        rgb*=lerp(half3(1,1,1),half3(.955h,1.036h,.88h),green);
                        half strokes=(marks.g-.5h)*.55h+marks.b*.12h;
                        detail=1+.29h*mottling+.24h*grit+.20h*patchiness-.12h*wet+(.21h*blades+strokes)*meadow;
                    }
                    else
                    {
                        // Mode 4. Keep subtle grain on tile roofs, masonry and wheel ruts.
                        detail=1+.16h*mottling+.22h*grit;
                    }
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        detail=sqrt(detail);
                    #endif
                    // Fade the extra relief before individual marks become subpixel.
                    float footprint=max(fwidth(uv.x),fwidth(uv.y));
                    half nearWeight=1-smoothstep(.045,.17,footprint);
                    if (_QSurface>1.5h && _QSurface<2.5h)
                    {
                        half bank=1-smoothstep(.08,.56,p.surface.x+.19*mottling);
                        half cliff=1-smoothstep(.53h,.94h,p.surface.z);
                        // Broken outcrops follow the slope without tracing elevation contours.
                        float2 bluff=float2(ground.x+.47*ground.y,p.surface.x+.24*ground.y);
                        float2 faceUV=float2(ground.y-.38*ground.x,p.surface.x-.31*ground.x);
                        half stone=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,bluff*.017).r-.5h;
                        half chip=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,faceUV*.069).r-.5h;
                        half outcrop=smoothstep(-.14h,.16h,stone+.48h*chip+.35h*mottling);
                        rgb*=lerp(half3(1,1,1),half3(.68h,.79h,.81h),bank);
                        half3 slate=lerp(half3(.91h,.88h,.92h),half3(1.48h,1.09h,1.04h),outcrop);
                        rgb*=lerp(half3(1,1,1),slate*(1+.65h*stone+.62h*chip),cliff);
                        float2 offset=ground-_KeepFootprint.xy;
                        half townWeight=_KeepFootprint.z*(1-smoothstep(28.0*28.0,40.0*40.0,dot(offset,offset)));
                        // Use the same contrast on all sixteen tiles. A slow warp
                        // breaks up repeats without disturbing tile boundaries.
                        half localWeight=1-smoothstep(.085,.28,footprint);
                        float2 fieldUV=ground*.091+float2(.12,-.15)*mottling;
                        float2 dx=ddx(fieldUV),dy=ddy(fieldUV);
                        UNITY_BRANCH if(localWeight>.001h)
                        {
                            half3 cover=SAMPLE_TEXTURE2D_GRAD(_GroundAtlas,sampler_GroundAtlas,fieldUV,dx,dy).rgb;
                            half turf=(1-cliff)*(1-bank)*(1-smoothstep(3,6,p.surface.x));
                            half apron=1-smoothstep(.0,1.35,abs(offset.x)-1.36+.38*mottling);
                            apron*=townWeight*smoothstep(4.76,5.88,offset.y)*(1-smoothstep(_KeepFootprint.w,_KeepFootprint.w+2,offset.y));
                            half earth=saturate(apron+smoothstep(.07h,.34h,mottling+.44h*grit)*.42h);
                            half gravel=.73h*saturate(bank+earth+cliff*.78h);
                            half relief=(cover.r-.502h)*turf*(1-earth)*1.05h+(cover.g-.502h)*gravel;
                            half3 tint=lerp(half3(1,1,1),half3(1.26h,.86h,.66h),earth*turf);
                            tint=lerp(tint,half3(1.22h,1.06h,.96h),cover.b*gravel);
                            #if defined(UNITY_COLORSPACE_GAMMA)
                                tint=sqrt(tint);
                                relief*=.56h;
                            #endif
                            rgb*=lerp(half3(1,1,1),tint*(1+relief),localWeight);
                        }
                    }
                    rgb*=lerp(detail,1.0h,_QSurface>0.5h ? .54h-.38h*nearWeight : 0.0h);
                    UNITY_BRANCH if(_SurfaceKind>.5h)
                    {
                        float2 local=p.uv.xy;
                        float h=p.surface.x;
                        half3 normal=SafeNormalize(p.normalGlaze.xyz);
                        half slope=1-smoothstep(.42h,.91h,normal.y);
                        if(_SurfaceKind<1.5h)
                        {
                            // Two oblique projections keep narrow ledges readable
                            // on vertical faces as well as the crown of a ridge.
                            float2 uvA=float2(local.x+.43*local.y,h-.32*local.y);
                            float2 uvB=float2(local.y-.57*local.x,h+.26*local.x);
                            half crag=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,uvA*float2(.063,.115)).r-.5h;
                            half fissure=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,uvB*float2(.027,.084)).r-.5h;
                            half seam=1-smoothstep(.008h,.055h,abs(fissure+.34h*crag+.05h));
                            half split=seam*smoothstep(-.09h,.13h,crag);
                            rgb*=1+(.61h*crag+.65h*fissure-.17h*split*slope)*nearWeight;
                            rgb*=lerp(half3(1,1,1),half3(.89h,.93h,1.02h),slope);
                        }
                        else
                        {
                            float2 plank=local+float2(.21,.35)*h;
                            half wood=1-step(2.5h,_SurfaceKind);
                            float2 grainUV=lerp(plank*.105,plank*float2(.29,.024),wood);
                            half grain=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,grainUV).r-.5h;
                            half rough=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,plank*.19).r-.5h;
                            rgb*=1+nearWeight*(grain*.57h+rough*.27h);
                        }
                    }
                }
                else if (_GroundDetail>.5h)
                {
                    // The same authored grass/earth/rock atlas used by the
                    // battlefield; mirror repetition avoids hard tile seams.
                    float2 g=ground*_DetailScale;
                    float2 uv=float2(.8*g.x-.6*g.y,.6*g.x+.8*g.y);
                    half3 grain=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,uv*.043).rgb;
                    half variation=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,g*.0029).r-.5h;
                    half fleck=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,g*.011).r-.5h;
                    float2 tile=(1-abs(frac(ground*.055*_DetailScale+variation*.065)*2-1))*.482+.009;
                    half3 grass=SAMPLE_TEXTURE2D(_GroundAtlas,sampler_GroundAtlas,tile+float2(0,.5)).rgb;
                    half3 earth=SAMPLE_TEXTURE2D(_GroundAtlas,sampler_GroundAtlas,tile+float2(.5,.5)).rgb;
                    half3 rock=SAMPLE_TEXTURE2D(_GroundAtlas,sampler_GroundAtlas,tile).rgb;
                    if (_GroundDetail>1.5h)
                    {
                        grass=rgb*half3(.83,1.08,.79);
                        earth=rgb*half3(1.12,.89,.69);
                        rock=dot(rgb,half3(.22,.63,.15))*half3(.82,.82,.8);
                    }
                    half greenery=smoothstep(-.07,.058,rgb.g-rgb.r+variation*.052+fleck*.018);
                    half cliff=1-smoothstep(.72,.94,p.surface.z);
                    half3 surface=lerp(lerp(earth,grass,greenery),rock,cliff);
                    // Preserve the biome and roads in the large-scale painting.
                    half3 tint=rgb/max(.16h,dot(rgb,half3(.21h,.72h,.07h)));
                    rgb=lerp(rgb,surface*lerp(half3(1,1,1),tint,.19h),.28h);
                    // Readable meadow and dry grass under small moving units.
                    half3 meadow=lerp(half3(.52h,.385h,.155h),half3(.235h,.435h,.138h),greenery);
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        meadow=sqrt(meadow);
                    #endif
                    rgb=lerp(rgb,meadow,.44h*(1-cliff));
                    rgb*=1+variation*.12h+fleck*.07h;
                    rgb=lerp(rgb,rock,grain.b*.21h);
                    rgb*=1+(grain.g-.5h)*.28h+(grain.r-.5h)*.062h;
                    half wet=1-smoothstep(.03,.65,p.surface.x);
                    rgb=lerp(rgb,rgb*half3(.68h,.82h,.79h),wet*.65h);
                }
                if (_Water>.5h)
                {
                    float depth=max(0,p.surface.y);
                    half ripple=WaterNoise(ground*float2(.53,1.11)-_Time.y*float2(.095,.07));
                    half shallow=1-smoothstep(.06,2.05,depth);
                    half3 deep=half3(.017h,.188h,.263h);
                    half3 shoal=half3(.20h,.59h,.491h);
                    half3 foam=half3(.81h,.963h,.855h);
                    if (campaignWater)
                    {
                        // Match the overview's lit Blender riverbed and silt gradient.
                        // Depth is interpolated on the welded water vertices.
                        deep=half3(.018h,.322h,.423h);
                        shoal=half3(.169h,.730h,.653h);
                        shallow=1-smoothstep(.02,1.65,depth+.12*(ripple-.5h));
                    }
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        deep=sqrt(deep);shoal=sqrt(shoal);foam=sqrt(foam);
                    #endif
                    half3 river=lerp(deep,shoal,shallow);
                    rgb=campaignWater ? river : lerp(rgb,river,.67h);
                    rgb*=1+.105h*p.surface.x+.065h*(ripple-.5h);
                    // Broken lines follow isobaths as the channel bends. The
                    // bright crests only catch light on sun-facing slopes.
                    half lap=sin(depth*10.5+4.7*ripple+_Time.y*1.95);
                    half wash=(1-smoothstep(.025,.43,depth))*(.27h+.22h*lap+.29h*ripple);
                    half glint=smoothstep(.53,.86,p.surface.x+.34h*(ripple-.5h));
                    half thread=campaignWater ? (1-smoothstep(.012,.055,abs(depth-.14+.11*(ripple-.5h))))*smoothstep(.38,.74,ripple) : 0;
                    if(campaignWater)
                    {
                        // World coordinates and shared depth keep moving crests continuous
                        // across independently streamed water meshes.
                        float2 flow=ground*float2(.78,2.86)+float2(.19,-.29)*_Time.y;
                        half wave=WaterNoise(flow+float2(.8,-.5)*ripple);
                        half resolved=1-smoothstep(.22,.74,max(fwidth(flow.x),fwidth(flow.y)));
                        half crest=smoothstep(.74h,.93h,wave)*smoothstep(.34h,.69h,ripple);
                        half rim=1-smoothstep(.015,.065,abs(depth-.34+.08*wave+.06*lap));
                        half bed=shallow*(1-smoothstep(.04h,.28h,abs(wave-.54h)));
                        // A thin broken reflection at the front of each wave.
                        // Broaden it by the pixel footprint rather than relying on MSAA.
                        float front=wave+.16*ripple-.68;
                        float aa=max(.012,fwidth(front)*.55);
                        half silver=(1-smoothstep(.012,.033+aa,abs(front)))
                            *smoothstep(.38h,.77h,ripple)*(1-smoothstep(.065,.20,aa));
                        rgb*=1+resolved*(.12h*(wave-.5h)+.052h*bed);
                        rgb+=resolved*silver*half3(.14h,.22h,.19h);
                        // Sparse glints anchored in map space, filtered before
                        // the short rays become smaller than one screen pixel.
                        float2 cells=ground*.62;
                        float phase=WaterNoise(floor(cells)*5.13);
                        float2 jitter=(frac(phase*float2(7.3,13.7))-.5)*.42;
                        float2 delta=frac(cells)-.5-jitter;
                        half pulse=smoothstep(.76,1,sin(phase*39+_Time.y*1.8));
                        float2 ray=abs(delta);
                        float star=min(ray.x+ray.y*.16,ray.y+ray.x*.12);
                        float radius2=dot(delta,delta);
                        half rays=(1-smoothstep(.006,.036,star))*(1-smoothstep(.024,.073,radius2));
                        half halo=1-smoothstep(.0,.018,radius2);
                        half sparkle=(rays+.44h*halo)*pulse*smoothstep(.25,.65,wave);
                        rgb+=resolved*sparkle*half3(.98h,.91h,.66h);
                        thread=resolved*(thread+.61h*crest+.33h*rim*smoothstep(.31h,.71h,wave));
                    }
                    rgb=lerp(rgb,foam,saturate(wash+glint*.21h+thread*.5h));
                }
                if (_QSurface>2.5h && _QSurface<3.5h)
                {
                    // Read as ochre earth at command scale. Reveal subtle seams
                    // only once the bevelled paving is large enough to resolve.
                    float2 stone=ground*float2(1.25,2.0);
                    half grit=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,ground*.116).r-.5h;
                    float span=max(fwidth(stone.x),fwidth(stone.y));
                    stone.x+=frac(floor(stone.y)*.5);
                    float2 edge=abs(frac(stone)-.5);
                    half joint=smoothstep(.425,.498,max(edge.x,edge.y));
                    half bevel=smoothstep(.32,.43,max(edge.x,edge.y))*(1-joint);
                    half slab=frac(dot(floor(stone),float2(.754877,.56984)))-.5h;
                    half damp=1-smoothstep(.10,.75,p.surface.x);
                    half worn=(.115h*slab+.074h*bevel-.27h*joint+.43h*grit);
                    rgb*=1.0h+worn*(1-smoothstep(.085,.26,span));
                    rgb*=lerp(half3(1,1,1),half3(.79h,.83h,.86h),damp);
                }
                if (_QSurface>.5h && _QSurface<1.5h)
                {
                    // Preserve roads, snow and baked occlusion at strategic zoom.
                    half sea=smoothstep(.002h,.05h,rgb.b-rgb.r);
                    half land=saturate((rgb.g-rgb.b)*8.0h);
                    rgb*=lerp(half3(1,1,1),half3(1.01h,1.02h,.995h),land);
                    rgb*=lerp(half3(1,1,1),half3(.98h,1.02h,1.02h),sea);
                }
                half3 result=rgb*p.shade;
                if ((_QSurface>1.5h && _QSurface<2.5h) || campaignWater)
                    result=CampaignEdge(result,ground,campaignWater ? 0 : p.surface.x);
                if (_QSurface>3.5h && _Meadow>.5h)
                {
                    // Interpolate curved normals before evaluating the highlight. Fade
                    // unresolved lobes at distance and when a roof is edge-on.
                    half3 n=SafeNormalize(p.normalGlaze.xyz);
                    half3 h=SafeNormalize((half3)UNITY_MATRIX_V[2].xyz+half3(-.48h,.78h,-.40h));
                    half gloss=saturate(dot(n,h));
                    half width=abs(ddx(gloss))+abs(ddy(gloss));
                    half resolved=(1-smoothstep(.025h,.18h,width))*
                        (1-smoothstep(.055,.19,max(fwidth(ground.x),fwidth(ground.y))));
                    half lobe=gloss*gloss;
                    lobe*=lobe;
                    lobe*=lobe;
                    lobe*=lobe;
                    half reflection=lobe*lobe*resolved*p.normalGlaze.w*_LightAmount;
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        reflection*=.52h;
                    #endif
                    result+=reflection*half3(.39h,.32h,.21h);
                }
                // World-space shading follows the actual mesh through camera rotation,
                // relief and tile changes. Never tint a building, pawn or river.
                if (_Territory>0.001h || _MapFog>0.5h)
                {
                    float4 pairIds = round(SAMPLE_TEXTURE2D_LOD(_Provinces,sampler_Provinces,ground/float2(2400,1600),0)*255.0);
                    float2 ids=(pairIds.xz+pairIds.yw*256.0+0.5)/1024.0;
                    half4 a=SAMPLE_TEXTURE2D_LOD(_Heraldry,sampler_Heraldry,float2(ids.x,0.5),0);
                    half4 b=SAMPLE_TEXTURE2D_LOD(_Heraldry,sampler_Heraldry,float2(ids.y,0.5),0);
                    half edge=saturate(length(a-b)*8.0h);
                    half3 tint=lerp(result,a.rgb*(0.54h+0.75h*Luminance(result)),0.56h);
                    tint=lerp(tint,a.rgb*0.43h+0.05h,edge*0.93h);
                    half strength=a.a>0.5h ? saturate((a.a-0.5h)*2.0h) : saturate(a.a-0.09h);
                    result=lerp(result,tint,_Territory*strength);
                    if (_MapFog>0.5h && a.a>0.005h && a.a<0.5h)
                        result=lerp(result,half3(.045h,.065h,.09h),a.a<.05h?.82h:.42h);
                }
                return half4(result,1);
            }
            ENDHLSL
        }
    }
}
