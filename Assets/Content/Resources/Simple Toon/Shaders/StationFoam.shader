// The heaps of a cleaner grenade's foam (CleanerFoamHeaps.cs): each lump a smooth round puff drawn many at a time, bulging
// unevenly and stirring slowly. Clean flat colour as the rest of the station, green low down and pale on top, and lit softly,
// as light goes through foam. It is in the depth and normals, so the ambient occlusion can darken where puffs meet, but only by
// _Crease: at the strength solid things get, the puffs looked like balls.
Shader "SS3D/Station Foam"
{
    Properties
    {
        [Header(Colour)][Space(5)]
        _Low ("At the Floor", Color) = (0.42, 0.78, 0.42, 1)
        _High ("On Top", Color) = (0.76, 1, 0.7, 1)
        _Tall ("Metres Up to It", Range(0.05, 1)) = 0.4
        _Soft ("Light Let Through (turns its shading to the ceiling)", Range(0, 1)) = 0.5
        _Crease ("Dark Where Puffs Meet", Range(0, 1)) = 0.2
        _Glint ("Shine", Range(0, 1)) = 0.25

        [Header(Lumps)][Space(5)]
        _Uneven ("Bulge (of its radius)", Range(0, 0.4)) = 0.1
        _Stir ("Stirring Speed", Range(0, 4)) = 0.9
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Low;
            half4 _High;
            float _Tall;
            float _Soft;
            float _Crease;
            float _Glint;
            float _Uneven;
            float _Stir;
        CBUFFER_END

        // The floor it lies on, set per burst.
        float _FloorY;

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
        };

        // One wave over the lump: its height at a direction, and how steeply it rises there.
        float4 Foam_Wave(float3 direction, float3 axis, float times, float phase)
        {
            float at = dot(direction, axis) * times + phase;
            return float4(axis * (cos(at) * times), sin(at));
        }

        Varyings FoamVert(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            float4x4 toWorld = GetObjectToWorldMatrix();
            float3 middle = float3(toWorld._m03, toWorld._m13, toWorld._m23);
            float3 size = float3(length(toWorld._m00_m10_m20), length(toWorld._m01_m11_m21), length(toWorld._m02_m12_m22));
            float seed = dot(middle.xz, float2(17.3, 29.7));

            float3 direction = normalize(input.positionOS.xyz);
            float time = _Time.y * _Stir + seed;
            float4 wave = Foam_Wave(direction, float3(0.8, 0.6, 0.0), 3.1, time);
            wave += Foam_Wave(direction, float3(-0.36, 0.48, 0.8), 4.3, time * 0.71 + 1.7);
            wave += Foam_Wave(direction, float3(0.0, -0.6, 0.8), 5.7, 4.1 - time * 0.53);
            wave *= _Uneven / 3.0;

            float3 positionOS = direction * (1.0 + wave.w);
            float3 normalOS = normalize(direction - (wave.xyz - direction * dot(wave.xyz, direction)));
            output.positionWS = TransformObjectToWorld(positionOS);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = normalize(normalOS / max(size, 0.0001));
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FoamVert
            #pragma fragment FoamFrag
            #pragma multi_compile_instancing

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "StationFlatLighting.hlsl"

            half4 FoamFrag(Varyings input) : SV_Target
            {
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 normalWS = normalize(input.normalWS);

                float up = saturate((input.positionWS.y - _FloorY) / _Tall);
                float open = saturate(up * 0.75 + (normalWS.y * 0.5 + 0.5) * 0.4 - 0.1);

                StationSurface surface;
                surface.albedo = lerp(_Low.rgb, _High.rgb, open);
                surface.emission = 0.0;
                surface.normalWS = normalize(lerp(normalWS, float3(0.0, 1.0, 0.0), _Soft));
                surface.positionWS = input.positionWS;
                surface.viewDirWS = viewDirWS;
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;
                half3 colour = Station_Shade(surface);
                colour *= lerp(1.0, SAMPLE_TEXTURE2D(_SS3DOcclusionTexture, sampler_LinearClamp,
                    GetNormalizedScreenSpaceUV(input.positionCS)).r, _Crease);

                // A soft wet glint, up and to the left as the camera sees it, as strong as the light on it.
                float spot = dot(normalWS, normalize(viewDirWS - UNITY_MATRIX_V[0].xyz * 0.45 + UNITY_MATRIX_V[1].xyz * 0.6));
                colour *= 1.0 + smoothstep(0.94, 0.97, spot) * _Glint;
                return half4(colour, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FoamVert
            #pragma fragment FoamDepth
            #pragma multi_compile_instancing

            half FoamDepth(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // Feeds the ambient occlusion.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FoamVert
            #pragma fragment FoamNormals
            #pragma multi_compile_instancing

            half4 FoamNormals(Varyings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
