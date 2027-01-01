// A jetpack's thrust flame (armor.md §3): an additive cone, white-hot at its heart near the nozzle and cooling to blue at its
// edges and tip, with a flicker running down its length. The mesh is JetpackVisuals' cone: uv.x around it, uv.y from the
// nozzle (0) to the tip (1). _Intensity and _Core are set per flame: the halo round each flame is the same cone, wider, with
// no white core.
Shader "SS3D/Jetpack/Flame"
{
    Properties
    {
        _CoreColor ("Core", Color) = (1, 0.93, 0.72, 1)
        _EdgeColor ("Edge", Color) = (0.32, 0.75, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Core ("Core", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Content/Resources/Simple Toon/Shaders/StationEmission.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _CoreColor;
            half4 _EdgeColor;
            half _Intensity;
            half _Core;
            CBUFFER_END

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 normalWS:TEXCOORD1; float3 viewWS:TEXCOORD2; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            half4 Frag(Varyings input):SV_Target
            {
                float along = input.uv.y;
                // Seen side-on the middle of the cone is the thickest flame and the brightest; its rim fades out.
                float facing = abs(dot(normalize(input.normalWS), normalize(input.viewWS)));
                // The halo (no core) fades harder toward its rim and its mouth, so it reads as haze, not a shell.
                float soft = 1 - _Core;
                float body = pow(facing, 1.6 + soft * 2.4);
                float core = saturate(pow(facing, 4) * (1 - along * 1.6)) * _Core;
                // Bands of heat running from the nozzle to the tip.
                float flicker = 0.9 + 0.1 * sin(along * 14 - _Time.y * 40 + input.uv.x * 6.283);
                float fade = pow(saturate(1 - along), 1.4) * smoothstep(0, 0.03 + soft * 0.3, along);
                half3 color = lerp(_EdgeColor.rgb, _CoreColor.rgb, core);
                half intensity = _Intensity + min(_Intensity, 1.0h) * _Core * Station_EmissionBoost() * 1.6h;
                return half4(color * body * fade * flicker * intensity, 0);
            }
            ENDHLSL
        }
    }
}
