Shader "Zhulu/URP/RiverWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.19, 0.83, 0.76, 0.82)
        _DeepColor ("Deep Color", Color) = (0.05, 0.36, 0.53, 0.95)
        _SkyReflect ("Sky Reflection", Color) = (0.68, 0.80, 0.86, 1)
        _WaveSpeed ("Wave Speed", Float) = 0.35
        _WaveScale ("Wave Scale", Float) = 0.42
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma multi_compile_instancing
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _SkyReflect;
                float _WaveSpeed;
                float _WaveScale;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float ripple = sin(posWS.x * 0.65 + _Time.y * 1.4) * cos(posWS.z * 0.55 - _Time.y * 1.1) * 0.04;
                posWS.y += ripple;
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                return OUT;
            }

            TEXTURE2D(_ZhuluVision);
            SAMPLER(sampler_ZhuluVision);
            half4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.positionWS.xz * _WaveScale;
                float t = _Time.y * _WaveSpeed;

                // Dual scrolling analytical wave normals for realistic water glints
                float w1 = sin(uv.x * 2.3 + t * 2.1) * cos(uv.y * 1.9 - t * 1.6);
                float w2 = sin((uv.x - uv.y) * 3.7 - t * 2.8);
                float3 N = normalize(float3((w1 + w2) * 0.14, 1.0, (w1 - w2) * 0.14));

                float3 V = normalize(GetCameraPositionWS() - IN.positionWS);
                float fresnel = pow(1.0 - saturate(dot(N, V)), 3.2);

                Light mainLight = GetMainLight();
                float3 H = normalize(mainLight.direction + V);
                float sunSpec = pow(saturate(dot(N, H)), 140.0) * 1.35;

                float4 waterCol = lerp(_ShallowColor, _DeepColor, saturate(0.45 + w1 * 0.15));
                float glint = smoothstep(.91,.95,w1 + .12*w2);
                float3 col = lerp(waterCol.rgb, _SkyReflect.rgb, fresnel * 0.55) * (.38+.52*mainLight.color);
                col += mainLight.color * (.33*glint + min(.56,sunSpec));

                float2 gridUV = (IN.positionWS.xz * 0.5 + 0.5) / float2(85, 51);
                half vision = SAMPLE_TEXTURE2D(_ZhuluVision, sampler_ZhuluVision, gridUV).r;
                // The decorative four-tile skirt fades into the camera clear
                // colour. Never fade the outermost playable cell.
                float2 outside = (abs(gridUV - .5) - .5) * float2(85, 51);
                vision *= 1 - smoothstep(0, 3.8, max(outside.x, outside.y));
                return half4(lerp(half3(.006, .012, .018), col, vision), lerp(1, saturate(waterCol.a + fresnel * 0.15), vision));
            }
            ENDHLSL
        }
    }
}
