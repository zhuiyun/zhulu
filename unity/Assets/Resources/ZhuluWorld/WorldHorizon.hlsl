#ifndef ZHULU_WORLD_HORIZON
#define ZHULU_WORLD_HORIZON
half4 WorldHorizon(float2 ground)
{
    float2 extent=float2(1200,800)*_MapScale;
    float2 nearest=clamp(ground,float2(0,0),extent);
    float2 outside=ground-nearest;
    float d=length(outside);

    // Keep the contours in world space as the camera rotates. Noise in the
    // shared grain texture is linear, tileable and already mip filtered.
    float2 q=float2(.82*ground.x+.57*ground.y,.82*ground.y-.57*ground.x);
    half bend=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,q*float2(.000012,.000018)).r-.5h;
    half bank=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,q*float2(.000029,.000048)+bend*.006).r-.5h;
    half hill=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,q*float2(.000071,.000127)+bank*.006).r-.5h;
    half rock=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,q*float2(.00023,.00033)+hill*.004).r-.5h;
    half mist=SAMPLE_TEXTURE2D(_Soil,sampler_Soil,ground*float2(.000025,.000107)+bank*.005+hill*.002).r-.5h;

    // Widen the sample footprint into the map with distance from the seam.
    // Keep high frequencies only at the join, so paths end at the border.
    float2 toUV=float2(1,-1)/extent;
    float2 edge=nearest*toUV+float2(0,1);
    float2 drift=float2(bank+.27*rock,hill+.31*bank);
    float2 inner=edge+(drift*1.35-outside/(d+1.0)*.45)*min(d,33.0)*toUV;
    half3 joinTint=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,inner,1.9+3.8*smoothstep(0,29,d)).rgb;

    // The low resolution map separates sea from land and filters out small
    // islands. Warp this boundary gently as it disappears into the haze.
    float reach=d/(d+240);
    float2 current=float2(1.12*bend+.43*bank,-.94*bend+bank*.74)+drift*.31;
    float2 shelf=edge+toUV*(current*317*reach-outside*(30/(d+68)));
    half3 coast=SAMPLE_TEXTURE2D_LOD(_BaseMap,sampler_BaseMap,shelf,5.55+3.25*reach+.68*smoothstep(0,122,d)).rgb;
    half water=smoothstep(-.1h,.089h,coast.b-coast.r);

    half profile=bank+.58h*hill+.26h*rock;
    half ridge=smoothstep(-.43h,.48h,profile+.29h*bend);
    half light=.08h*hill+.036h*rock;
    half3 land=lerp(half3(.305h,.545h,.475h),half3(.645h,.75h,.48h),ridge)+light;
    half3 sea=half3(.127h,.588h,.685h)+.024h*mist+.043h*bend;
    half3 clouds=half3(.915h,.948h,.825h);
    half veil=smoothstep(-.155h,.565h,mist+.34h*bank+.21h*hill+.12h*rock);
    half distanceFog=smoothstep(16,1320,d*(1+.73*bend+.43*hill));
    half cloudFade=smoothstep(0,235,d*(1.28+.56*bank+.71*mist));
    half haze=lerp(.16h,.025h,water)+.52h*distanceFog+(.24h-.09h*distanceFog)*veil*cloudFade;
    half3 horizon=lerp(lerp(land,sea,water),clouds,haze);
    #if !defined(UNITY_COLORSPACE_GAMMA)
        horizon=SRGBToLinear(horizon);
    #endif
    half fade=smoothstep(0,76,d*(1.39+1.25*hill+.65*rock));
    return half4(lerp(joinTint,horizon,fade),1);
}
#endif
