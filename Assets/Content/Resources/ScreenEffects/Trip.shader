Shader "SS3D/ScreenEffects/Trip"
{
    // The trip (chemistry.md 8b), over the finished view and under the UI. TripRenderPass feeds it.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Trip"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_TripView);
            TEXTURE2D(_TripBefore);
            // x: how hard, 0-1; y: time; z: share of the last frame that stays; w: seconds since it.
            float4 _Trip;
            float _TripAspect;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.uv = float2((vertexID << 1) & 2, vertexID & 2);
                output.positionCS = float4(output.uv * 2.0 - 1.0, 0.0, 1.0);
                return output;
            }

            // Mirrored at the edge, so a warp never drags in a smear.
            float2 ToTexture(float2 uv)
            {
                uv = 1.0 - abs(1.0 - abs(uv));
#if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
#endif
                return uv;
            }

            float3 View(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_TripView, sampler_LinearClamp, ToTexture(uv), 0).rgb; }

            float3 TurnHue(float3 color, float angle)
            {
                const float3 grey = 0.57735;
                float c = cos(angle);
                return max(0.0, color * c + cross(grey, color) * sin(angle) + grey * dot(grey, color) * (1.0 - c));
            }

            float3 Rainbow(float phase) { return 0.5 + 0.5 * cos(phase + float3(0.0, 2.094, 4.189)); }

            // Sines bent by sines: a slow liquid with no visible grid.
            float2 Flow(float2 p, float t)
            {
                float2 q = p;
                q += 0.35 * sin(q.yx * 3.1 + float2(t * 0.55, -t * 0.43));
                q += 0.22 * sin(q.yx * 5.7 + float2(-t * 0.71, t * 0.62) + 1.7);
                return float2(sin(q.y * 4.3 + t * 0.5) + 0.5 * sin(q.x * 7.9 - t * 0.8), cos(q.x * 4.7 - t * 0.6) + 0.5 * cos(q.y * 8.3 + t * 0.7));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float trip = _Trip.x;
                float t = _Trip.y;
                float2 aspect = float2(_TripAspect, 1.0);
                float2 p = (input.uv - 0.5) * aspect;
                float r = length(p);

                // Less of it by the body, in the middle, so its player can still find their feet.
                float reach = lerp(0.4, 1.0, smoothstep(0.08, 0.6, r));

                float swirl = trip * 0.7 * sin(t * 0.31) * r * (0.4 + r);
                float s, c;
                sincos(swirl, s, c);
                float2 bent = float2(p.x * c - p.y * s, p.x * s + p.y * c);
                bent *= 1.0 - trip * 0.09 * sin(t * 0.8);
                bent += p / max(r, 0.001) * trip * reach * 0.016 * sin(r * 26.0 - t * 2.6);
                float2 flow = Flow(p, t) * trip * reach * 0.05;

                // Each colour drifts a little further along the same flow.
                float2 red = (bent + flow * 0.8) / aspect + 0.5;
                float2 green = (bent + flow) / aspect + 0.5;
                float2 blue = (bent + flow * 1.25) / aspect + 0.5;
                float3 color = float3(View(red).r, View(green).g, View(blue).b);

                float bands = dot(Flow(p * 0.6, t * 0.7), 1.0) * 1.3 + r * 3.0 - t * 0.9;
                color = lerp(color, TurnHue(color, bands), saturate(trip * 1.3));

                // The station is mostly grey, which has no hue to turn: paint the bands on its light as well.
                float light = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = max(0.0, lerp(light, color, 1.0 + trip * 0.8));
                color = lerp(color, light * 2.0 * Rainbow(bands * 1.3), trip * 0.55);

                float2 px = float2(1.5 / 1080.0, 0.0);
                float3 across = View(green + px.xy) - View(green - px.xy);
                float3 up = View(green + px.yx) - View(green - px.yx);
                float edge = saturate((dot(abs(across), 1.0) + dot(abs(up), 1.0)) * 1.6);
                float3 glow = Rainbow(bands * 1.7 + t);
                color += glow * edge * trip * 0.7;
                color += glow * glow * trip * 0.018;

                // The last frame, creeping outward and turning colour, kept wherever it is brighter: trails that melt.
                float2 older = (p * (1.0 - 0.22 * _Trip.w) - flow * _Trip.w * 1.5) / aspect + 0.5;
                float3 before = SAMPLE_TEXTURE2D_LOD(_TripBefore, sampler_LinearClamp, ToTexture(older), 0).rgb;
                before = TurnHue(before, _Trip.w * 2.2) * _Trip.z;
                color = lerp(color, max(color, before), saturate(trip * 1.4) * 0.9);
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
