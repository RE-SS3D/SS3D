namespace SS3D.Systems.Inputs
{
    /// <summary>What <see cref="DoubleTapDetector.Press"/> makes of a press.</summary>
    public enum TapKind
    {
        /// <summary>Nothing can follow it: do what the key always did, now.</summary>
        Single,

        /// <summary>The first of a possible double tap, kept back: do nothing yet. It becomes <see cref="Single"/> through <see cref="DoubleTapDetector.TakeExpired"/> when no second press comes in time.</summary>
        Held,

        /// <summary>The second press of a double tap, within the window of the held one: both are used up, and the first never acts.</summary>
        Double,
    }

    /// <summary>
    /// Tells a quick second press of a key from the first. Pure state with the clock passed in, so the timing is testable; the
    /// owner of the key feeds it each press (<c>HumanoidCombatController</c> for Swap Hands, X). A key whose single press
    /// would act at once (X swaps hands) cannot also tell a double tap without acting twice, so the first press is held back for the window
    /// while a double tap is possible, and acts only if no second press comes (<see cref="TakeExpired"/>).
    /// </summary>
    public struct DoubleTapDetector
    {
        /// <summary>
        /// The longest gap between two presses that still counts as a double tap. A hand double-taps in 0.1 to 0.25 seconds; much
        /// longer and two deliberate toggles of the same key would read as one tap.
        /// </summary>
        public const float WindowSeconds = 0.3f;

        private bool _hasTap;
        private float _lastTapAt;

        /// <summary>A first press is being held back, waiting for a second.</summary>
        public readonly bool IsHeld => _hasTap;

        /// <summary>
        /// A press at <paramref name="now"/> (seconds). True when it is the second of a double tap, within
        /// <see cref="WindowSeconds"/> of the one before; the pair is then used up, so a third press starts a new one.
        /// </summary>
        public bool Tap(float now) => Press(now, true) == TapKind.Double;

        /// <summary>
        /// A press at <paramref name="now"/>. <see cref="TapKind.Double"/> when it follows a held press within
        /// <see cref="WindowSeconds"/>. Otherwise <see cref="TapKind.Held"/> when <paramref name="canDouble"/> (a second press would
        /// mean something), else <see cref="TapKind.Single"/>. Call <see cref="TakeExpired"/> first: a held press that ran out its
        /// window must act as the single press it was before this one is read.
        /// </summary>
        public TapKind Press(float now, bool canDouble)
        {
            if (_hasTap && now - _lastTapAt <= WindowSeconds)
            {
                _hasTap = false;
                return TapKind.Double;
            }

            _hasTap = canDouble;
            _lastTapAt = now;
            return canDouble ? TapKind.Held : TapKind.Single;
        }

        /// <summary>True once, when a held press has waited out the whole window: it was a single press, to act on now.</summary>
        public bool TakeExpired(float now)
        {
            if (_hasTap && now - _lastTapAt > WindowSeconds)
            {
                _hasTap = false;
                return true;
            }

            return false;
        }

        /// <summary>Forgets a held press without acting on it.</summary>
        public void Clear() => _hasTap = false;
    }
}
