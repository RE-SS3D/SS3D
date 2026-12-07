// The glow of a hot bullet hole (BulletHoleGlow). Drawn as a box round the hit that paints whatever surface is inside it,
// found from the depth texture (every SS3D quality level keeps it): a wall's visible face sits behind its collider, so a flat
// card at the hit would float or be buried, as the hole's own decal would.
Shader "SS3D/Combat/BulletHoleGlow"
{
    Properties
    {
        _MainTex ("Hole mask (alpha)", 2D) = "white" {}
        _Color ("Hot colour", Color) = (1, 0.42, 0.06, 1)
        _Heat ("Heat", Range(0, 1)) = 1
    }
    SubShader
    {
        // After the decals, which are drawn with the opaques.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            // The back of the box, whatever is in front: the surface test below does the hiding.
            ZTest Always
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Heat;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
                float depth = SampleSceneDepth(screen);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 positionWS = ComputeWorldSpacePosition(screen, depth, UNITY_MATRIX_I_VP);
                float3 local = TransformWorldToObject(positionWS);
                clip(0.5 - abs(local));
                // Only the face that was hit, not a floor or a side that runs into the box.
                float3 face = normalize(cross(ddy(positionWS), ddx(positionWS)));
                float3 into = normalize(mul((float3x3)GetObjectToWorldMatrix(), float3(0, 0, 1)));
                clip(abs(dot(face, into)) - 0.5);

                float mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, local.xy + 0.5).a;
                // 1 in the middle of the hole, 0 at the box's edge.
                float middle = saturate(1.0 - length(local.xy) * 2.0);
                // The rim goes cold first and the middle last.
                float heat = saturate(_Heat * (0.55 + middle * 1.1));

                float3 dull = _Color.rgb * float3(0.45, 0.12, 0.05);
                float3 yellow = lerp(_Color.rgb, float3(1.0, 0.82, 0.3), 0.75);
                float3 colour = heat < 0.65 ? lerp(dull, _Color.rgb, heat / 0.65) : lerp(_Color.rgb, yellow, (heat - 0.65) / 0.35);
                // A little brighter than the colour while hottest, which glows where bloom is on.
                colour *= 1.0 + heat * heat * 0.3;

                float hole = mask * smoothstep(0.0, 0.35, heat);
                // A little spill onto the surface round it.
                float halo = middle * middle * _Heat * _Heat * 0.45;
                return half4(colour, saturate(hole + halo) * _Color.a);
            }
            ENDHLSL
        }
    }
}
