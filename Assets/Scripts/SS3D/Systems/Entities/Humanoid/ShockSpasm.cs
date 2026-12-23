using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The clock and the physics of a body's electric shock (<see cref="Ragdoll.ServerShock"/> starts it). Stiff, the muscles
    /// clench the body (arms up, legs and spine locked, elbows and knees straight) and it shudders between a full and a half
    /// clench; limp, it jerks back into the clench now and then, less often and less hard as the shock fades. Random kicks on
    /// every limb roughen both. Every peer keeps the clock; only the one that moves the bones ticks the physics. The clock
    /// reads the time it is given (<see cref="Ragdoll"/> passes <see cref="Time.time"/>), so a test can step it.
    /// </summary>
    internal sealed class ShockSpasm
    {
        /// <summary>
        /// How hard the convulsion is, as a multiple of its first tuning: the clench's spring and the random kicks both scale by
        /// it (the owner, 2026-12-20: "like 4x stronger").
        /// </summary>
        private const float Scale = 4f;

        /// <summary>A kicked part slides no faster than this (m/s), so a strong spasm thrashes in place instead of skating off.</summary>
        private const float MaxSlideSpeed = 3f;

        /// <summary>A kicked part rises no faster than this (m/s): the body jumps off the floor, but doesn't launch.</summary>
        private const float MaxRiseSpeed = 2.5f;

        /// <summary>Elbows and knees are held within this many degrees of straight while stiff.</summary>
        private const float LockDegrees = 3f;

        /// <summary>Random spin per physics step on each limb while stiff (rad/s, velocity change).</summary>
        private const float KickSpin = 2.6f;

        /// <summary>Random shove per physics step on each limb while stiff (m/s, velocity change).</summary>
        private const float KickShove = 0.35f;

        /// <summary>How much of the stiff spasm's kick is left when the limbs let go; it fades from there to nothing.</summary>
        private const float TwitchShare = 0.45f;

        /// <summary>The stiff clench's tremor, beats a second: the body shudders between a full and a half clench.</summary>
        private const float TremorHz = 9f;

        /// <summary>Once limp, a jerk comes this often at first (seconds), spreading out to <see cref="JerkSlowSeconds"/> as it fades.</summary>
        private const float JerkFastSeconds = 0.16f;

        private const float JerkSlowSeconds = 0.7f;

        /// <summary>How long each jerk's clench holds (seconds): one sharp snap, then limp again.</summary>
        private const float JerkSeconds = 0.07f;

        /// <summary>A second start this soon is the same shock: on a host its RPC can arrive twice (seconds).</summary>
        private const float RepeatSeconds = 0.05f;

        private static readonly HumanBodyBones[] LockedBones =
        {
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
        };

        private ConfigurableJoint[] _lockJoints;
        private SoftJointLimit[] _savedLimits;
        private bool _limbsLocked;
        private float _start = -1f;
        private float _stiffSeconds;
        private float _jitterSeconds;
        private float _jerkWait;
        private float _jerkLeft;

        /// <summary>True while any part of the shock (spasm, twitch or shake) still runs.</summary>
        public bool IsRunning => _start >= 0f;

        public float StiffSeconds => _stiffSeconds;

        /// <summary>Starts the shock's clock. False when it is the shock that just started, heard twice.</summary>
        public bool TryBegin(float stiffSeconds, float jitterSeconds, float now)
        {
            if (IsRunning && now - _start < RepeatSeconds)
            {
                return false;
            }

            _start = now;
            _jerkWait = 0f;
            _jerkLeft = 0f;
            _stiffSeconds = Mathf.Max(0.1f, stiffSeconds);
            _jitterSeconds = Mathf.Max(_stiffSeconds + 0.1f, jitterSeconds);
            return true;
        }

        /// <summary>0–1 how hard the shock still shakes the body: full while stiff, then fading to nothing.</summary>
        public float Strength(float now, out bool stiff)
        {
            stiff = false;
            if (!IsRunning)
            {
                return 0f;
            }

            float elapsed = now - _start;
            if (elapsed >= _jitterSeconds)
            {
                _start = -1f;
                return 0f;
            }

            if (elapsed < _stiffSeconds)
            {
                stiff = true;
                return 1f;
            }

            return 1f - ((elapsed - _stiffSeconds) / (_jitterSeconds - _stiffSeconds));
        }

        /// <summary>
        /// Physics step. <paramref name="down"/>: the body is a ragdoll that this peer moves, awake; otherwise the limbs and
        /// muscles are let go.
        /// </summary>
        public void Tick(float now, bool down, RagdollMuscles muscles, Animator animator, Transform[] parts)
        {
            float strength = Strength(now, out bool stiff);
            SetLimbsLocked(stiff && down, animator);
            if (strength <= 0f || !down)
            {
                muscles.SetShockClench(0f, false);
                return;
            }

            float clench = Clench(stiff, strength, now - _start, Time.fixedDeltaTime, out bool flutter);
            muscles.SetShockClench(clench * Scale, flutter);
            float kick = stiff ? 1f : clench > 0f ? TwitchShare * strength : 0f;
            if (kick > 0f)
            {
                Kick(parts, kick * Scale);
            }
        }

        /// <summary>How hard the muscles clench this physics step: held while stiff, a short snap every so often once limp.</summary>
        private float Clench(bool stiff, float strength, float elapsed, float dt, out bool flutter)
        {
            if (stiff)
            {
                flutter = Mathf.FloorToInt(elapsed * TremorHz * 2f) % 2 == 1;
                return 1f;
            }

            flutter = false;
            _jerkWait -= dt;
            if (_jerkWait <= 0f)
            {
                _jerkWait = Mathf.Lerp(JerkSlowSeconds, JerkFastSeconds, strength) * Random.Range(0.75f, 1.25f);
                _jerkLeft = JerkSeconds;
            }

            if (_jerkLeft <= 0f)
            {
                return 0f;
            }

            _jerkLeft -= dt;
            return Mathf.Lerp(0.4f, 1f, strength);
        }

        /// <summary>
        /// A fresh random kick on every limb, every physics step: it mostly cancels out, so the body shakes in place. The heavy
        /// hips and spine get less, so it's the limbs that thrash.
        /// </summary>
        private static void Kick(Transform[] parts, float kick)
        {
            foreach (Transform part in parts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic)
                {
                    continue;
                }

                float share = body.mass >= 10f ? 0.35f : 1f;
                body.AddTorque(Random.onUnitSphere * (KickSpin * kick * share), ForceMode.VelocityChange);
                body.AddForce(Random.onUnitSphere * (KickShove * kick * share), ForceMode.VelocityChange);
                body.linearVelocity = CapVelocity(body.linearVelocity);
            }
        }

        /// <summary>The kicks add up step after step; this keeps a part's slide and rise in bounds (a fall is left alone).</summary>
        private static Vector3 CapVelocity(Vector3 velocity)
        {
            Vector3 flat = Vector3.ClampMagnitude(new Vector3(velocity.x, 0f, velocity.z), MaxSlideSpeed);
            return new Vector3(flat.x, Mathf.Min(velocity.y, MaxRiseSpeed), flat.z);
        }

        /// <summary>Locks the elbows and knees straight, or gives them their normal range back.</summary>
        private void SetLimbsLocked(bool locked, Animator animator)
        {
            if (locked == _limbsLocked || (locked && !CacheLockJoints(animator)))
            {
                return;
            }

            _limbsLocked = locked;
            for (int i = 0; i < _lockJoints.Length; i++)
            {
                ConfigurableJoint joint = _lockJoints[i];
                if (joint == null)
                {
                    continue;
                }

                if (locked)
                {
                    _savedLimits[i * 3] = joint.lowAngularXLimit;
                    _savedLimits[(i * 3) + 1] = joint.highAngularXLimit;
                    _savedLimits[(i * 3) + 2] = joint.angularYLimit;
                    joint.lowAngularXLimit = WithAngle(joint.lowAngularXLimit, -LockDegrees);
                    joint.highAngularXLimit = WithAngle(joint.highAngularXLimit, LockDegrees);
                    joint.angularYLimit = WithAngle(joint.angularYLimit, LockDegrees);
                }
                else
                {
                    joint.lowAngularXLimit = _savedLimits[i * 3];
                    joint.highAngularXLimit = _savedLimits[(i * 3) + 1];
                    joint.angularYLimit = _savedLimits[(i * 3) + 2];
                }
            }
        }

        private bool CacheLockJoints(Animator animator)
        {
            if (_lockJoints != null)
            {
                return _lockJoints.Length > 0;
            }

            List<ConfigurableJoint> joints = new();
            if (animator != null && animator.isHuman)
            {
                foreach (HumanBodyBones bone in LockedBones)
                {
                    Transform boneTransform = animator.GetBoneTransform(bone);
                    if (boneTransform != null && boneTransform.TryGetComponent(out ConfigurableJoint joint))
                    {
                        joints.Add(joint);
                    }
                }
            }

            _lockJoints = joints.ToArray();
            _savedLimits = new SoftJointLimit[_lockJoints.Length * 3];
            return _lockJoints.Length > 0;
        }

        private static SoftJointLimit WithAngle(SoftJointLimit limit, float degrees)
        {
            limit.limit = degrees;
            return limit;
        }
    }
}
