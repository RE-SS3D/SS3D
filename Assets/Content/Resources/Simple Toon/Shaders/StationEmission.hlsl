#ifndef SS3D_STATION_EMISSION_INCLUDED
#define SS3D_STATION_EMISSION_INCLUDED

float4 _SS3DStationFalloff;

half3 Station_Emission(half3 emission)
{
    half boost = _SS3DStationFalloff.z;
    UNITY_BRANCH
    if (boost > 0.0h)
    {
        half peak = Max3(emission.r, emission.g, emission.b);
        half gain = saturate((peak - 0.35h) * 2.0h) * boost;
        emission += emission * (gain / max(1.0h, peak));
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
