using FishNet.Object;
using UnityEngine;
using SS3D.Core.Behaviours;
using SS3D.Systems.Comms;
namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// An electric shock (/tg/ <c>electrocute_act</c>): the body drops at once and spasms, elbows and knees locked
    /// straight and every limb kicking, for the stiff part (/tg/'s two seconds of stun before the floor); then the limbs
    /// let go and it keeps twitching, fading, until it gets up; and once up it keeps shaking, fading out, until the whole
    /// jitter runs out (/tg/'s 20 s <c>adjust_jitter</c>). The server tells every peer when it started: the server moves the
    /// bones while the body is down (<see cref="ShockSpasm"/>; every client sees them in the pose), and every peer shakes its
    /// own animated body once it's up (<see cref="ShockJitterView"/>) and draws the arcs (<see cref="ShockArcsView"/>).
    /// </summary>
    public partial class Ragdoll
    {
        private readonly ShockSpasm _shock = new();
        private ShockJitterView _shockView;
        private ShockArcsView _shockArcs;

        /// <summary>True while any part of the shock (spasm, twitch or shake) still runs on this peer.</summary>
        public bool IsShockJittering => _shock.IsRunning;

        /// <summary>
        /// Floors the body for at least <paramref name="knockdownSeconds"/>. It spasms stiff for <paramref name="stiffSeconds"/>, twitches
        /// or shakes, fading, until <paramref name="jitterSeconds"/>, and stutters for <paramref name="stutterSeconds"/>. A dead body only shows the arcs.
        /// </summary>
        public void ServerShock(float knockdownSeconds, float stiffSeconds, float jitterSeconds, float stutterSeconds)
        {
            if (this.RefuseOnClient()) return;
            if (!_deathRagdoll) ServerKnockdownAtLeast(knockdownSeconds);
            if (TryGetComponent(out LocalSpeechEmitter speech)) speech.ServerStutterFor(stutterSeconds);
            RpcShock(stiffSeconds, jitterSeconds, !_deathRagdoll);
        }

        // RunLocally: the server moves the bones. On a host the call can arrive twice; the spasm ignores the repeat.
        [ObserversRpc(RunLocally = true)]
        private void RpcShock(float stiffSeconds, float jitterSeconds, bool spasms)
        {
            if (this != null) FeelShock(stiffSeconds, jitterSeconds, spasms);
        }

        private void FeelShock(float stiffSeconds, float jitterSeconds, bool spasms)
        {
            if (spasms && !_shock.TryBegin(stiffSeconds, jitterSeconds, Time.time))
            {
                return;
            }

            // Human.prefab ships this component disabled until something needs its updates.
            enabled |= spasms;
            // The rest is only something to look at: a dedicated server has nobody to show it to.
            if (!IsClientInitialized)
            {
                return;
            }

            if (spasms && _shockView == null && !TryGetComponent(out _shockView))
            {
                _shockView = gameObject.AddComponent<ShockJitterView>();
            }

            if (_shockArcs == null && !TryGetComponent(out _shockArcs))
            {
                _shockArcs = gameObject.AddComponent<ShockArcsView>();
            }

            EnsureAnimatorCached();
            if (spasms) _shockView.Begin(this, _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Hips) : _hips);
            _shockArcs.Begin(_animator, stiffSeconds);
        }

        /// <summary>0–1 how hard the shock still shakes the body: full while stiff, then fading to nothing.</summary>
        internal float ShockStrength(out bool stiff) => _shock.Strength(Time.time, out stiff);

        /// <summary>True while the animator drives the bones (standing, or crawling Downed): the shake is a visual offset then.</summary>
        internal bool IsAnimatorPosed => _currentState == RagdollState.Walking;

        /// <summary>Physics step: the convulsion, on the server while the body is down.</summary>
        private void TickShockSpasm()
        {
            bool down = _currentState == RagdollState.Ragdoll && IsRagdollPhysicsAuthority();
            if (down && _shock.Strength(Time.time, out _) > 0f)
            {
                EnsureAnimatorCached();
                ServerWakeRagdoll();
            }

            _shock.Tick(Time.time, down, _muscles, _animator, _ragdollParts);
        }
    }
}
