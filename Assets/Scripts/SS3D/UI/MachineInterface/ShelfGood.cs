using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// One of the goods on show in a vending machine (<see cref="VendorShelves"/>). When the machine is hit it is thrown about on
    /// its shelf: it tips over its own edges and hops, against the machine's lean and out of step with its neighbours. One that
    /// hangs swings from its top instead.
    /// </summary>
    internal sealed class ShelfGood
    {
        /// <summary>The latest any of them starts to move, as a share of the whole rattle.</summary>
        private const float LatestStart = 0.12f;

        /// <summary>How much slower and faster than the rest some of them rock, and the least any of them moves against the most.</summary>
        private const float PaceSpread = 0.3f;

        private const float LeastShare = 0.6f;

        private readonly Vector3 _spot;
        private readonly Vector3 _restAt;
        private readonly Quaternion _restTurn;
        private readonly float _halfWidth;
        private readonly bool _hangs;
        private readonly float _own;
        private readonly float _start;

        /// <summary>
        /// <paramref name="copy"/> as it stands on its shelf, the middle of its underside at <paramref name="spot"/>, or as it hangs,
        /// the middle of its top there.
        /// </summary>
        public ShelfGood(GameObject copy, Vector3 spot, float halfWidth, bool hangs, int number)
        {
            Copy = copy;
            _spot = spot;
            _halfWidth = hangs ? 0f : halfWidth;
            _hangs = hangs;
            copy.transform.GetLocalPositionAndRotation(out _restAt, out _restTurn);

            // Spread evenly whatever their number, and the same at every peer.
            _own = Mathf.Repeat(number * 0.618f, 1f);
            _start = Mathf.Repeat(number * 0.382f, 1f) * LatestStart;
        }

        public GameObject Copy { get; }

        /// <summary>
        /// Puts it where it is <paramref name="t"/> (0 to 1) into the rattle from <paramref name="blow"/> (-1 to 1). The hardest
        /// blow tips it <paramref name="lean"/> degrees and lifts it <paramref name="hop"/> metres.
        /// </summary>
        public void Pose(float t, float blow, float rocks, float lean, float hop)
        {
            float pace = rocks * Mathf.Lerp(1f - PaceSpread, 1f + PaceSpread, _own);
            (float leaned, float hopped) = HitWobble.At(Mathf.InverseLerp(_start, 1f, t), pace);
            float share = Mathf.Lerp(LeastShare, 1f, _own) * blow;
            float angle = leaned * share * lean;
            Quaternion turn = Quaternion.AngleAxis(angle, Vector3.forward);

            // On the edge it tips over, so it never sinks into its shelf.
            Vector3 edge = _spot + new Vector3(-Mathf.Sign(angle) * _halfWidth, 0f, 0f);
            Vector3 up = _hangs ? Vector3.zero : Vector3.up * (hopped * Mathf.Abs(share) * hop);
            Copy.transform.SetLocalPositionAndRotation(edge + (turn * (_restAt - edge)) + up, turn * _restTurn);
        }
    }
}
