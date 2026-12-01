using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>A hand's finger direction and palm normal, local to the hand bone (see <see cref="ProceduralRig"/>).</summary>
    public readonly struct HandAxes
    {
        public HandAxes(Vector3 finger, Vector3 palm, Vector3 thumbSide = default)
        {
            Finger = finger;
            Palm = palm;
            ThumbSide = thumbSide;
        }

        public Vector3 Finger { get; }
        public Vector3 Palm { get; }
        /// <summary>Across the knuckles toward the thumb (ring to index), local to the hand bone.</summary>
        public Vector3 ThumbSide { get; }

        public bool IsValid => Finger.sqrMagnitude > 0.5f && Palm.sqrMagnitude > 0.5f;

        /// <summary>
        /// The rotation that turns <paramref name="hand"/> so its fingers point along <paramref name="finger"/> and its
        /// palm faces as near <paramref name="palm"/> as that allows (world directions).
        /// </summary>
        public Quaternion TurnToward(Transform hand, Vector3 finger, Vector3 palm)
        {
            Vector3 currentFinger = hand.rotation * Finger;
            Vector3 currentPalm = hand.rotation * Palm;
            Vector3 palmTarget = Vector3.ProjectOnPlane(palm, finger);
            if (palmTarget.sqrMagnitude < 1e-6f || Vector3.Cross(currentFinger, currentPalm).sqrMagnitude < 1e-6f)
            {
                return Quaternion.FromToRotation(currentFinger, finger);
            }

            return Quaternion.LookRotation(finger, palmTarget) * Quaternion.Inverse(Quaternion.LookRotation(currentFinger, currentPalm));
        }
    }
}
