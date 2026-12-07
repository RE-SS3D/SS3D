using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A two-bone solve for an arm, used by the Item holds mode to move a held item with its hand: the hand goes where the
    /// item was taken to, and the shoulder, the elbow and the wrist turn to reach it. It does not run in the game (the arm
    /// is posed from the hold guide's rotations there); it finds the rotations the guide then keeps. It solves an arm given as
    /// numbers (<see cref="ViewerArmChain"/>), so an edit can start from the arm a stored hold lays, not the bones on screen.
    /// </summary>
    internal static class ViewerArmIk
    {
        /// <summary>As <see cref="Solve(in ViewerArmChain, Vector3, Quaternion, out Quaternion, out Quaternion, out Quaternion)"/>, for the arm as its bones are now.</summary>
        internal static bool Solve(Transform upper, Transform fore, Transform hand, Vector3 handPosition, Quaternion handRotation,
            out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld)
        {
            return Solve(ViewerArmChain.Of(upper, fore, hand), handPosition, handRotation, out upperWorld, out foreWorld, out handWorld);
        }

        /// <summary>
        /// The upper arm's, the forearm's and the hand's world rotations that put the hand bone at <paramref name="handPosition"/>
        /// and <paramref name="handRotation"/>, the elbow bending the way it bends in <paramref name="arm"/>. A target out of reach
        /// puts the hand as near as the arm gets, on the line to it. False when the arm has no length to solve.
        /// </summary>
        internal static bool Solve(in ViewerArmChain arm, Vector3 handPosition, Quaternion handRotation,
            out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld)
        {
            Quaternion upperNow = arm.UpperWorld;
            Quaternion foreNow = arm.ForeWorld;
            upperWorld = upperNow;
            foreWorld = foreNow;
            handWorld = handRotation;

            Vector3 shoulder = arm.Shoulder;
            Vector3 elbow = arm.Elbow;
            Vector3 wrist = arm.Wrist;
            float upperLength = (elbow - shoulder).magnitude;
            float foreLength = (wrist - elbow).magnitude;
            Vector3 toTarget = handPosition - shoulder;
            if (upperLength < 1e-4f || foreLength < 1e-4f || toTarget.sqrMagnitude < 1e-8f)
            {
                return false;
            }

            // How far the wrist can be from the shoulder: never straight (the elbow would flip), never folded flat.
            float distance = Mathf.Clamp(toTarget.magnitude, (Mathf.Abs(upperLength - foreLength) * 1.001f) + 1e-4f, (upperLength + foreLength) * 0.999f);
            Vector3 direction = toTarget.normalized;
            Vector3 target = shoulder + (direction * distance);

            // The elbow sits off the line to the target, on the side it is on now.
            Vector3 side = elbow - shoulder;
            side -= Vector3.Project(side, direction);
            if (side.sqrMagnitude < 1e-8f)
            {
                side = Vector3.Cross(direction, Vector3.up);
                if (side.sqrMagnitude < 1e-8f)
                {
                    side = Vector3.Cross(direction, Vector3.right);
                }
            }

            float along = ((upperLength * upperLength) - (foreLength * foreLength) + (distance * distance)) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, (upperLength * upperLength) - (along * along)));
            Vector3 newElbow = shoulder + (direction * along) + (side.normalized * height);

            Quaternion swingUpper = Quaternion.FromToRotation(elbow - shoulder, newElbow - shoulder);
            upperWorld = swingUpper * upperNow;
            Vector3 wristAfterUpper = newElbow + (swingUpper * (wrist - elbow));
            Quaternion swingFore = Quaternion.FromToRotation(wristAfterUpper - newElbow, target - newElbow);
            foreWorld = swingFore * swingUpper * foreNow;
            return true;
        }
    }
}
