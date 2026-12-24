// The drops and specks round a pool that hovers without gravity (FloorLiquidDroplets, Documents/architecture/systems/liquids-zero-g.md).
// Each is a quad turned to the camera and shaded as a round bead, in its pool's colours and the station's light. All their
// moving is done here, from the one number the pools lift by (_LiquidFloat): out of the pool, round about in place, and back down.
// A spill's drops in the air are the same beads while there is no gravity (LiquidDrops, _Particles): their particle system moves
// those, and each has one colour rather than its pool's two.
Shader "SS3D/Station Liquid Droplets"
{
    Properties
    {
        _Drift ("Drift (m)", Range(0, 0.4)) = 0.09
        _Wobble ("Wobble: how far they squash and stretch", Range(0, 0.8)) = 0.35
        _Rim ("Rim Light", Range(0, 1)) = 0.45
        _Glint ("Glint: its size", Range(0, 0.3)) = 0.06
        _Shadow ("Shadow", Range(0, 1)) = 0.35
        _GlossPower ("Gloss Power", Range(1, 200)) = 40
        [HideInInspector] _FloatLayer ("Layer: 0 the drops, over 0 their shadows", Float) = 0
        [HideInInspector] _Particles ("1: a particle system's drops", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-99"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DropVert
            #pragma fragment DropFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Drift;
                float _Wobble;
                float _Rim;
                float _Glint;
                float _Shadow;
                float _GlossPower;
                float _FloatLayer;
                float _Particles;
            CBUFFER_END

            // x: how far the pools have lifted off, 0 lying to 1 hovering (FloorLiquidFloat).
            float4 _LiquidFloat;

            // A particle's: corner is its quad's uv and its middle's x and y; spot is its middle's z, its size and its number
            // (LiquidDrops sets those vertex streams), and home isn't used.
            struct Attributes
            {
                float3 home : POSITION;
                half4 colour : COLOR;
                float4 corner : TEXCOORD0;
                float4 spot : TEXCOORD1;
                half4 deep : TEXCOORD2;
                half4 thin : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 middleWS : TEXCOORD0;
                float4 at : TEXCOORD1;
                nointerpolation half4 deep : TEXCOORD2;
                nointerpolation half4 thin : TEXCOORD3;
                // x: how far it is out; y: its shine; z: its number.
                nointerpolation float3 drop : TEXCOORD4;
            };

            Varyings DropVert(Attributes input)
            {
                bool particle = _Particles > 0.5;
                float seed = particle ? input.spot.z : input.corner.w;
                float phase = seed * 41.0;
                float time = _Time.y;
                float lift = _LiquidFloat.x;

                // They let go of the pool one after another, and fall back all at once.
                float out1 = smoothstep(seed * 0.5, seed * 0.5 + 0.45, lift);
                float3 middle = input.home;
                middle.xz += input.spot.xy * smoothstep(0.0, 0.5, out1);
                middle.xz += float2(sin(time * 0.37 + phase), cos(time * 0.31 + phase * 1.7)) * (_Drift * out1);
                middle.y += (input.spot.z + sin(time * (0.6 + 0.7 * frac(seed * 7.3)) + phase) * _Drift) * out1 * lift;
                // Its home and its drift are its map's.
                middle = TransformObjectToWorld(middle);
                float size = input.corner.z;
                float radius = size * smoothstep(0.02, 0.3, out1);
                float2 corner = input.corner.xy;
                if (particle)
                {
                    out1 = 1.0;
                    middle = float3(input.corner.zw, input.spot.x);
                    size = input.spot.y * 0.5;
                    radius = size;
                    corner = input.corner.xy * 2.0 - 1.0;
                }

                // Squashing and stretching, each on its own beat along its own axis; the big ones slower.
                float beat = sin(time * lerp(5.0, 1.9, saturate(size / 0.05)) + phase);
                float stretch = 1.0 + _Wobble * beat * saturate(size / 0.03);
                float2 axis;
                sincos(phase + time * (seed - 0.5) * 0.8, axis.y, axis.x);
                float2 q = corner * 1.15;
                float2 shape = axis * (dot(q, axis) * stretch) + float2(-axis.y, axis.x) * (dot(q, float2(-axis.y, axis.x)) / stretch);

                float3 positionWS;
                if (_FloatLayer > 0.5)
                {
                    middle.y = input.home.y + 0.012;
                    positionWS = middle + float3(shape.x, 0.0, shape.y) * radius;
                }
                else
                {
                    positionWS = middle + (UNITY_MATRIX_V[0].xyz * shape.x + UNITY_MATRIX_V[1].xyz * shape.y) * radius;
                }

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.middleWS = middle;
                output.at = float4(q, shape);
                output.deep = input.deep;
                output.thin = input.thin;
                output.drop = float3(out1, input.spot.w, seed);
                if (particle)
                {
                    // The numbers the drop was given, which its particle system took for sRGB; back from how LiquidDrops.ColourOf
                    // lightens them for drops no light falls on, to the liquid's own; then darker and paler of that.
                    half3 mid = saturate((LinearToSRGB(input.colour.rgb) / 1.25 - 0.15) / 0.85);
                    output.deep = half4(mid * 0.6, input.colour.a * 0.95);
                    output.thin = half4(lerp(mid, 1.0, 0.04), input.colour.a * 0.7);
                    output.drop.y = 1.0;
                }

                return output;
            }

            half4 DropFrag(Varyings input) : SV_Target
            {
                // Its outline: round, a little out of true.
                float2 q = input.at.xy;
                float turn = atan2(q.y, q.x);
                float off = length(q) * (1.0 + 0.07 * sin(turn * 2.0 + input.drop.z * 50.0 + _Time.y * 1.7)
                    + 0.05 * sin(turn * 3.0 - _Time.y * 1.3 + input.drop.z * 23.0));
                float inside = saturate((1.0 - off) / max(fwidth(off), 1e-4) + 0.5) * saturate(input.drop.x * 4.0);
                clip(inside - 0.004);
                if (_FloatLayer > 0.5)
                {
                    return half4(0.0, 0.0, 0.0, _Shadow * inside * (1.0 - off * off * 0.6));
                }

                float stands = sqrt(saturate(1.0 - off * off));
                float3 toEye = UNITY_MATRIX_V[2].xyz;
                float3 normalWS = normalize(UNITY_MATRIX_V[0].xyz * q.x + UNITY_MATRIX_V[1].xyz * q.y + toEye * stands);

                // Its deep colour through its middle, its thin one at its edge, and a paler rim; see-through as far as it is.
                float4 body = lerp(input.thin, input.deep, stands * 0.8);
                float rim = (1.0 - stands) * (1.0 - stands) * _Rim;
                body.rgb = lerp(body.rgb, lerp(input.thin.rgb, 1.0, 0.45), rim);
                body.a = saturate(max(body.a, 0.4) + rim);

                // A hard-cut glint up on one side, as if seen from mostly above.
                float3 above = normalize(lerp(toEye, float3(0.0, 1.0, 0.0), 0.5));
                float facing = dot(normalWS, normalize(normalize(float3(0.75, 1.0, 0.5)) + above));
                float cut = facing - (1.0 - _Glint);
                float glint = saturate(cut / max(fwidth(cut), 1e-4) + 0.5) * saturate(input.drop.y * 2.0);
                body.rgb = lerp(body.rgb, lerp(input.thin.rgb, 1.0, 0.85), glint);
                body.a = lerp(body.a, 1.0, glint);

                StationSurface surface;
                surface.albedo = body.rgb;
                surface.emission = 0.0;
                surface.normalWS = normalWS;
                surface.positionWS = input.middleWS;
                surface.viewDirWS = above;
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;
                half3 specular;
                half3 colour = Station_ShadeSpecular(surface, _GlossPower, specular);
                half alpha = inside * body.a;
                return half4(colour * alpha, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
