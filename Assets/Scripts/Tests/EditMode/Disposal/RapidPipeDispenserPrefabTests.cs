using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Disposal
{
    /// <summary>The rapid pipe dispenser is aimed as a pistol is, through the same <see cref="RangedItemExtension"/>, and is no gun.</summary>
    public class RapidPipeDispenserPrefabTests
    {
        private const string PrefabPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/RapidPipeDispenser.prefab";

        [Test]
        public void ItIsHeldAsAPistol_WithAMuzzle_AndDoesNotFire()
        {
            GameObject tool = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(tool, PrefabPath);
            Assert.IsNotNull(tool.GetComponent<IAimedTool>(), "it does something when aimed");
            RangedItemExtension ranged = tool.GetComponent<RangedItemExtension>();
            Assert.IsNotNull(ranged, "it is held and aimed as a gun is");
            Assert.IsNotInstanceOf<RangedWeaponItemExtension>(ranged, "it is no gun");
            Assert.AreEqual(WeaponHoldStyle.Pistol, ranged.HoldStyle);
            Assert.IsNotNull(ranged.Muzzle);
            Assert.AreNotSame(tool.transform, ranged.Muzzle, "it points from its own muzzle");
            Assert.IsTrue(ViewerHeldItem.IsAimedTool(tool), "the viewer knows it is a tool");
            Assert.AreEqual(ViewerItemKind.Melee, ViewerHeldItem.LoadoutKindOf(tool), "carried with the plain items, as before it was aimed like a gun");
        }

        // The hand holds it by its handle: a grip left at the model's origin hung it below the hand in its carry hold.
        [Test]
        public void ItsGripIsOnTheHandle_NotTheModelsOrigin()
        {
            Item item = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<Item>();
            Assert.IsNotNull(item.AttachmentPoint);
            Assert.Greater(item.AttachmentPoint.localPosition.magnitude, 0.05f, "set in the Procedural Animation Viewer's carry hold");
        }
    }
}
