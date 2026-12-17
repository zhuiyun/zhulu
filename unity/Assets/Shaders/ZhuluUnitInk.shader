Shader "Zhulu/URP/UnitInk"
{
    Properties
    {
        [MainTexture] _BaseMap("Imported colour atlas", 2D) = "white" {}
        _Pigment("Imported base colour", Color) = (1,1,1,1)
        _Banner("Headband", Color) = (0.1, 0.4, 0.8, 1)
        _Dye("Armour and trim", Color) = (1, 1, 1, 1)
        _DyeStrength("Dye strength", Range(0,1)) = 0
        _Portrait("Eye centre and spacing", Vector) = (0,0,0,0)
        _FaceFold("Mirrored UV axis", Float) = 0
        [HideInInspector] _Cull("Cull mode", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _Portrait;
                float _FaceFold;
                half4 _Dye, _Banner, _Pigment;
                half _DyeStrength;
            CBUFFER_END
            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half spot(float2 p, float2 radii, float feather)
            {
                return 1 - smoothstep(1-feather, 1+feather, length(p/radii));
            }

            // Details live directly on the skinned face UVs. Fade fine brush
            // marks as the face shrinks to a few pixels at tactical zoom.
            half3 portrait(half3 albedo, float2 uv)
            {
                if (_FaceFold > 0) uv.x = abs(uv.x - _FaceFold);
                float2 p = (uv - _Portrait.xy) / max(_Portrait.zw, .0001);
                float feather = clamp(length(fwidth(p)), .04, 1);
                float2 q = float2(abs(p.x)-1, p.y);
                half3 ink = half3(.029,.012,.019);
                half3 peach = half3(1,.59,.36);
                half mask = 1 - smoothstep(1.72, 2.52, length(p));
                half3 face = lerp(albedo, peach, .92);
                half rouge = spot(q - float2(.31,-.56), float2(.51,.24), .65);
                face = lerp(face, half3(.95,.19,.11), rouge*.47);
                half3 details = face;
                half eye = spot(q, float2(.35,.47), feather);
                half3 iris = lerp(half3(.31,.08,.015),ink,smoothstep(-.38,-.06,q.y));
                details = lerp(details, iris, eye);
                half glint = spot(q - float2(-.09,.17), float2(.104,.125), feather);
                details = lerp(details, half3(1,.98,.85), glint);
                float brow = q.y - .64 - q.x*.26 + q.x*q.x*.34;
                details = lerp(details, ink, spot(float2(q.x,brow),float2(.54,.103),feather));
                float smile = p.y + 1.05 - p.x*p.x*.49;
                details = lerp(details, ink, spot(float2(p.x,smile),float2(.41,.071),feather));
                face = lerp(face, details, 1-smoothstep(.36,.91,feather));

                float ribbon = abs(p.y - 1.36 + .04*p.x*p.x);
                half3 cloth = lerp(_Banner.rgb, half3(1,.63,.085), smoothstep(.18,.23,ribbon));
                face = lerp(face, cloth, 1-smoothstep(.25,.31,ribbon));
                return lerp(albedo, face, mask);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 texel = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb * _Pigment.rgb;
                // Replace bright magenta faction masks in the original cloth atlas.
                half sash = smoothstep(.28, .64, min(texel.r,texel.b)-texel.g);
                texel = lerp(texel, _Banner.rgb * (0.8 + texel.r*.5), sash);
                half tone = dot(texel, half3(.23,.65,.12));
                half3 pigment = saturate(lerp(tone.xxx,texel,1.22)*1.08+.017);
                pigment = lerp(pigment, _Dye.rgb*(.53+.62*sqrt(tone)), _DyeStrength);
                if (_Portrait.z > 0) pigment = portrait(pigment, i.uv);
                half3 n = normalize(i.normal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half diffuse = dot(n, sun.direction)*sun.shadowAttenuation;
                half bands = .54 + .25*smoothstep(.04,.12,diffuse) + .21*smoothstep(.57,.65,diffuse);
                half3 lighting = lerp(half3(.76,.81,1),half3(1,.97,.88),saturate(diffuse+.34));
                half3 result = pigment*bands*lighting*(.52+.51*sun.color);
                half facing = saturate(dot(n,GetWorldSpaceNormalizeViewDir(i.world)));
                result = lerp(half3(.026,.013,.027), result, .23+.77*smoothstep(.04,.30,facing));
                return half4(result,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
