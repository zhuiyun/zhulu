Shader "Zhulu/URP/WindowHorizon"
{
    Properties
    {
        _BaseMap("Map", 2D) = "white" {}
        _Soil("Grain", 2D) = "gray" {}
        _MapScale("Scale", Float) = 2
        _SkyOrigin("Centre", Vector) = (0,0,0,0)
        _SkySteps("Axes", Vector) = (1,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Pass
        {
            Name "WindowHorizon"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Soil);
            SAMPLER(sampler_Soil);
            CBUFFER_START(UnityPerMaterial)
                float4 _SkyOrigin;
                float4 _SkySteps;
                float _MapScale;
            CBUFFER_END
            #include "WorldHorizon.hlsl"
            struct Input { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Pixel { float4 positionCS : SV_POSITION; float2 ground : TEXCOORD0; };
            Pixel Vert(Input v)
            {
                Pixel p;
                // Draw at the far plane of the atlas target, independent of window
                // aspect, camera tilt and Metal's reversed depth convention.
                float2 clip=v.positionOS.xy*2.004;
                clip.y*=_ProjectionParams.x;
                p.positionCS=float4(clip,UNITY_RAW_FAR_CLIP_VALUE,1);
                p.ground=_SkyOrigin.xy+(v.uv.x-.5)*_SkySteps.xy+(v.uv.y-.5)*_SkySteps.zw;
                return p;
            }
            half4 Frag(Pixel p) : SV_Target
            {
                return WorldHorizon(p.ground);
            }
            ENDHLSL
        }
    }
}
