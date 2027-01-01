Shader "SS3D/Combat/FlameBed"
{
    // One fire over all the burning floor (FlameBed.cs): a ray steps through a single box around it and reads how hard
    // the floor under each point burns from a soft map. Height and bare patches come from noise, never from tiles.
    // The heat goes to FlameRendererFeature's buffer; FlamePaint.shader colours it.
    Properties
    {
        [NoScaleOffset] _Bed ("How hard each spot burns", 2D) = "black" {}
        _Top ("Metres from the lowest fire to the box's top", Float) = 2.05
        _Sampling ("Steps per metre, minimum, maximum", Vector) = (9, 6, 48, 0)
        _Cloud ("Fire rolling through the gas above, 0 for none", Float) = 0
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
                float4 _Box;  // xz = low corner, zw = high corner
                float4 _Lean; // xy = metres the tips lean, z = height of the lowest fire, w = tiles across the map
                float4 _Sampling;
                float _Cloud;
                float _Top;
            CBUFFER_END
            TEXTURE2D(_Bed);
            SAMPLER(sampler_Bed);
            #include "FlameField.hlsl"

            // As FlameBed.Height and MostRise.
            #define BED_HEIGHT 2.05
            #define BED_RISE 2.5

            struct Varyings { float4 positionCS : SV_POSITION; float4 screen : TEXCOORD0; float3 world : TEXCOORD1; };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(positionOS.xyz);
                output.positionCS = position.positionCS;
                output.screen = position.positionNDC;
                output.world = position.positionWS;
                return output;
            }

            float Fire(float3 p, float t, float clearance)
            {
                float2 bed = SAMPLE_TEXTURE2D_LOD(_Bed, sampler_Bed, p.xz / _Lean.w, 0).rg;
                float fire = bed.r;
                if (fire <= 0.02) return 0;
                float strong = smoothstep(0.4, 0.7, fire);

                // Up from what burns here: the floor, or the surface of deep liquid.
                float y = p.y - _Lean.z - bed.g / fire * BED_RISE;
                if (y < 0) return 0;
                float4 broad = Noise(float3(p.x * 0.8, t * 0.45, p.z * 0.8));
                float3 wave = Noise(float3(p.x * 1.7, p.y * 1.1 - t * 1.5, p.z * 1.7)).xyz - 0.5;
                float tall = lerp(0.3, 1.8, fire) * (0.3 + 1.1 * broad.x);
                float h = y / tall;
                float heat = 0;
                if (h < 1)
                {
                    float3 sway = wave * (0.15 + 0.6 * h);
                    sway.xz -= _Lean.xy * h;
                    // Dense at the foot, torn into tongues above; weak fire and the noise's lows leave bare floor.
                    float bar = lerp(0.37, 0.39, strong) + lerp(0.36, 0.35, strong) * h + 0.2 * (1 - fire) + 0.5 * (0.5 - broad.y);
                    // In gas the flames share the room with the cloud, so they burn thinner.
                    heat = (1 - h) * smoothstep(bar, bar + lerp(0.2, 0.175, strong), Streaks(p, sway, t)) * saturate(fire * 4) * (_Cloud > 0 ? 0.42 : 0.65);
                }

                if (_Cloud > 0)
                {
                    float3 q = float3(p.x, p.y * 0.8 - t * 0.4, p.z) + wave * 0.5;
                    float roll = Noise(q * 1.3 + 5.3).x * 0.55 + Noise(q * 3.1).y * 0.3 + Noise(q * 7.3).z * 0.15;
                    // Only over a strong burn: over a weak one it hung in the air as loose balls.
                    heat += _Cloud * smoothstep(0.35, 0.9, fire) * smoothstep(0.48, 0.85, roll) * saturate((BED_HEIGHT - y) * 2.5);
                }

                return heat * lerp(1, saturate(clearance * 10.0), strong);
            }

            float2 Foot(float3 p)
            {
                if (any(p.xz < _Box.xy) || any(p.xz > _Box.zw)) return float2(0, _Lean.z);
                float2 bed = SAMPLE_TEXTURE2D_LOD(_Bed, sampler_Bed, p.xz / _Lean.w, 0).rg;
                return float2(bed.r, _Lean.z + (bed.r < 0.12 ? 0 : bed.g / bed.r * BED_RISE));
            }

            float FloorGlow(float3 eye, float3 ray, float scene, float t)
            {
                float height = _Lean.z + _Top - BED_HEIGHT;
                float3 surface = eye + ray * scene;
                float2 bed = 0;
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    float reach = ray.y < -0.001 && eye.y > height ? (height - eye.y) / ray.y : scene;
                    surface = eye + ray * min(reach, scene);
                    bed = Foot(surface);
                    height = bed.y;
                }
                if (bed.r < 0.12) return 0;
                float contact = 1.0 - smoothstep(0.015, 0.06, abs(surface.y - height));
                if (contact <= 0) return 0;
                float ember = Streaks(surface, 0, t);
                float core = smoothstep(0.52, 0.7, ember) * smoothstep(0.36, 0.7, bed.r);
                return contact * (0.095 * smoothstep(0.12, 0.5, bed.r) + 2.4 * core);
            }

            float Frag(Varyings input) : SV_Target
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(input.world - eye);
                float3 nearSide = (float3(_Box.x, _Lean.z, _Box.y) - eye) / ray;
                float3 farSide = (float3(_Box.z, _Lean.z + _Top, _Box.w) - eye) / ray;
                float3 enter = min(nearSide, farSide), leave = max(nearSide, farSide);
                float from = max(max(enter.x, max(enter.y, enter.z)), _ProjectionParams.y);
                float depth = LinearEyeDepth(SampleSceneDepth(input.screen.xy / input.screen.w), _ZBufferParams);
                float scene = depth / max(dot(ray, -UNITY_MATRIX_V[2].xyz), 0.001);
                float to = min(min(leave.x, min(leave.y, leave.z)), scene);
                if (to <= from) return 0;

                int steps = clamp((int)ceil((to - from) * _Sampling.x), (int)_Sampling.y, (int)_Sampling.z);
                float stride = (to - from) / steps;
                // A different start for each pixel turns the steps' bands into grain, which the upscale then smooths away.
                float at = from + stride * InterleavedGradientNoise(input.positionCS.xy, 0);
                float heat = 0;
                [loop]
                for (int i = 0; i < steps; i++, at += stride)
                    heat += Fire(eye + ray * at, _Time.y, scene - at);
                return heat * stride * HEAT_PER_METRE + FloorGlow(eye, ray, scene, _Time.y);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
