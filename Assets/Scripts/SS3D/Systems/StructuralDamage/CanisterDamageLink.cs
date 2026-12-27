using SS3D.Systems.Atmospherics.Canisters;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// /tg/'s <c>gas_leaker</c> element for a gas canister: turns hits on its <see cref="BreakableDevice"/> casing into
    /// holes, the casing's wear into the leak rate and a lower pressure limit, overpressure and fire into wear, and the
    /// casing failing into a burst, and slides a draggable canister away from its jets. It lives on the damage side so
    /// Atmospherics never depends on StructuralDamage (SystemsFolderCycleTests).
    /// </summary>
    [RequireComponent(typeof(BreakableDevice))]
    [RequireComponent(typeof(GasCanister))]
    public sealed class CanisterDamageLink : MonoBehaviour
    {
        private BreakableDevice _device;
        private GasCanister _canister;

        private bool _bound;

        /// <summary>Listens to the casing. Runs from OnEnable; EditMode tests call it themselves. Safe to call twice.</summary>
        public void Bind()
        {
            if (_bound)
                return;

            _device = GetComponent<BreakableDevice>();
            _canister = GetComponent<GasCanister>();
            _device.OnServerHitLanded += HandleHitLanded;
            _device.OnBrokenChanged += HandleBrokenChanged;
            _canister.OnServerStress += HandleStress;
            _canister.OnServerJet += HandleJet;
            _bound = true;
        }

        private void OnEnable() => Bind();

        private void OnDisable()
        {
            if (!_bound)
                return;

            _device.OnServerHitLanded -= HandleHitLanded;
            _device.OnBrokenChanged -= HandleBrokenChanged;
            _canister.OnServerStress -= HandleStress;
            _canister.OnServerJet -= HandleJet;
            _bound = false;
        }

        private void HandleHitLanded(BreakableDeviceHit hit)
        {
            PushIntegrity();

            // Rounds, blades and shrapnel leave a hole where they struck; a blunt dent or a blast without a point only
            // wears the casing, which /tg/'s formula turns into a leak once it is below 90%.
            if (hit.HasPoint && (hit.Kind != StructuralDamageKind.Blunt || hit.Source == StructuralDamageSource.Ranged))
                _canister.ServerPuncture(hit.Point, hit.Normal);
        }

        private void HandleStress(float share) =>
            _device.ServerApplyDamage(share * _device.MaxIntegrity, StructuralDamageSource.Thermal);

        // A large tank isn't draggable: it is too heavy to move.
        private void HandleJet(Vector3 velocity)
        {
            if (TryGetComponent(out Draggable draggable))
                draggable.ServerSetJet(velocity);
        }

        private void HandleBrokenChanged(bool broken)
        {
            PushIntegrity();
            if (!broken)
                return;

            _canister.ServerBurst();
            HandleJet(Vector3.zero);
        }

        private void PushIntegrity()
        {
            float fraction = _device.MaxIntegrity > 0f ? _device.Integrity / _device.MaxIntegrity : 1f;
            _canister.ServerSetCasingIntegrity(fraction, fraction < BreakableDevice.DentedFraction);
        }
    }
}
