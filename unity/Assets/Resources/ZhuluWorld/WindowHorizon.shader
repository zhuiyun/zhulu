Shader "Zhulu/URP/WindowHorizon"
{
    Properties
    {
        _MainTex("Rendered atlas", 2D) = "white" {}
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
        ZTest Always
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
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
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
            struct Pixel { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 ground : TEXCOORD1; };
            Pixel Vert(Input v)
            {
                Pixel p;
                p.positionCS=TransformObjectToHClip(v.positionOS);
                p.uv=v.uv;
                // Texture Y points up. The atlas uses positive Y southwards.
                p.ground=_SkyOrigin.xy+(v.uv.x-.5)*_SkySteps.xy+(.5-v.uv.y)*_SkySteps.zw;
                return p;
            }
            half4 Frag(Pixel p) : SV_Target
            {
                float2 extent=float2(1200,800)*_MapScale;
                float2 border=min(p.ground,extent-p.ground);
                float2 pixel=max(fwidth(p.ground),.0001);
                // Blend the final pixel inside the map into the same coastal
                // mip used outside. Do not classify pixels by scene colour.
                float weight=saturate(min(border.x/pixel.x,border.y/pixel.y));
                half4 atlas=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,p.uv);
                if(weight>=1) return atlas;
                return lerp(WorldHorizon(p.ground),atlas,weight);
            }
            ENDHLSL
        }
    }
}
