using System;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Server: the one hand action waiting for the hand to make contact (animation pass revised Decision 15). It runs at its
    /// time if the same hand is still selected and usable, the body can act and its own check still passes; a knockdown, stun
    /// or hand swap before then cancels it, as for a throw (combat §2).
    /// </summary>
    internal sealed class PendingHandAction
    {
        private float _at = -1f;
        private Hand _hand;
        private Func<bool> _stillValid;
        private Action _run;
        private Action _cancelled;

        public bool IsPending => _at >= 0f;

        /// <summary>A later action may land this one at once and take its place (moving items about the body).</summary>
        public bool Replaceable { get; private set; }

        public void Hold(float at, Hand hand, Func<bool> stillValid, Action run, bool replaceable = false,
            Action cancelled = null)
        {
            _cancelled = cancelled;
            Replaceable = replaceable;
            _at = at;
            _hand = hand;
            _stillValid = stillValid;
            _run = run;
        }

        public void Clear() => Hold(-1f, null, null, null);

        /// <summary>Ends a waiting action now, whatever its time: false when something interrupted it.</summary>
        public bool CompleteNow(Func<bool> bodyCanAct, Func<Hand> selected) => Tick(float.PositiveInfinity, bodyCanAct, selected);

        /// <summary>
        /// At or after its time, ends the action: runs it, or returns false when something interrupted it. Does nothing
        /// before then. <paramref name="bodyCanAct"/> and <paramref name="selected"/> are read when it is due.
        /// </summary>
        public bool Tick(float now, Func<bool> bodyCanAct, Func<Hand> selected)
        {
            if (!IsPending || now < _at)
            {
                return true;
            }

            Hand hand = _hand;
            Func<bool> stillValid = _stillValid;
            Action run = _run;
            Action cancelled = _cancelled;
            Clear();
            bool sameHand = hand == null || (selected() == hand && hand.CanUseHand);
            if (!bodyCanAct() || !sameHand || (stillValid != null && !stillValid()))
            {
                cancelled?.Invoke();
                return false;
            }

            run?.Invoke();
            return true;
        }
    }
}
