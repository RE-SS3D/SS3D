using FishNet.Object;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// An electric shock (/tg/ <c>electrocute_act</c>): the body drops at once and spasms, elbows and knees locked
    /// straight and every limb kicking, for the stiff part (/tg/'s two seconds of stun before the floor); then the limbs
    /// let go and it keeps twitching, fading, until it gets up; and once up it keeps shaking, fading out, until the whole
    /// jitter runs out (/tg/'s 20 s <c>adjust_jitter</c>). The server tells every peer when it started: the physics
    /// authority moves the bones while the body is down, and every peer shakes its own animated body once it's up.
    /// </summary>
    public partial class Ragdoll
    {
        /// <summary>Elbows and knees are held within this many degrees of straight while stiff.</summary>
        private const float ShockLockDegrees = 3f;

        /// <summary>Random spin per physics step on each limb while stiff (rad/s, velocity change).</summary>
        private const float ShockJitterSpin = 2.6f;

        /// <summary>Random shove per physics step on each limb while stiff (m/s, velocity change).</summary>
        private const float ShockJitterShove = 0.35f;

        /// <summary>How much of the stiff spasm's kick is left when the limbs let go; it fades from there to nothing.</summary>
        private const float ShockTwitchShare = 0.45f;

        private static readonly HumanBodyBones[] ShockLockedBones =
        {
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
        };

        private CharacterJoint[] _shockJoints;
        private SoftJointLimit[] _shockSavedLimits;
        private bool _shockLimbsLocked;
        private float _shockStart = -1f;
        private float _shockStiffSeconds;
        private float _shockJitterSeconds;
        private ShockJitterView _shockView;

        /// <summary>True while any part of the shock (spasm, twitch or shake) still runs on this peer.</summary>
        public bool IsShockJittering => _shockStart >= 0f;

        /// <summary>
        /// Floors the body for at least <paramref name="knockdownSeconds"/>. It spasms stiff for
        /// <paramref name="stiffSeconds"/>, and twitches or shakes, fading, until <paramref name="jitterSeconds"/>.
        /// </summary>
        [Server]
        public void ServerShock(float knockdownSeconds, float stiffSeconds, float jitterSeconds)
        {
            if (_deathRagdoll)
            {
                return;
            }

            ServerKnockdownAtLeast(knockdownSeconds);
            RpcShock(stiffSeconds, jitterSeconds, _presentation);
        }

        // RunLocally: the server moves the bones of a body nobody owns. On a host the call can arrive twice; FeelShock
        // ignores the repeat.
        [ObserversRpc(RunLocally = true)]
        private void RpcShock(float stiffSeconds, float jitterSeconds, BodyPresentationState presentation)
        {
            if (this == null)
            {
                return;
            }

            // The body timeline's presentation event may land after this RPC, and a spasm on still-kinematic bones is lost.
            if (presentation != BodyPresentationState.Locomotion && presentation != _presentation && !IsServerInitialized)
            {
                ApplyPresentation(presentation, false);
            }

            FeelShock(stiffSeconds, jitterSeconds);
        }

        private void FeelShock(float stiffSeconds, float jitterSeconds)
        {
            if (_shockStart >= 0f && Time.time - _shockStart < 0.05f)
            {
                return;
            }

            // Human.prefab ships this component disabled until something needs its updates.
            enabled = true;
            _shockStart = Time.time;
            _shockStiffSeconds = Mathf.Max(0.1f, stiffSeconds);
            _shockJitterSeconds = Mathf.Max(_shockStiffSeconds + 0.1f, jitterSeconds);
            // The standing shake is only something to look at: a dedicated server has nobody to show it to.
            if (!IsClientInitialized)
            {
                return;
            }

            if (_shockView == null && !TryGetComponent(out _shockView))
            {
                _shockView = gameObject.AddComponent<ShockJitterView>();
            }

            EnsureAnimatorCached();
            _shockView.Begin(this, _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Hips) : _hips);
        }

        /// <summary>0–1 how hard the shock still shakes the body: full while stiff, then fading to nothing.</summary>
        internal float ShockStrength(out bool stiff)
        {
            stiff = false;
            if (_shockStart < 0f)
            {
                return 0f;
            }

            float elapsed = Time.time - _shockStart;
            if (elapsed >= _shockJitterSeconds)
            {
                _shockStart = -1f;
                return 0f;
            }

            if (elapsed < _shockStiffSeconds)
            {
                stiff = true;
                return 1f;
            }

            return 1f - ((elapsed - _shockStiffSeconds) / (_shockJitterSeconds - _shockStiffSeconds));
        }

        /// <summary>True while the animator drives the bones (standing, or crawling Downed): the shake is a visual offset then.</summary>
        internal bool IsAnimatorPosed => _currentState == RagdollState.Walking;

        /// <summary>Physics step: the spasm and twitch, on the physics authority while the body is down.</summary>
        private void TickShockSpasm()
        {
            float strength = ShockStrength(out bool stiff);
            bool down = _currentState == RagdollState.Ragdoll && IsRagdollPhysicsAuthority();
            SetShockLimbsLocked(stiff && down);
            if (strength <= 0f || !down)
            {
                return;
            }

            float kick = stiff ? 1f : ShockTwitchShare * strength;
            foreach (Transform part in _ragdollParts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic)
                {
                    continue;
                }

                // A fresh random kick every physics step: it mostly cancels out, so the body shakes in place.
                // The heavy hips and spine get less, so it's the limbs that thrash.
                float share = body.mass >= 10f ? 0.35f : 1f;
                body.AddTorque(Random.onUnitSphere * (ShockJitterSpin * kick * share), ForceMode.VelocityChange);
                body.AddForce(Random.onUnitSphere * (ShockJitterShove * kick * share), ForceMode.VelocityChange);
            }
        }

        /// <summary>Locks the elbows and knees straight, or gives them their normal range back.</summary>
        private void SetShockLimbsLocked(bool locked)
        {
            if (locked == _shockLimbsLocked || (locked && !CacheShockJoints()))
            {
                return;
            }

            _shockLimbsLocked = locked;
            for (int i = 0; i < _shockJoints.Length; i++)
            {
                CharacterJoint joint = _shockJoints[i];
                if (joint == null)
                {
                    continue;
                }

                if (locked)
                {
                    _shockSavedLimits[i * 3] = joint.lowTwistLimit;
                    _shockSavedLimits[(i * 3) + 1] = joint.highTwistLimit;
                    _shockSavedLimits[(i * 3) + 2] = joint.swing1Limit;
                    joint.lowTwistLimit = WithAngle(joint.lowTwistLimit, -ShockLockDegrees);
                    joint.highTwistLimit = WithAngle(joint.highTwistLimit, ShockLockDegrees);
                    joint.swing1Limit = WithAngle(joint.swing1Limit, ShockLockDegrees);
                }
                else
                {
                    joint.lowTwistLimit = _shockSavedLimits[i * 3];
                    joint.highTwistLimit = _shockSavedLimits[(i * 3) + 1];
                    joint.swing1Limit = _shockSavedLimits[(i * 3) + 2];
                }
            }
        }

        private bool CacheShockJoints()
        {
            if (_shockJoints != null)
            {
                return _shockJoints.Length > 0;
            }

            EnsureAnimatorCached();
            System.Collections.Generic.List<CharacterJoint> joints = new();
            if (_animator != null && _animator.isHuman)
            {
                foreach (HumanBodyBones bone in ShockLockedBones)
                {
                    Transform boneTransform = _animator.GetBoneTransform(bone);
                    if (boneTransform != null && boneTransform.TryGetComponent(out CharacterJoint joint))
                    {
                        joints.Add(joint);
                    }
                }
            }

            _shockJoints = joints.ToArray();
            _shockSavedLimits = new SoftJointLimit[_shockJoints.Length * 3];
            return _shockJoints.Length > 0;
        }

        private static SoftJointLimit WithAngle(SoftJointLimit limit, float degrees)
        {
            limit.limit = degrees;
            return limit;
        }
    }
}
