using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Shows a body trembling (<see cref="Tremor"/>) while it goes without a drug it needs (<see cref="Nerves.ShakeOf"/>). Only a
    /// look: it goes over the finished pose, before what follows the hands and mouth, and comes off again before the next frame.
    /// On each client; carries no network state.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class TremorView : MonoBehaviour
    {
        private Tremor _tremor;
        private HumanHealthController _health;
        private Ragdoll _ragdoll;
        private ProceduralHumanoidAnimator _body;

        /// <summary>Gives <paramref name="body"/> its tremble, once; it does nothing until something shakes it.</summary>
        public static void AddTo(GameObject body)
        {
            if (!body.TryGetComponent(out TremorView _) && body.TryGetComponent(out HumanHealthController health))
            {
                body.AddComponent<TremorView>().Follow(health);
            }
        }

        private void Follow(HumanHealthController health)
        {
            _health = health;
            _ragdoll = GetComponent<Ragdoll>();
            _tremor = new Tremor(GetInstanceID());
            _health.SnapshotChanged += HandleHealth;
            HandleHealth(_health.Snapshot);
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.SnapshotChanged -= HandleHealth;
            }
        }

        private void HandleHealth(HealthSnapshot snapshot) => enabled = _tremor.Strength > 0f || Nerves.ShakeOf(snapshot) > 0f;

        private void Update() => _tremor.Restore();

        private void LateUpdate()
        {
            float strength = Nerves.ShakeOf(_health.Snapshot);
            _tremor.Step(strength, Time.deltaTime);
            if (_tremor.Strength <= 0f && strength <= 0f)
            {
                enabled = false;
                return;
            }

            // Down in the ragdoll the physics has the bones.
            if ((_ragdoll == null || _ragdoll.IsAnimatorPosed) && (_body != null || TryGetComponent(out _body))
                && _body.isActiveAndEnabled && _body.Rig != null)
            {
                _tremor.Pose(_body);
            }
        }

        private void OnDisable() => _tremor?.Restore();
    }
}
