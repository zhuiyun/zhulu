Shader "Zhulu/URP/WorldMap"
{
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _FogTex("Exploration", 2D) = "white" {}
        _LightAmount("Relief", Range(0,1)) = 1
        _GroundDetail("Ground detail", Range(0,1)) = 0
        _GroundAtlas("Ground atlas", 2D) = "white" {}
        _DetailScale("Ground scale", Float) = 1
        _Soil("Ground grain", 2D) = "gray" {}
        _Meadow("Grass blades", Float) = 0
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
            TEXTURE2D(_FogTex);
            SAMPLER(sampler_FogTex);
            TEXTURE2D(_GroundAtlas);
            SAMPLER(sampler_GroundAtlas);
            TEXTURE2D(_Soil);
            SAMPLER(sampler_Soil);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _LightAmount;
                half _GroundDetail;
                float _DetailScale;
                float4 _CampPaths, _WorkPaths;
                float _TrackWidth;
                half _Water;
                half _Meadow;
            CBUFFER_END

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
            };

            Pixel AtlasVertex(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Pixel p;
                float3 world = TransformObjectToWorld(v.positionOS);
                p.positionCS = TransformWorldToHClip(world);
                p.uv = float4(v.uv, world.x / 1200.0, -world.z / 800.0);
                half3 n = TransformObjectToWorldNormal(v.normalOS);
                half light = saturate(dot(n, half3(-.46h,.77h,-.44h)));
                half3 shade = half3(.64h,.69h,.70h) + light * half3(.64h,.56h,.43h);
                p.shade = lerp(half3(1,1,1),shade,_LightAmount);
                if (_Meadow>.5h)
                {
                    half3 pigment=v.color.rgb;
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                        pigment=SRGBToLinear(pigment);
                    #endif
                    p.shade*=pigment;
                }
                p.surface=float3(v.positionOS.y,v.depth.x,n.y);
                return p;
            }

            float GroundNoise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float a=frac(sin(dot(i,float2(127.1,311.7)))*43758.5453);
                float b=frac(sin(dot(i+float2(1,0),float2(127.1,311.7)))*43758.5453);
                float c=frac(sin(dot(i+float2(0,1),float2(127.1,311.7)))*43758.5453);
                float d=frac(sin(dot(i+float2(1,1),float2(127.1,311.7)))*43758.5453);
                return lerp(lerp(a,b,f.x),lerp(c,d,f.x),f.y);
            }

            float PathDistance(float2 p, float2 a, float2 b)
            {
                float2 v=b-a;
                float t=saturate(dot(p-a,v)/max(.001,dot(v,v)));
                float2 d=p-a-v*t;
                return dot(d,d);
            }

            half4 AtlasFragment(Pixel p) : SV_Target
            {
                half3 rgb = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.uv.xy).rgb * _BaseColor.rgb;
                float2 ground=p.uv.zw*float2(1200,800);
                if (_GroundDetail>.5h)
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
                    if (_TrackWidth>.001)
                    {
                        float2 origin=_CampPaths.xy;
                        float d=min(PathDistance(ground,origin,_CampPaths.zw),
                                min(PathDistance(ground,origin,_WorkPaths.xy),PathDistance(ground,origin,_WorkPaths.zw)));
                        float w=_TrackWidth*(1.03+.32*variation+.25*fleck);
                        half path=(1-smoothstep(.02*w*w,2.32*w*w,d))*(1-cliff);
                        half3 soil=lerp(earth,half3(.62,.42,.23),.26h);
                        rgb=lerp(rgb,soil*half3(1.08,.95,.82),path*.77h);
                    }
                    rgb=lerp(rgb,rock,grain.b*.21h);
                    rgb*=1+(grain.g-.5h)*.28h+(grain.r-.5h)*.062h;
                    half wet=1-smoothstep(.03,.65,p.surface.x);
                    rgb=lerp(rgb,rgb*half3(.68h,.82h,.79h),wet*.65h);
                }
                if (_Water>.5h)
                {
                    float depth=max(0,p.surface.y);
                    half shallow=1-smoothstep(.08,2.4,depth);
                    half ripple=GroundNoise(ground*.45+float2(_Time.y*.035,_Time.y*.02));
                    rgb=lerp(rgb,half3(.10h,.44h,.55h),.45h);
                    rgb=lerp(rgb,half3(.30h,.67h,.65h),shallow*.75h);
                    half foam=(1-smoothstep(.06,.46,depth))*(.35h+.25h*ripple);
                    rgb=lerp(rgb,half3(.79h,.91h,.82h),foam);
                    rgb+=(ripple-.5h)*.035h;
                }
                half reveal = SAMPLE_TEXTURE2D(_FogTex,sampler_FogTex,p.uv.zw).r;
                half luma = dot(rgb,half3(.21h,.72h,.07h));
                half3 distant = half3(.10h,.17h,.17h) + luma * half3(.20h,.26h,.25h);
                half3 light = p.shade;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    light = sqrt(light);
                    distant = half3(.20h,.30h,.29h) + luma * half3(.22h,.30h,.27h);
                #endif
                return half4(lerp(distant, rgb * light, reveal),1);
            }
            ENDHLSL
        }
    }
}
