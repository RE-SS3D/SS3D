using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The Animator body's Upper Body layer: a throw or a reach holds it up (Peaceful keeps it at zero), a floor bend or a held loop
    /// holds it down, and after a one-shot it fades over the reach fade (a throw hands back as gently as a reach); otherwise it follows
    /// the stance. The game's body (<see cref="AnimationOrchestrator"/>) and the animation viewer's twin both run this one.
    /// </summary>
    internal static class UpperBodyLayerWeight
    {
        /// <summary>The fade rate around a throw: fast enough that the wind-up shows from its first frames.</summary>
        private const float OneshotRate = 12f;

        /// <summary>
        /// The fade-out after an interaction reach or a throw in Peaceful: the hold pose and the locomotion arms differ, so a fast
        /// drop reads as a snap at the end of the motion.
        /// </summary>
        private const float FadeOutRate = 1f / InteractionAnimation.LayerFadeOutSeconds;

        /// <summary>The layer's weight <paramref name="dt"/> after <paramref name="weight"/>.</summary>
        /// <param name="upUntil">When the last throw or reach lets go of the layer.</param>
        /// <param name="fullBodyUntil">When the last whole-body one-shot ends.</param>
        /// <param name="oneshots">One-shots count (a ragdolled body plays none).</param>
        /// <param name="fullBody">A whole-body one-shot plays now.</param>
        /// <param name="stanceWeight">What the stance wants.</param>
        /// <param name="stanceRate">How fast the stance's weight comes and goes.</param>
        internal static float Step(float weight, float now, float upUntil, float fullBodyUntil, bool oneshots, bool fullBody, float stanceWeight,
            float stanceRate, float dt)
        {
            fullBody &= oneshots;
            bool up = oneshots && !fullBody && now < upUntil;
            bool fading = !up && !fullBody && now < Mathf.Max(upUntil, fullBodyUntil) + (1f / FadeOutRate);
            float rate = up || fullBody ? OneshotRate : fading ? FadeOutRate : stanceRate;
            return Mathf.MoveTowards(weight, fullBody ? 0f : up ? 1f : stanceWeight, dt * rate);
        }
    }
}
