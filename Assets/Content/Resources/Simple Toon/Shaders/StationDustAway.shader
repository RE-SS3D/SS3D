// A dusted person turning to ash (DustAway.cs): their own meshes, clothes too, as they stood. They crumble from the head
// to the feet along a ragged line: what is about to go turns to ash, then comes off in flakes that drift away to one side
// and wear out, and their skeleton is left standing where they were. Two kinds of mesh are drawn with it: the person
// (_DustFlake 0), clipped away behind the line, and one of loose squares lying on their skin (_DustFlake 1), which come off
// as the same line reaches them. All of it is worked out here from the seconds since, so nothing is simulated. Lit like
// the station (StationFlatLighting.hlsl). Drawn with the transparents because it isn't in the depth prepass; it is opaque
// and writes depth.
Shader "SS3D/Station Dust Away"
{
    Properties
    {
        [HideInInspector] _MainTex ("Albedo (set per mesh)", 2D) = "white" {}
        [HideInInspector] _Color ("Colour (set per mesh)", Color) = (1, 1, 1, 1)

        [Header(Ash)][Space(5)]
        _AshColor ("Ash", Color) = (0.4, 0.37, 0.35, 1)
        _CharColor ("Edge And Inside", Color) = (0.1, 0.085, 0.08, 1)
        _AshSeconds ("Turns To Ash Ahead Of The Line (s)", Range(0.01, 1)) = 0.3
        _CharSeconds ("Dark Edge (s)", Range(0.005, 0.3)) = 0.05

        [Header(Line)][Space(5)]
        _Ragged ("Raggedness", Range(0, 1)) = 0.42
        _Patches ("Patches (per metre)", Range(1, 30)) = 7
        _Grain ("Grain (per metre)", Range(10, 200)) = 55

        [Header(Flakes)][Space(5)]
        _Wander ("Wander (m)", Range(0, 0.5)) = 0.09
        _Tumble ("Tumble (turns a second)", Range(0, 5)) = 1.1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-90"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DustVert
            #pragma fragment DustFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "StationFlatLighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _AshColor;
                float4 _CharColor;
                float _AshSeconds;
                float _CharSeconds;
                float _Ragged;
                float _Patches;
                float _Grain;
                float _Wander;
                float _Tumble;
            CBUFFER_END

            // Set per person (DustAway.cs). The middle they are drawn round (xyz, world).
            float4 _DustMiddle;
            // Where the line starts, the head's end (xyz, from the middle), and 1 over the metres it has to go (w).
            float4 _DustHead;
            // Which way it goes (xyz).
            float4 _DustAxis;
            // x seconds since; y seconds until the line is through; z a seed; w the longest a flake lasts.
            float4 _Dust;
            // Metres a second the flakes are carried (xyz).
            float4 _DustWind;
            // 1 for the flakes, 0 for the person.
            float _DustFlake;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                // xy the colour's place in the texture; a flake's corner in zw, -1 to 1.
                float4 uv : TEXCOORD0;
                // A flake's own: three random numbers and its size in metres.
                float4 own : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                // Where on the person it was.
                float3 standing : TEXCOORD2;
                // xy the texture; zw a flake's corner.
                float4 uv : TEXCOORD3;
                // How far a flake has worn away, 0 to 1.
                float worn : TEXCOORD4;
            };

            float Dust_Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Dust_Noise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(Dust_Hash(i), Dust_Hash(i + float3(1, 0, 0)), u.x),
                         lerp(Dust_Hash(i + float3(0, 1, 0)), Dust_Hash(i + float3(1, 1, 0)), u.x), u.y),
                    lerp(lerp(Dust_Hash(i + float3(0, 0, 1)), Dust_Hash(i + float3(1, 0, 1)), u.x),
                         lerp(Dust_Hash(i + float3(0, 1, 1)), Dust_Hash(i + float3(1, 1, 1)), u.x), u.y),
                    u.z);
            }

            // Seconds until the line reaches this place on the person; below 0 it has gone.
            float Dust_Left(float3 standing)
            {
                float along = saturate(dot(standing - _DustHead.xyz, _DustAxis.xyz) * _DustHead.w);
                // The noise lies mostly between 0.2 and 0.8.
                float patches = saturate((Dust_Noise(standing * _Patches + _Dust.z) - 0.2) / 0.6);
                float grain = Dust_Noise(standing * _Grain + _Dust.z);
                float turn = lerp(along, patches * 0.7 + grain * 0.3, _Ragged);
                return turn * _Dust.y - _Dust.x;
            }

            Varyings DustVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.standing = positionWS - _DustMiddle.xyz;
                output.uv = input.uv;

                if (_DustFlake > 0.5)
                {
                    float3 own = input.own.xyz;
                    float loose = -Dust_Left(output.standing);
                    float worn = saturate(loose / (_Dust.w * lerp(0.45, 1.0, own.x)));
                    // Nothing yet, and nothing any more: all four corners in one place.
                    float size = loose > 0.0 ? input.own.w * (1.0 - worn * worn) : 0.0;
                    float seconds = max(loose, 0.0);

                    // It lets go slowly, then the draught has it.
                    float carried = seconds * seconds / (seconds + 0.22);
                    float3 sway = sin(float3(5.1, 4.3, 6.2) * seconds + own.yzx * 40.0) - sin(own.yzx * 40.0);
                    positionWS += normalWS * (0.004 + 0.05 * carried);
                    positionWS += _DustWind.xyz * (carried * float3(1.0, 1.6 * own.y - 0.35, 1.0) * lerp(0.55, 1.3, own.z));
                    positionWS += sway * (_Wander * saturate(seconds * 1.5));

                    // Facing the camera, turning over as it goes.
                    float angle = own.y * 6.2832 + seconds * _Tumble * 6.2832 * (own.z - 0.5) * 2.0;
                    float flip = lerp(1.0, abs(cos(own.x * 6.2832 + seconds * _Tumble * 9.0)), saturate(seconds * 4.0));
                    float2 corner = input.uv.zw * float2(1.0, flip * lerp(0.6, 1.0, own.x));
                    corner = float2(corner.x * cos(angle) - corner.y * sin(angle), corner.x * sin(angle) + corner.y * cos(angle));
                    positionWS += (UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y) * (size * 0.5);
                    output.worn = worn;
                }

                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = normalWS;
                return output;
            }

            half4 DustFrag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv.xy).rgb * _Color.rgb;
                float3 normalWS = normalize(input.normalWS);

                if (_DustFlake > 0.5)
                {
                    // Chipped corners, each flake its own.
                    clip(1.25 - abs(input.uv.z) - abs(input.uv.w));
                    albedo = lerp(albedo, _AshColor.rgb, saturate(0.55 + input.worn * 1.5));
                }
                else
                {
                    float left = Dust_Left(input.standing);
                    clip(left);
                    albedo = lerp(_AshColor.rgb, albedo, smoothstep(0.0, _AshSeconds, left));
                    albedo = lerp(_CharColor.rgb, albedo, smoothstep(0.0, _CharSeconds, left));
                    albedo = front ? albedo : _CharColor.rgb;
                    normalWS = front ? normalWS : -normalWS;
                }

                StationSurface surface;
                surface.albedo = albedo;
                surface.emission = 0.0;
                surface.normalWS = normalWS;
                surface.positionWS = input.positionWS;
                surface.viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                surface.positionCS = input.positionCS;
                surface.receiveOcclusion = false;
                return half4(Station_Shade(surface), 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
