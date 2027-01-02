using System.Linq;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.Roles;
using SS3D.Tests;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace EditorTests
{
    /// <summary>What the Quartermaster starts with besides clothes: a clipboard in hand and a bronze telescopic baton packed away.</summary>
    public class QuartermasterGearTests : EditModeTest
    {
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string Items = "Assets/Content/WorldObjects/Items/";

        [Test]
        public void TheyStart_WithAClipboardInHand_AndTheBatonInTheBackpack()
        {
            RoleLoadout loadout = DB.LoadAssetAtPath<RoleLoadout>("Assets/Content/Data/Roles/Loadouts/QuartermasterLoadout.asset");

            Assert.AreEqual(DB.LoadAssetAtPath<ObjectAssetReference>(References + "Clipboard.asset"), loadout.HandLeftAsset);
            LoadoutContents bag = loadout.EquipmentContents.Single(contents => contents.Slot == ContainerType.Bag);
            CollectionAssert.Contains(bag.Items, DB.LoadAssetAtPath<ObjectAssetReference>(References + "TelescopicBatonBronze.asset"));
        }

        [Test]
        public void TheBaton_FoldsUpSmall_AndOnlyKnocksDownUnhurt()
        {
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(Items + "Weapons/TelescopicBatonBronze.prefab");
            var fields = new SerializedObject(prefab.GetComponent<TelescopicBaton>());
            Mesh collapsed = (Mesh)fields.FindProperty("_collapsed").objectReferenceValue;
            Mesh extended = (Mesh)fields.FindProperty("_extended").objectReferenceValue;
            Assert.AreSame(collapsed, prefab.GetComponent<MeshFilter>().sharedMesh);
            Assert.Greater(extended.bounds.size.y, 2f * collapsed.bounds.size.y);
            Assert.AreEqual(SizeClass.Small, prefab.GetComponent<Item>().SizeClass, "it fits a pocket");

            MeleeWeaponProfile stun = MeleeWeaponProfile.TelescopicBatonStun;
            Assert.AreEqual((0f, 55f, 1.5f), (stun.BruteDamage, stun.StaminaDamage, stun.KnockdownSeconds));
            Assert.AreSame(MeleeAudio.WoodHit, MeleeAudio.HitClipsFor(stun), "no current in it");
            Assert.AreEqual(0f, MeleeWeaponProfile.TelescopicBaton.KnockdownSeconds, "a Harm swing only hurts");
            Assert.AreEqual(0f, MeleeWeaponProfile.TelescopicBatonCollapsed.ResolveStructuralForce(), "folded up, it is a handle");
        }

        [Test]
        public void TheClipboard_TakesAPenAndNoStamp_AndStartsEmpty()
        {
            GameObject prefab = DB.LoadAssetAtPath<GameObject>(Items + "Functional/Generic/Paper/Clipboard.prefab");
            Clipboard clipboard = prefab.GetComponent<Clipboard>();
            Item Get(string path) => DB.LoadAssetAtPath<GameObject>(Items + path).GetComponent<Item>();

            Assert.IsNotNull(new SerializedObject(clipboard).FindProperty("_penSlot").objectReferenceValue);
            Assert.IsNull(clipboard.Pen);
            Assert.IsTrue(clipboard.TakesPen(Get("Functional/Generic/Paper/PenBlue.prefab")));
            Assert.IsFalse(clipboard.TakesPen(Get("Functional/Generic/Paper/Paper.prefab")));
            string stamp = DB.FindAssets("StampAccepted t:Prefab").Select(DB.GUIDToAssetPath).First();
            Assert.IsFalse(clipboard.TakesPen(DB.LoadAssetAtPath<GameObject>(stamp).GetComponent<Item>()));
            Assert.AreEqual(0, new SerializedObject(prefab.GetComponent<PaperStack>()).FindProperty("_startingSheets").intValue);
        }
    }
}
