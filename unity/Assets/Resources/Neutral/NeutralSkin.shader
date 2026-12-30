Shader "Zhulu/NeutralSkin"
{
    Properties
    {
        _Paint("Albedo",2D)="white"{}
        _Detail("Normal",2D)="bump"{}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Paint); SAMPLER(sampler_Paint);
            TEXTURE2D(_Detail); SAMPLER(sampler_Detail);
            struct Input { float4 pos:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0; float3 mat:TEXCOORD1; };
            struct Vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 mat:TEXCOORD1;
                half3 n:TEXCOORD2; half4 t:TEXCOORD3; half3 view:TEXCOORD4; };
            Vary vert(Input i)
            {
                Vary o;
                float3 p=TransformObjectToWorld(i.pos.xyz);
                o.pos=TransformWorldToHClip(p);
                o.n=TransformObjectToWorldNormal(i.n);
                o.t=half4(TransformObjectToWorldDir(i.t.xyz),i.t.w);
                o.view=GetWorldSpaceNormalizeViewDir(p);
                o.uv=i.uv; o.mat=i.mat;
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                half3 baseColor, map;
                if (i.mat.x < -0.5)
                {
                    float2 directUv = float2(i.uv.x, 1.0 - i.uv.y);
                    baseColor = SAMPLE_TEXTURE2D(_Paint, sampler_Paint, directUv).rgb;
                    map = SAMPLE_TEXTURE2D(_Detail, sampler_Detail, directUv).xyz * 2 - 1;
                }
                else
                {
                    float k=floor(i.mat.x+.5);
                    float2 tile=float2(fmod(k,6.0),floor(k/6.0));
                    float2 uv=(tile*136+4+frac(i.uv)*128)/816;
                    uv.y=1-uv.y;
                    float2 grad=i.uv*float2(128,-128)/816;
                    float2 dx=clamp(ddx(grad),-.006,.006),dy=clamp(ddy(grad),-.006,.006);
                    baseColor=SAMPLE_TEXTURE2D_GRAD(_Paint,sampler_Paint,uv,dx,dy).rgb;
                    map=SAMPLE_TEXTURE2D_GRAD(_Detail,sampler_Detail,uv,dx,dy).xyz*2-1;
                }
                half3 n=normalize(i.n+.72*(map.x*i.t.xyz+map.y*cross(i.n,i.t.xyz)*i.t.w));
                half3 l=normalize(half3(-.45,.8,.55));
                half3 v=normalize(i.view);
                half shine=pow(saturate(dot(n,normalize(l+v))),lerp(80,9,i.mat.z));
                half3 color=baseColor*(half3(.43,.44,.50)+half3(.83,.77,.65)*saturate(dot(l,n)*.8+.2));
                color+=shine*lerp(half3(.11,.10,.09),baseColor,i.mat.y)*(1-.65*i.mat.z);
                color+=half3(.16,.12,.08)*pow(1-saturate(dot(n,v)),3)*saturate(n.y+.25);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
