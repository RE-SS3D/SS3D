using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Draws the floor states of <see cref="FloorTimeline"/> on the bones: the fall, the bone blends, the lying loops laid
    /// along the floor, the get-ups and a ragdoll's held pose.
    /// </summary>
    public sealed class FloorPoser
    {
        private Quaternion[] _floorPose;
        private Quaternion[] _floorFrom;
        private Quaternion[] _floorTo;
        private Quaternion[] _floorMix;
        private Vector3 _floorFromHips;
        private Quaternion _floorFromHipsRotation = Quaternion.identity;
        private Vector3 _floorToHips;
        private Quaternion _floorToHipsRotation = Quaternion.identity;
        private Vector3 _floorShownHips;
        private Quaternion _floorShownHipsRotation = Quaternion.identity;
        private Quaternion _floorTilt = Quaternion.identity;
        private float _floorRise;
        private Quaternion[] _ragdollPose;
        /// <summary>The bones' local positions as the ragdoll left them: its joints stretch a little (1-2 cm measured).</summary>
        private Vector3[] _ragdollPositions;
        private Vector3[] _floorFromPositions;
        private Vector3 _ragdollHips;
        private Quaternion _ragdollHipsRotation = Quaternion.identity;

        /// <summary>The floor pose's hips this frame in root space, before the floor tilt (a blend from a lying pose starts untilted).</summary>
        internal Vector3 ShownHips => _floorShownHips;

        internal Quaternion ShownHipsRotation => _floorShownHipsRotation;

        /// <summary>
        /// The straight line (least squares) through three floor points along <paramref name="along"/> (flat, unit): its rise per
        /// metre, and its height at <paramref name="b"/>.
        /// </summary>
        public static void FitFloorLine(Vector3 a, Vector3 b, Vector3 c, Vector3 along, out float slope, out float heightAtB)
        {
            float sa = Vector3.Dot(a, along);
            float sb = Vector3.Dot(b, along);
            float sc = Vector3.Dot(c, along);
            float meanS = (sa + sb + sc) / 3f;
            float meanH = (a.y + b.y + c.y) / 3f;
            float spread = ((sa - meanS) * (sa - meanS)) + ((sb - meanS) * (sb - meanS)) + ((sc - meanS) * (sc - meanS));
            slope = spread > 1e-6f
                ? (((sa - meanS) * (a.y - meanH)) + ((sb - meanS) * (b.y - meanH)) + ((sc - meanS) * (c.y - meanH))) / spread
                : 0f;
            heightAtB = meanH + (slope * (sb - meanS));
        }

        /// <summary>The floor under <paramref name="at"/>, probed from above it (or the root); the root's height when there is none.</summary>
        internal static bool ProbeFloor(ProceduralFrame frame, Vector3 at, float rootHeight, out Vector3 point, out Vector3 normal)
        {
            float height = frame.Body.FloorProbeHeight;
            Vector3 origin = new(at.x, Mathf.Max(at.y, rootHeight) + height, at.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, height * 2.5f, frame.GroundMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }

            point = new Vector3(at.x, rootHeight, at.z);
            normal = Vector3.up;
            return false;
        }

        internal void EnsureArrays(ProceduralFrame frame)
        {
            int bones = frame.Bones.Whole.Length;
            if (_floorPose != null && _floorPose.Length == bones)
            {
                return;
            }

            _floorPose = new Quaternion[bones];
            _floorFrom = new Quaternion[bones];
            _floorTo = new Quaternion[bones];
            _floorMix = new Quaternion[bones];
            _floorFromPositions = new Vector3[bones];
        }

        /// <summary>Takes the floor's tilt and rise off at once.</summary>
        internal void ResetTilt()
        {
            _floorTilt = Quaternion.identity;
            _floorRise = 0f;
        }

        /// <summary>Blends from the pose the body last showed.</summary>
        internal void HoldPose(ProceduralFrame frame)
        {
            System.Array.Copy(frame.Bones.FinalPose, _floorFrom, frame.Bones.FinalPose.Length);
        }

        /// <summary>Notes where the bones are now (a ragdoll's, stretched), to ease out of it over the blend.</summary>
        internal void HoldPositions(ProceduralFrame frame)
        {
            Transform[] whole = frame.Bones.Whole;
            for (int b = 0; b < whole.Length; b++)
            {
                _floorFromPositions[b] = whole[b].localPosition;
            }
        }

        /// <summary>The hips the coming blend starts from, in root space.</summary>
        internal void BlendFrom(Vector3 hips, Quaternion hipsRotation)
        {
            _floorFromHips = hips;
            _floorFromHipsRotation = hipsRotation;
        }

        /// <summary>The hips the coming blend goes to, in root space.</summary>
        internal void BlendTo(Vector3 hips, Quaternion hipsRotation)
        {
            _floorToHips = hips;
            _floorToHipsRotation = hipsRotation;
        }

        /// <summary>
        /// Takes the lying state's first frame as the blend's target: face up, or the belly-down mix of the still pose and the
        /// crawl by <paramref name="crawl"/>. False when the poses are not captured.
        /// </summary>
        internal bool TrySampleLyingTarget(ProceduralFrame frame, bool faceUp, float crawl, out Vector3 hips, out Quaternion hipsRotation)
        {
            Quaternion[] pose = _floorTo;
            hips = Vector3.zero;
            hipsRotation = Quaternion.identity;
            if (faceUp)
            {
                if (!frame.Prepared.TryPrepare(frame, FloorTimeline.DownedFaceUpActionName, out PreparedAction lying))
                {
                    return false;
                }

                SampleWhole(frame, lying, 0f, pose, out hips, out hipsRotation);
                return true;
            }

            if (!frame.Prepared.TryPrepare(frame, FloorTimeline.DownedStillActionName, out PreparedAction still))
            {
                return false;
            }

            SampleWhole(frame, still, 0f, pose, out hips, out hipsRotation);
            if (crawl > 0.001f && frame.Prepared.TryPrepare(frame, FloorTimeline.DownedCrawlActionName, out PreparedAction crawling))
            {
                SampleWhole(frame, crawling, 0f, _floorMix, out Vector3 crawlHips, out Quaternion crawlHipsRotation);
                MixInto(pose, _floorMix, crawl, ref hips, ref hipsRotation, crawlHips, crawlHipsRotation);
            }

            return true;
        }

        /// <summary>Takes a get-up's first frame as the blend's target.</summary>
        internal void SampleGetUpTarget(ProceduralFrame frame, PreparedAction getUp, out Vector3 hips, out Quaternion hipsRotation)
        {
            SampleWhole(frame, getUp, 0f, _floorTo, out hips, out hipsRotation);
        }

        /// <summary>The bones as the ragdoll left them this frame, before anything of the body's writes them.</summary>
        internal void CaptureRagdoll(ProceduralFrame frame)
        {
            Transform[] whole = frame.Bones.Whole;
            if (_ragdollPose == null || _ragdollPose.Length != whole.Length)
            {
                _ragdollPose = new Quaternion[whole.Length];
                _ragdollPositions = new Vector3[whole.Length];
            }

            for (int b = 0; b < whole.Length; b++)
            {
                _ragdollPose[b] = whole[b].localRotation;
                _ragdollPositions[b] = whole[b].localPosition;
            }

            _ragdollHips = frame.Rig.Hips.position;
            _ragdollHipsRotation = frame.Rig.Hips.rotation;
        }

        /// <summary>Puts the ragdoll's pose back over whatever the body's layers wrote this frame.</summary>
        internal void WriteRagdoll(ProceduralFrame frame)
        {
            if (_ragdollPose == null)
            {
                return;
            }

            Transform[] whole = frame.Bones.Whole;
            for (int b = 0; b < whole.Length; b++)
            {
                whole[b].SetLocalPositionAndRotation(_ragdollPositions[b], _ragdollPose[b]);
            }

            frame.Rig.Hips.SetPositionAndRotation(_ragdollHips, _ragdollHipsRotation);
        }

        /// <summary>
        /// Writes the floor pose over everything the body did this frame, by the timeline's weight: the bones by their local
        /// rotations, the hips by their root-space pose, then (lying) tilted and lifted onto the floor.
        /// </summary>
        internal void Pose(ProceduralFrame frame, FloorTimeline timeline, float dt)
        {
            ProceduralRig rig = frame.Rig;
            Transform[] whole = frame.Bones.Whole;
            Vector3 hips;
            Quaternion hipsRotation;
            switch (timeline.Phase)
            {
                case ProceduralFloorPhase.Falling:
                    SampleWhole(frame, timeline.OneShot, timeline.Clock, _floorPose, out hips, out hipsRotation);
                    if (timeline.SnapshotWeight > 0f)
                    {
                        MixInto(_floorPose, _floorFrom, timeline.SnapshotWeight, ref hips, ref hipsRotation, _floorFromHips, _floorFromHipsRotation);
                    }

                    break;
                case ProceduralFloorPhase.BlendingDown:
                case ProceduralFloorPhase.Rolling:
                case ProceduralFloorPhase.BlendingUp:
                    // RagdollPoseBlend lerps every bone's local pose.
                    for (int b = 0; b < _floorPose.Length; b++)
                    {
                        _floorPose[b] = Quaternion.Lerp(_floorFrom[b], _floorTo[b], timeline.Blend);
                    }

                    if (timeline.FromRagdoll)
                    {
                        // The layers under the floor pose put the bones at their rest positions this frame: ease out of the stretch.
                        for (int b = 0; b < whole.Length; b++)
                        {
                            Transform bone = whole[b];
                            bone.localPosition = Vector3.Lerp(_floorFromPositions[b], bone.localPosition, timeline.Blend);
                        }
                    }

                    hips = Vector3.Lerp(_floorFromHips, _floorToHips, timeline.Blend);
                    hipsRotation = Quaternion.Lerp(_floorFromHipsRotation, _floorToHipsRotation, timeline.Blend);
                    break;
                case ProceduralFloorPhase.Lying:
                    SampleLying(frame, timeline, out hips, out hipsRotation);
                    break;
                default:
                    SampleWhole(frame, timeline.OneShot, timeline.Clock, _floorPose, out hips, out hipsRotation);
                    break;
            }

            _floorShownHips = hips;
            _floorShownHipsRotation = hipsRotation;
            float weight = timeline.Weight;
            for (int b = 0; b < whole.Length; b++)
            {
                Transform bone = whole[b];
                bone.localRotation = weight < 1f ? Quaternion.Slerp(bone.localRotation, _floorPose[b], weight) : _floorPose[b];
            }

            Transform root = frame.Root;
            Vector3 hipsWorld = root.position + (root.rotation * hips);
            Quaternion hipsWorldRotation = root.rotation * hipsRotation;
            if (weight < 1f)
            {
                hipsWorld = Vector3.Lerp(rig.Hips.position, hipsWorld, weight);
                hipsWorldRotation = Quaternion.Slerp(rig.Hips.rotation, hipsWorldRotation, weight);
            }

            rig.Hips.SetPositionAndRotation(hipsWorld, hipsWorldRotation);
            FollowFloor(frame, timeline.Follow, dt);
        }

        /// <summary>An action's whole-body pose at <paramref name="time"/> into <paramref name="pose"/> (bones it lacks keep theirs).</summary>
        private static void SampleWhole(ProceduralFrame frame, PreparedAction action, float time, Quaternion[] pose, out Vector3 hips,
            out Quaternion hipsRotation)
        {
            action.Curve.Evaluate(time, action.Scratch, out hips, out hipsRotation);
            hips *= frame.Rig.BodyScale;
            int[] channels = action.WholeChannels;
            Transform[] whole = frame.Bones.Whole;
            for (int b = 0; b < whole.Length; b++)
            {
                pose[b] = channels[b] >= 0 ? action.Scratch[channels[b]] : whole[b].localRotation;
            }
        }

        private static void MixInto(Quaternion[] pose, Quaternion[] other, float t, ref Vector3 hips, ref Quaternion hipsRotation, Vector3 otherHips,
            Quaternion otherHipsRotation)
        {
            for (int b = 0; b < pose.Length; b++)
            {
                pose[b] = Quaternion.Slerp(pose[b], other[b], t);
            }

            hips = Vector3.Lerp(hips, otherHips, t);
            hipsRotation = Quaternion.Slerp(hipsRotation, otherHipsRotation, t);
        }

        private void SampleLying(ProceduralFrame frame, FloorTimeline timeline, out Vector3 hips, out Quaternion hipsRotation)
        {
            if (timeline.FaceUp)
            {
                if (frame.Prepared.TryPrepare(frame, FloorTimeline.DownedFaceUpActionName, out PreparedAction lying))
                {
                    SampleWhole(frame, lying, Mathf.Repeat(timeline.FaceUpTime, lying.Source.Length), _floorPose, out hips, out hipsRotation);
                    return;
                }
            }
            else if (frame.Prepared.TryPrepare(frame, FloorTimeline.DownedStillActionName, out PreparedAction still))
            {
                SampleWhole(frame, still, Mathf.Repeat(timeline.StillTime, still.Source.Length), _floorPose, out hips, out hipsRotation);
                if (timeline.CrawlWeight > 0.001f && frame.Prepared.TryPrepare(frame, FloorTimeline.DownedCrawlActionName, out PreparedAction crawl))
                {
                    SampleWhole(frame, crawl, timeline.CrawlTime, _floorMix, out Vector3 crawlHips, out Quaternion crawlHipsRotation);
                    MixInto(_floorPose, _floorMix, timeline.CrawlWeight, ref hips, ref hipsRotation, crawlHips, crawlHipsRotation);
                }

                return;
            }

            // Nothing captured: hold whatever the floor pose last was.
            hips = frame.Bones.FinalHipsPosition;
            hipsRotation = frame.Bones.FinalHipsRotation;
            System.Array.Copy(frame.Bones.FinalPose, _floorPose, _floorPose.Length);
        }

        /// <summary>
        /// Lying, the body lies along the floor (decision 32): probes under the feet, the hips and the neck give the floor's slope
        /// along the body (a line through their heights, so a step edge under the body reads as the stairs' slope, not the step's)
        /// and across it (their normals); the body tilts by that about the point under the hips and rises to the line there. The
        /// twin's lying clips ignore the slope.
        /// </summary>
        private void FollowFloor(ProceduralFrame frame, float follow, float dt)
        {
            if (follow <= 0.001f)
            {
                ResetTilt();
                return;
            }

            ProceduralRig rig = frame.Rig;
            ProceduralBodySettings body = frame.Body;
            Vector3 root = frame.Root.position;
            Vector3 hips = rig.Hips.position;
            Vector3 neck = rig.Neck.position;
            Vector3 feet = (rig.LegLeft.End.position + rig.LegRight.End.position) * 0.5f;
            Vector3 along = neck - feet;
            along.y = 0f;
            Quaternion tilt = Quaternion.identity;
            float rise = 0f;
            if (along.sqrMagnitude > 0.01f)
            {
                along.Normalize();
                ProbeFloor(frame, feet, root.y, out Vector3 underFeet, out Vector3 feetNormal);
                ProbeFloor(frame, hips, root.y, out Vector3 underHips, out Vector3 hipsNormal);
                ProbeFloor(frame, neck, root.y, out Vector3 underNeck, out Vector3 neckNormal);
                FitFloorLine(underFeet, underHips, underNeck, along, out float slope, out float heightAtHips);
                Vector3 across = Vector3.Cross(Vector3.up, along);
                float pitch = Mathf.Clamp(Mathf.Atan(slope) * Mathf.Rad2Deg, -body.MaxFloorTilt, body.MaxFloorTilt);
                Vector3 normal = (feetNormal + hipsNormal + neckNormal).normalized;
                float roll = Mathf.Clamp(Mathf.Atan2(Vector3.Dot(normal, across), normal.y) * Mathf.Rad2Deg, -body.MaxFloorTilt, body.MaxFloorTilt);
                // Unity turns +Z toward -Y for a positive angle about +X: raising the head end is negative about the across axis.
                tilt = Quaternion.AngleAxis(-pitch, across) * Quaternion.AngleAxis(-roll, along);
                rise = heightAtHips - root.y;
            }

            float rate = 1f - Mathf.Exp(-body.FloorFollowRate * dt);
            _floorTilt = Quaternion.Slerp(_floorTilt, tilt, rate);
            _floorRise = Mathf.Lerp(_floorRise, rise, rate);
            Quaternion applied = Quaternion.Slerp(Quaternion.identity, _floorTilt, follow);
            Vector3 pivot = new(hips.x, root.y, hips.z);
            Vector3 placed = pivot + (applied * (hips - pivot)) + (Vector3.up * (_floorRise * follow));
            rig.Hips.SetPositionAndRotation(placed, applied * rig.Hips.rotation);
        }
    }
}
