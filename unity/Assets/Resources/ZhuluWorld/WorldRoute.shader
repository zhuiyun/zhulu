Shader "Zhulu/URP/WorldRoute"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float3 positionOS:POSITION; };
            struct Pixel { float4 positionCS:SV_POSITION; };
            Pixel Vert(Input v) { Pixel p; p.positionCS=TransformObjectToHClip(v.positionOS);return p; }
            half4 Frag(Pixel p):SV_Target {return half4(.28h,.92h,.71h,.74h);}
            ENDHLSL
        }
    }
}
