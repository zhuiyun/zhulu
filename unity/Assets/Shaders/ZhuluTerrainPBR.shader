Shader "Zhulu/URP/TerrainPBR"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Atlas ("Peach Valley terrain", 2D) = "white" {}
        _Patch ("Atlas origin", Vector) = (0, .5, 0, 0)
        _RockColor ("Cliff Rock Color", Color) = (0.36, 0.31, 0.27, 1)
        _Smoothness ("Base Smoothness", Range(0, 1)) = 0.18
        _FogColor ("Aerial Fog Color", Color) = (0.64, 0.74, 0.76, 1)
        _FogStart ("Fog Start Distance", Float) = 65.0
        _FogEnd ("Fog End Distance", Float) = 240.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma multi_compile_instancing
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 shadowCoord : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _Patch;
                float4 _RockColor;
                float _Smoothness;
                float4 _FogColor;
                float _FogStart;
                float _FogEnd;
            CBUFFER_END

            // Lightweight procedural micro-detail so close-up ground has natural grain.
            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;

                OUT.shadowCoord = GetShadowCoord(posInputs);
                return OUT;
            }

            TEXTURE2D(_Atlas);
            SAMPLER(sampler_Atlas);
            TEXTURE2D(_ZhuluVision);
            SAMPLER(sampler_ZhuluVision);
            half4 frag(Varyings IN) : SV_Target
            {
                float3 N = normalize(IN.normalWS);
                // Broad stepped brush tones keep roads, grass and ridges distinct when zoomed out.
                float grain = valueNoise(IN.positionWS.xz * .25);
                float2 uv = abs(frac(IN.positionWS.xz / 17.0) * 2 - 1);
                float2 atlasUV = _Patch.xy + 0.013 + uv * 0.474;
                half3 paint = SAMPLE_TEXTURE2D(_Atlas,sampler_Atlas,atlasUV).rgb;
                float3 albedo = lerp(_BaseColor.rgb, paint, _Patch.z) * (.91 + .10*smoothstep(.32,.36,grain) + .08*smoothstep(.66,.70,grain));
                float steepness = saturate((.86 - N.y) * 3.8);
                albedo = lerp(albedo, _RockColor.rgb * lerp(.87,1.19,grain), steepness*.77);
                albedo *= lerp(1,.8,saturate((.15-IN.positionWS.y)*1.8));
                Light sun = GetMainLight(IN.shadowCoord);
                float direct = saturate(dot(N, sun.direction))*sun.shadowAttenuation;
                float shade = .56+.20*smoothstep(.12,.21,direct)+.24*smoothstep(.48,.59,direct);
                float3 lit = albedo * (.35+.52*sun.color) * shade;
                float camDist = distance(GetCameraPositionWS(), IN.positionWS);
                float fogFactor = saturate((camDist - _FogStart) / max(1.0, _FogEnd - _FogStart));
                lit = lerp(lit, unity_FogColor.rgb, fogFactor * 0.50);

                float2 gridUV = (IN.positionWS.xz * 0.5 + 0.5) / float2(85, 51);
                half vision = SAMPLE_TEXTURE2D(_ZhuluVision, sampler_ZhuluVision, gridUV).r;
                // The decorative four-tile skirt fades into the camera clear
                // colour. Never fade the outermost playable cell.
                float2 outside = (abs(gridUV - .5) - .5) * float2(85, 51);
                vision *= 1 - smoothstep(0, 3.8, max(outside.x, outside.y));
                return half4(lerp(half3(.006, .012, .018), lit, vision), 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
