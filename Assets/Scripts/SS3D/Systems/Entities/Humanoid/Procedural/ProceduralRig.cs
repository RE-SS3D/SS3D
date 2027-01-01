using SS3D.Systems.Inventory.Containers;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The SS3D humanoid skeleton bound by bone name: the bones the procedural animator drives, their rest pose,
    /// and the leg and arm hinge chains. Create it while the bones hold the model's rest pose (before any
    /// Animator has evaluated), so the hinge axes come from the T-pose.
    /// </summary>
    public sealed class ProceduralRig
    {
        private readonly Transform[] _bones;
        private readonly string[] _bonePaths;
        private readonly Quaternion[] _restLocalRotations;
        private readonly Vector3[] _restLocalPositions;
        private readonly Dictionary<string, int> _boneIndex = new();
        private readonly Dictionary<HumanoidKeyPose, int[]> _poseMaps = new();
        private readonly Quaternion[] _blendScratch;
        private readonly Dictionary<HumanoidKeyPose, Vector4[]> _mixRotations = new();
        private readonly Vector4[] _mixSums;
        private readonly Quaternion[] _poseScratch;
        private readonly int _hipsIndex;
        private readonly int[] _armBonesLeft;
        private readonly int[] _armBonesRight;
        private readonly int[] _parentIndex;
        private readonly int[] _mirrorIndex;
        private readonly Quaternion[] _mirrorCorrection;
        private readonly Quaternion[] _mirrorScratch;

        private ProceduralRig(Transform root, Transform armature)
        {
            Root = root;
            Armature = armature;
            Transform[] all = SkeletonOf(armature);
            _bones = all;
            _bonePaths = new string[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                _bonePaths[i] = PathUnder(root, all[i]);
            }

            _blendScratch = new Quaternion[all.Length];
            _mixSums = new Vector4[all.Length];
            _poseScratch = new Quaternion[all.Length];
            _restLocalRotations = new Quaternion[all.Length];
            _restLocalPositions = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                _restLocalRotations[i] = all[i].localRotation;
                _restLocalPositions[i] = all[i].localPosition;
                _boneIndex.TryAdd(all[i].name, i);
            }

            Hips = Bone(HumanoidBoneNames.Hips);
            _hipsIndex = System.Array.IndexOf(all, Hips);
            Spine = Bone(HumanoidBoneNames.Spine);
            Chest = Bone(HumanoidBoneNames.Chest);
            Neck = Bone(HumanoidBoneNames.Neck);
            Head = Bone(HumanoidBoneNames.Head);
            ToesLeft = Bone(HumanoidBoneNames.ToesLeft);
            ToesRight = Bone(HumanoidBoneNames.ToesRight);
            ShoulderLeft = Bone(HumanoidBoneNames.ShoulderLeft);
            ShoulderRight = Bone(HumanoidBoneNames.ShoulderRight);

            Vector3 forward = root.forward;
            LegLeft = new TwoBoneChain(
                Bone(HumanoidBoneNames.ThighLeft), Bone(HumanoidBoneNames.LowerLegLeft), Bone(HumanoidBoneNames.FootLeft), forward);
            LegRight = new TwoBoneChain(
                Bone(HumanoidBoneNames.ThighRight), Bone(HumanoidBoneNames.LowerLegRight), Bone(HumanoidBoneNames.FootRight), forward);
            ArmLeft = new TwoBoneChain(
                Bone(HumanoidBoneNames.UpperArmLeft), Bone(HumanoidBoneNames.ForearmLeft), Bone(HumanoidBoneNames.HandLeft), -forward);
            ArmRight = new TwoBoneChain(
                Bone(HumanoidBoneNames.UpperArmRight), Bone(HumanoidBoneNames.ForearmRight), Bone(HumanoidBoneNames.HandRight), -forward);
            FingersLeft = FindFingers(true);
            FingersRight = FindFingers(false);
            GripFingersLeft = FindGripFingers(true);
            GripFingersRight = FindGripFingers(false);
            HoldLeft = Bone(HumanoidBoneNames.HoldLeft);
            HoldRight = Bone(HumanoidBoneNames.HoldRight);
            HandAxesLeft = MeasureHandAxes(ArmLeft.End, FingersLeft, -1f);
            HandAxesRight = MeasureHandAxes(ArmRight.End, FingersRight, 1f);
            _armBonesLeft = BonesUnder(ShoulderLeft);
            _armBonesRight = BonesUnder(ShoulderRight);

            // Mirroring: each bone's partner across the body (itself on the centre line), and the turn that takes the
            // partner's rest rotation, reflected, onto the bone's own (the two sides' local axes need not mirror).
            _parentIndex = new int[all.Length];
            _mirrorIndex = new int[all.Length];
            _mirrorCorrection = new Quaternion[all.Length];
            _mirrorScratch = new Quaternion[all.Length];
            Quaternion toRoot = Quaternion.Inverse(root.rotation);
            for (int i = 0; i < all.Length; i++)
            {
                _parentIndex[i] = all[i].parent != null && _boneIndex.TryGetValue(all[i].parent.name, out int parent) ? parent : -1;
                _mirrorIndex[i] = _boneIndex.TryGetValue(MirrorName(all[i].name), out int partner) ? partner : i;
            }

            for (int i = 0; i < all.Length; i++)
            {
                Quaternion partnerRest = toRoot * all[_mirrorIndex[i]].rotation;
                _mirrorCorrection[i] = Quaternion.Inverse(Reflect(partnerRest)) * (toRoot * all[i].rotation);
            }

            // The chains were just measured at the armature's scale now; the height may already be applied.
            BodyScale = CurrentScale();
        }

        /// <summary>A root-space rotation reflected across the body's centre plane (left and right swap).</summary>
        public static Quaternion Reflect(Quaternion rotation) => new(rotation.x, -rotation.y, -rotation.z, rotation.w);

        /// <summary>A root-space point or offset reflected across the body's centre plane.</summary>
        public static Vector3 Reflect(Vector3 point) => new(-point.x, point.y, point.z);

        /// <summary>The bone name on the other side (<c>_l</c>/<c>_r</c>, <c>.l</c>/<c>.r</c>), or the name itself on the centre line.</summary>
        public static string MirrorName(string name)
        {
            if (name.Length < 2)
            {
                return name;
            }

            string stem = name.Substring(0, name.Length - 2);
            return name.Substring(name.Length - 2) switch
            {
                "_l" => stem + "_r",
                "_r" => stem + "_l",
                ".l" => stem + ".r",
                ".r" => stem + ".l",
                _ => name,
            };
        }

        /// <summary>
        /// <paramref name="pose"/> mirrored across the body (a right-handed hold becomes the left-handed one), named
        /// <paramref name="name"/>. Writes the rig's bones; apply the frame's pose afterwards.
        /// </summary>
        public HumanoidKeyPose Mirror(HumanoidKeyPose pose, string name)
        {
            ApplyPose(pose);
            Quaternion toRoot = Quaternion.Inverse(Root.rotation);
            for (int i = 0; i < _bones.Length; i++)
            {
                _blendScratch[i] = toRoot * _bones[i].rotation;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                _mirrorScratch[i] = Reflect(_blendScratch[_mirrorIndex[i]]) * _mirrorCorrection[i];
            }

            List<string> names = new();
            List<Quaternion> rotations = new();
            for (int i = 0; i < _bones.Length; i++)
            {
                if (!_bones[i].IsChildOf(Hips))
                {
                    continue;
                }

                int parent = _parentIndex[i];
                names.Add(_bones[i].name);
                rotations.Add(parent >= 0 ? Quaternion.Inverse(_mirrorScratch[parent]) * _mirrorScratch[i] : _mirrorScratch[i]);
            }

            int hips = _boneIndex[Hips.name];
            return new HumanoidKeyPose(name, Reflect(pose.HipsPosition), _mirrorScratch[hips], names.ToArray(), rotations.ToArray());
        }

        /// <summary>
        /// A local rotation of <paramref name="bone"/>'s partner across the body, as <paramref name="bone"/>'s own local
        /// rotation in the mirrored pose (a right hand's finger joint onto the left hand's).
        /// </summary>
        public Quaternion MirrorLocalRotation(Transform bone, Quaternion partnerLocal)
        {
            int i = _boneIndex[bone.name];
            int parent = _parentIndex[i];
            Quaternion parentCorrection = parent >= 0 ? _mirrorCorrection[parent] : Quaternion.identity;
            return Quaternion.Inverse(parentCorrection) * Reflect(partnerLocal) * _mirrorCorrection[i];
        }

        /// <summary>A centre bone's turn in the root's frame, reflected to the other side.</summary>
        public Quaternion MirrorRootRotation(Transform bone, Quaternion rootRotation) => Reflect(rootRotation) * _mirrorCorrection[_boneIndex[bone.name]];

        /// <summary>
        /// A pose in the frame of <paramref name="bone"/>'s partner across the body (an item in the right hand) as the
        /// mirrored pose in <paramref name="bone"/>'s own frame (the item in the left hand).
        /// </summary>
        public void MirrorInBone(Transform bone, ref Vector3 position, ref Quaternion rotation)
        {
            Quaternion correction = Quaternion.Inverse(_mirrorCorrection[_boneIndex[bone.name]]);
            position = correction * Reflect(position);
            rotation = correction * Reflect(rotation);
        }

        /// <summary>
        /// The pose of <paramref name="hand"/>'s partner in an item's frame (the right hand on a rifle) as
        /// <paramref name="hand"/>'s pose on the mirrored item.
        /// </summary>
        public void MirrorHandOnItem(Transform hand, ref Vector3 position, ref Quaternion rotation)
        {
            position = Reflect(position);
            rotation = Reflect(rotation) * _mirrorCorrection[_boneIndex[hand.name]];
        }

        /// <summary>The character root: the floor point under the body, facing the body's forward.</summary>
        public Transform Root { get; }
        public Transform Armature { get; }
        public Transform Hips { get; }
        public Transform Spine { get; }
        public Transform Chest { get; }
        public Transform Neck { get; }
        public Transform Head { get; }
        public Transform ToesLeft { get; }
        public Transform ToesRight { get; }
        public Transform ShoulderLeft { get; }
        public Transform ShoulderRight { get; }
        public TwoBoneChain LegLeft { get; }
        public TwoBoneChain LegRight { get; }
        public TwoBoneChain ArmLeft { get; }
        public TwoBoneChain ArmRight { get; }

        /// <summary>
        /// The curling fingers' joints, knuckle out (<see cref="HumanoidBoneNames.CurlingFingers"/>). Optional: a finger
        /// with a joint missing is left out.
        /// </summary>
        public IReadOnlyList<Transform[]> FingersLeft { get; }
        public IReadOnlyList<Transform[]> FingersRight { get; }

        /// <summary>
        /// Every finger's joints for a held-item grip, thumb, index, middle, ring (<see cref="HumanoidBoneNames.GripFingers"/>),
        /// knuckle out; null when a joint is missing.
        /// </summary>
        public Transform[][] GripFingersLeft { get; }
        public Transform[][] GripFingersRight { get; }

        /// <summary>The hands' item displays (<see cref="HumanoidBoneNames.HoldLeft"/>); null when the model has none.</summary>
        public Transform HoldLeft { get; }
        public Transform HoldRight { get; }

        /// <summary>Each hand's finger direction and palm normal in its own bone's space, from the rest pose.</summary>
        public HandAxes HandAxesLeft { get; }
        public HandAxes HandAxesRight { get; }

        /// <summary>Binds the rig under <paramref name="root"/>; false (with a reason) when a required bone is missing.</summary>
        public static bool TryCreate(Transform root, out ProceduralRig rig, out string error)
        {
            rig = null;
            Transform armature = FindDeep(root, HumanoidBoneNames.Armature);
            if (armature == null)
            {
                error = $"No '{HumanoidBoneNames.Armature}' under {root.name}.";
                return false;
            }

            string[] required =
            {
                HumanoidBoneNames.Hips, HumanoidBoneNames.Spine, HumanoidBoneNames.Chest, HumanoidBoneNames.Neck,
                HumanoidBoneNames.Head, HumanoidBoneNames.ThighLeft, HumanoidBoneNames.LowerLegLeft,
                HumanoidBoneNames.FootLeft, HumanoidBoneNames.ToesLeft, HumanoidBoneNames.ThighRight,
                HumanoidBoneNames.LowerLegRight, HumanoidBoneNames.FootRight, HumanoidBoneNames.ToesRight,
                HumanoidBoneNames.ShoulderLeft, HumanoidBoneNames.UpperArmLeft, HumanoidBoneNames.ForearmLeft,
                HumanoidBoneNames.HandLeft, HumanoidBoneNames.ShoulderRight, HumanoidBoneNames.UpperArmRight,
                HumanoidBoneNames.ForearmRight, HumanoidBoneNames.HandRight,
            };
            foreach (string boneName in required)
            {
                if (FindDeep(armature, boneName) == null)
                {
                    error = $"Missing bone '{boneName}' under {armature.name}.";
                    return false;
                }
            }

            rig = new ProceduralRig(root, armature);
            error = null;
            return true;
        }

        /// <summary>
        /// The armature's scale against the root: a character's height in the game (<c>HumanoidMorphApplier</c> scales the
        /// armature 0.88–1.12), 1 in the viewer. Key poses and actions hold the hips where a body of scale 1 has them, so the rig
        /// and the animator scale those by this; everything measured off the live body already carries it.
        /// </summary>
        public float BodyScale { get; private set; } = 1f;

        /// <summary>Reads <see cref="BodyScale"/> again; true when it changed (the stance's measures are then stale).</summary>
        public bool RefreshBodyScale()
        {
            float scale = CurrentScale();
            if (Mathf.Abs(scale - BodyScale) < 1e-4f)
            {
                return false;
            }

            // The limbs' lengths follow, or the IK solves bent legs and arms (a short body stood on bent knees, off the floor).
            float factor = scale / BodyScale;
            LegLeft.Rescale(factor);
            LegRight.Rescale(factor);
            ArmLeft.Rescale(factor);
            ArmRight.Rescale(factor);
            BodyScale = scale;
            return true;
        }

        private float CurrentScale()
        {
            float root = Mathf.Max(1e-4f, Root.lossyScale.y);
            return Hips != null && Hips.parent != null ? Mathf.Max(1e-4f, Hips.parent.lossyScale.y / root) : 1f;
        }

        /// <summary>
        /// The first Transform the rig bound that has been destroyed since, as its path under the body, or null while all of
        /// them are there. The rig binds everything under the armature when it is built, so something parented under a
        /// bone then and destroyed later leaves the rig holding a dead Transform (the style sockets are left out for that reason).
        /// </summary>
        public string FirstDestroyedBone()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] == null)
                {
                    return _bonePaths[i];
                }
            }

            return null;
        }

        private static string PathUnder(Transform root, Transform bone)
        {
            string path = bone.name;
            for (Transform parent = bone.parent; parent != null && parent != root; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }

            return path;
        }

        /// <summary>
        /// The armature's own transforms, depth first. What hangs from the hand holds (a held item, the inventory's pivot for it)
        /// comes and goes in the game, so the holds are kept and their children left out: a bone list holding them broke the
        /// rig the moment the item left the hand (put in a locker). The same goes for an item shown anywhere else on the body
        /// (the ID slot's on the hip), which is there already on a client that joins mid-round.
        /// </summary>
        private static Transform[] SkeletonOf(Transform armature)
        {
            List<Transform> bones = new();
            CollectSkeleton(armature, bones);
            return bones.ToArray();
        }

        private static void CollectSkeleton(Transform bone, List<Transform> bones)
        {
            // The style sockets' meshes are respawned whenever the appearance is applied again, and a displayed item leaves: not bones.
            if (SS3D.Systems.Entities.Character.HumanoidStyleApplier.IsStyleSocket(bone.name) || ContainerItemDisplay.IsDisplayed(bone))
            {
                return;
            }

            bones.Add(bone);
            if (bone.name == HumanoidBoneNames.HoldLeft || bone.name == HumanoidBoneNames.HoldRight)
            {
                return;
            }

            for (int i = 0; i < bone.childCount; i++)
            {
                CollectSkeleton(bone.GetChild(i), bones);
            }
        }

        /// <summary>Puts every bone back to its rest local pose.</summary>
        public void ResetToRest()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = _restLocalRotations[i];
                _bones[i].localPosition = _restLocalPositions[i];
            }
        }

        /// <summary>
        /// Writes <paramref name="pose"/>: local rotations on every bone it names (other bones keep their rest
        /// rotation), and the hips placed at the pose's root-space position and rotation.
        /// </summary>
        public void ApplyPose(HumanoidKeyPose pose)
        {
            System.Array.Copy(_restLocalRotations, _poseScratch, _bones.Length);
            int[] map = GetPoseMap(pose);
            for (int i = 0; i < map.Length; i++)
            {
                int bone = map[i];
                if (bone >= 0)
                {
                    _poseScratch[bone] = pose.GetLocalRotation(i);
                }
            }

            WriteBones(_poseScratch);
            Hips.SetPositionAndRotation(
                Root.TransformPoint(pose.HipsPosition * BodyScale),
                Root.rotation * pose.HipsRotation);
        }

        /// <summary>The rig's bone index for each name (-1 where the rig has none), for <see cref="ApplyRotations"/>.</summary>
        public int[] BoneMap(IReadOnlyList<string> boneNames)
        {
            int[] map = new int[boneNames.Count];
            for (int i = 0; i < map.Length; i++)
            {
                map[i] = _boneIndex.TryGetValue(boneNames[i], out int index) ? index : -1;
            }

            return map;
        }

        /// <summary>
        /// As <see cref="ApplyPose"/>, from raw data: local rotations by <paramref name="map"/> (<see cref="BoneMap"/>; other
        /// bones keep their rest rotation) and the hips at a root-space pose. Allocates nothing.
        /// </summary>
        public void ApplyRotations(int[] map, Quaternion[] rotations, Vector3 hipsPosition, Quaternion hipsRotation)
        {
            System.Array.Copy(_restLocalRotations, _poseScratch, _bones.Length);
            for (int i = 0; i < map.Length; i++)
            {
                int bone = map[i];
                if (bone >= 0)
                {
                    _poseScratch[bone] = rotations[i];
                }
            }

            WriteBones(_poseScratch);
            Hips.SetPositionAndRotation(Root.TransformPoint(hipsPosition), Root.rotation * hipsRotation);
        }

        /// <summary>
        /// Writes <paramref name="from"/> blended toward <paramref name="to"/> by <paramref name="t"/>: every bone's local
        /// rotation slerped, the hips' root-space position and rotation interpolated.
        /// </summary>
        public void ApplyPoseBlend(HumanoidKeyPose from, HumanoidKeyPose to, float t)
        {
            if (from == null || from == to || t >= 1f)
            {
                ApplyPose(to);
                return;
            }

            if (t <= 0f)
            {
                ApplyPose(from);
                return;
            }

            ApplyPose(from);
            for (int i = 0; i < _bones.Length; i++)
            {
                _blendScratch[i] = _bones[i].localRotation;
            }

            ApplyPose(to);
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != Hips)
                {
                    _bones[i].localRotation = Quaternion.Slerp(_blendScratch[i], _bones[i].localRotation, t);
                }
            }

            Hips.SetPositionAndRotation(
                Root.TransformPoint(Vector3.Lerp(from.HipsPosition, to.HipsPosition, t) * BodyScale),
                Root.rotation * Quaternion.Slerp(from.HipsRotation, to.HipsRotation, t));
        }

        /// <summary>
        /// Writes a weighted mix of key poses: every bone's local rotation and the hips' root-space pose averaged by
        /// weight (a bone a pose does not cover counts as the rest pose). The poses are a stance and its walking poses,
        /// close enough that normalised sums match nested slerps. Returns the mixed hips pose in root space.
        /// </summary>
        public void ApplyPoseMix(IReadOnlyList<HumanoidKeyPose> poses, IReadOnlyList<float> weights, out Vector3 hipsPosition, out Quaternion hipsRotation)
        {
            float total = 0f;
            hipsPosition = Vector3.zero;
            Vector4 hipsSum = Vector4.zero;
            Quaternion hipsReference = Quaternion.identity;
            System.Array.Clear(_mixSums, 0, _mixSums.Length);
            for (int k = 0; k < poses.Count; k++)
            {
                float weight = weights[k];
                HumanoidKeyPose pose = poses[k];
                if (weight <= 0f || pose == null)
                {
                    continue;
                }

                if (total <= 0f)
                {
                    hipsReference = pose.HipsRotation;
                }

                total += weight;
                hipsPosition += pose.HipsPosition * weight;
                hipsSum += Aligned(pose.HipsRotation, hipsReference) * weight;
                // Component by component: this runs for every bone of every pose of every body, and Mono does not
                // inline the vector operators.
                Vector4[] rotations = MixRotations(pose);
                for (int i = 0; i < rotations.Length; i++)
                {
                    _mixSums[i].x += rotations[i].x * weight;
                    _mixSums[i].y += rotations[i].y * weight;
                    _mixSums[i].z += rotations[i].z * weight;
                    _mixSums[i].w += rotations[i].w * weight;
                }
            }

            if (total <= 0f)
            {
                hipsPosition = Vector3.zero;
                hipsRotation = Quaternion.identity;
                return;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                _poseScratch[i] = ToRotation(_mixSums[i]);
            }

            WriteBones(_poseScratch);
            hipsPosition *= BodyScale / total;
            hipsRotation = ToRotation(hipsSum);
            Hips.SetPositionAndRotation(Root.TransformPoint(hipsPosition), Root.rotation * hipsRotation);
        }

        /// <summary>
        /// <paramref name="pose"/> as the mix adds it up, made once: for every bone its rotation (the rest rotation where
        /// the pose has none) as a vector on the rest rotation's side, so a weighted sum averages it.
        /// </summary>
        private Vector4[] MixRotations(HumanoidKeyPose pose)
        {
            if (_mixRotations.TryGetValue(pose, out Vector4[] rotations))
            {
                return rotations;
            }

            rotations = new Vector4[_bones.Length];
            for (int i = 0; i < rotations.Length; i++)
            {
                rotations[i] = Aligned(_restLocalRotations[i], _restLocalRotations[i]);
            }

            int[] map = GetPoseMap(pose);
            for (int i = 0; i < map.Length; i++)
            {
                int bone = map[i];
                if (bone >= 0)
                {
                    rotations[bone] = Aligned(pose.GetLocalRotation(i), _restLocalRotations[bone]);
                }
            }

            _mixRotations[pose] = rotations;
            return rotations;
        }

        /// <summary>Forgets what was worked out from the key poses (after poses were captured again).</summary>
        public void ForgetPoses()
        {
            _poseMaps.Clear();
            _mixRotations.Clear();
        }

        /// <summary>
        /// Every bone but the hips to its rest position and <paramref name="rotations"/>' turn, in one write each. The
        /// caller places the hips.
        /// </summary>
        private void WriteBones(Quaternion[] rotations)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                if (i != _hipsIndex)
                {
                    _bones[i].SetLocalPositionAndRotation(_restLocalPositions[i], rotations[i]);
                }
            }
        }

        /// <summary>
        /// Carries one arm (the shoulder and everything under it) toward <paramref name="pose"/>'s by
        /// <paramref name="weight"/>, as an Animator layer masked to that arm would.
        /// </summary>
        public void BlendArmToward(HumanoidKeyPose pose, bool left, float weight)
        {
            if (pose == null || weight <= 0f)
            {
                return;
            }

            int[] map = GetPoseMap(pose);
            foreach (int bone in left ? _armBonesLeft : _armBonesRight)
            {
                Quaternion target = _restLocalRotations[bone];
                for (int i = 0; i < map.Length; i++)
                {
                    if (map[i] == bone)
                    {
                        target = pose.GetLocalRotation(i);
                        break;
                    }
                }

                _bones[bone].localRotation = Quaternion.Slerp(_bones[bone].localRotation, target, weight);
            }
        }

        private int[] BonesUnder(Transform top)
        {
            List<int> indices = new();
            if (top == null)
            {
                return indices.ToArray();
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].IsChildOf(top))
                {
                    indices.Add(i);
                }
            }

            return indices.ToArray();
        }

        private static Vector4 Aligned(Quaternion rotation, Quaternion reference)
        {
            Vector4 v = new(rotation.x, rotation.y, rotation.z, rotation.w);
            return Quaternion.Dot(rotation, reference) < 0f ? -v : v;
        }

        private static Quaternion ToRotation(Vector4 sum)
        {
            float length = Mathf.Sqrt((sum.x * sum.x) + (sum.y * sum.y) + (sum.z * sum.z) + (sum.w * sum.w));
            return length > 1e-5f ? new Quaternion(sum.x / length, sum.y / length, sum.z / length, sum.w / length) : default;
        }

        /// <summary>A world-space point expressed in root space (yaw frame on the floor, no scale).</summary>
        public Vector3 ToRootSpace(Vector3 worldPoint) => Quaternion.Inverse(Root.rotation) * (worldPoint - Root.position);

        public Quaternion ToRootSpace(Quaternion worldRotation) => Quaternion.Inverse(Root.rotation) * worldRotation;

        /// <summary>How far a left and right pair of joints is turned from the root's facing, degrees about up (+ turns right).</summary>
        public float AcrossYaw(Transform left, Transform right)
        {
            Vector3 across = ToRootSpace(right.position) - ToRootSpace(left.position);
            return Mathf.Atan2(-across.z, across.x) * Mathf.Rad2Deg;
        }

        private int[] GetPoseMap(HumanoidKeyPose pose)
        {
            if (_poseMaps.TryGetValue(pose, out int[] map))
            {
                return map;
            }

            map = new int[pose.BoneCount];
            for (int i = 0; i < map.Length; i++)
            {
                map[i] = _boneIndex.TryGetValue(pose.GetBoneName(i), out int index) ? index : -1;
            }

            _poseMaps[pose] = map;
            return map;
        }

        /// <summary>
        /// The finger direction (wrist to middle knuckle) and palm normal, local to the hand bone. <paramref name="side"/>
        /// is -1 for the left hand: across the knuckles (index to ring) turns the other way on that hand.
        /// </summary>
        private static HandAxes MeasureHandAxes(Transform hand, IReadOnlyList<Transform[]> fingers, float side)
        {
            if (fingers.Count < 3)
            {
                return default;
            }

            Vector3 finger = (fingers[1][0].position - hand.position).normalized;
            Vector3 across = fingers[0][0].position - fingers[2][0].position;
            Vector3 palm = Vector3.Cross(finger, across).normalized * side;
            Quaternion inverse = Quaternion.Inverse(hand.rotation);
            Vector3 thumbSide = Vector3.ProjectOnPlane(across, finger).normalized;
            return new HandAxes(inverse * finger, inverse * palm, inverse * thumbSide);
        }

        private Transform[][] FindGripFingers(bool left)
        {
            string[] fingers = HumanoidBoneNames.GripFingers;
            Transform[][] joints = new Transform[fingers.Length][];
            for (int f = 0; f < fingers.Length; f++)
            {
                joints[f] = new Transform[HumanoidBoneNames.FingerJoints];
                for (int j = 0; j < HumanoidBoneNames.FingerJoints; j++)
                {
                    joints[f][j] = Bone(HumanoidBoneNames.FingerJoint(fingers[f], j + 1, left));
                    if (joints[f][j] == null)
                    {
                        return null;
                    }
                }
            }

            return joints;
        }

        private List<Transform[]> FindFingers(bool left)
        {
            List<Transform[]> fingers = new();
            foreach (string finger in HumanoidBoneNames.CurlingFingers)
            {
                Transform[] joints = new Transform[HumanoidBoneNames.FingerJoints];
                bool complete = true;
                for (int i = 0; i < joints.Length && complete; i++)
                {
                    joints[i] = Bone(HumanoidBoneNames.FingerJoint(finger, i + 1, left));
                    complete = joints[i] != null;
                }

                if (complete)
                {
                    fingers.Add(joints);
                }
            }

            return fingers;
        }

        /// <summary>The bone named <paramref name="boneName"/>, or null.</summary>
        public Transform FindBone(string boneName) => Bone(boneName);

        /// <summary><paramref name="bone"/>'s local rotation at rest, or its current one when it is not the rig's.</summary>
        public Quaternion RestLocalRotation(Transform bone)
        {
            int index = System.Array.IndexOf(_bones, bone);
            return index >= 0 ? _restLocalRotations[index] : bone.localRotation;
        }

        /// <summary>
        /// The bones an upper-body action takes over, as the Animator's upper-body mask: the spine, chest, both shoulders,
        /// arms, hands and fingers. Not the neck and head (they stay on the stance) or the hands' item displays.
        /// </summary>
        public Transform[] UpperBodyBones()
        {
            List<Transform> bones = new();
            foreach (Transform bone in _bones)
            {
                if (bone.IsChildOf(Spine) && !bone.IsChildOf(Neck) && bone != HoldLeft && bone != HoldRight
                    && (HoldLeft == null || !bone.IsChildOf(HoldLeft)) && (HoldRight == null || !bone.IsChildOf(HoldRight)))
                {
                    bones.Add(bone);
                }
            }

            return bones.ToArray();
        }

        /// <summary>
        /// The bones a whole-body action takes over besides the hips (placed by their root-space pose): every bone below the
        /// hips, not the hands' item displays.
        /// </summary>
        public Transform[] WholeBodyBones()
        {
            List<Transform> bones = new();
            foreach (Transform bone in _bones)
            {
                if (bone != Hips && bone.IsChildOf(Hips) && bone != HoldLeft && bone != HoldRight
                    && (HoldLeft == null || !bone.IsChildOf(HoldLeft)) && (HoldRight == null || !bone.IsChildOf(HoldRight)))
                {
                    bones.Add(bone);
                }
            }

            return bones.ToArray();
        }

        private Transform Bone(string boneName)
        {
            return _boneIndex.TryGetValue(boneName, out int index) ? _bones[index] : null;
        }

        private static Transform FindDeep(Transform parent, string childName)
        {
            if (parent.name == childName)
            {
                return parent;
            }

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
