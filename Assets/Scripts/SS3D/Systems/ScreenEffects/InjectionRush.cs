using UnityEngine;

namespace SS3D.Systems.ScreenEffects
{
    /// <summary>How hard the rush of an injected medipen shows over its time (chemistry §9): a jolt, then a softer second beat. No flicker.</summary>
    public static class InjectionRush
    {
        public const float Seconds = 1.5f;

        /// <summary>When the second beat comes, and how hard against the first.</summary>
        private const float SecondBeat = 0.5f;
        private const float SecondShare = 0.75f;

        private const float RiseSeconds = 0.06f;
        private const float FadeSeconds = Seconds - SecondBeat;

        /// <summary>0 to 1, <paramref name="elapsed"/> seconds after the needle.</summary>
        public static float Strength(float elapsed) => Mathf.Max(Beat(elapsed), SecondShare * Beat(elapsed - SecondBeat));

        private static float Beat(float elapsed) => elapsed <= 0f || elapsed >= FadeSeconds
            ? 0f
            : Mathf.Clamp01(elapsed / RiseSeconds) * (1f - Mathf.SmoothStep(0f, 1f, (elapsed - RiseSeconds) / (FadeSeconds - RiseSeconds)));
    }
}
