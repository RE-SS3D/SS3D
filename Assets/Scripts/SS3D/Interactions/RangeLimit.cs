using System;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// Defines a range limit check for interactions
    /// </summary>
    [Serializable]
    public struct RangeLimit
    {
        public float Horizontal;
        public float Vertical;

        public RangeLimit(float horizontal, float vertical)
        {
            Horizontal = horizontal;
            Vertical = vertical;
        }

        /// <summary>
        /// Checks if an interaction is within range
        /// </summary>
        /// <param name="origin">The origin of the interaction</param>
        /// <param name="target">The target object that creates the interaction</param>
        /// <returns></returns>
        public bool IsInRange(Vector3 origin, Vector3 target)
        {
            bool isInVerticalRange = Mathf.Abs(target.y - origin.y) < Vertical;
            Vector2 vector2 = (new Vector2(target.x, target.z) - new Vector2(origin.x, origin.z));
            bool isInHorizontalRange = vector2.sqrMagnitude < Horizontal * Horizontal;

            return isInVerticalRange && isInHorizontalRange;
        }

        /// <summary>
        /// Whether <paramref name="inRange"/> holds from <paramref name="origin"/>, or failing that from it plus the lead of
        /// <paramref name="leading"/> (<see cref="Interfaces.IInteractionReachLead"/>, asked only then): the server's copy of a
        /// moving client trails where the client was when it asked.
        /// </summary>
        public static bool InReach(Vector3 origin, Interfaces.IInteractionReachLead leading, Func<Vector3, bool> inRange)
        {
            if (inRange(origin))
            {
                return true;
            }

            Vector3 lead = leading != null ? leading.ReachLead : Vector3.zero;
            return lead != Vector3.zero && inRange(origin + lead);
        }

        /// <summary>
        /// The same limit with the horizontal reach scaled (the vertical one stays), for verbs that reach less far than
        /// the hand does, such as picking something up.
        /// </summary>
        public RangeLimit WithHorizontalScale(float scale)
        {
            return new RangeLimit(Horizontal * scale, Vertical);
        }

        public static readonly RangeLimit Max = new() {Horizontal = float.MaxValue, Vertical = float.MaxValue};
    }
}