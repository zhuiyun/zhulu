Shader "Zhulu/URP/HanModel"
{
    Properties
    {
        _TeamColor("Faction dye (alpha controls strength)", Color) = (1,1,1,0)
        _FogStrength("Scene fog", Range(0,1)) = 1
        [HideInInspector] _UnitFill("Unit light", Range(0,1)) = 0
        [HideInInspector] _StructuralDamage("Collapse progress and sway", Vector) = (0,0,0,0)
        [HideInInspector] _VegetationWind("Plant bend and speed", Vector) = (0,0,0,0)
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
            half _FogStrength;
            half _UnitFill;
            float4 _StructuralDamage;
            float4 _VegetationWind;
        CBUFFER_END

        // Every vertex of a timber, tile or masonry block shares its pivot, release
        // order and landing pose. Keep the same rigid motion in all three passes.
        float3 TurnPart(float3 v, float3 axis, float s, float c)
        {
            return v * c + cross(axis, v) * s + axis * (dot(axis, v) * (1.0 - c));
        }

        half FallPart(inout float3 positionOS, inout float3 normalOS, float4 pivot, float4 landing, float stage)
        {
            // Release in waves inside each interval. All pieces have landed at
            // the stable damage levels, even if the simulation pauses indefinitely.
            float q = pivot.w;
            float2 band = q < .20 ? float2(0, .20) : q < .56 ? float2(.20, .56)
                        : q < .85 ? float2(.56, .85) : float2(.85, 1);
            float t = stage >= band.y ? 1.0 :
                saturate((stage - band.x - .38 * (q - band.x)) / (.62 * (band.y - band.x)));
            float fall = saturate(t / .77);
            float bounce = saturate((t - .77) / .23);
            bounce = 4.0 * bounce * (1.0 - bounce);

            if (t > 0.0)
            {
                float3 delta = landing.xyz - pivot.xyz;
                float h2 = dot(delta.xz, delta.xz);
                float3 axis = h2 < 1e-8 ? float3(1, 0, 0)
                    : float3(-delta.z, 0, delta.x) * rsqrt(max(h2, 1e-8));
                float s, c;
                sincos(landing.w * (fall + .035 * bounce), s, c);
                float3 center = pivot.xyz + delta * float3(fall, fall * fall, fall);
                center.y += .09 * max(0.0, -delta.y) * bounce;
                positionOS = center + TurnPart(positionOS - pivot.xyz, axis, s, c);
                normalOS = TurnPart(normalOS, axis, s, c);
            }
            // Only the structure still above the ground sways.
            float sway = _StructuralDamage.y * (1.0 - fall);
            if (sway != 0.0)
            {
                float s, c;
                sincos(sway, s, c);
                positionOS.xy = c * positionOS.xy + s * float2(-positionOS.y, positionOS.x);
                normalOS.xy = c * normalOS.xy + s * float2(-normalOS.y, normalOS.x);
            }
            return saturate(.68 * fall + .24 * stage);
        }

        half Fracture(inout float3 positionOS, inout float3 normalOS, float4 pivot, float4 landing)
        {
            // Zero by default for buildings and troops. The rooted bend is shared
            // by color, depth and shadows and requires no per-frame CPU updates.
            UNITY_BRANCH if (_VegetationWind.x > 0.0)
            {
                float height=max(0.0,positionOS.y);
                float phase=_Time.y*_VegetationWind.y+unity_ObjectToWorld._m03*.31+unity_ObjectToWorld._m23*.23;
                float bend=sin(phase)+.25*sin(phase*1.73+positionOS.x);
                positionOS.xz+=float2(1,.4)*bend*_VegetationWind.x*height;
            }
            // Troops, vehicles and intact buildings share the same material.
            half scorch = 0.0h;
            UNITY_BRANCH if (_StructuralDamage.x > 0.0)
                scorch = FallPart(positionOS, normalOS, pivot, landing, _StructuralDamage.x);
            return scorch;
        }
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
                float4 pivot : TEXCOORD1;
                float4 landing : TEXCOORD2;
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
                half scorch = Fracture(v.positionOS, v.normalOS, v.pivot, v.landing);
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
                half mask = (.36h + .20h * _UnitFill) * v.pigment.a * _TeamColor.a;
                o.paint = lerp(paint, saturate(dye * value), mask);
                o.paint *= lerp(half3(1, 1, 1), half3(.43h, .35h, .31h), scorch);
                o.surfaceFog.y = lerp(o.surfaceFog.y, 1.0h, scorch);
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
                // A soft, warm bounce on the camera-facing planes of units
                // keeps armour and faces legible at dusk. Leave the scenery
                // and the world lighting untouched.
                half face = saturate(dot(normal,view));
                half bounce = _UnitFill * (1.0h - .72h * saturate(direct.g * bands));
                fill += half3(.30h,.255h,.195h) * bounce * (.45h + .55h * face);
                half3 lit = i.paint * (fill + direct * (.62h * bands));

                half3 halfway = SafeNormalize(sun.direction + view);
                half shine = pow(saturate(dot(normal,halfway)), 8.0h + 58.0h * gloss);
                half3 highlight = lerp(half3(.055h,.055h,.055h), i.paint, metal);
                lit += direct * highlight * (shine * gloss * saturate(nl * 3.0h));
                half edge = 1.0h - face;
                half rim = edge * edge * edge * (.03h + .09h * metal);
                lit += rim * (i.paint + .12h) * (.25h + direct * wrap);
                lit += half3(.055h,.044h,.030h) * bounce * edge * edge;

                #if defined(UNITY_COLORSPACE_GAMMA)
                    lit = LinearToSRGB(lit);
                #endif
                return half4(lerp(lit,MixFog(lit, i.surfaceFog.z),_FogStrength), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            float4 ShadowVertex(float3 positionOS : POSITION, float3 normalOS : NORMAL,
                                float4 pivot : TEXCOORD1, float4 landing : TEXCOORD2) : SV_POSITION
            {
                Fracture(positionOS, normalOS, pivot, landing);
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
            #pragma target 3.0
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            float4 DepthVertex(float3 positionOS : POSITION, float4 pivot : TEXCOORD1,
                               float4 landing : TEXCOORD2) : SV_POSITION
            {
                float3 unusedNormal = float3(0, 0, 0);
                Fracture(positionOS, unusedNormal, pivot, landing);
                return TransformObjectToHClip(positionOS);
            }
            float DepthFragment(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
