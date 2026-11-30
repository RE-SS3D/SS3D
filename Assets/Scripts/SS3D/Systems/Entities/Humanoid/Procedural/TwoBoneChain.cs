using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A hinge limb: upper bone, lower bone, end bone (thigh, lower leg, foot; or upper arm, forearm, hand).
    /// The hinge axis is fixed in the upper bone's frame, so the joint always bends in its own plane and the
    /// knee or elbow never folds sideways, whatever twist the source pose had.
    /// </summary>
    public sealed class TwoBoneChain
    {
        private const float MinReachFraction = 0.02f;
        private const float MaxReachFraction = 0.9995f;

        public TwoBoneChain(Transform upper, Transform lower, Transform end, Vector3 bendDirectionWorld)
        {
            Upper = upper;
            Lower = lower;
            End = end;
            UpperLength = Vector3.Distance(upper.position, lower.position);
            LowerLength = Vector3.Distance(lower.position, end.position);

            Vector3 limbDirection = (end.position - upper.position).normalized;
            Vector3 hinge = Vector3.Cross(bendDirectionWorld, limbDirection);
            if (hinge.sqrMagnitude < 1e-6f)
            {
                hinge = Vector3.Cross(Vector3.up, limbDirection);
            }

            UpperHingeLocal = Quaternion.Inverse(upper.rotation) * hinge.normalized;
        }

        public Transform Upper { get; }
        public Transform Lower { get; }
        public Transform End { get; }
        public float UpperLength { get; private set; }
        public float LowerLength { get; private set; }
        public float Length => UpperLength + LowerLength;

        /// <summary>The bones grew or shrank by <paramref name="factor"/>: a character's height scales its armature.</summary>
        public void Rescale(float factor)
        {
            UpperLength *= factor;
            LowerLength *= factor;
        }

        /// <summary>Hinge axis in the upper bone's local frame. A positive turn about it flexes the joint.</summary>
        public Vector3 UpperHingeLocal { get; }

        /// <summary>Hinge axis in world space for the current pose.</summary>
        public Vector3 HingeWorld => Upper.rotation * UpperHingeLocal;

        /// <summary>
        /// Rotates <see cref="Upper"/> and <see cref="Lower"/> so <see cref="End"/> reaches <paramref name="target"/>,
        /// with the middle joint offset toward <paramref name="poleDirection"/>. A target out of reach is clamped
        /// along the line from the root joint, so the limb points at it fully extended. Leaves the end bone's
        /// own rotation to the caller.
        /// </summary>
        public void Solve(Vector3 target, Vector3 poleDirection)
        {
            Vector3 root = Upper.position;
            Vector3 toTarget = target - root;
            float distance = toTarget.magnitude;
            Vector3 direction = distance > 1e-5f ? toTarget / distance : (End.position - root).normalized;

            float minReach = Mathf.Max(Mathf.Abs(UpperLength - LowerLength), Length * MinReachFraction);
            distance = Mathf.Clamp(distance, minReach, Length * MaxReachFraction);
            Vector3 clampedTarget = root + (direction * distance);

            Vector3 bendDirection = PerpendicularComponent(poleDirection, direction);
            if (bendDirection.sqrMagnitude < 1e-6f)
            {
                // Pole along the limb: keep the joint where it bends now.
                bendDirection = PerpendicularComponent(Lower.position - root, direction);
                if (bendDirection.sqrMagnitude < 1e-6f)
                {
                    bendDirection = PerpendicularComponent(Vector3.Cross(HingeWorld, direction), direction);
                }
            }

            bendDirection.Normalize();

            float cosRoot = ((UpperLength * UpperLength) + (distance * distance) - (LowerLength * LowerLength))
                / (2f * UpperLength * distance);
            cosRoot = Mathf.Clamp(cosRoot, -1f, 1f);
            float sinRoot = Mathf.Sqrt(1f - (cosRoot * cosRoot));
            Vector3 jointDirection = (direction * cosRoot) + (bendDirection * sinRoot);
            Vector3 desiredHinge = Vector3.Cross(bendDirection, direction);

            // Upper bone: map its current (bone direction, hinge) frame onto the desired one.
            Vector3 currentUpperDirection = (Lower.position - root).normalized;
            Vector3 currentHinge = HingeWorld;
            Quaternion from = Quaternion.LookRotation(currentUpperDirection, currentHinge);
            Quaternion to = Quaternion.LookRotation(jointDirection, desiredHinge);
            Upper.rotation = to * Quaternion.Inverse(from) * Upper.rotation;

            // Lower bone: swing it onto the target; with the hinge aligned this turns about the hinge.
            Vector3 currentLowerDirection = End.position - Lower.position;
            Vector3 desiredLowerDirection = clampedTarget - Lower.position;
            Lower.rotation = Quaternion.FromToRotation(currentLowerDirection, desiredLowerDirection) * Lower.rotation;
        }

        /// <summary>Turns the lower bone about the hinge by <paramref name="degrees"/> (positive flexes).</summary>
        public void Flex(float degrees)
        {
            Lower.rotation = Quaternion.AngleAxis(degrees, HingeWorld) * Lower.rotation;
        }

        private static Vector3 PerpendicularComponent(Vector3 vector, Vector3 unitAxis)
        {
            return vector - (unitAxis * Vector3.Dot(vector, unitAxis));
        }
    }
}
