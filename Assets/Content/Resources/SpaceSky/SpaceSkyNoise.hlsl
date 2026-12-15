#ifndef SS3D_SPACE_SKY_NOISE_INCLUDED
#define SS3D_SPACE_SKY_NOISE_INCLUDED

// Hashes and value noise for the space sky (SpaceSky.shader). Arithmetic only, no textures, so the sky stays sharp
// at any resolution. Inputs stay small (directions times a scale, plus a seed offset under 100), which keeps the
// frac-based hashes stable on half-precision-happy GPUs.

float SpaceSky_Hash13(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float3 SpaceSky_Hash33(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx);
}

float SpaceSky_ValueNoise(float3 p)
{
    float3 cell = floor(p);
    float3 f = frac(p);
    // Quintic fade: no creases at cell edges, so the lattice doesn't show through soft gas.
    float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

    float n000 = SpaceSky_Hash13(cell);
    float n100 = SpaceSky_Hash13(cell + float3(1.0, 0.0, 0.0));
    float n010 = SpaceSky_Hash13(cell + float3(0.0, 1.0, 0.0));
    float n110 = SpaceSky_Hash13(cell + float3(1.0, 1.0, 0.0));
    float n001 = SpaceSky_Hash13(cell + float3(0.0, 0.0, 1.0));
    float n101 = SpaceSky_Hash13(cell + float3(1.0, 0.0, 1.0));
    float n011 = SpaceSky_Hash13(cell + float3(0.0, 1.0, 1.0));
    float n111 = SpaceSky_Hash13(cell + float3(1.0, 1.0, 1.0));

    float x00 = lerp(n000, n100, u.x);
    float x10 = lerp(n010, n110, u.x);
    float x01 = lerp(n001, n101, u.x);
    float x11 = lerp(n011, n111, u.x);
    return lerp(lerp(x00, x10, u.y), lerp(x01, x11, u.y), u.z);
}

// Each octave is turned before it is scaled, so the lattices of successive octaves never line up and the gas shows
// no square grain.
static const float3x3 SpaceSky_OctaveTurn = float3x3(
    0.00, 0.80, 0.60,
   -0.80, 0.36, -0.48,
   -0.60, -0.48, 0.64);

// Fractal sums, 0..1.
float SpaceSky_Fbm2(float3 p)
{
    float sum = 0.6667 * SpaceSky_ValueNoise(p);
    p = mul(SpaceSky_OctaveTurn, p) * 2.03 + 17.1;
    sum += 0.3333 * SpaceSky_ValueNoise(p);
    return sum;
}

float SpaceSky_Fbm4(float3 p)
{
    float sum = 0.5333 * SpaceSky_ValueNoise(p);
    p = mul(SpaceSky_OctaveTurn, p) * 2.03 + 17.1;
    sum += 0.2667 * SpaceSky_ValueNoise(p);
    p = mul(SpaceSky_OctaveTurn, p) * 2.01 + 41.7;
    sum += 0.1333 * SpaceSky_ValueNoise(p);
    p = mul(SpaceSky_OctaveTurn, p) * 1.99 + 73.3;
    sum += 0.0667 * SpaceSky_ValueNoise(p);
    return sum;
}

#endif
