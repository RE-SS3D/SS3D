// A ball of liquid floating over the floor (FloatingLiquidBall.cs): what the map editor places, hanging there until the
// round runs again. Its surface wobbles slowly in place. In the colours of the pool it will make (the same look as
// StationLiquid.shader draws): deep in the middle, thin toward the rim, where it also hides what is behind it, so that clear
// water still reads as a ball. Lit like the station, darker underneath, with one hard-cut shine of its own: the map editor's
// plain light has no highlights. A soft shadow straight below shows which tile it hangs over, and how high.
Shader "SS3D/Station Liquid Ball"
{
    Properties
    {
        [Header(Wobble)][Space(5)]
        _Wobble ("Height (of its radius)", Range(0, 0.3)) = 0.04
        _WobbleSpeed ("Speed", Range(0, 8)) = 2.2

        [Header(Rim)][Space(5)]
        _RimPower ("Narrowness", Range(0.5, 8)) = 2.5
        _RimOpacity ("Hides What Is Behind", Range(0, 1)) = 0.8
        _RimLight ("Light", Range(0, 1)) = 0.15

        [Header(Shading)][Space(5)]
        _Underside ("Underside (of its light)", Range(0, 1)) = 0.6
        _ShineSize ("Shine Size", Range(0.8, 1)) = 0.955
        _Shine ("Shine (times the liquid's own)", Range(0, 2)) = 1

        [Header(Shadow)][Space(5)]
        _Shadow ("Darkness", Range(0, 1)) = 0.45
        _ShadowWidth ("Width (of its radius)", Range(0.5, 2)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-80"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Wobble;
            float _WobbleSpeed;
            float _RimPower;
            float _RimOpacity;
            float _RimLight;
            float _Underside;
            float _ShineSize;
            float _Shine;
            float _Shadow;
            float _ShadowWidth;
        CBUFFER_END

        // Set per ball (FloatingLiquidBall.cs). Its look, as FloorLiquidLook has it: linear colours, alpha being how much is
        // hidden behind; x its shine and z its glow. A number of its own, so two balls don't wobble in step. The floor's height.
        // How much there is to see of it: less once it has spilled.
        float4 _Deep;
        float4 _Thin;
        float4 _Surface;
        float _Seed;
        float _FloorY;
        float _Strength;

        struct Attributes
        {
            float4 positionOS : POSITION;
        };
        ENDHLSL

        // Drawn before the ball: its upper half laid flat on the floor.
        Pass
        {
            Name "Shadow"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -2, -2

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float height : TEXCOORD0;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                float3 direction = normalize(input.positionOS.xyz);
                float3 positionWS = TransformObjectToWorld(float3(direction.x, 0.0, direction.z) * (0.5 * _ShadowWidth));
                positionWS.y = _FloorY + 0.006;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.height = direction.y;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                clip(input.height);
                return half4(0.0, 0.0, 0.0, _Strength * _Shadow * smoothstep(0.0, 0.75, input.height));
            }
            ENDHLSL
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BallVert
            #pragma fragment BallFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "StationFlatLighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            // One wave over the ball: its height at a direction, and how steeply it rises there.
            float4 Ball_Wave(float3 direction, float3 axis, float times, float phase)
            {
                float at = dot(direction, axis) * times + phase;
                return float4(axis * (cos(at) * times), sin(at));
            }

            Varyings BallVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 direction = normalize(input.positionOS.xyz);
                float time = _Time.y * _WobbleSpeed + _Seed;
                float4 wave = Ball_Wave(direction, float3(0.8, 0.6, 0.0), 2.6, time);
                wave += Ball_Wave(direction, float3(-0.36, 0.48, 0.8), 3.3, time * 1.31 + 1.7);
                wave += Ball_Wave(direction, float3(0.0, -0.6, 0.8), 4.1, time * 0.77 + 4.1);
                wave *= _Wobble / 3.0;

                // The mesh is half a unit in radius. The surface leans by as much of the rise as runs along it.
                float3 positionOS = direction * (0.5 * (1.0 + wave.w));
                float3 normalOS = normalize(direction - (wave.xyz - direction * dot(wave.xyz, direction)));
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 BallFrag(Varyings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float facing = saturate(dot(normalWS, viewDirWS));
                float rim = pow(1.0 - facing, _RimPower);
                float4 body = lerp(_Thin, _Deep, facing);

                StationSurface surface;
                float lit = lerp(_Underside, 1.0, saturate(normalWS.y * 0.5 + 0.5));
                surface.albedo = lerp(body.rgb, 1.0, rim * _RimLight) * lit;
                surface.emission = body.rgb * _Surface.z;
                surface.normalWS = normalWS;
                surface.positionWS = input.positionWS;
                surface.viewDirWS = viewDirWS;
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;
                half3 colour = Station_Shade(surface);

                // The shine: a round spot up and to the left as the camera sees it, cut hard.
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float spot = dot(normalWS, normalize(viewDirWS - right * 0.45 + up * 0.5));
                half shine = smoothstep(_ShineSize - fwidth(spot), _ShineSize + fwidth(spot), spot) * saturate(_Surface.x * _Shine);
                colour = lerp(colour, 1.0, shine);

                half hidden = lerp(body.a, 1.0, rim * _RimOpacity);
                return half4(colour, lerp(hidden, 1.0, shine) * _Strength);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
