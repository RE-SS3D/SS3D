#if UNITY_EDITOR
using System;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEngine;

namespace SS3D.Systems.Bureaucracy.Editor
{
    /// <summary>
    /// Tier-B recipe for the hand labeler and its roll of labels (paper.md §10), on the parcel tools' base. The labeler is the
    /// art's own <c>HandLabeler.fbx</c>, which also stands for the destination tagger; the roll borrows the toilet paper,
    /// having no model yet. Idempotent.
    /// </summary>
    public static class HandLabelerSetup
    {
        public const string Name = "HandLabeler";
        public const string RefillName = "HandLabelerRefill";

        private const string Model = "Assets/Art/Models/Items/Functional/Generic/HandLabeler.fbx";
        private const string RollModel = "Assets/Art/Models/Items/Functional/Tools/Custodial/ToiletPaper.fbx";
        private const string StickSound = "Assets/Art/Sound/Items/Handling/TG/ComponentPickup.ogg";

        // By name: the window lives in the UI assembly, which references this one's runtime.
        private const string WindowType = "SS3D.UI.MachineInterface.HandLabelerInterfaceController, SS3D.UI.MachineInterface";

        public static (ObjectAssetReference Labeler, ObjectAssetReference Refill) SetupAll()
        {
            ImportedItemPrefab.RegisterSound(StickSound);
            Mesh mesh = DisposalParcelPrefabSetup.Fitted(Model, Name, 0.26f, out Material[] materials);
            ObjectAssetReference labeler = DisposalParcelPrefabSetup.Build(Name, "Hand Labeler", "items.tools.hand_labeler",
                "A combined label printer, applicator, and remover, all in a single portable device. Designed to be easy to operate and use.",
                mesh, materials, keepContainer: false, (root, reference) =>
                {
                    Ensure(root, typeof(HandLabeler));
                    Ensure(root, Type.GetType(WindowType) ?? throw new InvalidOperationException("Missing " + WindowType));
                    // Aimed as a pistol, held by the keypad end with its screen towards the holder: labels come off the far end.
                    RangedItemExtension.SetUp(root, WeaponHoldStyle.Pistol, new Vector3(0f, 0.01f, -0.12f), Quaternion.Euler(50f, 180f, 0f));
                });

            Mesh roll = DisposalParcelPrefabSetup.Fitted(RollModel, RefillName, 0.09f, out Material[] rollMaterials);
            ObjectAssetReference refill = DisposalParcelPrefabSetup.Build(RefillName, "Hand Labeler Paper Roll", "items.tools.hand_labeler_refill",
                "A roll of paper. Use it on a hand labeler to refill it.", roll, rollMaterials, keepContainer: false,
                (root, reference) => Ensure(root, typeof(HandLabelerRefill)));
            return (labeler, refill);
        }

        internal static void Ensure(GameObject root, Type component)
        {
            if (root.GetComponent(component) == null)
            {
                root.AddComponent(component);
            }
        }
    }
}
#endif
