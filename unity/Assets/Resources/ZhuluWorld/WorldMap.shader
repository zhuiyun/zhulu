Shader "Zhulu/URP/WorldMap"
{
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _FogTex("Exploration", 2D) = "white" {}
        _LightAmount("Relief", Range(0,1)) = 1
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
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FogTex);
            SAMPLER(sampler_FogTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _LightAmount;
            CBUFFER_END

            struct Input
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half3 shade : TEXCOORD1;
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
                half3 shade = half3(.44h,.51h,.58h) + light * half3(.87h,.76h,.62h);
                p.shade = lerp(half3(1,1,1),shade,_LightAmount);
                return p;
            }

            half4 AtlasFragment(Pixel p) : SV_Target
            {
                half3 rgb = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.uv.xy).rgb * _BaseColor.rgb;
                half reveal = SAMPLE_TEXTURE2D(_FogTex,sampler_FogTex,p.uv.zw).r;
                half luma = dot(rgb,half3(.21h,.72h,.07h));
                half3 distant = half3(.018h,.043h,.055h) + luma * half3(.16h,.22h,.26h);
                half3 light = p.shade;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    light = sqrt(light);
                    distant = half3(.08h,.14h,.17h) + luma * half3(.21h,.31h,.35h);
                #endif
                return half4(lerp(distant, rgb * light, reveal),1);
            }
            ENDHLSL
        }
    }
}
