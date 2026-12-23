// The gravity generator's core (design gravity.md §5): a black hole at the middle of the three pillars. A black event
// horizon; round it the scene behind bent as a point mass bends light, so what is straight behind it wraps into a ring
// and the middle shows the far side turned inside out; a thin photon ring at the horizon's edge; and an accretion disc
// in /tg/'s green, lying flat round the hole, its far side bent up over the top of the horizon and one side brighter
// where it turns toward you. Draw it on a quad (uv 0..1); it turns to face the camera. The bending fades to nothing at
// the quad's rim, so its edge never shows.
// The scene comes from URP's opaque texture, which every SS3D quality level keeps; see-through things behind the core
// are not in it. It draws before the rings, so they show over the lens; its second pass writes the horizon's depth, so
// a ring passing behind the hole goes out of sight.
Shader "SS3D/Gravity/GravityWell"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (0.45, 1, 0.55, 1)
        _Size ("Lens radius (m)", Float) = 1.1
        _Lens ("Formed (0 none, 1 full)", Range(0, 1)) = 1
        _Horizon ("Horizon radius at full (share of the lens)", Range(0.02, 0.4)) = 0.15
        _Einstein ("Einstein ring radius at full (share of the lens)", Range(0.02, 0.6)) = 0.34
        _Disc ("Disc outer edge (horizon radii)", Float) = 3.4
        _Spin ("Disc spin (radians a second)", Float) = 1.4
        _Core ("Glow brightness", Float) = 5
    }
    HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Size;
            float _Lens;
            float _Horizon;
            float _Einstein;
            float _Disc;
            float _Spin;
            float _Core;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 corner : TEXCOORD0;
            float4 centre : TEXCOORD1;
            // x: screen pixels per lens radius; y: how steeply the camera looks down on the disc (sine).
            float2 view : TEXCOORD2;
        };

        float2 ToPixels(float4 clip) { return clip.xy / clip.w * 0.5 * _ScreenParams.xy; }

        Varyings Vert(Attributes input)
        {
            float3 originWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
            float2 corner = input.uv * 2.0 - 1.0;
            float3 right = UNITY_MATRIX_V[0].xyz;
            float3 up = UNITY_MATRIX_V[1].xyz;
            float3 positionWS = originWS + (right * corner.x + up * corner.y) * _Size;

            float4 centreCS = TransformWorldToHClip(originWS);
            float3 toCamera = normalize(GetCameraPositionWS() - originWS);

            Varyings output;
            output.positionCS = TransformWorldToHClip(positionWS);
            output.corner = corner;
            output.centre = ComputeScreenPos(centreCS);
            output.view = float2(
                length(ToPixels(TransformWorldToHClip(originWS + right * _Size)) - ToPixels(centreCS)),
                max(abs(toCamera.y), 0.12));
            return output;
        }

        float HorizonRadius() { return max(_Horizon * saturate(_Lens), 1e-4); }
    ENDHLSL
    SubShader
    {
        // Before the rings (Transparent+1), so they draw over the bent scene.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Well"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            // Streaks for the disc: spiral arms that turn as one, so they read as gas winding in, and bands drifting
            // inward. Whole numbers of turns round, so there is no seam where the angle wraps.
            float Streaks(float angle, float radius, float spin)
            {
                float lr = log(radius);
                float a = sin(angle * 4.0 + lr * 7.0 - spin);
                float b = sin(angle * 9.0 - lr * 5.0 - spin * 1.7 + 1.3);
                float c = sin(radius * 5.0 + spin * 0.8 + 2.1);
                return saturate(0.6 + 0.25 * a + 0.15 * b + 0.15 * c);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.corner;
                float r = length(p);
                clip(1.0 - r);
                float t = _Time.y;
                float formed = saturate(_Lens);
                float horizon = HorizonRadius();
                // A slow heartbeat in the bending, so the space round it never sits still.
                float einstein = _Einstein * formed * (1.0 + 0.04 * sin(t * 1.3));

                // The bending, in screen pixels so it stays round on a wide screen: a point mass sends the ray at
                // angle r out to r - E^2 / r, so inside the Einstein ring the scene comes from the other side.
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 centreUV = input.centre.xy / input.centre.w;
                float2 d = (screenUV - centreUV) * _ScreenParams.xy;
                float rim = smoothstep(1.0, 0.45, r);
                float bend = einstein * einstein / max(r, horizon) * rim;
                float2 source = d - normalize(d + 1e-5) * bend * input.view.x;
                half3 scene = SampleSceneColor(centreUV + source / _ScreenParams.xy);
                // The bent light near the hole is the dimmest: a darker ring hugs the horizon.
                scene *= lerp(1.0, smoothstep(horizon * 0.9, einstein * 1.1, r), formed);

                // The horizon: nothing comes out.
                float hole = smoothstep(horizon * 1.04, horizon * 0.94, r);
                float spin = t * _Spin;

                // The disc lies flat round the hole; seen from above it is an ellipse, its near side low on the screen.
                float2 flat = float2(p.x, p.y / input.view.y);
                float discR = length(flat) / horizon;
                float inner = 2.0;
                float band = smoothstep(inner, inner * 1.12, discR) * smoothstep(_Disc, inner * 1.5, discR);
                float heat = pow(saturate(inner / max(discR, 1e-3)), 1.6);
                // It turns toward you on the left: that side brighter, the other dimmer.
                float beaming = 1.0 + 0.75 * (-flat.x / max(length(flat), 1e-4));
                float disc = band * Streaks(atan2(flat.y, flat.x), discR, spin) * heat * beaming;
                // The far half is behind the horizon; the near half crosses in front of it.
                disc *= lerp(1.0 - hole, 1.0, step(flat.y, 0.0));
                // Thinner as the camera looks along it.
                disc *= lerp(0.55, 1.0, input.view.y);

                // The disc's far side, bent up over the top of the horizon, and a fainter image wrapped under it. Seen
                // from above the far side is in plain view, so the bent image is mostly a side-on sight.
                float hr = r / horizon;
                float arcBand = smoothstep(1.1, 1.22, hr) * smoothstep(1.7, 1.3, hr);
                float above = smoothstep(-0.1, 0.8, p.y / max(r, 1e-4));
                float arc = arcBand * lerp(0.15, 1.0, above) * Streaks(atan2(p.y, p.x), hr, spin + 2.0)
                    * (1.0 + 0.5 * (-p.x / max(r, 1e-4))) * lerp(1.0, 0.35, input.view.y);

                // The photon ring: light that orbits once before it escapes, a hairline at the horizon's edge.
                float photon = exp(-pow((hr - 1.05) / 0.04, 2.0));

                half3 hot = lerp(_Color.rgb, half3(1.0, 1.0, 0.92), 0.55);
                half3 glow = (_Color.rgb * disc * 0.8 + lerp(_Color.rgb, hot, heat) * disc * 0.6
                    + lerp(_Color.rgb, hot, 0.4) * arc * 1.3) * _Core * formed
                    + hot * photon * _Core * 0.7 * formed;

                half3 colour = scene * (1.0 - hole) + glow;
                float alpha = max(smoothstep(1.0, 0.85, r), hole);
                return half4(colour, alpha);
            }
            ENDHLSL
        }
        Pass
        {
            // The horizon's depth, pushed back a hair so the well's own colour still passes over it.
            Name "Horizon"
            Tags { "LightMode"="UniversalForward" }
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Offset 1, 1
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                clip(HorizonRadius() - length(input.corner));
                return 0;
            }
            ENDHLSL
        }
    }
}
