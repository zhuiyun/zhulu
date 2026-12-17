Shader "Zhulu/URP/Blueprint"
{
    Properties { _Tint ("Site availability",Color)=(.12,1,.61,.68) }
    SubShader
    {
        Tags {"RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4"}
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            CBUFFER_END
            struct In { float4 vertex:POSITION; float3 normal:NORMAL; };
            struct Out { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; };
            Out vert(In v)
            {
                Out o;
                o.world=TransformObjectToWorld(v.vertex.xyz);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                half3 n=normalize(i.normal);
                half rim=pow(1-saturate(dot(normalize(_WorldSpaceCameraPos-i.world),n)),2);
                half top=saturate(.55+.44*dot(n,half3(.4,.85,-.34)));
                return half4(lerp(_Tint.rgb*(.54+.52*top),half3(1,.95,.80),rim*.54),_Tint.a+.24*rim);
            }
            ENDHLSL
        }
    }
}
