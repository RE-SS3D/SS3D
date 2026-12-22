Shader "SS3D/Combat/Flame"
{
    // Camera-facing particles around a fire: smoke, heat haze and sparks. The fire itself is FlameVolume.shader. Sparks
    // add their heat to FlameRendererFeature's buffer like the flames do; smoke and haze draw as ordinary transparents.
    // Particle streams: POSITION, COLOR, TEXCOORD0.xy = UV, .z = StableRandom.x, .w = AgePercent.
    Properties
    {
        _Mode ("2 smoke, 3 ember, 4 heat haze", Float) = 2
        _Heat ("Heat one particle adds", Float) = 1
        _Distortion ("Heat haze strength", Float) = 0.012
        _SoftDistance ("Soft depth fade (m)", Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Mode;
            float _Heat;
            float _SoftDistance;
            float _Distortion;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4 color : COLOR;
            float4 uv : TEXCOORD0;
            float4 screen : TEXCOORD1;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = position.positionCS;
            output.screen = position.positionNDC;
            output.color = input.color;
            output.uv = input.uv;
            return output;
        }

        float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
        }
        float Billow(float2 p) { return Noise(p) * 0.68 + Noise(p * 2.1 + 17.1) * 0.32; }

        // 1 in front of the scene, 0 behind it, easing over _SoftDistance.
        float InFront(Varyings input, float2 screenUV)
        {
            float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
            return saturate((sceneDepth - input.screen.w) / max(_SoftDistance, 0.001));
        }
        ENDHLSL

        Pass
        {
            Name "Smoke and haze"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                float seed = input.uv.z * 63.7;
                float t = _Time.y;
                float2 p = uv * 2 - 1;
                float2 screenUV = input.screen.xy / input.screen.w;
                float soft = InFront(input, screenUV);

                if (_Mode > 3.5)
                {
                    // Heat haze: refract the opaque scene with rising noise. The opaque copy holds no transparents;
                    // flames are painted over the shimmer afterwards.
                    float r = saturate(1 - length(p));
                    float mask = r * r * input.color.a * soft;
                    float2 flow = float2(uv.x * 3 + seed, uv.y * 2.5 - t * 2.4);
                    float2 offset = float2(Noise(flow) - 0.5, Noise(flow + 31.7) - 0.5);
                    // Scale by inverse depth so the shimmer keeps a world size as the camera zooms.
                    float2 sampleUV = screenUV + offset * _Distortion * mask * (6 / max(input.screen.w, 1));
                    half3 scene = SampleSceneColor(screenUV);
                    half3 bent = SampleSceneColor(sampleUV);
                    // Don't pull dark pixels into bright fire light (same guard as the atmos distortion pass).
                    half lumScene = dot(scene, half3(0.299, 0.587, 0.114));
                    half lumBent = dot(bent, half3(0.299, 0.587, 0.114));
                    bent = lumBent < lumScene * 0.8 ? lerp(scene, bent, 0.35) : bent;
                    return half4(bent * mask, mask);
                }

                // Smoke: a dark billow in two tones, its edge a little softer than the fire's.
                float body = 1 - length(p) - (Billow(float2(uv.x * 2.4 + seed, uv.y * 2.4 - t * 0.5)) - 0.35) * 0.9;
                float a = smoothstep(0.0, 0.14, body) * input.color.a * soft;
                return half4(input.color.rgb * lerp(1.0, 1.7, smoothstep(0.3, 0.36, body)) * a, a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ember heat"
            Tags { "LightMode"="SS3DFlame" }
            Blend One One
            ZWrite Off
            // The buffer is half size and has no depth of its own: InFront tests against the scene's.
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float Frag(Varyings input) : SV_Target
            {
                float front = InFront(input, input.screen.xy / input.screen.w);
                if (front <= 0) return 0;

                float speck = saturate(1 - length(input.uv.xy * 2 - 1));
                return speck * speck * (1 - input.uv.w * 0.7) * input.color.a * front * _Heat;
            }
            ENDHLSL
        }
    }
}
