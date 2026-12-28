using SS3D.Systems.Firefighting;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Connects a fire extinguisher's <see cref="BreakableDevice"/> casing to its <see cref="ExtinguisherLeak"/>, as
    /// <see cref="GasTankDamageLink"/> does a gas tank's. On the damage side, so Firefighting never depends on StructuralDamage.
    /// </summary>
    [RequireComponent(typeof(BreakableDevice))]
    [RequireComponent(typeof(ExtinguisherLeak))]
    public sealed class ExtinguisherDamageLink : MonoBehaviour
    {
        private BreakableDevice _device;
        private ExtinguisherLeak _leak;
        private bool _bound;

        /// <summary>Listens to the casing. Safe to call twice; EditMode tests call it themselves.</summary>
        public void Bind()
        {
            if (_bound)
                return;

            _device = GetComponent<BreakableDevice>();
            _leak = GetComponent<ExtinguisherLeak>();
            _device.OnServerHitLanded += HandleHitLanded;
            _device.OnBrokenChanged += HandleBrokenChanged;
            _bound = true;
        }

        private void Awake() => Bind();

        private void OnDestroy()
        {
            if (!_bound)
                return;

            _device.OnServerHitLanded -= HandleHitLanded;
            _device.OnBrokenChanged -= HandleBrokenChanged;
        }

        private void HandleHitLanded(BreakableDeviceHit hit)
        {
            if (hit.HasPoint && (hit.Kind != StructuralDamageKind.Blunt || hit.Source == StructuralDamageSource.Ranged))
                _leak.ServerPuncture(hit.Point, hit.Normal);
        }

        private void HandleBrokenChanged(bool broken)
        {
            if (broken)
                _leak.ServerBurst();
        }
    }
}
