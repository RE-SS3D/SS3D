#ifndef SS3D_STATION_SOLES_INCLUDED
#define SS3D_STATION_SOLES_INCLUDED

// Dirt on the soles of shoes and bare feet (SoleDirtView on a body, ClothSoot on shoes lying about), set per renderer: what
// lies within a few centimetres of the sole takes the colour of what was trodden in, with a ragged edge that climbs the
// dirtier it is.

#include "StationScorch.hlsl"

// How many soles are set (0, the default: everything else in the station pays one branch), the frame of each (world to
// sole: y up from the sole, z to the toes) and its dirt (linear colour, and how dirty in w, 0..1).
float _SS3DSoleCount;
float4x4 _SS3DSoleFrames[2];
float4 _SS3DSoleDirt[2];

half3 Station_SoleAlbedo(half3 albedo, float3 positionWS)
{
    if (_SS3DSoleCount < 0.5)
        return albedo;

    float3 p = mul(_SS3DSoleFrames[0], float4(positionWS, 1.0)).xyz;
    float4 dirt = _SS3DSoleDirt[0];
    if (_SS3DSoleCount > 1.5)
    {
        float3 other = mul(_SS3DSoleFrames[1], float4(positionWS, 1.0)).xyz;
        if (dot(other.xz, other.xz) < dot(p.xz, p.xz))
        {
            p = other;
            dirt = _SS3DSoleDirt[1];
        }
    }

    if (dirt.w <= 0.004)
        return albedo;

    float ragged = Station_ScorchNoise(p * 48.0) * 0.6 + Station_ScorchNoise(p * 120.0 + 5.0) * 0.4;
    float climbs = (0.012 + 0.045 * dirt.w) * lerp(0.35, 1.65, ragged);
    float cover = 1.0 - smoothstep(climbs - 0.003, climbs + 0.003, p.y);
    // Specks flung above it.
    float speck = Station_ScorchNoise(p * 95.0 + 31.0);
    cover = max(cover, smoothstep(0.80, 0.84, speck) * (1.0 - smoothstep(0.05, 0.14, p.y)) * dirt.w);
    return lerp(albedo, dirt.rgb, cover);
}

#endif
