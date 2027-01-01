using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Turns a hand and what it holds so the item's tip points at a spot: a medipen's needle at the body it goes into.</summary>
    internal static class HeldTip
    {
        /// <summary>The furthest the wrist turns for it, degrees; the item turns in the fist for the rest.</summary>
        internal const float MostWrist = 30f;

        /// <summary>With the spot nearer to the fist than this there is no way to point, metres.</summary>
        private const float Nearest = 0.03f;

        /// <summary>
        /// Points <paramref name="tip"/> (in the item's space) at <paramref name="target"/> by <paramref name="weight"/> of the way,
        /// the fist (<paramref name="hold"/>, on the hand) staying where it is.
        /// </summary>
        internal static void Point(TwoBoneChain arm, Transform hold, Transform item, Vector3 tip, Vector3 target, float weight)
        {
            if (weight <= 0f || !TryTurn(hold, item, tip, target, out Quaternion turn))
            {
                return;
            }

            Vector3 fist = hold.position;
            Quaternion wrist = Quaternion.RotateTowards(Quaternion.identity, turn, MostWrist);
            Quaternion hand = Quaternion.Slerp(Quaternion.identity, wrist, weight) * arm.End.rotation;
            arm.End.rotation = hand;
            arm.Shift(arm.End.position + fist - hold.position);
            arm.End.rotation = hand;
            if (TryTurn(hold, item, tip, target, out Quaternion rest))
            {
                Quaternion inFist = Quaternion.Slerp(Quaternion.identity, rest, weight);
                item.SetPositionAndRotation(hold.position + (inFist * (item.position - hold.position)), inFist * item.rotation);
            }
        }

        private static bool TryTurn(Transform hold, Transform item, Vector3 tip, Vector3 target, out Quaternion turn)
        {
            Vector3 from = item.TransformPoint(tip) - hold.position;
            Vector3 to = target - hold.position;
            bool can = from.sqrMagnitude > 1e-6f && to.magnitude > Nearest;
            turn = can ? Quaternion.FromToRotation(from, to) : Quaternion.identity;
            return can;
        }
    }
}
