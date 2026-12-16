Shader "Zhulu/URP/Markers"
{
    Properties { _Feather("Soft particle", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Feather;
            CBUFFER_END
            struct Input { float4 pos : POSITION; half4 tint : COLOR; float2 uv : TEXCOORD0; };
            struct Varying { float4 pos : SV_POSITION; half4 tint : COLOR; float2 uv : TEXCOORD0; };
            Varying vert(Input i)
            {
                Varying o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.tint = i.tint;
                o.uv = i.uv * 2 - 1;
                return o;
            }
            half4 frag(Varying i) : SV_Target
            {
                half falloff = saturate(1 - dot(i.uv, i.uv));
                return half4(i.tint.rgb, i.tint.a * lerp(1, falloff * falloff, _Feather));
            }
            ENDHLSL
        }
    }
}
