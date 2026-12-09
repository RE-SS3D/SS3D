using UnityEngine;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Bracket / label tint for the zone reticle. Exactly one mode applies per frame;
    /// compose priority is Recharging > Valid > Idle. The crosshair looks (<see cref="ZoneReticleLook"/>) take
    /// <see cref="Hostile"/> or <see cref="Aiming"/> instead: their recovery shows as tick gap and opacity, not colour.
    /// </summary>
    public enum ZoneReticleColorMode
    {
        Idle = 0,
        Valid = 1,
        Recharging = 2,
        /// <summary>Harm intent without a weapon that aims: the red crosshair.</summary>
        Hostile = 3,
        /// <summary>Harm intent with a weapon that aims: the light crosshair.</summary>
        Aiming = 4,
    }

    /// <summary>
    /// What the reticle looks like. Brackets are the zone treatment's corner frame (Help with a medical item). Harm is a
    /// small crosshair (centre dot, four ticks, no frame or line): red with nothing that aims in hand, light with a gun,
    /// where the gap between dot and ticks is the accuracy bloom.
    /// </summary>
    public enum ZoneReticleLook
    {
        Brackets = 0,
        Hostile = 1,
        Aim = 2,
    }

    /// <summary>
    /// Immutable per-frame snapshot for <see cref="ZoneTargetReticle.Apply"/>.
    /// Produced only by <see cref="ZoneReticleDriver.Tick"/>.
    /// </summary>
    public readonly struct ZoneReticleFrame
    {
        public readonly bool Visible;
        public readonly Vector2 CursorScreen;
        public readonly string ZoneLabel;
        public readonly ZoneReticleColorMode Color;
        public readonly float BracketReady01;
        /// <summary>Progress of the connect-hit punch, 0 = just landed, 1 = over; negative when none is playing.</summary>
        public readonly float HitT;
        public readonly Vector2 ShakeOffset;
        /// <summary>0 = tight aim, 1 = max bloom (ranged accuracy cone feedback).</summary>
        public readonly float Bloom01;
        public readonly ZoneReticleLook Look;

        public ZoneReticleFrame(
            bool visible,
            Vector2 cursorScreen,
            string zoneLabel,
            ZoneReticleColorMode color,
            float bracketReady01,
            float hitT,
            Vector2 shakeOffset,
            float bloom01 = 0f,
            ZoneReticleLook look = ZoneReticleLook.Brackets)
        {
            Look = look;
            Visible = visible;
            CursorScreen = cursorScreen;
            ZoneLabel = zoneLabel ?? string.Empty;
            Color = color;
            BracketReady01 = bracketReady01;
            HitT = hitT;
            ShakeOffset = shakeOffset;
            Bloom01 = Mathf.Clamp01(bloom01);
        }

        /// <summary>
        /// How hard the connect-hit punch is right now: 1 the moment a hit lands, easing out to 0 with no overshoot
        /// (the HUD keeps its motion short and bounce-free). 0 when no punch is playing.
        /// </summary>
        public float HitPunch01
        {
            get
            {
                if (HitT < 0f || HitT >= 1f)
                {
                    return 0f;
                }

                float remaining = 1f - HitT;
                return remaining * remaining;
            }
        }
    }
}
