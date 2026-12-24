#ifndef SS3D_STATION_SCORCH_INCLUDED
#define SS3D_STATION_SCORCH_INCLUDED

// Fire scorch on the station (AtmosScorch on the server, AtmosScorchView on the client): one texel per tile of how
// charred the air's cell got. Floors char where they lie; a wall face, a cabinet side or a table edge reads the tile
// in front of it, so soot climbs a wall on the burnt side only. Heavier char climbs higher. Only renderers that take
// world decals (tile objects, PlacedTileObject) char: people and loose items keep their colours, as with blood.

#include "Assets/Content/Resources/Simple Toon/Shaders/TileChart.hlsl"

TEXTURE2D(_SS3DScorch);
SAMPLER(sampler_SS3DScorch);
// The flamethrower's scorch blot (Resources/Combat/NapalmScorch), stamped to give the char its shape.
TEXTURE2D(_SS3DScorchMask);
SAMPLER(sampler_SS3DScorchMask);
// min x, min z, width, height in tiles of the chart (TileChart.hlsl); width 0 = nothing charred anywhere.
float4 _SS3DScorchBounds;

// Soot on people (CharacterSootView) and folded garments (ClothSoot), set per renderer: the number of capsules in use
// (0 = none, at most 16), each a rigid world-to-bone matrix and its end in that frame (w = body zone), and the soot
// level of each zone (zone 0 in [0].x, zone 4 in [1].x).
float _SS3DSootCount;
float4x4 _SS3DSootBones[16];
float4 _SS3DSootBoneEnds[16];
float4 _SS3DSootLevels[2];

// Matches DecalRenderingLayers.ReceiveWorldDecals.
#define SS3D_SCORCH_RENDERING_LAYER 2u

float Station_ScorchHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float Station_ScorchNoise(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(lerp(Station_ScorchHash(i), Station_ScorchHash(i + float3(1, 0, 0)), u.x),
             lerp(Station_ScorchHash(i + float3(0, 1, 0)), Station_ScorchHash(i + float3(1, 1, 0)), u.x), u.y),
        lerp(lerp(Station_ScorchHash(i + float3(0, 0, 1)), Station_ScorchHash(i + float3(1, 0, 1)), u.x),
             lerp(Station_ScorchHash(i + float3(0, 1, 1)), Station_ScorchHash(i + float3(1, 1, 1)), u.x), u.y),
        u.z);
}

// Burn marks stamped across a surface: the flamethrower's scorch blot (Combat/NapalmScorch, its alpha), one per
// cell on a jittered grid, turned and sized per cell (sizeMin..sizeMax across); the four nearest cells cover any point.
float Station_ScorchStamps(float2 planar, float cellSize, float sizeMin, float sizeMax, float seed)
{
    float2 base = floor(planar / cellSize - 0.5);
    float best = 0.0;
    [unroll]
    for (int i = 0; i < 4; i++)
    {
        float2 cell = base + float2(i & 1, i >> 1);
        float jitterX = Station_ScorchHash(float3(cell, 1.7 + seed));
        float jitterZ = Station_ScorchHash(float3(cell, 5.3 + seed));
        float turn = Station_ScorchHash(float3(cell, 9.1 + seed)) * 6.2831853;
        float size = lerp(sizeMin, sizeMax, Station_ScorchHash(float3(cell, 13.9 + seed)));
        float2 centre = (cell + 0.5 + (float2(jitterX, jitterZ) - 0.5) * 0.7) * cellSize;
        float2 d = planar - centre;
        float c = cos(turn);
        float sn = sin(turn);
        float2 uv = float2(c * d.x - sn * d.y, sn * d.x + c * d.y) / size + 0.5;
        if (all(uv > 0.0) && all(uv < 1.0))
            best = max(best, SAMPLE_TEXTURE2D_LOD(_SS3DScorchMask, sampler_SS3DScorchMask, uv, 0).a);
    }

    return best;
}

// The char level sets how much of a 0..1 pattern shows: a light burn leaves the blots' dark cores, a full one merges
// them into solid black with ragged gaps. grainPos sets the scale of the fine grain (about 13 per metre on the station).
float Station_SootCover(float level, float pattern, float3 grainPos)
{
    float threshold = 1.0 - level;
    float soot = smoothstep(threshold - 0.3, threshold + 0.3, pattern + level * 0.2);
    // Grain: even solid char varies in how black it is, finely.
    float grain = Station_ScorchNoise(grainPos + 3.0) * 0.6 + Station_ScorchNoise(grainPos * 2.4 + 7.0) * 0.4;
    return soot * lerp(0.72, 1.0, grain);
}

// How much soot covers this point, 0..1.
float Station_Soot(float3 positionWS, float3 normalWS)
{
    if (_SS3DScorchBounds.z <= 0.0 || (GetMeshRenderingLayer() & SS3D_SCORCH_RENDERING_LAYER) == 0u)
        return 0.0;

    // The char belongs to the tiles: read, and shaped, where they lie on the chart, so a shuttle's flies along with it.
    float2 heading;
    positionWS.xz = TileChart_From(positionWS.xz, positionWS.xz - normalWS.xz * 0.1, heading);
    normalWS.xz = TileChart_Turn(normalWS.xz, heading);

    // Step half a tile out along the surface's horizontal facing: floors stay put, walls read the room they face.
    float2 facing = normalWS.xz;
    float facingLength = length(facing);
    bool upright = facingLength > 0.3;
    float2 facingDir = upright ? facing / facingLength : 0.0;
    // Outside the charred area's box (padded for the wobble below) before paying for any noise: with one room burnt,
    // every other station pixel stops here.
    float2 roughUv = (positionWS.xz + facingDir * 0.5 - _SS3DScorchBounds.xy + 0.5) / _SS3DScorchBounds.zw;
    float2 pad = 0.4 / _SS3DScorchBounds.zw;
    if (any(roughUv < -pad) || any(roughUv > 1.0 + pad))
        return 0.0;

    // A slow wobble on where the tile level is read hides the one-texel-per-tile grid.
    float2 wobble = float2(Station_ScorchNoise(positionWS * 0.9), Station_ScorchNoise(positionWS * 0.9 + 17.0)) - 0.5;
    float2 xz = positionWS.xz + facingDir * 0.5 + wobble * 0.7;
    float2 uv = (xz - _SS3DScorchBounds.xy + 0.5) / _SS3DScorchBounds.zw;
    if (any(uv < 0.0) || any(uv > 1.0))
        return 0.0;

    float level = SAMPLE_TEXTURE2D_LOD(_SS3DScorch, sampler_SS3DScorch, uv, 0).r;
    if (level <= 0.004)
        return 0.0;

    // Floors take the stamps flat; a wall takes them across its face (along it, and up).
    float2 planar = upright ? float2(dot(positionWS.xz, float2(-facingDir.y, facingDir.x)), positionWS.y) : positionWS.xz;
    float stamps = Station_ScorchStamps(planar, 1.1, 1.3, 2.1, 0.0);
    // Smaller blots in between give the char detail at the scale the camera sees it.
    float flecks = Station_ScorchStamps(planar, 0.42, 0.45, 0.85, 31.0);
    float mottle = Station_ScorchNoise(positionWS * 1.9);
    float pattern = max(stamps, flecks * 0.85) * 0.75 + mottle * 0.35;

    float soot = Station_SootCover(level, pattern, positionWS * 13.0);

    // Soot climbs with the char: a light burn blackens the floor and wall feet, a full one stays solid to about 1.9 m
    // and still marks the wall tops (classic 2.07 m).
    float reach = lerp(0.8, 3.2, level);
    float height = positionWS.y + (mottle - 0.5) * 0.5;
    return soot * (1.0 - smoothstep(reach * 0.6, reach, height));
}

// The bone capsule nearest a point on a person (_SS3DSootBones, set while they are sooted or bloodied): the point in
// that bone's frame, which capsule, and its body zone. Soot and a gib's blood both read it, so a person pays for one
// search.
struct StationCapsule
{
    float3 local;
    int bone;
    int zone;
};

StationCapsule Station_NearestCapsule(float3 positionWS)
{
    StationCapsule capsule;
    capsule.local = 0.0;
    capsule.bone = 0;
    capsule.zone = 0;

    float nearest = 1e6;
    int count = min((int)_SS3DSootCount, 16);
    [loop]
    for (int i = 0; i < count; i++)
    {
        float3 p = mul(_SS3DSootBones[i], float4(positionWS, 1.0)).xyz;
        float3 end = _SS3DSootBoneEnds[i].xyz;
        float along = saturate(dot(p, end) / max(dot(end, end), 1e-5));
        // A little noise on the distance makes the line between two zones ragged instead of a clean cut.
        float d = length(p - end * along) + (Station_ScorchNoise(p * 18.0 + i) - 0.5) * 0.04;
        if (d < nearest)
        {
            nearest = d;
            capsule.local = p;
            capsule.zone = (int)_SS3DSootBoneEnds[i].w;
            capsule.bone = i;
        }
    }

    return capsule;
}

// Soot on a person: reads the level of the nearest capsule's zone, and lays the same blots out in the bone's frame at
// body scale, across whichever of its planes the surface faces most.
float Station_CharacterSoot(StationCapsule capsule, float3 normalWS)
{
    int zone = capsule.zone;
    int nearestBone = capsule.bone;
    float3 local = capsule.local;
    float4 levels = zone < 4 ? _SS3DSootLevels[0] : _SS3DSootLevels[1];
    int slot = zone & 3;
    float level = slot == 0 ? levels.x : slot == 1 ? levels.y : slot == 2 ? levels.z : levels.w;
    if (level <= 0.004)
        return 0.0;

    float3 n = abs(mul((float3x3)_SS3DSootBones[nearestBone], normalWS));
    float2 planar = n.x > n.y && n.x > n.z ? local.yz : n.y > n.z ? local.xz : local.xy;
    planar += nearestBone * 3.7;
    float stamps = Station_ScorchStamps(planar, 0.16, 0.18, 0.32, 0.0);
    float flecks = Station_ScorchStamps(planar, 0.06, 0.07, 0.13, 31.0);
    float mottle = Station_ScorchNoise(local * 14.0);
    float pattern = max(stamps, flecks * 0.85) * 0.75 + mottle * 0.35;
    return Station_SootCover(level, pattern, local * 45.0);
}

// Char tints the albedo and also soaks up light: station lights roll off softly with no tonemapping, so a lit floor
// reaches several times its albedo, and darker albedo alone still lands at a light grey.
half3 Station_ScorchAlbedo(half3 albedo, float soot)
{
    // Soot is near neutral: keep a little of the surface's hue, or a yellow jumpsuit chars brown instead of black.
    half luma = dot(albedo, half3(0.2126, 0.7152, 0.0722));
    half3 charred = lerp(luma.xxx, albedo, 0.3) * 0.12 + half3(0.03, 0.024, 0.019);
    return lerp(albedo, charred, soot);
}

half3 Station_ScorchLight(half3 colour, float soot)
{
    return colour * lerp(1.0, 0.2, soot);
}

#endif
