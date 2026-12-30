using SS3D.Interactions;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Tells a stale click from a real disagreement among one body's refused interactions. The client offers from a copy of
    /// the world a round trip old, so a lone refusal is expected: the target moved, or the first of two clicks used it up.
    /// Tapping fast on something that toggles (a break-action gun, a vessel at a sink) gets every other click refused, a
    /// different action each time. The same action refused on the same target with no other refusal in between is neither.
    /// Pure, so EditMode tests can feed it times.
    /// </summary>
    internal sealed class RefusalStreaks
    {
        /// <summary>The refusal in a row that earns the warning. On the 2026-12-22 to 30 server log this turns 139 warnings into 5.</summary>
        public const int WarnAt = 3;

        /// <summary>A longer pause than this between two refusals starts a new streak.</summary>
        public const float MaxGapSeconds = 10f;

        private int _target;
        private InteractionId _interaction;
        private int _refusals;
        private float _lastAt;

        /// <summary>Counts a refusal at <paramref name="now"/>. True for the one that makes its streak worth a warning, once per streak.</summary>
        public bool Add(int target, InteractionId interaction, float now)
        {
            bool continues = _refusals > 0 && target == _target && interaction == _interaction && now - _lastAt <= MaxGapSeconds;
            _refusals = continues ? _refusals + 1 : 1;
            _target = target;
            _interaction = interaction;
            _lastAt = now;
            return _refusals == WarnAt;
        }
    }
}
