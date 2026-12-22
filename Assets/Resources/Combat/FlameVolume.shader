Shader "SS3D/Combat/FlameVolume"
{
    // Fire with real volume. Each particle is a box in the world; the shader steps a ray through it and adds up the
    // heat of one flame field that all boxes share, so overlapping fires join without seams, look right from any side,
    // and stop at whatever stands in them. The heat goes to FlameRendererFeature's buffer; FlamePaint.shader colours it.
    // Particle streams: POSITION, COLOR, TEXCOORD0.xyz = box centre, .w = StableRandom.x, TEXCOORD1.xyz = box size, .w = AgePercent, TEXCOORD2.xyz = velocity.
    Properties
    {
        _Mode ("0 jet blob, 1 flame standing on a surface", Float) = 0
        _Heat ("Heat it adds", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Fire heat"
            Tags { "LightMode"="SS3DFlame" }
            Blend One One
            ZWrite Off
            ZTest Always
            // Far faces only: one ray for each pixel, also with the camera inside the box.
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                float _Heat;
            CBUFFER_END
            #include "FlameField.hlsl"

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float4 centre : TEXCOORD0; float4 size : TEXCOORD1; float3 velocity : TEXCOORD2; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screen : TEXCOORD0;
                float3 world : TEXCOORD1;
                nointerpolation float4 centre : TEXCOORD2;
                nointerpolation float4 size : TEXCOORD3;
                nointerpolation float3 lean : TEXCOORD4; // xz = metres the top leans, y = heat
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.screen = position.positionNDC;
                output.world = position.positionWS;
                output.centre = input.centre;
                output.size = input.size;
                // A ball of fire is as bright whatever its size: a big one spreads the same heat over a longer way through it.
                float heat = input.color.a * _Heat * (_Mode > 0.5 ? 1 : 1 / max(input.size.y, 0.1));
                output.lean = float3(input.velocity.x * 0.35, heat, input.velocity.z * 0.35);
                return output;
            }

            float Standing(float3 p, float3 local, float2 lean, float t)
            {
                float h = local.y + 0.5;
                float3 wave = Noise(float3(p.x * 1.7, p.y * 1.1 - t * 1.5, p.z * 1.7)).xyz - 0.5;
                float3 sway = wave * (0.15 + 0.6 * h);
                float2 across = (local.xz + (sway.xz - lean * h) * 0.5) * 2.0;
                float body = saturate(1 - dot(across, across) * (1 + 1.6 * h));
                // Whatever the sway does, nothing shows at the walls of the box.
                float2 wall = saturate((0.5 - abs(local.xz)) * 6.0);
                body *= wall.x * wall.y * saturate(h * 14.0) * (1 - h);
                if (body <= 0) return 0;

                float bar = 0.29 + 0.40 * h; // Denser at the foot: holes there show from above.
                return body * smoothstep(bar, bar + 0.15, Streaks(p, sway, t));
            }

            float Blob(float3 p, float3 local, float t)
            {
                float3 wave = Noise(p * 2.3 - float3(0, t * 1.5, 0)).xyz - 0.5;
                float3 q = (local + wave * 0.25) * 2.0;
                float body = saturate(1 - dot(q, q)) * saturate((0.5 - max(abs(local.x), max(abs(local.y), abs(local.z)))) * 6.0);
                return body <= 0 ? 0 : body * smoothstep(0.36, 0.56, Streaks(p, wave * 0.5, t));
            }

            float Frag(Varyings input) : SV_Target
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(input.world - eye);
                float3 nearSide = (input.centre.xyz - input.size.xyz * 0.5 - eye) / ray;
                float3 farSide = (input.centre.xyz + input.size.xyz * 0.5 - eye) / ray;
                float3 enter = min(nearSide, farSide), leave = max(nearSide, farSide);
                float from = max(max(enter.x, max(enter.y, enter.z)), _ProjectionParams.y);
                float depth = LinearEyeDepth(SampleSceneDepth(input.screen.xy / input.screen.w), _ZBufferParams);
                float to = min(min(leave.x, min(leave.y, leave.z)), depth / max(dot(ray, -UNITY_MATRIX_V[2].xyz), 0.001));
                if (to <= from) return 0;

                bool stands = _Mode > 0.5;
                int steps = stands ? 16 : 8;
                float stride = (to - from) / steps;
                // A different start for each pixel turns the steps' bands into grain, which the upscale then smooths away.
                float at = from + stride * InterleavedGradientNoise(input.positionCS.xy, 0);
                float t = _Time.y;
                // A blast's big balls get detail to match, not the fine grain of a small flame.
                float grain = min(1, 1.2 / input.size.y);
                float heat = 0;
                [loop]
                for (int i = 0; i < steps; i++, at += stride)
                {
                    float3 p = eye + ray * at;
                    float3 local = (p - input.centre.xyz) / input.size.xyz;
                    heat += stands ? Standing(p, local, input.lean.xz, t) : Blob(p * grain, local, t);
                }

                return heat * stride * HEAT_PER_METRE * input.lean.y;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
