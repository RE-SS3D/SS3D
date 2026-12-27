using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The shake a shocked body keeps once the animator has it again, standing or crawling (/tg/'s jitter, which runs
    /// on after the stun). Only a look: each frame the hips are nudged off where the animation put them, after every
    /// animation and IK pass, and put back before the next one, so nothing builds up and nothing else reads the shake.
    /// Added at runtime by <see cref="Ragdoll"/> on each client; carries no network state. Withdrawal has a softer one
    /// (<see cref="TremorView"/>).
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class ShockJitterView : MonoBehaviour
    {
        /// <summary>How far the body is thrown about at the start of the shake (metres); it fades from there.</summary>
        private const float ShakeMetres = 0.035f;

        /// <summary>How often the shake picks a new direction (seconds): fast enough to read as a shiver.</summary>
        private const float RerollSeconds = 0.035f;

        private Ragdoll _ragdoll;
        private HumanHealthController _health;
        private Transform _hips;
        private Vector3 _offset;
        private float _nextReroll;
        private bool _applied;
        private Vector3 _restLocal;

        public void Begin(Ragdoll ragdoll, Transform hips)
        {
            _ragdoll = ragdoll;
            _hips = hips;
            TryGetComponent(out _health);
            enabled = _ragdoll != null && _hips != null;
        }

        private void Update()
        {
            // Put the hips back before the animator runs: if it skips a frame (culled), the shake can't pile up.
            Restore();
        }

        private void LateUpdate()
        {
            float strength = _ragdoll != null ? _ragdoll.ShockStrength(out _) : 0f;
            if (strength <= 0f || _hips == null)
            {
                Restore();
                enabled = false;
                return;
            }

            // Down in the ragdoll, the physics spasm does the shaking. A stimulant stills it while it lasts.
            if (!_ragdoll.IsAnimatorPosed || (_health != null && _health.Snapshot.Stimulated))
            {
                return;
            }

            if (Time.time >= _nextReroll)
            {
                _nextReroll = Time.time + RerollSeconds;
                Vector3 shake = Random.insideUnitSphere * (ShakeMetres * strength);
                shake.y *= 0.5f;
                _offset = shake;
            }

            _restLocal = _hips.localPosition;
            _hips.position += _offset;
            _applied = true;
        }

        private void OnDisable() => Restore();

        private void Restore()
        {
            if (!_applied)
            {
                return;
            }

            _applied = false;
            if (_hips != null)
            {
                _hips.localPosition = _restLocal;
            }
        }
    }
}
