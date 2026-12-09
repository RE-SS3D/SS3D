#ifndef SS3D_STATION_SCORCH_INCLUDED
#define SS3D_STATION_SCORCH_INCLUDED

// Fire scorch on the station (AtmosScorch on the server, AtmosScorchView on the client): one texel per tile of how
// charred the air's cell got. Floors char where they lie; a wall face, a cabinet side or a table edge reads the tile
// in front of it, so soot climbs a wall on the burnt side only. Heavier char climbs higher. Only renderers that take
// world decals (tile objects, PlacedTileObject) char: people and loose items keep their colours, as with blood.

TEXTURE2D(_SS3DScorch);
SAMPLER(sampler_SS3DScorch);
// The flamethrower's scorch blot (Resources/Combat/NapalmScorch), stamped to give the char its shape.
TEXTURE2D(_SS3DScorchMask);
SAMPLER(sampler_SS3DScorchMask);
// min x, min z, width, height in tiles; width 0 = nothing charred anywhere.
float4 _SS3DScorchBounds;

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

// How much soot covers this point, 0..1.
float Station_Soot(float3 positionWS, float3 normalWS)
{
    if (_SS3DScorchBounds.z <= 0.0 || (GetMeshRenderingLayer() & SS3D_SCORCH_RENDERING_LAYER) == 0u)
        return 0.0;

    // Step half a tile out along the surface's horizontal facing: floors stay put, walls read the room they face.
    float2 facing = normalWS.xz;
    float facingLength = length(facing);
    bool upright = facingLength > 0.3;
    float2 facingDir = upright ? facing / facingLength : 0.0;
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

    // The char level sets how much of the pattern shows: a light burn leaves the blots' dark cores,
    // a full one merges them into solid black with ragged gaps.
    float threshold = 1.0 - level;
    float soot = smoothstep(threshold - 0.3, threshold + 0.3, pattern + level * 0.2);
    // Grain: even solid char varies in how black it is, finely.
    float grain = Station_ScorchNoise(positionWS * 13.0 + 3.0) * 0.6 + Station_ScorchNoise(positionWS * 31.0 + 7.0) * 0.4;
    soot *= lerp(0.72, 1.0, grain);

    // Soot climbs with the char: a light burn blackens the floor and wall feet, a full one stays solid to about 1.9 m
    // and still marks the wall tops (classic 2.07 m).
    float reach = lerp(0.8, 3.2, level);
    float height = positionWS.y + (mottle - 0.5) * 0.5;
    return soot * (1.0 - smoothstep(reach * 0.6, reach, height));
}

// Char tints the albedo and also soaks up light: station lights roll off softly with no tonemapping, so a lit floor
// reaches several times its albedo, and darker albedo alone still lands at a light grey.
half3 Station_ScorchAlbedo(half3 albedo, float soot)
{
    half3 charred = albedo * 0.12 + half3(0.03, 0.024, 0.019);
    return lerp(albedo, charred, soot);
}

half3 Station_ScorchLight(half3 colour, float soot)
{
    return colour * lerp(1.0, 0.2, soot);
}

#endif
