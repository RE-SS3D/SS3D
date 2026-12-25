#ifndef SS3D_STATION_BLOOD_INCLUDED
#define SS3D_STATION_BLOOD_INCLUDED

// Blood on a cut-off or gibbed body part (BodyPartLook), set per renderer through its property blocks: blotches all
// over at the part's level, soaked solid near where it was cut off. Laid out in the mesh's own space, so it stays on
// the part as the part tumbles; a baked skinned part carries its rest pose in uv3, so it stays put as the part bends
// too. An item near a gib takes the burst's blood the same way, the burst as one more "cut" (GibSpatter).
//
// Blood sprayed round a gib on what stays put (walls, floors, furniture; GibSpatter) is laid out in world space
// instead, from a global list of the latest bursts, on the renderers GibSpatter marked with the spatter rendering
// layer: they keep no property block, so they stay SRP-batched, and nothing that walks into the spray later picks it up.

#include "StationScorch.hlsl"

// x how bloody, 0..1 (0 = clean, the default: everything else in the station pays one branch);
// y a seed, so no two parts bleed alike; z 1 when the mesh carries its rest pose in uv3; w how many cuts (at most 6).
float4 _SS3DBlood;
// Where the part was cut off the body, in the mesh's own space (xyz), and how far its blood soaks from there (w, metres).
float4 _SS3DBloodCuts[6];

// DecalRenderingLayers.BloodSpatter.
#define SS3D_SPATTER_RENDERING_LAYER 16u
// GibSpatter.MostSpatters.
#define SS3D_MOST_SPATTERS 16
// The latest bursts, in any order: where each was (xyz, on the chart of tiles, TileChart.hlsl) and how far its blood reached (w, metres); count how many.
float4 _SS3DSpatter[SS3D_MOST_SPATTERS];
float _SS3DSpatterCount;
// GibSpatterWash.Reach.
#define SS3D_WASH_REACH 4
// The tiles mopped since each burst, a bit a tile round the burst's own, 24 to a float (GibSpatterWash).
float4 _SS3DSpatterWashed[SS3D_MOST_SPATTERS];

// Whether the tile a surface lies over (a wall: the one it faces, as BloodSplats.IsOver) was mopped since a burst.
bool Station_Washed(int burst, float2 tile)
{
    int2 offset = (int2)(tile - round(_SS3DSpatter[burst].xz)) + SS3D_WASH_REACH;
    const int side = SS3D_WASH_REACH * 2 + 1;
    if (any(offset < 0) || any(offset >= side))
        return false;

    uint bit = (uint)(offset.y * side + offset.x);
    return (((uint)_SS3DSpatterWashed[burst][bit / 24u] >> (bit % 24u)) & 1u) != 0u;
}

// A gib's blood on a person (CharacterSootView), set per renderer beside the soot's bone capsules: for each capsule two
// bursts ([capsule * 2], [capsule * 2 + 1]), each where it went off in that capsule's bone frame (xyz) and how far its
// blood reached (w, metres; 0 = none). Read through the nearest capsule, so the blood stays on the side of the limb
// that faced the burst as the limb moves.
float4 _SS3DCharacterBlood[32];
// The blood of the wearer's own wounds a garment soaked up (ClothSoot.Stains), by zone, as _SS3DSootLevels is.
float4 _SS3DStainLevels[2];

// Where on the mesh to lay the blood out: its rest pose when it has one, else where the vertex is.
float3 Station_BloodPosition(float3 positionOS, float4 restPosition)
{
    return _SS3DBlood.z > 0.5 ? restPosition.xyz : positionOS;
}

// Blotches a few centimetres across with ragged edges, at p: the level (0..1) sets how much of the pattern shows, and
// the edge stays crisp, like the station's flat colours. Returns the cover (x) and how thick it is there (y).
float2 Station_BloodBlotches(float3 p, float level)
{
    float pattern = Station_ScorchNoise(p * 17.0) * 0.65 + Station_ScorchNoise(p * 43.0 + 11.0) * 0.35;
    float threshold = 1.0 - level;
    float cover = smoothstep(threshold - 0.035, threshold + 0.035, pattern);
    float thick = smoothstep(threshold + 0.09, threshold + 0.17, pattern);
    return float2(cover, thick);
}

// How much blood covers this point (x, 0..1) and how thick it is there (y, 0..1).
float2 Station_Blood(float3 meshPosition)
{
    if (_SS3DBlood.x <= 0.0)
        return 0.0;

    // Soaked near a cut, fading out over its reach.
    float soak = 0.0;
    int cuts = min((int)_SS3DBlood.w, 6);
    [loop]
    for (int i = 0; i < cuts; i++)
    {
        float4 cut = _SS3DBloodCuts[i];
        soak = max(soak, 1.0 - saturate(distance(meshPosition, cut.xyz) / max(cut.w, 1e-3)));
    }

    float level = saturate(_SS3DBlood.x * 0.75 + soak * soak * 1.1);
    return Station_BloodBlotches(meshPosition + _SS3DBlood.y * float3(7.31, 3.17, 5.71), level);
}

// How much of a gib's spray covers this point of a marked fixed surface (x, 0..1) and how thick it is there (y): thick
// near the burst, thinning out to its reach, and only on the side that faced it.
float2 Station_Spatter(float3 positionWS, float3 normalWS)
{
    if (_SS3DSpatterCount < 0.5 || (GetMeshRenderingLayer() & SS3D_SPATTER_RENDERING_LAYER) == 0u)
        return 0.0;

    float2 heading;
    positionWS.xz = TileChart_From(positionWS.xz, positionWS.xz - normalWS.xz * 0.1, heading);
    normalWS.xz = TileChart_Turn(normalWS.xz, heading);

    float soak = 0.0;
    float2 tile = round(positionWS.xz + normalWS.xz * 0.4);
    int count = min((int)_SS3DSpatterCount, SS3D_MOST_SPATTERS);
    [loop]
    for (int i = 0; i < count; i++)
    {
        float4 spatter = _SS3DSpatter[i];
        float3 toBurst = spatter.xyz - positionWS;
        float dist = length(toBurst);
        if (dist >= spatter.w || Station_Washed(i, tile))
            continue;

        // Facing the burst; a little past edge-on still catches some, so a corner doesn't cut it off straight.
        float facing = saturate(dot(normalWS, toBurst) / max(dist, 1e-4) * 4.0 + 0.2);
        soak = max(soak, (1.0 - saturate(dist / max(spatter.w, 1e-3))) * facing);
    }

    if (soak <= 0.0)
        return 0.0;

    // Gentler than a cut's soak: a wall a couple of metres off still catches some.
    return Station_BloodBlotches(positionWS, soak * sqrt(soak));
}

// How much of a gib's blood covers this point of a person (x, 0..1) and how thick it is (y), from the capsule nearest it.
float2 Station_CharacterBlood(StationCapsule capsule, float3 normalWS)
{
    // The capsule's frame is rigid, so it turns the normal without stretching it.
    float3 normal = mul((float3x3)_SS3DSootBones[capsule.bone], normalWS);
    float soak = 0.0;
    [unroll]
    for (int k = 0; k < 2; k++)
    {
        float4 burst = _SS3DCharacterBlood[capsule.bone * 2 + k];
        if (burst.w > 0.0)
        {
            float3 toBurst = burst.xyz - capsule.local;
            float dist = length(toBurst);
            float facing = saturate(dot(normal, toBurst) / max(dist, 1e-4) * 4.0 + 0.2);
            soak = max(soak, (1.0 - saturate(dist / burst.w)) * facing);
        }
    }

    // Its own stains soak through all round the limb, and never cover the cloth completely.
    float4 stains = capsule.zone < 4 ? _SS3DStainLevels[0] : _SS3DStainLevels[1];
    float level = max(soak * sqrt(soak), stains[capsule.zone & 3] * 0.7);
    if (level <= 0.004)
        return 0.0;

    return Station_BloodBlotches(capsule.local + capsule.bone * 3.7, level);
}

// Fresh red where it is thin, near black where it pooled. Green stays above blue: the station's cool white fixtures
// lift blue, and a red with more blue than green goes purple under them.
half3 Station_BloodAlbedo(half3 albedo, float2 blood)
{
    half3 colour = lerp(half3(0.40, 0.022, 0.014), half3(0.15, 0.008, 0.005), blood.y);
    return lerp(albedo, colour, blood.x);
}

#endif
