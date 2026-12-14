using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Marks an outer suit that carries a built-in deployable helmet (classic /tg/station hardsuits).
    /// The helmet is deployed into the wearer's <c>Head</c> slot as a <see cref="SuitBoundItem"/> and
    /// retracted back into the suit when toggled off or when the suit is removed. Durability and seal
    /// breach state persist on the suit across toggle cycles so retracting never repairs or unbreaches it.
    /// </summary>
    public sealed class IntegratedHelmetItemExtension : MonoBehaviour
    {
        [SerializeField]
        private ObjectAssetReference _helmetAsset;

        [Tooltip("Deploy the integrated helmet automatically when a role loadout spawns this suit onto an empty head.")]
        [SerializeField]
        private bool _startsDeployedOnLoadout = true;

        private Item _deployedHelmet;
        private bool _hasSavedState;
        private float _savedIntegrity;
        private bool _savedBreached;
        private float _savedSealWear;

        public ObjectAssetReference HelmetAsset => _helmetAsset;

        public bool StartsDeployedOnLoadout => _startsDeployedOnLoadout;

        /// <summary>Server-side reference to the currently deployed helmet instance, or null while retracted.</summary>
        public Item DeployedHelmet => _deployedHelmet;

        public bool IsHelmetDeployed => _deployedHelmet != null && _deployedHelmet.Container != null;

        /// <summary>Server: binds a freshly spawned helmet instance and restores any saved durability/seal state.</summary>
        public void ServerAttachDeployedHelmet(Item helmet)
        {
            _deployedHelmet = helmet;
            if (!_hasSavedState || helmet == null)
            {
                return;
            }

            if (helmet.TryGetComponent(out ArmorItemExtension armor))
            {
                armor.ServerSetIntegrity(_savedIntegrity);
            }

            if (helmet.TryGetComponent(out SealedGearItemExtension seal))
            {
                seal.ServerSetSealState(_savedBreached, _savedSealWear);
            }
        }

        /// <summary>
        /// Server: captures the deployed helmet's durability and seal state onto this suit, then removes
        /// and despawns it. Safe to call when already retracted or if the helmet was already destroyed.
        /// </summary>
        public void ServerRetractHelmet()
        {
            Item helmet = _deployedHelmet;
            _deployedHelmet = null;
            if (helmet == null)
            {
                return;
            }

            if (helmet.TryGetComponent(out ArmorItemExtension armor))
            {
                _savedIntegrity = armor.Integrity;
                _hasSavedState = true;
            }

            if (helmet.TryGetComponent(out SealedGearItemExtension seal))
            {
                _savedBreached = seal.IsBreached;
                _savedSealWear = seal.ServerWear;
                _hasSavedState = true;
            }

            helmet.Delete();
        }

        private void OnDestroy()
        {
            // Safety net: if the suit is destroyed while its helmet is deployed, never leave an orphan helmet on the wearer.
            if (_deployedHelmet != null && _deployedHelmet.IsServerInitialized)
            {
                ServerRetractHelmet();
            }
        }
    }
}
