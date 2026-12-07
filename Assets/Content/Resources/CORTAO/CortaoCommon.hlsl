#ifndef SS3D_CORTAO_COMMON_INCLUDED
#define SS3D_CORTAO_COMMON_INCLUDED

// Unity-side inputs shared by the CORTAO prepass and main pass wrappers.
// Vendored algorithm: Assets/Scripts/External/CORTAO (MIT, Daniel Isheden).

// URP _CameraNormalsTexture from the DepthNormals prepass: world-space xyz in a
// signed format (Simple Toon and URP Lit both write the raw normal in forward).
Texture2D<float4> _CortaoNormalsTexture;

// Unity view matrix (OpenGL convention, camera looks down -Z), which is the view
// space CORTAO expects.
float4x4 _CortaoWorldToView;

// Screen pixels per CORTAO pixel along each axis: 1 at full resolution, 2 when
// CORTAO runs at half resolution. CORTAO pixel p reads the depth and normal of
// screen pixel p * scale (the top-left pixel of its 2x2 block).
uint _CortaoInputScale;

int2 CortaoInputPixel(int2 pixelCoords)
{
    return pixelCoords * int(max(_CortaoInputScale, 1u));
}

float3 CortaoLoadViewNormalAt(int2 screenPixel)
{
    float3 normalWS = _CortaoNormalsTexture.Load(int3(screenPixel, 0)).xyz;
    float3 normalVS = mul((float3x3)_CortaoWorldToView, normalWS);
    float lengthSq = dot(normalVS, normalVS);
    // A depth pixel without a written normal would otherwise give NaN occlusion.
    return lengthSq > 1e-8 ? normalVS * rsqrt(lengthSq) : float3(0.0, 0.0, 1.0);
}

float3 CortaoLoadViewNormal(int2 pixelCoords)
{
    return CortaoLoadViewNormalAt(CortaoInputPixel(pixelCoords));
}

#ifdef CORTAO_PACKED_NORMAL_BITS
// cortao_decodeNormal, but never NaN. A component quantises to as low as -16/15, so a normal
// facing nearly away from the camera decodes with x^2 + y^2 > 1 and the vendored sqrt goes
// NaN. CORTAO's own passes tolerate that; SS3D's blur and upsample weigh samples by the
// normal, and one NaN weight reached the lit colour and bloomed into a white disc wherever
// TAA was off (it rejects NaN history). Include after CORTAOBase.hlsl.
float3 CortaoDecodeNormalSafe(uint packedData)
{
    const uint bitsPerComponent = CORTAO_PACKED_NORMAL_BITS / 2;
    const float componentMax = float(((1u << bitsPerComponent) - 1u) >> 1u);
    // Sign-extend each component: x sits in the lowest bits, y above it.
    int x = asint(packedData << (32u - bitsPerComponent)) >> (32u - bitsPerComponent);
    int y = asint(packedData << (32u - bitsPerComponent * 2u)) >> (32u - bitsPerComponent);
    float2 e = float2(x, y) / componentMax;
    float z = max(1.0 - dot(e, e), 0.0);
    return float3(e * (2.0 * sqrt(z)), z * 2.0 - 1.0);
}
#endif

#endif
