// The liquid inside a clear vessel, drawn from the vessel's own liquid mesh (a water cooler's jug) and cut by a level surface:
// everything of the mesh above the surface plane is clipped, and the cut is closed with a cap, so it reads as a solid body of
// liquid filled to _Fill and not as a disc floating in a cup. LiquidSurface.cs sets the plane every frame, a point on the
// vessel's axis at the fill and a world normal that leans as the vessel is moved, so the surface stays level with the world and
// sloshes (RE-SS3D/SS3D#1337). Lit like the station. Draws as the vessel's glass does not: opaque, ahead of the glass, which then
// tints it.
//
// The cap: the far wall of the mesh shows through the cut as a back face. Each back face is moved onto the plane along the
// view ray (and its depth with it), so the cap is a flat, lit surface at the right depth, and still correct against the glass
// and whatever else is in front of it.
Shader "SS3D/Station Liquid Fill"
{
    Properties
    {
        [Header(Liquid)][Space(5)]
        // Set per vessel to the colour of its contents.
        _Color ("Colour", COLOR) = (0.55, 0.75, 1, 1)
        _Fill ("Fill (0 = the mesh's foot, 1 = its top)", Range(0, 1)) = 1
        _FillRange ("Mesh foot and top (its own y)", Vector) = (-0.35, 0.35, 0, 0)
        _FillNormal ("Surface normal (world; leans to slosh)", Vector) = (0, 1, 0, 0)

        [Header(Look)][Space(5)]
        _Underside ("Underside (of its light)", Range(0, 1)) = 0.7
        _EdgeShade ("Edge Shade (deeper where the wall turns away)", Range(0, 1)) = 0.3
        _CapLift ("Surface Lift (towards white)", Range(0, 1)) = 0.25
        _Waterline ("Waterline Width (m)", Range(0, 0.05)) = 0.012
        _WaterlineLight ("Waterline Light", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry+10"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FillVert
            #pragma fragment FillFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StationFlatLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Fill;
                float4 _FillRange;
                float4 _FillNormal;
                float _Underside;
                float _EdgeShade;
                float _CapLift;
                float _Waterline;
                float _WaterlineLight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                // Where the surface passes through the vessel's axis.
                float3 planePointWS : TEXCOORD2;
            };

            struct FragmentOutput
            {
                half4 colour : SV_Target;
                float depth : SV_Depth;
            };

            Varyings FillVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.planePointWS = TransformObjectToWorld(float3(0.0, lerp(_FillRange.x, _FillRange.y, _Fill), 0.0));
                return output;
            }

            // The depth buffer's value for a point in the world.
            float Fill_Depth(float3 positionWS)
            {
                float4 clip = TransformWorldToHClip(positionWS);
                float depth = clip.z / clip.w;
#if !UNITY_REVERSED_Z
                depth = depth * 0.5 + 0.5;
#endif
                return depth;
            }

            FragmentOutput FillFrag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC)
            {
                float3 up = normalize(_FillNormal.xyz);
                // Above the surface is empty air.
                float above = dot(input.positionWS - input.planePointWS, up);
                clip(-above);

                bool front = IS_FRONT_VFACE(face, true, false);
                float3 positionWS = input.positionWS;
                float3 normalWS = normalize(input.normalWS);
                float depth = input.positionCS.z;
                half3 body = _Color.rgb;
                half3 albedo;

                if (front)
                {
                    // The wall, lit from above more than from below, and lighter along the waterline.
                    half lit = lerp(_Underside, 1.0, saturate(normalWS.y * 0.5 + 0.5));
                    half edge = _Waterline > 0.0 ? saturate(1.0 + above / _Waterline) : 0.0;
                    half facing = saturate(dot(normalWS, GetWorldSpaceNormalizeViewDir(positionWS)));
                    albedo = lerp(body, 1.0, edge * _WaterlineLight) * lit * lerp(1.0 - _EdgeShade, 1.0, facing);
                }
                else
                {
                    // The far wall seen through the cut, which is the surface: found on the plane along the view ray.
                    float3 toCamera = GetWorldSpaceViewDir(positionWS);
                    float facing = dot(toCamera, up);
                    // From under the surface there is nothing to see of it.
                    clip(facing - 1e-4);
                    positionWS += toCamera * (dot(input.planePointWS - positionWS, up) / facing);
                    normalWS = up;
                    depth = Fill_Depth(positionWS);
                    albedo = lerp(body, 1.0, _CapLift);
                }

                StationSurface surface;
                surface.albedo = albedo;
                surface.emission = 0.0;
                surface.normalWS = normalWS;
                surface.positionWS = positionWS;
                surface.viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;

                FragmentOutput output;
                output.colour = half4(Station_Shade(surface), 1.0);
                output.depth = depth;
                return output;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
