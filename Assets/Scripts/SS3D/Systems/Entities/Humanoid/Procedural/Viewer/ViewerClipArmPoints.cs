using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The edited arm as its keys put it, in the view: the shoulder (the arm's <see cref="ActionClipArm.Pivot"/>), the wrist (PATH)
    /// and the elbow solved between them toward ELBOW's point, as <see cref="PreparedClip"/> solves it. While the action plays
    /// the body's own arm can be elsewhere (the reach bends it to the target after the clip poses it), so the clip editor's gizmo, crosses and paths sit on
    /// these points, which are what an edit changes.
    /// </summary>
    internal sealed class ViewerClipArmPoints
    {
        private readonly ViewerClipEditor _editor;

        internal ViewerClipArmPoints(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>The bone the arm's points are kept in, the body's size and the arm's chain; false without a clip on a body.</summary>
        internal bool TryFrame(out Transform anchor, out float scale, out TwoBoneChain chain)
        {
            scale = 1f;
            if (!_editor.TryGetSide(out chain, out _, out anchor) || anchor == null || chain == null)
            {
                return false;
            }

            scale = Mathf.Max(0.01f, _editor.Body.Rig.BodyScale);
            return true;
        }

        /// <summary>A point kept in the anchor's frame at rest size, in the world.</summary>
        internal static Vector3 World(Transform anchor, float scale, Vector3 local) => anchor.position + (anchor.rotation * (local * scale));

        /// <summary>A world point in the anchor's frame at rest size, as the keys keep it.</summary>
        internal static Vector3 Local(Transform anchor, float scale, Vector3 world) => Quaternion.Inverse(anchor.rotation) * (world - anchor.position) / scale;

        /// <summary>The arm a wrist and an elbow point make (the anchor's frame at rest size), in the world.</summary>
        internal bool TryArm(Vector3 wristLocal, Vector3 poleLocal, out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist)
        {
            shoulder = elbow = wrist = Vector3.zero;
            ActionClipArm arm = _editor.EditArm;
            if (arm == null || !TryFrame(out Transform anchor, out float scale, out TwoBoneChain chain))
            {
                return false;
            }

            shoulder = World(anchor, scale, arm.Pivot);
            wrist = World(anchor, scale, wristLocal);
            elbow = chain.JointFor(shoulder, wrist, World(anchor, scale, poleLocal) - shoulder);
            return true;
        }

        /// <summary>
        /// The arm for an elbow wanted at <paramref name="target"/> (all of these in the anchor's frame at rest size): the elbow as
        /// near as the upper arm lets it, on its sphere about the shoulder, and the wrist as near <paramref name="was"/> as the
        /// forearm then lets it, so a swing round the shoulder to wrist line leaves the hand where it is.
        /// </summary>
        internal bool TryReach(Vector3 target, Vector3 was, out Vector3 elbow, out Vector3 wrist)
        {
            elbow = wrist = Vector3.zero;
            ActionClipArm arm = _editor.EditArm;
            if (arm == null || !TryFrame(out _, out float scale, out TwoBoneChain chain) || (target - arm.Pivot).sqrMagnitude < 1e-8f)
            {
                return false;
            }

            elbow = arm.Pivot + ((target - arm.Pivot).normalized * (chain.UpperLength / scale));
            wrist = elbow + ((was - elbow).normalized * (chain.LowerLength / scale));
            return true;
        }

        /// <summary>The arm at the held playhead: its keys' points there, or the curves'.</summary>
        internal bool TryNow(out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist)
        {
            ViewerClipPose pose = _editor.Pose;
            if (pose == null)
            {
                shoulder = elbow = wrist = Vector3.zero;
                return false;
            }

            return TryArm(pose.Hand, pose.Elbow, out shoulder, out elbow, out wrist);
        }

        /// <summary>The arm at <paramref name="time"/> on the clip's curves.</summary>
        internal bool TryAt(float time, out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist)
        {
            if (!_editor.TryPath(out PreparedClip path))
            {
                shoulder = elbow = wrist = Vector3.zero;
                return false;
            }

            path.Sample(_editor.ArmIndex, time, out Vector3 hand, out Vector3 pole);
            return TryArm(hand, pole, out shoulder, out elbow, out wrist);
        }

        /// <summary>
        /// The elbow's own axes at the playhead: X the hinge (its ring bends the elbow), Y the way it bends, Z down the forearm;
        /// false without an arm there.
        /// </summary>
        internal bool TryElbowAxes(out Vector3 elbow, out Vector3 hinge, out Vector3 bend, out Vector3 forearm)
        {
            hinge = Vector3.right;
            bend = Vector3.up;
            forearm = Vector3.forward;
            if (!TryNow(out Vector3 shoulder, out elbow, out Vector3 wrist))
            {
                return false;
            }

            Vector3 limb = wrist - shoulder;
            forearm = (wrist - elbow).sqrMagnitude > 1e-8f ? (wrist - elbow).normalized : Vector3.forward;
            Vector3 away = Vector3.ProjectOnPlane(elbow - shoulder, limb.sqrMagnitude > 1e-8f ? limb.normalized : forearm);
            bend = away.sqrMagnitude > 1e-8f ? away.normalized : Vector3.up;
            hinge = Vector3.Cross(bend, forearm);
            hinge = hinge.sqrMagnitude > 1e-8f ? hinge.normalized : Vector3.right;
            bend = Vector3.Cross(forearm, hinge).normalized;
            return true;
        }
    }
}
