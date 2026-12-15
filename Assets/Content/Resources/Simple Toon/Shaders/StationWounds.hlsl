#ifndef SS3D_STATION_WOUNDS_INCLUDED
#define SS3D_STATION_WOUNDS_INCLUDED

// Limb damage on a person (CharacterSootView, LimbDamageLook), read through the bone capsule nearest the pixel like
// their soot (StationScorch.hlsl), so it is laid out in that bone's frame and stays on the limb as it moves. Skin
// bruises, then cuts open; cloth over the same zone (_SS3DDamageCloth) scuffs, then tears with blood soaked round each
// tear. Flat colours with crisp edges, like the station's blood.

#include "StationBlood.hlsl"

// Per zone, by BodyZone: x how bruised and y how cut (0..1), z how much of the cutting is slashes rather than punctures.
float4 _SS3DDamage[8];
// 1 on cloth: a worn garment, underwear or socks.
float _SS3DDamageCloth;

// How much of each layer covers a point, 0..1.
struct StationWound
{
    float bruise;
    // The darker middle of a bruise.
    float bruiseCore;
    // A wider ring round each cut: reddened skin, or the blood a torn garment soaked up.
    float soak;
    float cut;
    // The deep middle of a cut, or the wound seen through a torn garment.
    float cutCore;
};

StationWound Station_CharacterWound(StationCapsule capsule)
{
    StationWound wound = (StationWound)0;
    float4 damage = _SS3DDamage[min(capsule.zone, 7)];
    if (damage.x <= 0.004)
        return wound;

    // Blotches a hand across; more damage spreads them and darkens their middles.
    float3 p = capsule.local + capsule.bone * 3.7;
    float bruisePattern = Station_ScorchNoise(p * 7.0) * 0.7 + Station_ScorchNoise(p * 19.0 + 4.0) * 0.3;
    float bruiseLine = 0.72 - damage.x * 0.32;
    wound.bruise = smoothstep(bruiseLine - 0.015, bruiseLine + 0.015, bruisePattern);
    wound.bruiseCore = smoothstep(bruiseLine + 0.085, bruiseLine + 0.115, bruisePattern);

    if (damage.y <= 0.004)
        return wound;

    // Cuts: slashes are long thin marks round the limb, slanted across its bone; punctures are round. Stretching the
    // noise across the bone and squeezing it along gives the slash its shape.
    float3 axis = _SS3DSootBoneEnds[capsule.bone].xyz;
    axis *= rsqrt(max(dot(axis, axis), 1e-6));
    float along = dot(capsule.local, axis);
    float3 across = capsule.local - axis * along;
    float3 side = cross(axis, float3(0.31, 0.0, 0.95));
    side *= rsqrt(max(dot(side, side), 1e-6));
    along += dot(across, side) * 0.6 * damage.z;
    float3 q = across * lerp(30.0, 8.0, damage.z) + axis * (along * lerp(30.0, 52.0, damage.z)) + capsule.bone * 5.3;
    float cutPattern = Station_ScorchNoise(q) * 0.82 + Station_ScorchNoise(p * 61.0 + 9.0) * 0.18;
    float cutLine = 0.80 - damage.y * 0.22;
    wound.soak = smoothstep(cutLine - 0.065, cutLine - 0.045, cutPattern) * saturate(damage.y * 3.0);
    wound.cut = smoothstep(cutLine - 0.012, cutLine + 0.012, cutPattern);
    wound.cutCore = smoothstep(cutLine + 0.07, cutLine + 0.095, cutPattern);
    return wound;
}

// Skin bruises purple and cuts red with dark middles. Cloth goes grimy, and each tear is a solid patch of dark blood with
// the red wound showing through its middle: a dark hole would vanish into a dark uniform and leave only a red ring. A
// bruise is purple at the skin's own lightness, so it reads as a bruise on any skin tone.
half3 Station_WoundAlbedo(half3 albedo, StationWound wound)
{
    if (_SS3DDamageCloth > 0.5)
    {
        albedo = lerp(albedo, albedo * half3(0.80, 0.77, 0.74), wound.bruise);
        albedo = lerp(albedo, albedo * half3(0.64, 0.60, 0.57), wound.bruiseCore);
        albedo = lerp(albedo, half3(0.22, 0.014, 0.01), wound.soak);
        albedo = lerp(albedo, half3(0.17, 0.01, 0.007), wound.cut);
        return lerp(albedo, half3(0.52, 0.045, 0.035), wound.cutCore);
    }

    half lightness = dot(albedo, half3(0.2126, 0.7152, 0.0722));
    albedo = lerp(albedo, lerp(albedo, lightness * half3(0.78, 0.50, 0.80), 0.8), wound.bruise);
    albedo = lerp(albedo, lightness * half3(0.50, 0.26, 0.52), wound.bruiseCore);
    albedo = lerp(albedo, albedo * half3(1.0, 0.72, 0.70), wound.soak);
    albedo = lerp(albedo, half3(0.52, 0.045, 0.035), wound.cut);
    return lerp(albedo, half3(0.20, 0.012, 0.01), wound.cutCore);
}

#endif
