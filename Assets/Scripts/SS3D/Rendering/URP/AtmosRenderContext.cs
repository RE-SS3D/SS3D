#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Per-tick atmospherics GPU snapshot and per-camera render requests consumed by
    /// <see cref="AtmosRendererFeature"/>.
    /// </summary>
    public static class AtmosRenderContext
    {
        /// <summary>0..1 heat haze over the local player's whole view, set by the screen effects.</summary>
        public static float PlayerHeatHaze { get; set; }

        public struct Request
        {
            // Metres ahead at the most: a camera near level looks at ground too far off to matter.
            private const float FarthestFocus = 18f;

            public Camera SourceCamera;

            /// <summary>Where the camera looks at the ground, for effects that live around the view.</summary>
            public readonly Vector3 GroundFocus()
            {
                Transform view = SourceCamera.transform;
                Vector3 forward = view.forward;
                return forward.y > -0.05f
                    ? view.position
                    : view.position + forward * Mathf.Min(view.position.y / -forward.y, FarthestFocus);
            }
        }

        public struct Snapshot
        {
            public Texture2D Pressure;
            public Texture2D Temperature;
            public Texture2D Composition;

            /// <summary>
            /// The hazes outside the composition, a byte each: water vapour in red in steps of 0.1 mol (2026-12_matter-model.md
            /// Decision 74), tobacco smoke in green in steps of 0.01 (smoking.md §6a). Null draws neither.
            /// </summary>
            public Texture2D Haze;
            public Texture2D Flow;
            public Texture2D FireIntensity;
            public Texture2D Mask;

            /// <summary>CPU copy of <see cref="Flow"/> (packed RG per texel) for world-space wind effects.</summary>
            public float[] FlowData;

            /// <summary>
            /// Scales packed flow so that what draws at full strength is the wind it always drew at; 0 reads as 1. The
            /// atlas packs up to the sim's top wind speed, for an owner predicting its push, and visuals saturate sooner.
            /// </summary>
            public float FlowVisualGain;

            /// <summary>CPU copy of <see cref="FireIntensity"/>, for the flames over burning gas.</summary>
            public float[] FireData;

            /// <summary>CPU copy of <see cref="Pressure"/> in kPa, for what the listener hears.</summary>
            public float[] PressureData;

            /// <summary>CPU copy of <see cref="Temperature"/> in kelvin, for the local player's heat feedback.</summary>
            public float[] TemperatureData;

            /// <summary>CPU copy of <see cref="Mask"/>, which says whether a pressure can be trusted.</summary>
            public byte[] MaskData;

            /// <summary>minX, minZ, width, height in world tile coordinates.</summary>
            public Vector4 AtlasBounds;
            public int MapId;
            public bool Valid;

            /// <summary>What the atlas holds that a fullscreen pass could draw; a pass with nothing in view is skipped. Null runs them all.</summary>
            public AtmosVisualActivity Activity;
            public float IgnitionTemperature;
            public Vector4[] GasScatter;
            public Vector4[] GasEmission;
            public Vector4[] GasMisc;
        }

        static Request? CurrentRequest;
        static Snapshot? CurrentSnapshot;
        static bool DebugSnapshotOverride;
        static bool RenderingSuppressed;

        /// <summary>
        /// When true, the atmos fullscreen passes and wind streaks are not drawn. The map editor
        /// sets this while it is open so the authoring view stays clean; simulation is unaffected.
        /// </summary>
        public static bool IsRenderingSuppressed => RenderingSuppressed;

        public static void SetRenderingSuppressed(bool suppressed)
        {
            RenderingSuppressed = suppressed;
        }

        static bool _fullAtlasRequested;

        /// <summary>
        /// When true, the host fills its snapshot for the whole station rather than its player's area of interest. The map
        /// editor's Room air sets it while it tints floors by pressure (map-editor-systems-views, Room air). It only widens
        /// what the CPU copy (<see cref="Snapshot.PressureData"/>) covers; <see cref="IsRenderingSuppressed"/> still hides
        /// the fog, glow and wind.
        /// </summary>
        public static bool FullAtlasRequested => _fullAtlasRequested;

        public static void SetFullAtlasRequested(bool requested)
        {
            _fullAtlasRequested = requested;
        }

        public static void SetRequest(Request request)
        {
            CurrentRequest = request.SourceCamera != null ? request : null;
        }

        public static void ClearRequest()
        {
            CurrentRequest = null;
        }

        public static bool TryGetRequest(out Request request)
        {
            if (CurrentRequest.HasValue && CurrentRequest.Value.SourceCamera != null)
            {
                request = CurrentRequest.Value;
                return true;
            }

            request = default;
            return false;
        }

        public static void SetSnapshot(Snapshot snapshot)
        {
            CurrentSnapshot = snapshot.Valid ? snapshot : null;
        }

        public static void ClearSnapshot()
        {
            CurrentSnapshot = null;
        }

        public static bool TryGetSnapshot(out Snapshot snapshot)
        {
            if (CurrentSnapshot.HasValue && CurrentSnapshot.Value.Valid)
            {
                snapshot = CurrentSnapshot.Value;
                return true;
            }

            snapshot = default;
            return false;
        }

        public static void SetDebugSnapshotOverride(bool enabled)
        {
            DebugSnapshotOverride = enabled;
        }

        public static bool IsDebugSnapshotOverrideEnabled()
        {
            return DebugSnapshotOverride;
        }
    }
}
