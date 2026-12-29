using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Keeps a lying body's wrists and elbows on the floor. The crawl's arms are keyed under a raised chest, but the body goes into
    /// it arms first (<see cref="CrawlStart"/>) and its chest bends round with a turn (<see cref="LyingTurn"/>), so between the
    /// poses a hand would go up to 6 cm through the floor. An arm clear of the floor keeps its pose exactly.
    /// </summary>
    internal static class LyingArms
    {
        /// <summary>Lifts what lies under the floor of the root's height: before the lying pose is tilted onto the real one.</summary>
        public static void KeepAboveFloor(ProceduralRig rig, float wristHeight, float elbowHeight)
        {
            float floor = rig.Root.position.y;
            Keep(rig.ArmLeft, floor + (wristHeight * rig.BodyScale), floor + (elbowHeight * rig.BodyScale));
            Keep(rig.ArmRight, floor + (wristHeight * rig.BodyScale), floor + (elbowHeight * rig.BodyScale));
        }

        private static void Keep(TwoBoneChain arm, float wristFloor, float elbowFloor)
        {
            Quaternion hand = arm.End.rotation;
            Vector3 wrist = arm.End.position;
            if (wrist.y < wristFloor)
            {
                arm.Shift(new Vector3(wrist.x, wristFloor, wrist.z));
            }

            if (arm.Lower.position.y < elbowFloor)
            {
                RaiseElbow(arm, elbowFloor);
            }

            arm.End.rotation = hand;
        }

        /// <summary>Swings the elbow up round the line from shoulder to wrist, on the side it is on: the wrist stays where it is.</summary>
        private static void RaiseElbow(TwoBoneChain arm, float floor)
        {
            Vector3 shoulder = arm.Upper.position;
            Vector3 along = (arm.End.position - shoulder).normalized;
            Vector3 toElbow = arm.Lower.position - shoulder;
            Vector3 centre = shoulder + (along * Vector3.Dot(toElbow, along));
            Vector3 bend = arm.Lower.position - centre;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, along);
            float rise = up.magnitude;
            if (bend.magnitude < 1e-3f || rise < 1e-3f)
            {
                return;
            }

            // The elbow's height round the circle, as the sine of its angle over the level.
            float now = Mathf.Asin(Mathf.Clamp(Vector3.Dot(bend.normalized, up / rise), -1f, 1f));
            float wanted = Mathf.Asin(Mathf.Clamp((floor - centre.y) / (bend.magnitude * rise), -1f, 1f));
            float side = Vector3.Dot(bend, Vector3.Cross(up, along)) < 0f ? 1f : -1f;
            arm.Upper.rotation = Quaternion.AngleAxis((wanted - now) * Mathf.Rad2Deg * side, along) * arm.Upper.rotation;
        }
    }
}
