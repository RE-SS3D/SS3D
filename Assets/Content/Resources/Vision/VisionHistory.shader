Shader "Vision/VisionHistory"
{
    // systems/fov.md Rooms: the tile views' picture over the ground around the player (VisionHistory). One pass a frame
    // rounds VisionField's outline and moves last frame's picture toward it, so a change fades where it is and no edge
    // travels. r is the picture for the floor, g for what stands above it.
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "VisionRound"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Vision.hlsl"

            // VisionHistory.TexelsPerTile.
            #define HISTORY_TEXELS 8.0

            TEXTURE2D(_VisionField);        // RG8, four texels a tile (VisionField): r in sight, g your room
            SAMPLER(sampler_VisionField);
            TEXTURE2D(_VisionPrevious);
            SAMPLER(sampler_VisionPrevious);
            float4 _VisionPreviousOrigin;   // xy = the ground corner the last picture started at
            float2 _VisionFadeStep;         // how far the picture may move this frame, x up and y down; 1 is at once
            float _VisionShade;             // brightness of your room where you have no line of sight
            float _VisionRound;             // radius the outline's corners are rounded to, in tiles

            float4 Vert(uint vertexID : SV_VertexID) : SV_POSITION
            {
                float2 corner = float2((vertexID << 1) & 2, vertexID & 2);
                return float4(corner * 2.0 - 1.0, 0.0, 1.0);
            }

            float2 FieldAt(float2 posWorld)
            {
                float2 uv = (posWorld - (_VisionTileOrigin.xy - 0.5)) / _VisionTileOrigin.z;
                if (any(uv < 0.0) || any(uv > 1.0))
                    return float2(0.0, 0.0);

                return SAMPLE_TEXTURE2D_LOD(_VisionField, sampler_VisionField, uv, 0).rg;
            }

            // The field averaged over a disc. Cut at half, a straight edge stays where it is and a corner comes out
            // round.
            float2 Rounded(float2 posWorld)
            {
                static const float2 ring[12] =
                {
                    float2(1.0, 0.0), float2(0.866, 0.5), float2(0.5, 0.866), float2(0.0, 1.0),
                    float2(-0.5, 0.866), float2(-0.866, 0.5), float2(-1.0, 0.0), float2(-0.866, -0.5),
                    float2(-0.5, -0.866), float2(0.0, -1.0), float2(0.5, -0.866), float2(0.866, -0.5),
                };

                float2 sum = FieldAt(posWorld) * 2.0;
                [unroll]
                for (int i = 0; i < 6; i++)
                    sum += FieldAt(posWorld + ring[i * 2] * (_VisionRound * 0.5)) * 2.0;
                [unroll]
                for (int j = 0; j < 12; j++)
                    sum += FieldAt(posWorld + ring[j] * _VisionRound);

                return sum / 26.0;
            }

            // Brightness from how much of the disc is in sight and in your room, cut there. The cut is soft over about a
            // texel, or an edge shows the texels' steps.
            float Shown(float2 amount, float cut)
            {
                float2 inside = smoothstep(cut - 0.1, cut + 0.1, amount);
                return inside.x + (1.0 - inside.x) * inside.y * _VisionShade;
            }

            float2 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                // The ground under this pixel: the target covers the tile grid, whose texel 0 is at this corner.
                float2 ground = _VisionTileOrigin.xy - 0.5 + positionCS.xy / HISTORY_TEXELS;
                float2 amount = Rounded(ground);

                // Above the floor, a face lying on a tile edge or down the middle of a wall reads half: let it show.
                float2 picture = float2(Shown(amount, 0.5), Shown(amount, 0.44));

                float2 uv = (ground - _VisionPreviousOrigin.xy) / _VisionTileOrigin.z;
                if (any(_VisionFadeStep < 1.0) && all(uv >= 0.0) && all(uv <= 1.0))
                {
                    float2 before = SAMPLE_TEXTURE2D_LOD(_VisionPrevious, sampler_VisionPrevious, uv, 0).rg;
                    picture = before + clamp(picture - before, -_VisionFadeStep.y, _VisionFadeStep.x);
                }

                return picture;
            }
            ENDHLSL
        }
    }
}
