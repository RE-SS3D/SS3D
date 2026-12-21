#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// What the meson and T-ray passes read each frame (<c>fov.md</c> §6a, §6b). Written only by the vision system on the
    /// client, from what the local body wears and carries; the rendering assembly can't reference it directly.
    /// Both are off unless the field of view itself is on (<see cref="VisionRenderContext.Enabled"/>).
    /// </summary>
    public static class VisionAidsRenderContext
    {
        /// <summary>Walls and floors around the eye, drawn as the meson scanner picture.</summary>
        public static readonly VisionDrawList Meson = new();

        /// <summary>Cable, pipes and disposal under the floor near the eye, drawn faint over it.</summary>
        public static readonly VisionDrawList TRay = new();

        /// <summary>True while the local body wears meson goggles.</summary>
        public static bool MesonActive { get; private set; }

        /// <summary>True while the local body carries a switched-on T-ray scanner.</summary>
        public static bool TRayActive { get; private set; }

        /// <summary>Centre of the meson picture (the eye, at deck height) and its reach in metres, for the edge fade.</summary>
        public static Vector4 MesonCenterAndReach { get; private set; }

        /// <summary>Centre of the T-ray picture (the eye, at deck height) and its reach in metres, for the edge fade.</summary>
        public static Vector4 TRayCenterAndReach { get; private set; }

        public static void PublishMeson(bool active, Vector3 center, float reach)
        {
            MesonActive = active;
            MesonCenterAndReach = new Vector4(center.x, center.y, center.z, reach);
        }

        public static void PublishTRay(bool active, Vector3 center, float reach)
        {
            TRayActive = active;
            TRayCenterAndReach = new Vector4(center.x, center.y, center.z, reach);
        }
    }
}
