#ifndef SS3D_CORTAO_NOISE_INCLUDED
#define SS3D_CORTAO_NOISE_INCLUDED

// Replaces CORTAO's per-pixel white-noise hash. White noise has low frequencies that no small
// blur removes, so it stays as blotches. This is a 4x4 tile: 16 evenly spread values laid out
// in Bayer order, so any 4x4 pixels hold the whole set and CortaoBlur, whose weights are built
// for this period, averages the pattern away.
//
// The passes add their random seed to the coordinates, which slides the tile each frame under
// TAA and holds it still otherwise.
uint2 CortaoTileNoise(uint2 coords)
{
    uint2 p = coords & 3u;
    uint2 q = uint2(p.x ^ p.y, p.y);
    // Bayer index: the coordinates' low bits choose the value's high bits.
    uint rotation = ((q.x & 1u) << 3) | ((q.y & 1u) << 2) | (q.x & 2u) | (q.y >> 1);
    // Times 2 in GF(16): dither, and rotation ^ dither (the ray rotation), are permutations too.
    uint dither = ((rotation << 1) & 15u) ^ ((rotation >> 3) * 3u);
    // Bit 0 of x flips the sample spiral; the half steps centre each value in its sixteenth.
    uint flip = (rotation ^ (rotation >> 2)) & 1u;
    return uint2((rotation << 28) | 0x08000000u | flip, (dither << 28) | 0x08000000u);
}

// For the prepass, which reads two 16-bit dithers (packed normal x and y) from one value.
uint CortaoTileNoisePacked(uint2 coords)
{
    uint2 noise = CortaoTileNoise(coords);
    return (noise.x >> 16) | (noise.y & 0xFFFF0000u);
}

#endif
