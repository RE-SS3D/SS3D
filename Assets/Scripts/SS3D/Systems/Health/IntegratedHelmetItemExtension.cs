using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Marks an outer suit that carries a built-in deployable helmet (classic /tg/station hardsuits).
    /// <see cref="EvaGearController"/> derives whether the helmet is deployed from the wearer's
    /// <c>Head</c> slot; this extension supplies the helmet asset and persists armor integrity and
    /// seal breach/wear in memory across retract/deploy cycles so toggling never repairs or unbreaches it.
    /// The suit's <see cref="ClothSoot"/> keeps the helmet's soot and blood, so toggling never cleans it either.
    /// </summary>
    public sealed class IntegratedHelmetItemExtension : MonoBehaviour
    {
        [SerializeField]
        private ObjectAssetReference _helmetAsset;

        [Tooltip("Deploy the integrated helmet automatically when a role loadout spawns this suit onto an empty head.")]
        [SerializeField]
        private bool _startsDeployedOnLoadout = true;

        private bool _hasSavedState;
        private float _savedIntegrity;
        private bool _savedBreached;
        private float _savedSealWear;

        public ObjectAssetReference HelmetAsset => _helmetAsset;

        public bool StartsDeployedOnLoadout => _startsDeployedOnLoadout;

        public bool HasSavedState => _hasSavedState;

        public float SavedIntegrity => _savedIntegrity;

        public bool SavedBreached => _savedBreached;

        public float SavedSealWear => _savedSealWear;

        /// <summary>Server: snapshots the helmet's current armor integrity, seal breach/wear, soot and stains onto this suit.</summary>
        public void ServerCaptureState(Item helmet)
        {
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

            if (TryGetComponent(out ClothSoot suitMarks) && helmet.TryGetComponent(out ClothSoot helmetMarks))
            {
                suitMarks.ServerKeepMarksOf(helmetMarks);
                _hasSavedState = true;
            }
        }

        /// <summary>Server: restores previously captured armor integrity, seal state, soot and stains onto a freshly deployed helmet.</summary>
        public void ServerApplyState(Item helmet)
        {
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

            if (TryGetComponent(out ClothSoot suitMarks) && helmet.TryGetComponent(out ClothSoot helmetMarks))
            {
                suitMarks.ServerReturnMarksTo(helmetMarks);
            }
        }
    }
}
