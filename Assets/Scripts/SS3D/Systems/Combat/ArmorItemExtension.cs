using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Per-zone absorption + integrity for a worn armor piece (Documents/design/armor.md §2).
    /// Sits alongside Item on the armor prefab, same discovery pattern as RangedWeaponItemExtension
    /// (item.TryGetComponent&lt;ArmorItemExtension&gt;()). Integrity has no client-prediction need,
    /// so unlike RangedWeaponItemExtension it's a plain SyncVar instead of manual RPC mirroring.
    /// </summary>
    public class ArmorItemExtension : NetworkBehaviour
    {
        [SerializeField] private ArmorProfile _profile = ArmorProfile.SecurityJumpsuit;

        private readonly SyncVar<float> _integrity = new();

        public ArmorProfile Profile => _profile;

        public float Integrity => _integrity.Value;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _integrity.Value = _profile.MaxIntegrity;
        }

        /// <summary>
        /// Absorbs one hit against this piece, depleting integrity by the amount actually absorbed.
        /// Returns the damage that gets through to the limb.
        /// </summary>
        /// <param name="share">The share of its flat absorption that counts, for one zone's part of a hit on the whole body.</param>
        public (float RemainingBrute, float RemainingBurn) ServerAbsorb(float incomingBrute, float incomingBurn, float share = 1f)
        {
            if (this.RefuseOnClient()) return (incomingBrute, incomingBurn);
            ArmorProfile profile = _profile;
            profile.BruteAbsorption *= share;
            profile.BurnAbsorption *= share;
            (float remainingBrute, float remainingBurn, float integrityLoss) =
                ArmorSimulation.ResolveAbsorption(profile, _integrity.Value, incomingBrute, incomingBurn);

            _integrity.Value -= integrityLoss;
            return (remainingBrute, remainingBurn);
        }

        /// <summary>Restores saved integrity onto a redeployed suit-bound piece (e.g. integrated helmet).</summary>
        public void ServerSetIntegrity(float integrity)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _integrity.Value = Mathf.Clamp(integrity, 0f, _profile.MaxIntegrity);
        }
    }
}
