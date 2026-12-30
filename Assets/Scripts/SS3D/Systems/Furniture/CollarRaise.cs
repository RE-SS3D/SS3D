using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// How far up the collar round a canister's foot is (<see cref="CanisterPortFastener"/>): placed at once for a peer that
    /// first sees the canister, moved from where it is when the canister is fastened or let go after that.
    /// </summary>
    public sealed class CollarRaise
    {
        private float _from;

        /// <summary>Whether it is up, or on its way there.</summary>
        public bool Up { get; private set; }

        /// <summary>From 0, hidden in the plate, to 1.</summary>
        public float Height { get; private set; }

        public void Place(bool up)
        {
            Up = up;
            Height = up ? 1f : 0f;
            _from = Height;
        }

        /// <summary>Starts it the other way from where it is; false when it already goes that way, as when a spawn value is told again.</summary>
        public bool TryTurn(bool up)
        {
            if (up == Up)
                return false;

            Up = up;
            _from = Height;
            return true;
        }

        /// <summary>Its height at <paramref name="share"/> (0 to 1) of the move <see cref="TryTurn"/> started.</summary>
        public float Advance(float share) => Height = Mathf.Lerp(_from, Up ? 1f : 0f, Mathf.SmoothStep(0f, 1f, share));
    }
}
