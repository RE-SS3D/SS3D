#ifndef SS3D_FLAME_FIELD_INCLUDED
#define SS3D_FLAME_FIELD_INCLUDED

// The noise all flames are cut from (FlameVolume, FlameBed), in world space: fires that touch join without seams.
// Four channels of random values, one cell a texel; made by FlameRendererFeature.
TEXTURE3D(_SS3DFlameNoise);
SAMPLER(sampler_SS3DFlameNoise);
#define NOISE_CELLS 32.0
#define HEAT_PER_METRE 6.0

float4 Noise(float3 p)
{
    float3 cell = floor(p), f = p - cell;
    return SAMPLE_TEXTURE3D_LOD(_SS3DFlameNoise, sampler_SS3DFlameNoise, (cell + f * f * (3 - 2 * f) + 0.5) / NOISE_CELLS, 0);
}

// The shared field at a world point: 0 to 1, in streaks that climb.
float Streaks(float3 p, float3 sway, float t)
{
    float3 q = float3(p.x + sway.x, p.y * 0.38 - t * 0.85, p.z + sway.z);
    return Noise(q * 5.6).z * 0.52 + Noise(q * 12.3 + 3.1).w * 0.3 + Noise(q * 25.0 + 7.7).x * 0.18;
}

#endif
