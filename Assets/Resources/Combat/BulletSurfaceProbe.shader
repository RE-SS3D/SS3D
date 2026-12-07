// For BulletHoleSurface: draws what a bullet reached into one pixel looked along its path, giving the face's normal (rgb) and how
// far along the path it is (a). Meshes only: what is drawn on screen, which a collider need not match.
Shader "Hidden/SS3D/Combat/BulletSurfaceProbe"
{
    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _ProbeFrom;
            float4 _ProbeWay;

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                // The face's own normal, turned toward where the bullet came from.
                float3 normal = normalize(cross(ddy(input.positionWS), ddx(input.positionWS)));
                normal = dot(normal, _ProbeWay.xyz) > 0.0 ? -normal : normal;
                return float4(normal, dot(input.positionWS - _ProbeFrom.xyz, _ProbeWay.xyz));
            }
            ENDHLSL
        }
    }
}
