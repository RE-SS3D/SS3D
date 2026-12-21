using FishNet.Object;
using UnityEngine;
#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// An electric shock (/tg/ <c>electrocute_act</c>): the body drops at once and spasms, elbows and knees locked
    /// straight and every limb kicking, for the stiff part (/tg/'s two seconds of stun before the floor); then the limbs
    /// let go and it keeps twitching, fading, until it gets up; and once up it keeps shaking, fading out, until the whole
    /// jitter runs out (/tg/'s 20 s <c>adjust_jitter</c>). The server tells every peer when it started: the server moves the
    /// bones while the body is down (every client sees them in the pose), and every peer shakes its own animated body once it's up.
    /// </summary>
    public partial class Ragdoll
    {
        /// <summary>
        /// How hard the convulsion is, as a multiple of its first tuning: the clench's spring and the random kicks both scale by
        /// it (the owner, 2026-12-20: "like 4x stronger").
        /// </summary>
        private const float ShockSpasmScale = 4f;

        /// <summary>A kicked part slides no faster than this (m/s), so a strong spasm thrashes in place instead of skating off.</summary>
        private const float ShockMaxSlideSpeed = 3f;

        /// <summary>A kicked part rises no faster than this (m/s): the body jumps off the floor, but doesn't launch.</summary>
        private const float ShockMaxRiseSpeed = 2.5f;

        /// <summary>Elbows and knees are held within this many degrees of straight while stiff.</summary>
        private const float ShockLockDegrees = 3f;

        /// <summary>Random spin per physics step on each limb while stiff (rad/s, velocity change).</summary>
        private const float ShockJitterSpin = 2.6f;

        /// <summary>Random shove per physics step on each limb while stiff (m/s, velocity change).</summary>
        private const float ShockJitterShove = 0.35f;

        /// <summary>How much of the stiff spasm's kick is left when the limbs let go; it fades from there to nothing.</summary>
        private const float ShockTwitchShare = 0.45f;

        /// <summary>The stiff clench's tremor, beats a second: the body shudders between a full and a half clench.</summary>
        private const float ShockTremorHz = 9f;

        /// <summary>Once limp, a jerk comes this often at first (seconds), spreading out to <see cref="ShockJerkSlowSeconds"/> as it fades.</summary>
        private const float ShockJerkFastSeconds = 0.16f;

        private const float ShockJerkSlowSeconds = 0.7f;

        /// <summary>How long each jerk's clench holds (seconds): one sharp snap, then limp again.</summary>
        private const float ShockJerkSeconds = 0.07f;

        private static readonly HumanBodyBones[] ShockLockedBones =
        {
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
        };

        private ConfigurableJoint[] _shockJoints;
        private SoftJointLimit[] _shockSavedLimits;
        private bool _shockLimbsLocked;
        private float _shockStart = -1f;
        private float _shockStiffSeconds;
        private float _shockJitterSeconds;
        private float _shockJerkWait;
        private float _shockJerkLeft;
        private ShockJitterView _shockView;
        private ShockArcsView _shockArcs;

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
            RpcShock(stiffSeconds, jitterSeconds);
        }

        // RunLocally: the server moves the bones. On a host the call can arrive twice; FeelShock ignores the repeat.
        [ObserversRpc(RunLocally = true)]
        private void RpcShock(float stiffSeconds, float jitterSeconds)
        {
            if (this != null)
            {
                FeelShock(stiffSeconds, jitterSeconds);
            }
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
            _shockJerkWait = 0f;
            _shockJerkLeft = 0f;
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

            // The yellow arcs, sparks and flicker that show it's electric (cables, the stun baton).
            if (_shockArcs == null && !TryGetComponent(out _shockArcs))
            {
                _shockArcs = gameObject.AddComponent<ShockArcsView>();
            }

            _shockArcs.Begin(_animator, _shockStiffSeconds);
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

        /// <summary>
        /// Physics step, on the server while the body is down: the convulsion. Stiff, the muscles clench it (arms up, legs and
        /// spine locked) and it shudders between a full and a half clench; limp, it jerks back into the clench now and then,
        /// less often and less hard as the shock fades, until it gets up. Random kicks on every limb roughen both.
        /// </summary>
        private void TickShockSpasm()
        {
            float strength = ShockStrength(out bool stiff);
            bool down = _currentState == RagdollState.Ragdoll && IsRagdollPhysicsAuthority();
            SetShockLimbsLocked(stiff && down);
            if (strength <= 0f || !down)
            {
                _muscles.SetShockClench(0f, false);
                return;
            }

            float clench = ShockClench(stiff, strength, Time.fixedDeltaTime, out bool flutter);
            _muscles.SetShockClench(clench * ShockSpasmScale, flutter);
            ServerWakeRagdoll();
            float kick = (stiff ? 1f : clench > 0f ? ShockTwitchShare * strength : 0f) * ShockSpasmScale;
            if (kick <= 0f)
            {
                return;
            }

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
                body.linearVelocity = CapShockVelocity(body.linearVelocity);
            }
        }

        /// <summary>The kicks add up step after step; this keeps a part's slide and rise in bounds (a fall is left alone).</summary>
        private static Vector3 CapShockVelocity(Vector3 velocity)
        {
            Vector3 flat = new(velocity.x, 0f, velocity.z);
            if (flat.sqrMagnitude > ShockMaxSlideSpeed * ShockMaxSlideSpeed)
            {
                flat = flat.normalized * ShockMaxSlideSpeed;
            }

            return new Vector3(flat.x, Mathf.Min(velocity.y, ShockMaxRiseSpeed), flat.z);
        }

        /// <summary>How hard the muscles clench this physics step: held while stiff, a short snap every so often once limp.</summary>
        private float ShockClench(bool stiff, float strength, float dt, out bool flutter)
        {
            if (stiff)
            {
                flutter = Mathf.FloorToInt((Time.time - _shockStart) * ShockTremorHz * 2f) % 2 == 1;
                return 1f;
            }

            flutter = false;
            _shockJerkWait -= dt;
            if (_shockJerkWait <= 0f)
            {
                _shockJerkWait = Mathf.Lerp(ShockJerkSlowSeconds, ShockJerkFastSeconds, strength) * Random.Range(0.75f, 1.25f);
                _shockJerkLeft = ShockJerkSeconds;
            }

            if (_shockJerkLeft <= 0f)
            {
                return 0f;
            }

            _shockJerkLeft -= dt;
            return Mathf.Lerp(0.4f, 1f, strength);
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
                ConfigurableJoint joint = _shockJoints[i];
                if (joint == null)
                {
                    continue;
                }

                if (locked)
                {
                    _shockSavedLimits[i * 3] = joint.lowAngularXLimit;
                    _shockSavedLimits[(i * 3) + 1] = joint.highAngularXLimit;
                    _shockSavedLimits[(i * 3) + 2] = joint.angularYLimit;
                    joint.lowAngularXLimit = WithAngle(joint.lowAngularXLimit, -ShockLockDegrees);
                    joint.highAngularXLimit = WithAngle(joint.highAngularXLimit, ShockLockDegrees);
                    joint.angularYLimit = WithAngle(joint.angularYLimit, ShockLockDegrees);
                }
                else
                {
                    joint.lowAngularXLimit = _shockSavedLimits[i * 3];
                    joint.highAngularXLimit = _shockSavedLimits[(i * 3) + 1];
                    joint.angularYLimit = _shockSavedLimits[(i * 3) + 2];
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
            System.Collections.Generic.List<ConfigurableJoint> joints = new();
            if (_animator != null && _animator.isHuman)
            {
                foreach (HumanBodyBones bone in ShockLockedBones)
                {
                    Transform boneTransform = _animator.GetBoneTransform(bone);
                    if (boneTransform != null && boneTransform.TryGetComponent(out ConfigurableJoint joint))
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
