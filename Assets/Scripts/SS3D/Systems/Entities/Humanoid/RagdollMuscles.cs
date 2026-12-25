using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The ragdoll's joints as PhysX runs them (the owner, 2026-12-15): soft limits, so a limb slows into the end of its range
    /// instead of stopping dead, and a weak SLERP drive toward NASA's neutral body posture (knees and elbows a little bent, hips
    /// a little flexed, shoulders forward, feet relaxed), which gravity easily beats. The drive fades to nothing over a few
    /// seconds of ragdoll, faster once the body stops moving. A body shoved over while conscious first throws its arms out toward
    /// the fall (<see cref="Activate"/>'s brace). All of that is the joints' own settings: nothing pushes the limbs frame by frame.
    /// Once the whole body has lain still a moment its bones go kinematic (<see cref="IsResting"/>): a body lying with a limb
    /// pressed past its joint limit trembles too much for PhysX ever to sleep it. <see cref="Wake"/> hands them back to physics;
    /// <see cref="Ragdoll.ServerWakeRagdoll"/> calls it before anything pushes the body.
    /// <para>
    /// The prefab's joints are <see cref="CharacterJoint"/>s, which have no drive; <see cref="Build"/> swaps each for a
    /// <see cref="ConfigurableJoint"/> with the same axes, limits and anchors, while the bones still hold the prefab's pose
    /// that the limits were set up around.
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class RagdollMuscles
    {
        /// <summary>Which way a braced body is falling, in its own frame.</summary>
        public enum BraceSide
        {
            Forward = 0,
            Back = 1,
            Left = 2,
            Right = 3,
        }

        /// <summary>
        /// The neutral body posture as humanoid muscle values (-1 to 1 across each muscle's range; 0 is the middle). A name
        /// without a side sets both sides.
        /// </summary>
        private static readonly (string Muscle, float Value)[] NeutralPosture =
        {
            ("Spine Front-Back", 0.1f),
            ("Chest Front-Back", 0.1f),
            ("Head Nod Down-Up", 0.15f),
            ("Shoulder Front-Back", 0.3f),
            ("Arm Down-Up", -0.1f),
            ("Arm Front-Back", 0.35f),
            ("Forearm Stretch", 0.5f),
            ("Upper Leg Front-Back", 0.3f),
            ("Upper Leg In-Out", 0.1f),
            ("Lower Leg Stretch", 0.6f),
            ("Foot Up-Down", -0.25f),
        };

        /// <summary>The arms reaching out to catch a fall, per <see cref="BraceSide"/>, over the neutral posture.</summary>
        private static readonly (string Muscle, float Value)[][] BracePoses =
        {
            new[] { ("Shoulder Front-Back", 0.6f), ("Arm Front-Back", 0.95f), ("Arm Down-Up", 0.15f), ("Forearm Stretch", 0.8f) },
            new[] { ("Arm Front-Back", -0.6f), ("Arm Down-Up", -0.3f), ("Forearm Stretch", 0.7f) },
            new[] { ("Left Arm Down-Up", 0.5f), ("Left Arm Front-Back", 0.3f), ("Left Forearm Stretch", 0.8f), ("Right Arm Front-Back", 0.6f) },
            new[] { ("Right Arm Down-Up", 0.5f), ("Right Arm Front-Back", 0.3f), ("Right Forearm Stretch", 0.8f), ("Left Arm Front-Back", 0.6f) },
        };

        /// <summary>The joints a plank fall holds straight: the legs and the spine.</summary>
        private static readonly HumanBodyBones[] TrunkBones =
        {
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest,
        };

        private static readonly HumanBodyBones[] ArmBones =
        {
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
        };

        /// <summary>
        /// A shock's clench at full, N·m per radian per kg of the limb: the arms snap up and the legs and spine lock straight,
        /// against gravity, so a body lying down visibly jerks.
        /// </summary>
        private const float ShockSpringPerKg = 60f;

        /// <summary>Kept low so a clench snaps rather than eases in.</summary>
        private const float ShockDamperPerKg = 1f;

        /// <summary>How far toward the clench the tremor's other beat holds (0 neutral, 1 the full clench).</summary>
        private const float ShockFlutterShare = 0.55f;

        [Header("Soft limits")]
        [Tooltip("Spring past a joint's limit, N·m per radian per kg of the limb: slows it into the end of its range.")]
        [SerializeField]
        private float _limitSpringPerKg = 40f;

        [Tooltip("Damping past a joint's limit, N·m·s per radian per kg of the limb.")]
        [SerializeField]
        private float _limitDamperPerKg = 12f;

        [Header("Neutral posture drive")]
        [Tooltip("SLERP drive spring toward the neutral posture, N·m per radian per kg of the limb. Keep it under gravity's pull.")]
        [SerializeField]
        private float _driveSpringPerKg = 1.5f;

        [Tooltip("SLERP drive damping, N·m·s per radian per kg of the limb.")]
        [SerializeField]
        private float _driveDamperPerKg = 0.25f;

        [Tooltip("The drive fades from full to nothing over this many seconds of ragdoll.")]
        [SerializeField]
        private float _fadeSeconds = 2.5f;

        [Tooltip("Once the hips move slower than this (m/s) the fade runs this many times faster.")]
        [SerializeField]
        private float _settleSpeed = 0.2f;

        [SerializeField]
        private float _settledFadeScale = 3f;

        [Header("Brace (a shoved, conscious body)")]
        [Tooltip("How long the arms reach out to catch the fall, seconds.")]
        [SerializeField]
        private float _braceSeconds = 0.45f;

        [Tooltip("The arms' drive spring while bracing, N·m per radian per kg: strong enough to get them out in time.")]
        [SerializeField]
        private float _braceSpringPerKg = 30f;

        [SerializeField]
        private float _braceDamperPerKg = 1.5f;

        [Header("Plank (a shove, half the time)")]
        [Tooltip("While bracing, a plank fall holds the legs and spine straight with this spring, N·m per radian per kg.")]
        [SerializeField]
        private float _plankSpringPerKg = 150f;

        [SerializeField]
        private float _plankDamperPerKg = 4f;

        [Header("Rest")]
        [Tooltip("The bones go kinematic once every part has moved slower than this (m/s) for Still Seconds.")]
        [SerializeField]
        private float _stillSpeed = 0.08f;

        [Tooltip("And turned slower than this, rad/s. Loose on purpose: a limb pressed past its limit trembles at about 1 rad/s.")]
        [SerializeField]
        private float _stillSpin = 3f;

        [Tooltip("A part may twitch faster than that while it stays this near where it last was still (metres): on a deck in flight a light limb never quite stops.")]
        [SerializeField]
        private float _twitchMetres = 0.05f;

        [Tooltip("And turned no further than this from it, degrees.")]
        [SerializeField]
        private float _twitchDegrees = 45f;

        [SerializeField]
        private float _stillSeconds = 1.5f;

        private ConfigurableJoint[] _joints = Array.Empty<ConfigurableJoint>();
        private float[] _masses = Array.Empty<float>();
        private bool[] _isArm = Array.Empty<bool>();
        private bool[] _isTrunk = Array.Empty<bool>();
        private bool _plank;
        private Quaternion[] _neutral = Array.Empty<Quaternion>();
        private Quaternion[][] _brace = Array.Empty<Quaternion[]>();
        private Quaternion[] _shock = Array.Empty<Quaternion>();
        private Quaternion[] _shockFlutter = Array.Empty<Quaternion>();
        private float _shockClench;
        private Rigidbody[] _bodies = Array.Empty<Rigidbody>();
        private Vector3[] _stillPositions = Array.Empty<Vector3>();
        private Quaternion[] _stillRotations = Array.Empty<Quaternion>();
        private BodyPhysics _physics;
        private float _tension;
        private float _braceLeft;
        private float _stillFor;
        private bool _built;

        /// <summary>The swapped joints, for code that changes their limits for a while (a shock).</summary>
        public IReadOnlyList<ConfigurableJoint> Joints => _joints;

        /// <summary>How strong the posture drive is now: 1 when the ragdoll starts, 0 once it has faded.</summary>
        public float Tension => _tension;

        /// <summary>True while the arms reach out to catch a fall.</summary>
        public bool IsBracing => _braceLeft > 0f;

        /// <summary>The body has lain still and its bones are kinematic until <see cref="Wake"/>.</summary>
        public bool IsResting => _physics != null && _physics.IsResting;

        /// <summary>
        /// Swaps the character joints on <paramref name="parts"/> for configurable ones and aims their drives at the neutral
        /// posture. Call once, while the bones are in the prefab's pose (Awake). <paramref name="physics"/> holds the bones still
        /// or hands them to physics from here on.
        /// </summary>
        public void Build(BodyPhysics physics, Transform[] parts, Animator animator)
        {
            if (_built || parts == null)
            {
                return;
            }

            _built = true;
            _physics = physics;
            HashSet<Transform> arms = BoneSet(animator, ArmBones);
            HashSet<Transform> trunk = BoneSet(animator, TrunkBones);

            List<ConfigurableJoint> joints = new();
            List<float> masses = new();
            List<bool> isArm = new();
            List<bool> isTrunk = new();
            List<Quaternion> rests = new();
            List<Rigidbody> bodies = new();
            foreach (Transform part in parts)
            {
                if (part == null)
                {
                    continue;
                }

                if (part.TryGetComponent(out Rigidbody body))
                {
                    bodies.Add(body);
                }

                if (!part.TryGetComponent(out CharacterJoint old) || old.connectedBody == null)
                {
                    continue;
                }

                rests.Add(RelativeRotation(part, old.connectedBody.transform));
                joints.Add(Swap(old));
                masses.Add(body != null ? body.mass : 1f);
                isArm.Add(arms.Contains(part));
                isTrunk.Add(trunk.Contains(part));
            }

            _joints = joints.ToArray();
            _masses = masses.ToArray();
            _isArm = isArm.ToArray();
            _isTrunk = isTrunk.ToArray();
            _bodies = bodies.ToArray();
            _stillPositions = new Vector3[_bodies.Length];
            _stillRotations = new Quaternion[_bodies.Length];
            _physics.SetBones(_bodies);
            _neutral = ToJointSpace(PoseTargets(animator, _joints, rests, NeutralPosture, null), rests);
            _brace = new Quaternion[BracePoses.Length][];
            for (int pose = 0; pose < BracePoses.Length; pose++)
            {
                _brace[pose] = ToJointSpace(PoseTargets(animator, _joints, rests, NeutralPosture, BracePoses[pose]), rests);
            }

            // A shock's clench: the arms thrown up and out as a forward brace throws them, the legs and spine locked straight
            // (the prefab's rest), the rest as neutral.
            _shock = new Quaternion[_joints.Length];
            _shockFlutter = new Quaternion[_joints.Length];
            Quaternion[] thrown = _brace[(int)BraceSide.Forward];
            for (int i = 0; i < _joints.Length; i++)
            {
                _shock[i] = _isArm[i] ? thrown[i] : _isTrunk[i] ? Quaternion.identity : _neutral[i];
                _shockFlutter[i] = Quaternion.Slerp(_neutral[i], _shock[i], ShockFlutterShare);
            }

            for (int i = 0; i < _joints.Length; i++)
            {
                ConfigurableJoint joint = _joints[i];
                joint.angularXLimitSpring = LimitSpring(_masses[i]);
                joint.angularYZLimitSpring = LimitSpring(_masses[i]);
                joint.rotationDriveMode = RotationDriveMode.Slerp;
                joint.targetRotation = _neutral[i];
            }

            SetTension(0f);
        }

        /// <summary>
        /// The ragdoll starts on the physics peer: the posture drive at full strength, fading from here. A body that
        /// <paramref name="brace"/>s throws its arms out toward the fall first (<paramref name="side"/>); a
        /// <paramref name="plank"/> one also holds its legs and spine straight meanwhile, so it goes over in one piece.
        /// </summary>
        public void Activate(bool brace = false, BraceSide side = BraceSide.Forward, bool plank = false)
        {
            Wake();
            _braceLeft = brace ? _braceSeconds : 0f;
            _plank = brace && plank;
            for (int i = 0; i < _joints.Length; i++)
            {
                if (_joints[i] != null)
                {
                    // The rest pose (identity) is the prefab's: legs and spine straight.
                    _joints[i].targetRotation = brace && _isArm[i] ? _brace[(int)side][i]
                        : _plank && _isTrunk[i] ? Quaternion.identity
                        : _neutral[i];
                }
            }

            SetTension(1f);
        }

        /// <summary>
        /// A shock's pull this physics step, on the physics peer: 0 lets the limbs go, 1 clenches the body at
        /// <see cref="ShockSpringPerKg"/> (arms up, legs and spine straight), and more clenches it harder.
        /// <paramref name="flutter"/> aims at a half clench instead, the tremor's other beat.
        /// </summary>
        public void SetShockClench(float clench, bool flutter)
        {
            clench = Mathf.Max(0f, clench);
            if (clench <= 0f && _shockClench <= 0f)
            {
                return;
            }

            for (int i = 0; i < _joints.Length; i++)
            {
                if (_joints[i] != null)
                {
                    _joints[i].targetRotation = clench > 0f ? (flutter ? _shockFlutter[i] : _shock[i]) : _neutral[i];
                }
            }

            _shockClench = clench;
            SetTension(_tension);
        }

        /// <summary>Which <see cref="BraceSide"/> a fall along <paramref name="fall"/> is, for a body facing <paramref name="bodyRotation"/>.</summary>
        public static BraceSide SideOf(Vector3 fall, Quaternion bodyRotation)
        {
            Vector3 local = Quaternion.Inverse(bodyRotation) * fall;
            if (Mathf.Abs(local.x) > Mathf.Abs(local.z))
            {
                return local.x < 0f ? BraceSide.Left : BraceSide.Right;
            }

            return local.z >= 0f ? BraceSide.Forward : BraceSide.Back;
        }

        /// <summary>
        /// Each ragdoll frame on the physics peer: ends the brace, fades the drive (faster once the hips have settled), and rests
        /// the body once it has lain still on <paramref name="deck"/>, the frame of the grid it is on.
        /// </summary>
        public void Tick(float dt, float hipsSpeed, in GridFrame deck = default)
        {
            if (_braceLeft > 0f)
            {
                _braceLeft -= dt;
                if (_braceLeft <= 0f)
                {
                    _plank = false;
                    for (int i = 0; i < _joints.Length; i++)
                    {
                        if (_joints[i] != null)
                        {
                            _joints[i].targetRotation = _shockClench > 0f ? _shock[i] : _neutral[i];
                        }
                    }

                    SetTension(_tension);
                }

                return;
            }

            if (_tension > 0f && _fadeSeconds > 0f)
            {
                float rate = hipsSpeed < _settleSpeed ? _settledFadeScale : 1f;
                SetTension(Mathf.Max(0f, _tension - (dt * rate / _fadeSeconds)));
                return;
            }

            TickRest(dt, deck);
        }

        /// <summary>
        /// The body no longer rests: its bones go back under physics, still, unless something else holds them (a stow;
        /// <see cref="BodyPhysics"/>).
        /// </summary>
        public void Wake()
        {
            _stillFor = 0f;
            if (_physics != null)
            {
                _physics.SetResting(false);
            }
        }

        private void TickRest(float dt, in GridFrame deck)
        {
            if (IsResting || _bodies.Length == 0)
            {
                return;
            }

            bool still = true;
            for (int i = 0; i < _bodies.Length; i++)
            {
                Rigidbody body = _bodies[i];
                if (body == null)
                {
                    continue;
                }

                // A bone someone else made kinematic (a get-up starting) means the ragdoll is not this class's to rest.
                if (body.isKinematic)
                {
                    _stillFor = 0f;
                    return;
                }

                Vector3 position = deck.PointToLocal(body.position);
                Quaternion rotation = deck.RotationToLocal(body.rotation);
                bool slow = body.linearVelocity.sqrMagnitude <= _stillSpeed * _stillSpeed
                    && body.angularVelocity.sqrMagnitude <= _stillSpin * _stillSpin;
                if (!slow && _stillFor > 0f && (position - _stillPositions[i]).sqrMagnitude <= _twitchMetres * _twitchMetres
                    && Quaternion.Angle(rotation, _stillRotations[i]) <= _twitchDegrees)
                {
                    continue;
                }

                still &= slow;
                _stillPositions[i] = position;
                _stillRotations[i] = rotation;
            }

            if (!still)
            {
                _stillFor = 0f;
                return;
            }

            _stillFor += dt;
            if (_stillFor < _stillSeconds)
            {
                return;
            }

            foreach (Rigidbody body in _bodies)
            {
                if (body != null)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            _physics.SetResting(true);
        }

        private void SetTension(float tension)
        {
            _tension = tension;
            float strength = tension * tension; // eased, so most of the hold goes early while the body is still falling
            for (int i = 0; i < _joints.Length; i++)
            {
                if (_joints[i] == null)
                {
                    continue;
                }

                bool bracing = _braceLeft > 0f && _isArm[i];
                bool planking = _braceLeft > 0f && _plank && _isTrunk[i];
                float spring = bracing ? _braceSpringPerKg : planking ? _plankSpringPerKg : _driveSpringPerKg * strength;
                float damper = bracing ? _braceDamperPerKg : planking ? _plankDamperPerKg : _driveDamperPerKg * strength;
                if (_shockClench > 0f)
                {
                    spring = Mathf.Max(spring, ShockSpringPerKg * _shockClench);
                    damper = Mathf.Max(damper, ShockDamperPerKg * _shockClench);
                }

                _joints[i].slerpDrive = new JointDrive
                {
                    positionSpring = spring * _masses[i],
                    positionDamper = damper * _masses[i],
                    maximumForce = float.MaxValue,
                };
            }
        }

        private static HashSet<Transform> BoneSet(Animator animator, HumanBodyBones[] bones)
        {
            HashSet<Transform> set = new();
            if (animator == null || !animator.isHuman)
            {
                return set;
            }

            foreach (HumanBodyBones bone in bones)
            {
                Transform transform = animator.GetBoneTransform(bone);
                if (transform != null)
                {
                    set.Add(transform);
                }
            }

            return set;
        }

        private SoftJointLimitSpring LimitSpring(float mass) => new()
        {
            spring = _limitSpringPerKg * mass,
            damper = _limitDamperPerKg * mass,
        };

        /// <summary>A configurable joint in the character joint's place: twist is X, swing 1 is Y, swing 2 is Z.</summary>
        private static ConfigurableJoint Swap(CharacterJoint old)
        {
            GameObject owner = old.gameObject;
            Rigidbody connected = old.connectedBody;
            Vector3 axis = old.axis;
            Vector3 swingAxis = old.swingAxis;
            Vector3 anchor = old.anchor;
            Vector3 connectedAnchor = old.connectedAnchor;
            bool autoConnected = old.autoConfigureConnectedAnchor;
            SoftJointLimit lowTwist = Hard(old.lowTwistLimit);
            SoftJointLimit highTwist = Hard(old.highTwistLimit);
            SoftJointLimit swing1 = Hard(old.swing1Limit);
            SoftJointLimit swing2 = Hard(old.swing2Limit);
            bool projection = old.enableProjection;
            float projectionDistance = old.projectionDistance;
            float projectionAngle = old.projectionAngle;
            float breakForce = old.breakForce;
            float breakTorque = old.breakTorque;
            bool collision = old.enableCollision;
            bool preprocessing = old.enablePreprocessing;
            float massScale = old.massScale;
            float connectedMassScale = old.connectedMassScale;
            UnityEngine.Object.DestroyImmediate(old);

            ConfigurableJoint joint = owner.AddComponent<ConfigurableJoint>();
            joint.axis = axis;
            joint.secondaryAxis = swingAxis;
            joint.anchor = anchor;
            joint.autoConfigureConnectedAnchor = autoConnected;
            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = lowTwist;
            joint.highAngularXLimit = highTwist;
            joint.angularYLimit = swing1;
            joint.angularZLimit = swing2;
            joint.projectionMode = projection ? JointProjectionMode.PositionAndRotation : JointProjectionMode.None;
            joint.projectionDistance = projectionDistance;
            joint.projectionAngle = projectionAngle;
            joint.breakForce = breakForce;
            joint.breakTorque = breakTorque;
            joint.enableCollision = collision;
            joint.enablePreprocessing = preprocessing;
            joint.massScale = massScale;
            joint.connectedMassScale = connectedMassScale;
            // Connected last: the joint takes the bones' pose now as the rest its limits and target are measured from.
            joint.connectedBody = connected;
            if (!autoConnected)
            {
                joint.connectedAnchor = connectedAnchor;
            }

            return joint;
        }

        /// <summary>A soft limit gets its give from the limit spring; bounce off it would undo that.</summary>
        private static SoftJointLimit Hard(SoftJointLimit limit)
        {
            limit.bounciness = 0f;
            return limit;
        }

        private static Quaternion RelativeRotation(Transform part, Transform connected) =>
            Quaternion.Inverse(connected.rotation) * part.rotation;

        private Quaternion[] ToJointSpace(Quaternion[] targets, List<Quaternion> rests)
        {
            Quaternion[] result = new Quaternion[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                result[i] = JointSpaceTarget(_joints[i], targets[i], rests[i]);
            }

            return result;
        }

        /// <summary>
        /// Each joint's rotation from its connected body in a posture given as muscle values (<paramref name="overrides"/> on top
        /// of <paramref name="posture"/>): the avatar is posed, read, and put back as it was. A rig without a human avatar keeps
        /// its rest pose as the target.
        /// </summary>
        private static Quaternion[] PoseTargets(Animator animator, ConfigurableJoint[] joints, List<Quaternion> rests,
            (string Muscle, float Value)[] posture, (string Muscle, float Value)[] overrides)
        {
            Quaternion[] targets = rests.ToArray();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                return targets;
            }

            Transform root = animator.transform;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            Vector3[] positions = new Vector3[all.Length];
            Quaternion[] rotations = new Quaternion[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                positions[i] = all[i].localPosition;
                rotations[i] = all[i].localRotation;
            }

            try
            {
                HumanPoseHandler handler = new(animator.avatar, root);
                HumanPose pose = default;
                handler.GetHumanPose(ref pose);
                Array.Clear(pose.muscles, 0, pose.muscles.Length);
                SetMuscles(pose.muscles, posture);
                if (overrides != null)
                {
                    SetMuscles(pose.muscles, overrides);
                }

                handler.SetHumanPose(ref pose);
                handler.Dispose();
                for (int i = 0; i < joints.Length; i++)
                {
                    targets[i] = RelativeRotation(joints[i].transform, joints[i].connectedBody.transform);
                }
            }
            finally
            {
                for (int i = 0; i < all.Length; i++)
                {
                    all[i].localPosition = positions[i];
                    all[i].localRotation = rotations[i];
                }
            }

            return targets;
        }

        private static void SetMuscles(float[] muscles, (string Muscle, float Value)[] values)
        {
            string[] names = HumanTrait.MuscleName;
            for (int m = 0; m < names.Length; m++)
            {
                foreach ((string muscle, float value) in values)
                {
                    if (names[m] == muscle || names[m] == "Left " + muscle || names[m] == "Right " + muscle)
                    {
                        muscles[m] = value;
                    }
                }
            }
        }

        /// <summary>
        /// <see cref="ConfigurableJoint.targetRotation"/> for a rotation from the connected body (<paramref name="target"/>),
        /// given the one the joint started at (<paramref name="rest"/>): the drive's target lives in the joint's own axes.
        /// </summary>
        private static Quaternion JointSpaceTarget(ConfigurableJoint joint, Quaternion target, Quaternion rest)
        {
            Vector3 right = joint.axis;
            Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;
            Quaternion jointSpace = Quaternion.LookRotation(forward, up);
            return Quaternion.Inverse(jointSpace) * (Quaternion.Inverse(target) * rest) * jointSpace;
        }
    }
}
