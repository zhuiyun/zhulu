Shader "Zhulu/URP/HanModel"
{
    Properties
    {
        _TeamColor("Faction dye (alpha controls strength)", Color) = (1,1,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        // Cloth, sails and the underside of tiles share the same thin geometry.
        Cull Off
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _TeamColor;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "HanPaint"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex PaintVertex
            #pragma fragment PaintFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 pigment : COLOR;
                half2 surface : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 paint : TEXCOORD2;
                half3 surfaceFog : TEXCOORD3;
            };

            Varyings PaintVertex(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.surfaceFog = half3(v.surface, ComputeFogFactor(o.positionCS.z));

                // COLOR carries raw sRGB bytes. Alpha is a dye mask, never opacity.
                // MaterialPropertyBlock.SetColor supplies the project's working space.
                half3 paint = SRGBToLinear(v.pigment.rgb);
                half3 dye = _TeamColor.rgb;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    dye = SRGBToLinear(dye);
                #endif
                const half3 luma = half3(.213h,.715h,.072h);
                half value = dot(paint, luma) / max(dot(dye, luma), .05h);
                o.paint = lerp(paint, saturate(dye * value), .36h * v.pigment.a * _TeamColor.a);
                return o;
            }

            half4 PaintFragment(Varyings i) : SV_Target
            {
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #endif
                Light sun = GetMainLight(shadowCoord);
                half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 normal = SafeNormalize(i.normalWS);
                normal *= dot(normal,view) < 0 ? -1.0h : 1.0h;
                half metal = saturate(i.surfaceFog.x);
                half gloss = 1.0h - saturate(i.surfaceFog.y);

                // Warm upper planes and a cool fill keep faces legible at tactical zoom.
                half nl = dot(normal, sun.direction);
                half wrap = saturate(.5h * nl + .5h);
                half bands = .55h * wrap + .30h * smoothstep(.36h,.54h,wrap)
                                          + .15h * smoothstep(.72h,.88h,wrap);
                half3 fill = lerp(half3(.25h,.24h,.26h), half3(.36h,.40h,.48h),
                                  saturate(normal.y * .5h + .5h));
                half3 direct = sun.color * (sun.shadowAttenuation * sun.distanceAttenuation);
                half3 lit = i.paint * (fill + direct * (.62h * bands));

                half3 halfway = SafeNormalize(sun.direction + view);
                half shine = pow(saturate(dot(normal,halfway)), 8.0h + 58.0h * gloss);
                half3 highlight = lerp(half3(.055h,.055h,.055h), i.paint, metal);
                lit += direct * highlight * (shine * gloss * saturate(nl * 3.0h));
                half edge = 1.0h - saturate(dot(normal,view));
                half rim = edge * edge * edge * (.03h + .09h * metal);
                lit += rim * (i.paint + .12h) * (.25h + direct * wrap);

                #if defined(UNITY_COLORSPACE_GAMMA)
                    lit = LinearToSRGB(lit);
                #endif
                return half4(MixFog(lit, i.surfaceFog.z), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            float4 ShadowVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(positionOS);
                float3 normal = TransformObjectToWorldNormal(normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 light = normalize(_LightPosition - world);
                #else
                    float3 light = _LightDirection;
                #endif
                normal *= dot(normal,light) < 0 ? -1.0 : 1.0;
                float4 clipPos = TransformWorldToHClip(ApplyShadowBias(world,normal,light));
                #if UNITY_REVERSED_Z
                    clipPos.z = min(clipPos.z, clipPos.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    clipPos.z = max(clipPos.z, clipPos.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return clipPos;
            }
            half4 ShadowFragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            float4 DepthVertex(float3 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS);
            }
            float DepthFragment(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
