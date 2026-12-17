Shader "Zhulu/URP/Painted"
{
    Properties
    {
        [MainTexture] _BaseMap("Painted wood and stone",2D) = "white" {}
        _SourceTint("Source material color",Color) = (1,1,1,1)
        _Lacquer("Household colors",Color) = (0.15,0.5,0.6,1)
        _Village("Architecture",Float) = 1
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _SourceTint;
                half4 _Lacquer;
                float _Village;
            CBUFFER_END
            struct Attributes { float4 pos:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 normal:TEXCOORD1; float3 world:TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(v.pos.xyz);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half3 n=normalize(i.normal);
                half3 albedo=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_SourceTint.rgb;
                half y=dot(albedo,half3(.25,.62,.13));
                half3 paint=saturate(lerp(y.xxx,albedo,1.38)*1.14+.032);
                // A sloped, dark ceramic roof picks up the owner's lacquer colour.
                half roof=_Village*smoothstep(.28,.75,n.y)*(1-smoothstep(.26,.68,y));
                half3 tile=_Lacquer.rgb*(.56+.75*y);
                paint=lerp(paint,tile,.77*roof);
                half red=smoothstep(.04,.22,albedo.r-albedo.g);
                paint=lerp(paint,half3(.94,.29,.11)*(.6+y),.36*_Village*red);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half nl=dot(n,sun.direction)*sun.shadowAttenuation;
                half light=.54+.25*smoothstep(.02,.09,nl)+.21*smoothstep(.55,.61,nl);
                half3 lit=paint*light*lerp(half3(.72,.83,1),half3(1,.97,.84),saturate(nl+.3));
                lit*=.42+.54*sun.color;
                half rim=1-saturate(dot(n,normalize(_WorldSpaceCameraPos-i.world)));
                lit=lerp(lit,half3(.16,.08,.07),smoothstep(.84,.99,rim)*.64);
                half dist=smoothstep(90,220,distance(i.world,_WorldSpaceCameraPos));
                return half4(lerp(lit,unity_FogColor.rgb,dist*.68),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
