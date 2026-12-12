// Splats of liquid on any surface (BloodSplats.cs): one quad each, flat on the surface, stretched the way the drop came in,
// thousands in one mesh and one draw. The shape is drawn here, not from a texture: a blob with a wavy rim and a few
// droplets flung past it, both from the splat's own seed, so no two match, all inside the quad so none is cut straight.
// Lit like the station (StationFlatLighting.hlsl), with a hard-cut highlight in the lights' colour, as liquid still wet.
Shader "SS3D/Station Splat"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.016, 0.01, 1)
        _RimColor ("Rim Colour", Color) = (0.17, 0.007, 0.004, 1)
        _Opacity ("Opacity", Range(0, 1)) = 1
        _GlossPower ("Highlight Tightness", Range(4, 1024)) = 400
        _HighlightCut ("Highlight Cut", Range(0.01, 1)) = 0.6
        _Gloss ("Highlight Strength", Range(0, 2)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-110"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex SplatVert
            #pragma fragment SplatFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _RimColor;
                float _Opacity;
                float _GlossPower;
                float _HighlightCut;
                float _Gloss;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // xy: across and along the splat, -1 to 1; z: its seed; w: how strong it is.
                float4 shape : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 shape : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings SplatVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.shape = input.shape;
                return output;
            }

            float Splat_Hash(float n)
            {
                return frac(sin(n) * 43758.5453);
            }

            half4 SplatFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 p = input.shape.xy;
                // Rounded, so the hash sees the same seed in every pixel: interpolation wobbles its last bits across the
                // quad, and the sine hash turns that into stripes.
                float seed = floor(input.shape.z * 1024.0 + 0.5) * (97.0 / 1024.0);
                float r = length(p);
                float angle = atan2(p.y, p.x);

                // A blob with a wavy rim, bulging the way the drop came in (+y).
                float rim = 0.5 + 0.09 * sin(angle * 3.0 + seed) + 0.06 * sin(angle * 5.0 + seed * 1.7)
                    + 0.04 * sin(angle * 9.0 + seed * 2.3) + 0.08 * saturate(p.y);
                float aa = max(fwidth(r), 1e-4);
                float body = 1.0 - smoothstep(rim - aa, rim + aa, r);

                // Droplets flung past the rim, most of them ahead.
                float drops = 0.0;
                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    float side = (Splat_Hash(seed + i * 7.1) - 0.5) * 2.4;
                    // Reach and size together stay under 0.96, inside the quad.
                    float reach = 0.62 + 0.24 * Splat_Hash(seed + i * 3.7);
                    float2 centre = float2(sin(side), cos(side)) * reach;
                    float radius = 0.03 + 0.07 * Splat_Hash(seed + i * 5.3);
                    float d = length(p - centre);
                    drops = max(drops, 1.0 - smoothstep(radius - aa, radius + aa, d));
                }

                float alpha = max(body, drops) * input.shape.w * _Opacity;
                clip(alpha - 0.004);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                StationSurface surface;
                surface.albedo = lerp(_Color.rgb, _RimColor.rgb, smoothstep(rim * 0.55, rim, r));
                surface.emission = 0.0;
                surface.normalWS = normalWS;
                surface.positionWS = input.positionWS;
                surface.viewDirWS = viewDirWS;
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;

                half3 specular;
                half3 colour = Station_ShadeSpecular(surface, _GlossPower, specular);
                half level = max(specular.r, max(specular.g, specular.b));
                half cut = smoothstep(_HighlightCut, _HighlightCut + max(fwidth(level), 0.01), level);
                colour += specular / max(level, 0.001) * (cut * _Gloss);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
