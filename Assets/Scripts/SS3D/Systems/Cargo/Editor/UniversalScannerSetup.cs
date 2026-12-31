#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the universal scanner (cargo.md §7), on the parcel tools' base. Its model is
    /// <c>UniversalScanner.fbx</c> from <c>Tools/export_item_meshes.py</c>. Idempotent.
    /// </summary>
    public static class UniversalScannerSetup
    {
        public const string Name = "UniversalScanner";

        private const string Model = "Assets/Art/Models/Items/Functional/Tools/Supply/UniversalScanner.fbx";
        private const string Sound = "Assets/Art/Sound/Furniture/Machines/TG/TerminalSelect.ogg";

        // As long as the hand labeler that stands for the destination tagger.
        private const float Length = 0.26f;

        public static ObjectAssetReference SetupAll(ExportCatalog prices)
        {
            ImportedItemPrefab.RegisterSound(Sound);
            Mesh mesh = DisposalParcelPrefabSetup.Fitted(Model, Name, Length, out Material[] materials);
            return DisposalParcelPrefabSetup.Build(Name, "Universal Scanner", "items.tools.universal_scanner",
                "A device used to check objects against Nanotrasen exports database, and to put sales barcodes on packages.",
                mesh, materials, keepContainer: false, (root, reference) =>
                {
                    UniversalScanner scanner = root.TryGetComponent(out UniversalScanner existing) ? existing : root.AddComponent<UniversalScanner>();
                    SerializedObject serialized = new(scanner);
                    serialized.FindProperty("_prices").objectReferenceValue = prices;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    // Aimed as a pistol: the reader is at the front of the body, over the handle.
                    RangedItemExtension.SetUp(root, WeaponHoldStyle.Pistol, new Vector3(0f, 0.04f, 0.13f), Quaternion.identity);
                });
        }
    }
}
#endif
