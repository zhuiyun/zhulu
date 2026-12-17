Shader "Zhulu/URP/WorldContact"
{
    Properties { _FogTex("Exploration",2D)="white" {} }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-20"}
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Tags {"LightMode"="UniversalForwardOnly"}
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_FogTex); SAMPLER(sampler_FogTex);
            struct A {float3 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float2 fog:TEXCOORD1;};
            V Vert(A a) {UNITY_SETUP_INSTANCE_ID(a);V v;float3 p=TransformObjectToWorld(a.positionOS);v.positionCS=TransformWorldToHClip(p);v.uv=a.uv;v.fog=float2(p.x/1200,-p.z/800);return v;}
            half4 Frag(V v):SV_Target {float2 p=v.uv*2-1;half alpha=(1-smoothstep(.08,1,dot(p,p)))*.24*SAMPLE_TEXTURE2D(_FogTex,sampler_FogTex,v.fog).r;return half4(.12,.17,.10,alpha);}
            ENDHLSL
        }
    }
}
