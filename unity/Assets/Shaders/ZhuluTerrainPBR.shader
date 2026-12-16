Shader "Zhulu/URP/TerrainPBR"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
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
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 color      : COLOR;
                float4 shadowCoord : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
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
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.color = IN.color;
                OUT.shadowCoord = GetShadowCoord(posInputs);
                return OUT;
            }

            TEXTURE2D(_ZhuluVision);
            SAMPLER(sampler_ZhuluVision);
            half4 frag(Varyings IN) : SV_Target
            {
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetCameraPositionWS() - IN.positionWS);

                // Multi-octave micro-grain to break flat vertex color shading
                float grain = valueNoise(IN.positionWS.xz * 0.55) * 0.65 + valueNoise(IN.positionWS.xz * 1.9) * 0.35;
                float3 albedo = IN.color.rgb * _BaseColor.rgb * lerp(0.88, 1.12, grain);

                // Slope-driven rock exposure on steep ridges and riverbanks
                float steepness = saturate((0.86 - N.y) * 3.8);
                albedo = lerp(albedo, _RockColor.rgb * lerp(0.82, 1.16, grain), steepness);

                // Wet darkening near water level
                float wet = saturate((0.15 - IN.positionWS.y) * 1.8);
                albedo *= lerp(1.0, 0.76, wet);
                float smoothness = saturate(_Smoothness + wet * 0.42);

                Light mainLight = GetMainLight(IN.shadowCoord);
                float NdotL = saturate(dot(N, mainLight.direction));
                float shadow = mainLight.shadowAttenuation;

                // Hemispheric sky/ground ambient + main directional PBR diffuse/specular
                float3 skyAmb = float3(0.46, 0.56, 0.64);
                float3 groundAmb = float3(0.24, 0.22, 0.18);
                float3 ambient = lerp(groundAmb, skyAmb, N.y * 0.5 + 0.5) * 0.55;

                float3 H = normalize(mainLight.direction + V);
                float spec = pow(saturate(dot(N, H)), lerp(12.0, 64.0, smoothness)) * smoothness * 0.35;

                float3 lit = albedo * (ambient + mainLight.color * NdotL * shadow) + mainLight.color * spec * shadow;

                // Subtle aerial perspective fog for grand battlefield depth
                float camDist = distance(GetCameraPositionWS(), IN.positionWS);
                float fogFactor = saturate((camDist - _FogStart) / max(1.0, _FogEnd - _FogStart));
                lit = lerp(lit, _FogColor.rgb, fogFactor * 0.55);

                float2 gridUV = (IN.positionWS.xz * 0.5 + 0.5) / float2(85, 51);
                half vision = SAMPLE_TEXTURE2D(_ZhuluVision, sampler_ZhuluVision, gridUV).r;
                return half4(lerp(half3(.006, .012, .018), lit, vision), 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
