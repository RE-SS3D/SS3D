using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Shapes a gripping hand's fingers round a held item.</summary>
    internal static class HandShaper
    {
        /// <summary>
        /// A gripping hand's fingers: from the captured grip base (or the pose's fingers), each finger curls toward the
        /// palm at every joint and spreads at the knuckle by its <see cref="FingerShape"/>.
        /// </summary>
        public static void Shape(ProceduralFrame frame, bool left, HandShape shape, float weight)
        {
            ProceduralRig rig = frame.Rig;
            Transform[][] fingers = left ? rig.GripFingersLeft : rig.GripFingersRight;
            HandAxes axes = left ? rig.HandAxesLeft : rig.HandAxesRight;
            if (!frame.Fingers || fingers == null || !axes.IsValid)
            {
                return;
            }

            Transform hand = left ? rig.ArmLeft.End : rig.ArmRight.End;
            Quaternion[] gripBase = left ? frame.Combat.GripBaseLeft : frame.Combat.GripBaseRight;
            if (gripBase != null && gripBase.Length == HeldItemPoseLibrary.GripBaseJoints)
            {
                for (int f = 0; f < fingers.Length; f++)
                {
                    for (int j = 0; j < fingers[f].Length; j++)
                    {
                        Transform joint = fingers[f][j];
                        joint.localRotation = Quaternion.Slerp(joint.localRotation, gripBase[(f * 3) + j], weight);
                    }
                }
            }

            Vector3 palm = hand.rotation * axes.Palm;
            Vector3 thumbSide = (fingers[1][0].position - fingers[3][0].position).normalized;
            for (int f = 0; f < fingers.Length; f++)
            {
                Transform[] joints = fingers[f];
                FingerShape finger = shape[f];
                Vector3 direction = (joints[2].position - joints[0].position).normalized;

                // Spread about the palm normal: index, middle and thumb toward the thumb side, the ring away from it.
                Vector3 away = f == 3 ? -thumbSide : thumbSide;
                float spreadSign = Mathf.Sign(Vector3.Dot(Vector3.Cross(palm, direction), away));
                joints[0].rotation = Quaternion.AngleAxis(finger.Spread * spreadSign * weight, palm) * joints[0].rotation;

                // Curl toward the palm: about (finger x palm), so it does not depend on how bent the base already is.
                direction = (joints[2].position - joints[0].position).normalized;
                Vector3 curlAxis = Vector3.Cross(direction, palm);
                if (curlAxis.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                for (int j = 0; j < joints.Length; j++)
                {
                    joints[j].rotation = Quaternion.AngleAxis(finger.JointCurl(j) * weight, curlAxis) * joints[j].rotation;
                }
            }
        }
    }
}
