#ifndef ZHULU_WORLD_HORIZON
#define ZHULU_WORLD_HORIZON
half4 WorldHorizon(float2 ground)
{
    // Continue the real coastline in soft colour. Mip filtering
    // keeps roads and buildings from repeating outside the map.
    float2 extent=float2(1200,800)*_MapScale;
    float2 closest=clamp(ground,float2(0,0),extent);
    float beyond=length(ground-closest);
    float2 drift=ground*float2(.000063,.000132);
    half rolling=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,drift).r-.5h;
    half wisps=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,drift*3.7+rolling*.003).r-.5h;
    half veil=rolling*.64h+wisps*.36h;
    float2 uv=closest/extent;
    uv.y=1-uv.y;
    half fade=smoothstep(0,96,beyond*(1+.53*veil));
    half3 rim=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,uv,2.6+4.6*fade).rgb;
    half3 hills=half3(.45h,.66h,.51h);
    half3 sea=half3(.17h,.57h,.64h);
    half3 clouds=half3(.91h,.96h,.83h);
    #if !defined(UNITY_COLORSPACE_GAMMA)
        hills=SRGBToLinear(hills);
        sea=SRGBToLinear(sea);
        clouds=SRGBToLinear(clouds);
    #endif
    half water=smoothstep(-.06h,.10h,rim.b-rim.r);
    half3 horizon=lerp(hills,sea,water)*(1+.18h*veil);
    half haze=smoothstep(0,460,beyond)*.34h+.24h*smoothstep(.07h,.38h,veil);
    return half4(lerp(rim,lerp(horizon,clouds,haze),fade),1);
}
#endif
