#ifndef SS3D_STATION_GLASS_INCLUDED
#define SS3D_STATION_GLASS_INCLUDED

// Station glass, two passes over whatever is behind it.
//
//   Transmit  behind × T          T = the palette swatch's hue (not its darkness) eased in by
//                                 _TintStrength, and a little dimming (_Dim), both more at grazing
//                                 angles where the light crosses more glass
//   Surface   behind × (1 − a) + C   a = a thin film of the swatch colour, thicker at the edges
//                                    C = film + edge glow + contact glow + fixture glints
//
// The swatch is sampled exactly as the opaque palette shaders do (mesh UV into _MainTex, times
// _Color), so a mapper recolours glass by moving its UVs. The film and edge glow are scaled by
// the light on the pane, so glass goes dark with the room and a fixture's colour tints it.
// Glints come straight from the lights, shadows included. The contact glow is a soft light line
// where the pane meets something solid (the sill, a frame, the floor), read from the scene depth.
// At the game's steep camera a pane is seen almost face on, so the edge terms only show on panes
// seen along their length; the tint and the contact glow carry the look the rest of the time.
//
// Only one glass layer draws per pixel (stencil, see StationGlass.shader), so panes over panes do
// not compound their tint, film or glints.
//
// Not refracted and not blurred: both would need the opaque colour copy, which is half
// resolution, leaves out other panes, and shows what stands in front of the pane.

#include "StationGlassInput.hlsl"
#include "StationFlatLighting.hlsl"
#include "StationScorch.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Assets/Content/Resources/Vision/Vision.hlsl"

struct GlassAttributes
{
    float4 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    float3 normalOS : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct GlassVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float3 viewDirWS : TEXCOORD2;
    float3 positionWS : TEXCOORD3;
    // Where the pixel is in its triangle, set by Glass_Geom (the Surface pass only), for the corner lines.
    float3 barycentric : TEXCOORD4;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

// Pane variation: value noise on the pane's plane in world space, so a row of panes continues one
// pattern instead of repeating per mesh, and the pattern stays put as the camera moves.
float Glass_Hash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float Glass_Noise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = Glass_Hash(cell);
    float b = Glass_Hash(cell + float2(1, 0));
    float c = Glass_Hash(cell + float2(0, 1));
    float d = Glass_Hash(cell + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float Glass_Field(float2 p)
{
    return Glass_Noise(p) * 0.65 + Glass_Noise(p * 2.7 + 11.3) * 0.35;
}

// Vector from the nearest of a jittered grid of points to p, in cells: the slope of a dimple
// (a hammered-glass bump) centred on that point.
float2 Glass_Dimple(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    float nearest = 8.0;
    float2 toPixel = 0.0;
    for (int j = -1; j <= 1; j++)
    {
        for (int i = -1; i <= 1; i++)
        {
            float2 offset = float2(i, j);
            float2 point_ = offset + float2(Glass_Hash(cell + offset), Glass_Hash(cell + offset + 57.3)) - f;
            float d = dot(point_, point_);
            if (d < nearest)
            {
                nearest = d;
                toPixel = -point_;
            }
        }
    }
    return toPixel;
}

// Pattern coordinates on the pane's plane in world space: walls use (along, up) and stretch the
// pattern upwards into streaks, floors and table tops use (x, z). `density` is pattern units per
// metre along each axis, to turn a slope in pattern space back into one in world space.
float2 Glass_PlaneUV(float3 positionWS, float3 normalWS, out float3 axisU, out float3 axisV, out float2 density)
{
    float3 a = abs(normalWS);
    density = _WobbleScale;
    if (a.y > max(a.x, a.z)) { axisU = float3(1, 0, 0); axisV = float3(0, 0, 1); }
    else
    {
        axisU = a.x > a.z ? float3(0, 0, 1) : float3(1, 0, 0);
        axisV = float3(0, 1, 0);
        density.y /= 1.0 + 4.0 * _Streaks;
    }
    return float2(dot(positionWS, axisU), dot(positionWS, axisV)) * density;
}

// Smudged patches (0..1): slightly frosted, so they dim what is behind, thicken the film and
// scatter the fixtures' highlights wider.
half Glass_Smudge(float3 positionWS, float3 normalWS)
{
    float3 axisU, axisV;
    float2 density;
    float2 uv = Glass_PlaneUV(positionWS, normalWS, axisU, axisV, density);
    return smoothstep(0.42, 0.72, Glass_Field(uv * 0.7 + 37.0)) * _Smudge;
}

// 0..1: how much this pixel sees something inside the glass's own thickness (a glass panel's
// grille stands between its two faces), by how far behind the face it is along the normal. 0 for
// panes without a _Slab. Whatever is inside stays clear: the tint, film and haze below fade out
// over it, so it reads as a crisp object inside the glass instead of one under a veil.
half Glass_Inside(float4 positionCS, float3 viewDirWS, float3 normalWS)
{
    if (_Slab <= 0.001)
        return 0.0;

    float sceneDepth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(positionCS)), _ZBufferParams);
    float gap = sceneDepth - positionCS.w;
    float3 ray = -normalize(viewDirWS);
    float alongAxis = max(dot(ray, GetViewForwardDir()), 0.1);
    float behind = gap / alongAxis * abs(dot(ray, normalWS));
    // A negative gap means no depth texture to read: stay a plain pane.
    return step(-0.02, gap) * (1.0 - smoothstep(_Slab - 0.02, _Slab + 0.02, behind));
}

// 0..1: how much of the pane the field of view shows. The mask is made from the scene depth, which glass is not in:
// in front of something solid the mask answers for that, but open space always shows, and a pane of a room out of
// sight would show with it. So there the pane asks for its own place.
half Glass_InSight(float4 positionCS, float3 positionWS)
{
    half inSight = 1.0;
    UNITY_BRANCH
    if (_SS3DSightMaskOn > 0.5 && VisionDepthIsSky(SampleSceneDepth(GetNormalizedScreenSpaceUV(positionCS))))
        inSight = VisionBrightnessWorld(positionWS);
    return inSight;
}

GlassVaryings Glass_Vert(GlassAttributes input)
{
    GlassVaryings output;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = positionInputs.positionCS;
    output.positionWS = positionInputs.positionWS;
    output.uv = TRANSFORM_TEX(input.uv, _MainTex);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.viewDirWS = GetWorldSpaceViewDir(positionInputs.positionWS);
    output.barycentric = float3(1000, 1000, 1000);
    return output;
}

// Corner lines: hands every pixel its position in its triangle, so the fragment can draw a thin line
// along each edge. A pane's borders and the creases between its faces are all triangle edges; the
// diagonal that splits a quad in two is not, and it is always the longest edge of both triangles, so
// that edge is pushed out of reach and gets no line. (Only the lines need this stage: it is why the
// Surface pass is shader model 4.)
[maxvertexcount(3)]
void Glass_Geom(triangle GlassVaryings input[3], inout TriangleStream<GlassVaryings> stream)
{
    // Length of the edge opposite each vertex, in world space so it does not depend on the view.
    float3 length3 = float3(
        distance(input[1].positionWS, input[2].positionWS),
        distance(input[2].positionWS, input[0].positionWS),
        distance(input[0].positionWS, input[1].positionWS));
    float3 skip = 0.0;
    if (length3.x >= length3.y && length3.x >= length3.z) skip.x = 1.0;
    else if (length3.y >= length3.z) skip.y = 1.0;
    else skip.z = 1.0;
    skip *= 1000.0;

    UNITY_UNROLL
    for (int i = 0; i < 3; i++)
    {
        GlassVaryings output = input[i];
        output.barycentric = float3(i == 0 ? 1.0 : 0.0, i == 1 ? 1.0 : 0.0, i == 2 ? 1.0 : 0.0) + skip;
        stream.Append(output);
    }
    stream.RestartStrip();
}

half3 Glass_Swatch(float2 uv, out half alpha)
{
    half4 swatch = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _Color;
    alpha = swatch.a;
    return swatch.rgb;
}

// Pass 1: what is behind the glass, filtered. Blended as a multiply.
half4 Glass_FragTransmit(GlassVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    Glass_DoorwayClip(input.positionWS);

    half alpha;
    half3 swatch = Glass_Swatch(input.uv, alpha);

    // Hue only: a dark swatch (the cryotube's navy, the ghost's face) must not turn the pane
    // black. How dark the glass reads stays with the film in the second pass.
    half3 hue = max(swatch / max(max(swatch.r, swatch.g), max(swatch.b, 0.001)), 0.02);

    half facing = saturate(dot(normalize(input.normalWS), normalize(input.viewDirWS)));
    half pathLength = 1.0 / max(facing, 0.5);

    half smudge = Glass_Smudge(input.positionWS, normalize(input.normalWS));

    half3 filter = lerp(half3(1, 1, 1), hue, saturate(_TintStrength * pathLength));
    filter *= saturate(1.0 - (_Dim + smudge * 0.25) * pathLength);
    half inside = Glass_Inside(input.positionCS, input.viewDirWS, normalize(input.normalWS));
    filter = lerp(filter, half3(1, 1, 1), inside * 0.85);
    // Fire soot on the pane blocks the view through it.
    filter *= 1.0 - Station_Soot(input.positionWS, normalize(input.normalWS)) * 0.88;
    return half4(lerp(half3(1, 1, 1), filter, Glass_InSight(input.positionCS, input.positionWS)), 1.0);
}

// Pass 2: the glass itself. Blended as One OneMinusSrcAlpha: colour is added in full, alpha only
// removes what is behind.
half4 Glass_FragSurface(GlassVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    Glass_DoorwayClip(input.positionWS);

    half filmAlpha;
    half3 swatch = Glass_Swatch(input.uv, filmAlpha);

    float3 flatNormalWS = normalize(input.normalWS);

    // Wavy glass: the normal leans with the slope of a slow noise field, which breaks the fixtures'
    // highlights and the light on the pane into irregular pools instead of one smooth gradient.
    float3 axisU, axisV;
    float2 density;
    float2 uv = Glass_PlaneUV(input.positionWS, flatNormalWS, axisU, axisV, density);
    float field = Glass_Field(uv);
    float2 slope = float2(Glass_Field(uv + float2(0.05, 0)) - field, Glass_Field(uv + float2(0, 0.05)) - field) / 0.05 * density;
    // Table tops and floors wave a third as much: a rippling table reads as water.
    half wobble = _Wobble * (abs(flatNormalWS.y) > 0.7 ? 0.3 : 1.0);
    // Hammered glass: every cell of a jittered grid is a small round bump.
    float2 dimple = Glass_Dimple(float2(dot(input.positionWS, axisU), dot(input.positionWS, axisV)) * _PebbleScale);
    float3 normalWS = normalize(flatNormalWS - wobble * (slope.x * axisU + slope.y * axisV)
        - _Pebbles * 0.6 * (dimple.x * axisU + dimple.y * axisV));

    half smudge = Glass_Smudge(input.positionWS, flatNormalWS);

    half facing = saturate(dot(normalWS, normalize(input.viewDirWS)));
    // 0 face on, 1 edge on.
    half edge = pow(1.0 - facing, _EdgePower);

    // Measure the light on the pane (white albedo), then colour it below.
    StationSurface surface;
    surface.albedo = 1.0;
    surface.emission = 0.0;
    surface.normalWS = normalWS;
    surface.positionWS = input.positionWS;
    surface.viewDirWS = input.viewDirWS;
    surface.positionCS = input.positionCS;
    // Not in the depth-normals prepass: the occlusion under it belongs to what is behind.
    surface.receiveOcclusion = false;

    half3 specular;
    half3 light = Station_ShadeSpecular(surface, _GlintPower, specular);

    half inside = Glass_Inside(input.positionCS, input.viewDirWS, flatNormalWS);
    half keep = 1.0 - inside * 0.85;

    half film = saturate(filmAlpha * (1.0 + smudge * 2.0) + edge * _EdgeFilm) * keep;
    half3 colour = swatch * light * film;

    // Edge glow: reflected room light, leaning white.
    // Glass edges are denser than its face: the light runs along more glass, so a rim leans toward
    // a deeper version of the swatch's hue instead of white.
    half3 hue = max(swatch / max(max(swatch.r, swatch.g), max(swatch.b, 0.001)), 0.02);
    half3 rimTint = lerp(half3(1, 1, 1), hue * hue, 0.8);

    colour += edge * _EdgeGlow * light * rimTint * keep;

    // Fake ceiling reflection: a light that is always overhead and slightly toward the viewer, in the
    // pane's own frame so every pane gets the same. A flat pane does not catch it; wherever the normal
    // leans toward it (waves, pebbles) the glass lights up, so the pattern shows in any lighting.
    float3 fakeLight = normalize(float3(0, 0.9, 0) + flatNormalWS * 0.45 + axisU * 0.25);
    float3 fakeHalf = normalize(fakeLight + normalize(input.viewDirWS));
    half sheen = smoothstep(0.0, 0.3, dot(normalWS, fakeHalf) - dot(flatNormalWS, fakeHalf));
    colour += sheen * _Reflect * light * lerp(half3(1, 1, 1), swatch, 0.4) * keep;

    // Iridescence: a pastel thin-film drift across the pane, strongest in the smudges.
    half3 rainbow = 0.5 + 0.5 * cos(6.2832 * (field * 1.6 + edge * 0.8 + half3(0.0, 0.33, 0.67)));
    colour += _Iridescence * (0.35 + smudge * 2.0) * 0.25 * light * rainbow * keep;

    // Contact: where the pane meets something solid (its frame, a sill, the floor) it catches light,
    // so it sits in its surroundings instead of floating over them.
    float sceneDepth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS)), _ZBufferParams);
    float gap = sceneDepth - input.positionCS.w;
    // A negative gap means no depth texture to read (the pane is only drawn where it is nearer).
    half contact = step(-0.02, gap) * saturate(1.0 - gap / max(_ContactWidth, 0.001));
    // A soft pool of the rim colour, and a thin bright line right where the two touch.
    half rim = contact * contact * 0.8 + pow(contact, 8.0) * 0.5;
    colour += rim * _ContactGlow * light * lerp(rimTint, half3(1, 1, 1), pow(contact, 8.0)) * (1.0 - inside);

    // Rim: where something close overlaps the pane (the frame around it, a sill), the glass shows a
    // thin bright edge along the overlap, like the cut edge of a pane in its frame. Four depth taps two
    // pixels out; a neighbour only counts if it stands between 3 cm and 40 cm in front of the pane, so
    // a character in front of a window does not get a halo.
    float2 pixel = _ScreenParams.zw - 1.0;
    float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
    half overlap = 0.0;
    float2 taps[4] = { float2(2, 0), float2(-2, 0), float2(0, 2), float2(0, -2) };
    UNITY_UNROLL
    for (int tap = 0; tap < 4; tap++)
    {
        float neighbour = LinearEyeDepth(SampleSceneDepth(screenUV + taps[tap] * pixel), _ZBufferParams);
        float inFront = input.positionCS.w - neighbour;
        overlap = max(overlap, step(0.03, inFront) * step(inFront, 0.4));
    }
    colour += overlap * _RimGlow * 0.6 * light * lerp(rimTint, half3(1, 1, 1), 0.5) * (1.0 - inside);

    // Corner lines: a thin pale line along every border and crease of the pane, a fixed number of pixels
    // wide at any distance. Barycentrics are perspective-correct, so a pixel's distance to an edge is its
    // barycentric over how fast that barycentric changes per pixel. The line stays lit in a dark room.
    half edgeLine = 0.0;
    if (_EdgeLine > 0.001)
    {
        float3 pixelsToEdge = input.barycentric / max(fwidth(input.barycentric), 1e-5);
        float nearest = min(pixelsToEdge.x, min(pixelsToEdge.y, pixelsToEdge.z));
        edgeLine = (1.0 - smoothstep(_EdgeLineWidth * 0.5, _EdgeLineWidth * 0.5 + 1.0, nearest)) * saturate(_EdgeLine);
        half3 lineLight = lerp(light, half3(1, 1, 1), _EdgeLit);
        colour += (edgeLine * max(_EdgeLine, 1.0)) * lineLight * lerp(half3(1, 1, 1), swatch, 0.3) * (1.0 - inside);
    }

    // Glints: the fixtures' highlights, levelled off so a close light stays a spark.
    half3 glint = specular * _GlintStrength * (1.0 + smudge * 3.0) * (1.0 - inside * 0.5);
    colour += glint / (1.0 + 0.25 * glint);

    colour += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;

    // Fire soot dulls the glass itself: its shine and colour go under the black.
    colour *= 1.0 - Station_Soot(input.positionWS, flatNormalWS) * 0.85;

    // The corner lines also cover a little of what is behind them, so they read over a bright floor.
    return half4(colour, saturate(film + edgeLine * 0.3)) * Glass_InSight(input.positionCS, input.positionWS);
}

#endif
