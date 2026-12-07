// The dent a bullet leaves, on the mesh BulletHoleDent makes and stands on the surface: a real raised shape, fixed in the world.
// It keeps no colour of its own: its shape is shaded against the flat surface and multiplied over what is drawn behind it, so it
// matches any wall, floor or table and a dark room stays dark. A second material draws the heat of a hot hole on the same mesh.
// The vertex stage only leans it toward where the shot came from, keeping its foot flat on the surface.
Shader "SS3D/Combat/BulletDent"
{
    Properties
    {
        _Mask ("Hole shape (alpha)", 2D) = "white" {}
        _Strength ("Strength", Range(0, 1)) = 0.9
        _HoleShare ("Hole's share of the dent", Range(0.05, 1)) = 0.47
        _HoleTurn ("Hole's turn (cos, sin)", Vector) = (1, 0, 0, 0)
        _Lean ("Lean", Float) = 0
        _Color ("Hot colour", Color) = (1, 0.42, 0.06, 1)
        _Heat ("Heat", Range(0, 1)) = 0
        [HideInInspector] _Hot ("Draws the heat", Float) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 2
        [HideInInspector] _DstBlend ("Destination blend", Float) = 3
    }
    SubShader
    {
        // After the opaques and their decals.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        TEXTURE2D(_Mask);
        SAMPLER(sampler_Mask);
        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _HoleTurn;
            float _Strength;
            float _HoleShare;
            float _Lean;
            float _Heat;
            float _Hot;
        CBUFFER_END

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            // The surface it stands on: its normal and the dent's middle.
            float3 flatWS : TEXCOORD2;
            float3 centreWS : TEXCOORD3;
            // Across the dent, -0.5 to 0.5.
            float2 across : TEXCOORD4;
        };

        Varyings Vert(Attributes input)
        {
            // The object's -Z is out of the surface; a height leans along X.
            float3 positionOS = input.positionOS;
            positionOS.x -= positionOS.z * _Lean;
            float3 normalOS = input.normalOS;
            normalOS.z += _Lean * normalOS.x;

            Varyings output;
            output.positionWS = TransformObjectToWorld(positionOS);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(normalOS);
            output.flatWS = TransformObjectToWorldNormal(float3(0.0, 0.0, -1.0));
            output.centreWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
            output.across = input.positionOS.xy;
            return output;
        }

        // Nothing to tint where its surface is no longer behind it: past the surface's edge, or once that is destroyed.
        void ClipToSurface(Varyings input)
        {
            float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
            float depth = SampleSceneDepth(screen);
            #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
            #endif
            float3 surface = ComputeWorldSpacePosition(screen, depth, UNITY_MATRIX_I_VP);
            clip(0.07 - abs(dot(surface - input.centreWS, input.flatWS)));
        }
        ENDHLSL

        // Its depth first, so only its nearest side tints a pixel (the heat's material has this pass off).
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Depth
            half4 Depth(Varyings input) : SV_Target
            {
                ClipToSurface(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            // Shading: twice the product, so 0.5 leaves a pixel as it was. Heat: laid over, as the flat hole's glow is.
            Blend [_SrcBlend] [_DstBlend], Zero One
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            // Which way the light mostly comes from here: the lamps' directions, weighed by how much each gives.
            float3 LightFrom(float3 positionWS, float4 positionCS)
            {
                Light main = GetMainLight();
                float3 sum = main.direction * Luminance(main.color);
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light light = GetAdditionalLight(lightIndex, positionWS);
                        sum += light.direction * (Luminance(light.color) * light.distanceAttenuation);
                    LIGHT_LOOP_END
                #endif
                return sum;
            }

            // The heat of a hot hole: the same colours as the flat hole's glow (BulletHoleGlow).
            half4 Heat(float mask, float2 inHole)
            {
                float middle = saturate(1.0 - length(inHole) * 2.0);
                float heat = saturate(_Heat * (0.55 + middle * 1.1));
                float3 dull = _Color.rgb * float3(0.45, 0.12, 0.05);
                float3 yellow = lerp(_Color.rgb, float3(1.0, 0.82, 0.3), 0.75);
                float3 colour = heat < 0.65 ? lerp(dull, _Color.rgb, heat / 0.65) : lerp(_Color.rgb, yellow, (heat - 0.65) / 0.35);
                colour *= 1.0 + heat * heat * 0.3;
                float hole = mask * smoothstep(0.0, 0.35, heat);
                float halo = middle * middle * _Heat * _Heat * 0.45;
                return half4(colour, saturate(hole + halo) * _Color.a);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                ClipToSurface(input);

                // The hole's own shape, in the middle and up the inside of the rim.
                float2 inHole = float2(input.across.x * _HoleTurn.x - input.across.y * _HoleTurn.y,
                    input.across.x * _HoleTurn.y + input.across.y * _HoleTurn.x) / _HoleShare;
                float mask = SAMPLE_TEXTURE2D(_Mask, sampler_Mask, saturate(inHole + 0.5)).a;
                mask *= all(abs(inHole) < 0.5) ? 1.0 : 0.0;

                if (_Hot > 0.5)
                    return Heat(mask, inHole);

                float3 flat = normalize(input.flatWS);
                float3 bent = normalize(input.normalWS);
                // Light the dent from the side the lamps are on, always at a slant so its shape reads under a lamp straight
                // overhead too. Nothing here depends on the camera: the shading stays put on the shape as the view moves.
                float3 from = LightFrom(input.positionWS, input.positionCS);
                const float3 Lean = float3(-0.4, 0.8, 0.45);
                float3 side = from - flat * dot(from, flat) + (Lean - flat * dot(Lean, flat)) * (0.25 * length(from) + 0.001);
                float3 light = normalize(normalize(side) * 0.75 + flat * 0.66);

                float shade = (saturate(dot(bent, light)) + 0.2) / (saturate(dot(flat, light)) + 0.2);
                float glint = max(pow(saturate(dot(bent, light)), 24.0) - pow(saturate(dot(flat, light)), 24.0), 0.0);
                // Less light gets inside the rim.
                float reach = length(input.across) * 2.0;
                float inside = lerp(0.6, 1.0, smoothstep(0.25, 0.55, reach));
                float change = shade * inside + glint * 0.35;

                // Gone by the outer edge, where the mesh meets the surface.
                float fade = 1.0 - smoothstep(0.82, 1.0, reach);
                float factor = lerp(1.0, clamp(change, 0.2, 1.9), _Strength * fade);
                factor = lerp(factor, 0.06, mask);
                return half4(factor.xxx * 0.5, 1.0);
            }
            ENDHLSL
        }
    }
}
