Shader "SS3D/Ghost"
{
    // A ghost: a faint glowing veil that is brighter at its silhouette, with ectoplasm drifting up through it,
    // a tail that thins into nothing, a slow flicker, and a glowing seam where it passes through a wall.
    // The vertices wobble with the ghost's inertia: GhostSway publishes how far its trail hangs behind
    // (_GhostLag.xyz, metres, world space) and how hard it is wobbling (_GhostLag.w, 0..1). The bottom of the
    // body trails the head, and a jelly ripple runs down it while it moves and dies away after it stops.
    // The displacement is a smooth field of world position only, so the face mesh rides the body exactly.
    // No shadows and no depth: a ghost is not there.
    Properties
    {
        _MainTex ("Palette", 2D) = "white" {}
        _Color ("Tint (alpha = base opacity)", COLOR) = (1,1,1,0.16)

        [Header(Glow)][Space(5)]
        [HDR] _GlowColor ("Inner Glow", COLOR) = (0.55,0.8,1,1)
        _InnerGlow ("Inner Glow Strength", Range(0,2)) = 0.45
        [HDR] _RimColor ("Rim", COLOR) = (0.9,1.3,1.8,1)
        _RimPower ("Rim Tightness", Range(0.5,8)) = 2.4
        _RimOpacity ("Rim Opacity", Range(0,1)) = 0.45
        _LightAmount ("Station Light", Range(0,1)) = 0.3
        _FeatureFrom ("Features Below (luminance)", Range(0,1)) = 0.12
        _FeatureTo ("Features Fade By (luminance)", Range(0,1)) = 0.4
        _FeatureOpacity ("Feature Opacity", Range(0,1)) = 0.6

        [Header(Ectoplasm)][Space(5)]
        _WispScale ("Wisp Scale", Range(0.5,12)) = 4
        _WispSpeed ("Wisp Rise Speed", Range(0,3)) = 0.5
        _WispStrength ("Wisp Strength", Range(0,1)) = 0.55

        [Header(Tail Fade)][Space(5)]
        _FadeBottom ("Fade Out At (m above origin)", Float) = 0.22
        _FadeTop ("Fade In By (m above origin)", Float) = 0.7
        _FadeNoise ("Fade Edge Raggedness (m)", Range(0,0.5)) = 0.18

        [Header(Flicker)][Space(5)]
        _Flicker ("Flicker", Range(0,0.5)) = 0.1

        [Header(Wobble)][Space(5)]
        _LagShear ("Trail Shear", Range(0,1)) = 0.4
        _JellyRipple ("Moving Ripple (per m of trail)", Range(0,0.5)) = 0.14
        _JellyFrequency ("Ripple Frequency (per m)", Range(1,20)) = 7
        _JellySpeed ("Ripple Speed", Range(0,20)) = 8
        _Breath ("Idle Breath (m)", Range(0,0.05)) = 0.008
        _BreathMoving ("Moving Breath (m)", Range(0,0.1)) = 0.025
        _BodyBottom ("Body Bottom (m above origin)", Float) = 0.2
        _BodyTop ("Body Top (m above origin)", Float) = 1.75

        [Header(Walls)][Space(5)]
        _SeamGlow ("Seam Glow", Range(0,4)) = 1.6
        _SeamWidth ("Seam Width (m)", Range(0.01,0.5)) = 0.1

        [HideInInspector] _GhostLag ("Ghost Lag", Vector) = (0,0,0,0)
        [HideInInspector] _GhostOrigin ("Ghost Origin", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }

            // Premultiplied: the veil darkens what is behind by its opacity, the glow adds on top.
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Ghost_Vert
            #pragma fragment Ghost_Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "StationFlatLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float4 _GlowColor;
                float _InnerGlow;
                float4 _RimColor;
                float _RimPower;
                float _RimOpacity;
                float _LightAmount;
                float _FeatureFrom;
                float _FeatureTo;
                float _FeatureOpacity;
                float _WispScale;
                float _WispSpeed;
                float _WispStrength;
                float _FadeBottom;
                float _FadeTop;
                float _FadeNoise;
                float _Flicker;
                float _LagShear;
                float _JellyRipple;
                float _JellyFrequency;
                float _JellySpeed;
                float _Breath;
                float _BreathMoving;
                float _BodyBottom;
                float _BodyTop;
                float _SeamGlow;
                float _SeamWidth;
                float4 _GhostLag;
                float4 _GhostOrigin;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Each ghost gets its own clock from GhostSway's seed, so two ghosts never pulse in step.
            float Ghost_Time()
            {
                return _Time.y + (_GhostOrigin.w * 37.0);
            }

            float Ghost_Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Ghost_Noise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(Ghost_Hash(i), Ghost_Hash(i + float3(1, 0, 0)), f.x),
                         lerp(Ghost_Hash(i + float3(0, 1, 0)), Ghost_Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Ghost_Hash(i + float3(0, 0, 1)), Ghost_Hash(i + float3(1, 0, 1)), f.x),
                         lerp(Ghost_Hash(i + float3(0, 1, 1)), Ghost_Hash(i + float3(1, 1, 1)), f.x), f.y),
                    f.z);
            }

            // Where a point of the ghost is drawn: a function of where it is, nothing else, so every mesh of
            // the ghost (body, face) bends as one.
            float3 Ghost_Displace(float3 positionWS)
            {
                float3 origin = _GhostOrigin.xyz;
                float height = positionWS.y - origin.y;
                float t = Ghost_Time();
                float3 lag = _GhostLag.xyz;
                float energy = _GhostLag.w;

                // The bottom trails, the head leads.
                float trail = 1.0 - smoothstep(_BodyBottom, _BodyTop, height);
                float3 offset = lag * (_LagShear * trail);

                // A ripple runs down the body along the trail; it swings with the trail, so it settles with it.
                float ripple = sin(height * _JellyFrequency - t * _JellySpeed);
                offset += lag * (ripple * _JellyRipple);

                // Breathing rings that travel down the body. Scaled by the distance from the ghost's axis, so the
                // field stays smooth through the middle.
                float2 fromAxis = positionWS.xz - origin.xz;
                float breath = sin(height * _JellyFrequency * 0.6 - t * 2.2) * (_Breath + energy * _BreathMoving);
                offset.xz += fromAxis * (breath * 4.0);

                return positionWS + offset;
            }

            Varyings Ghost_Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = Ghost_Displace(TransformObjectToWorld(input.positionOS.xyz));
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 Ghost_Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half3 swatch = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rgb * _Color.rgb;
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float t = Ghost_Time();
                float3 local = input.positionWS - _GhostOrigin.xyz;

                // Ectoplasm rising through the body, carried along with the ghost.
                float3 wispAt = local * _WispScale + float3(0.0, -t * _WispSpeed, 0.0) + _GhostOrigin.w * 19.0;
                float wisp = Ghost_Noise(wispAt) * 0.65 + Ghost_Noise(wispAt * 2.13 + 5.2) * 0.35;
                float wispShade = lerp(1.0 - _WispStrength, 1.0 + _WispStrength, wisp);

                // Brighter where the surface turns away: the silhouette glows.
                half rim = pow(1.0 - saturate(abs(dot(normalWS, viewDirWS))), _RimPower);

                // Dark swatches (the face) are the ghost's features: drawn denser, and without the glow.
                half luminance = dot(swatch, half3(0.299, 0.587, 0.114));
                half feature = 1.0 - smoothstep(_FeatureFrom, _FeatureTo, luminance);

                // The tail thins out raggedly into nothing.
                float fade = smoothstep(_FadeBottom, _FadeTop, local.y + (wisp - 0.5) * _FadeNoise);

                float flicker = 1.0 + _Flicker * sin(t * 11.3) * sin(t * 3.7 + 1.3);

                // A little of the room's light, so a ghost by a fixture takes its colour.
                StationSurface surface;
                surface.albedo = swatch;
                surface.emission = 0;
                surface.normalWS = normalWS;
                surface.positionWS = input.positionWS;
                surface.viewDirWS = viewDirWS;
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;
                half3 lit = Station_Shade(surface);

                // Where the ghost passes through a wall or the floor, a glowing seam.
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS)), _ZBufferParams);
                float seam = 1.0 - saturate((sceneDepth - input.positionCS.w) / _SeamWidth);

                half alpha = _Color.a * wispShade + rim * _RimOpacity;
                alpha = saturate(alpha + feature * _FeatureOpacity) * fade * flicker;

                half3 veil = swatch * (_GlowColor.rgb * (_InnerGlow * wispShade)) + lit * _LightAmount;
                half3 glow = (_RimColor.rgb * rim * wispShade + _RimColor.rgb * (seam * _SeamGlow)) * (1.0 - feature);
                half3 colour = veil * alpha + glow * (fade * flicker);

                return half4(colour, saturate(alpha));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
