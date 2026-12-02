using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The loose limbs of a Downed body someone drags (the owner, 2026-11-30: keep it animated, but with loose limbs). Each
    /// hand and foot stays where it lies until its shoulder or hip pulls it, then trails after it along the floor, and the
    /// head rolls as it is swung sideways. Laid over the lying pose, which holds still meanwhile. <see cref="HumanoidDragHold"/>
    /// runs one for the body it holds.
    /// </summary>
    internal sealed class LooseLimbs
    {
        /// <summary>
        /// How far round from straight back along the body a trailing hand or foot may lie, degrees: out to its own side, and
        /// in across the body.
        /// </summary>
        private const float ArmOut = 110f;
        private const float ArmIn = 12f;
        private const float LegOut = 40f;
        private const float LegIn = 6f;
        /// <summary>How quickly a limb takes up where it trails, per second.</summary>
        private const float Settle = 16f;
        /// <summary>A limb this short on the floor (pointing up in the pose) trails as if this long, metres.</summary>
        private const float ShortestTrail = 0.15f;

        /// <summary>Degrees the head rolls per metre per second it is swung sideways, and the most.</summary>
        private const float HeadRollPerSpeed = 45f;
        private const float MaxHeadRoll = 35f;
        private static readonly SpringShape HeadSpring = new(1.8f, 0.45f, 0f);

        private readonly Vector3[] _ends = new Vector3[HumanoidLimbs.Count];
        private SecondOrderFloat _headRoll;
        private Vector3 _headAt;
        private bool _placed;

        /// <summary>Another body, or the same one picked up again: its limbs start where the pose has them.</summary>
        public void Reset() => _placed = false;

        /// <summary>
        /// Lays the trail over the pose the bones hold, each limb by its share in <paramref name="weights"/> (0 leaves it
        /// where the pose has it, as for the arm being held), and the head by <paramref name="headWeight"/>.
        /// </summary>
        public void Apply(HumanoidLimbs limbs, Transform hips, Transform head, float[] weights, float headWeight, float dt)
        {
            Vector3 along = Flat(head.position - hips.position);
            if (along.sqrMagnitude < 0.0001f || dt <= 0f)
            {
                return;
            }

            along.Normalize();
            Vector3 back = -along;
            Vector3 across = Vector3.Cross(Vector3.up, along);
            float settle = 1f - Mathf.Exp(-Settle * dt);
            for (int i = 0; i < HumanoidLimbs.Count; i++)
            {
                Transform upper = limbs.Upper(i);
                Transform lower = limbs.Lower(i);
                Transform end = limbs.End(i);
                Vector3 joint = upper.position;
                Vector3 posed = end.position;
                float length = Mathf.Max(ShortestTrail, Flat(posed - joint).magnitude);
                // A first frame, or a jump (a teleport): start from the pose.
                if (!_placed || Flat(_ends[i] - joint).magnitude > 2f)
                {
                    _ends[i] = posed;
                }

                // Where it lay, drawn after the joint at the limb's own length, and kept to the sides a limb can lie on.
                Vector3 from = Flat(_ends[i] - joint);
                Vector3 way = from.sqrMagnitude > 0.0001f ? from.normalized : back;
                float side = Vector3.Dot(joint - hips.position, across) < 0f ? -1f : 1f;
                float outward = Mathf.Sign(Vector3.SignedAngle(back, across * side, Vector3.up));
                bool leg = HumanoidLimbs.IsLeg(i);
                float angle = Vector3.SignedAngle(back, way, Vector3.up) * outward;
                angle = Mathf.Clamp(angle, -(leg ? LegIn : ArmIn), leg ? LegOut : ArmOut);
                way = Quaternion.AngleAxis(angle * outward, Vector3.up) * back;
                Vector3 trailing = joint + (way * length);
                trailing.y = posed.y;
                _ends[i] = Vector3.Lerp(_ends[i], trailing, settle);
                _ends[i].y = posed.y;

                if (weights[i] > 0f)
                {
                    HumanoidReachIk.TwoBone(upper, lower, end, Vector3.Lerp(posed, _ends[i], weights[i]), lower.position - joint);
                }
            }

            Vector3 at = head.position;
            float swung = _placed ? Vector3.Dot(at - _headAt, across) / dt : 0f;
            _headAt = at;
            if (!_placed)
            {
                _headRoll.Reset(0f);
                _placed = true;
            }

            float roll = _headRoll.Update(Mathf.Clamp(swung * HeadRollPerSpeed, -MaxHeadRoll, MaxHeadRoll), dt, HeadSpring);
            head.rotation = Quaternion.AngleAxis(roll * headWeight, along) * head.rotation;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
