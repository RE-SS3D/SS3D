#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Core;
using SS3D.Systems.Vision;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Temporary authoring visibility while the map editor is open.
    /// <para>
    /// Scene lights / ambient cannot fullbright Simple Toon (ST only samples lights that
    /// actually reach the shader; dark rooms stay black). Instead we set
    /// <c>_SS3DAuthoringFullbright</c> on the toon path and suppress client vision FOV.
    /// </para>
    /// <para>
    /// The Real Lighting button beside the Atmos and Power views (<see cref="SetRealLighting"/>) turns the fullbright off while the
    /// editor stays open, so an author placing lights sees what they reach; vision stays suppressed. Client-only, kept
    /// for the session.
    /// </para>
    /// </summary>
    internal sealed class MapEditorLighting
    {
        private const string FullbrightGlobal = "_SS3DAuthoringFullbright";

        // The lighting the open editor applied, so the switch reaches it; null while the editor is closed.
        private static MapEditorLighting Active;

        private bool _applied;

        /// <summary>Whether the editor shows the station's real lights instead of its authoring fullbright.</summary>
        public static bool RealLighting { get; private set; }

        public static void SetRealLighting(bool on)
        {
            RealLighting = on;
            Active?.ApplyFullbright();
        }

        public void Apply()
        {
            if (_applied)
                return;

            Active = this;
            ApplyFullbright();

            if (SubSystems.TryGet(out VisionSubSystem vision))
                vision.SetSuppressed(true);

            _applied = true;
        }

        public void Restore()
        {
            if (!_applied)
                return;

            if (Active == this)
                Active = null;

            Shader.SetGlobalFloat(FullbrightGlobal, 0f);

            if (SubSystems.TryGet(out VisionSubSystem vision))
                vision.SetSuppressed(false);

            _applied = false;
        }

        private void ApplyFullbright() => Shader.SetGlobalFloat(FullbrightGlobal, RealLighting ? 0f : 1f);
    }
}
