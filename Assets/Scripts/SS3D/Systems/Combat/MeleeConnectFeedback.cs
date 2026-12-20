#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Client-local signal when a melee swing's connect frame (or a ranged shot) applied damage.
    /// Used by Main HUD for the crosshair's hit punch (whiffs stay silent).
    /// </summary>
    public static class MeleeConnectFeedback
    {
        public static event Action LocalConnectHitLanded;

        public static void NotifyLocalConnectHitLanded()
        {
            LocalConnectHitLanded?.Invoke();
        }
    }
}
