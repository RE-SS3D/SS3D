#ifndef SS3D_STATION_SOLES_INCLUDED
#define SS3D_STATION_SOLES_INCLUDED

// Dirt on the soles of shoes and bare feet (SoleDirtView on a body, ClothSoot on shoes lying about), set per renderer: what
// lies within a few centimetres of the sole takes the colour of what was trodden in, with a ragged edge that climbs the
// dirtier it is. And a body that waded through liquid is wet up to how deep it went (WetLegsView), till it dries.

#include "StationScorch.hlsl"

// How many soles are set (0, the default: everything else in the station pays one branch), the frame of each (world to
// sole: y up from the sole, z to the toes) and its dirt (linear colour, and how dirty in w, 0..1).
float _SS3DSoleCount;
float4x4 _SS3DSoleFrames[2];
float4 _SS3DSoleDirt[2];

// Wet from wading (WetLegsView), set per renderer: x the wet line's height (world), y how wet it still is (0..1; 0, the
// default, is dry: everything else in the station pays one branch). The liquid's colour (linear) and how much of it shows
// on what is wet (w: none for clear water, which only darkens).
float4 _SS3DWet;
float4 _SS3DWetColour;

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

// What lies under the wet line, ragged as a splashed hem, is darker and takes a share of the liquid's colour.
half3 Station_WetAlbedo(half3 albedo, float3 positionWS)
{
    if (_SS3DWet.y <= 0.0)
        return albedo;

    float ragged = Station_ScorchNoise(positionWS * 21.0) * 0.6 + Station_ScorchNoise(positionWS * 57.0 + 3.0) * 0.4;
    float wetLine = _SS3DWet.x + (ragged - 0.5) * 0.05;
    float cover = 1.0 - smoothstep(wetLine - 0.004, wetLine + 0.004, positionWS.y);
    half3 wet = lerp(albedo * 0.65, _SS3DWetColour.rgb, _SS3DWetColour.w);
    return lerp(albedo, wet, cover * _SS3DWet.y);
}

#endif
