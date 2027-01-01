#ifndef SS3D_STATION_EMISSION_INCLUDED
#define SS3D_STATION_EMISSION_INCLUDED

float4 _SS3DStationFalloff;

half Station_EmissionBoost()
{
    return _SS3DStationFalloff.z;
}

half3 Station_Emission(half3 emission)
{
    half boost = Station_EmissionBoost();
    UNITY_BRANCH
    if (boost > 0.0h)
    {
        half peak = Max3(emission.r, emission.g, emission.b);
        half gain = smoothstep(0.075h, 0.32h, peak) * boost;
        half3 share = emission / max(peak, 0.001h);
        emission += emission * share * share * (gain / max(0.24h, peak));
    }
    return emission;
}

half3 Station_MappedEmission(TEXTURE2D_PARAM(map, mapSampler), float2 uv, half3 tint)
{
    half3 emission = 0.0h;
    UNITY_BRANCH
    if (any(tint))
        emission = Station_Emission(SAMPLE_TEXTURE2D(map, mapSampler, uv).rgb * tint);
    return emission;
}

#endif
