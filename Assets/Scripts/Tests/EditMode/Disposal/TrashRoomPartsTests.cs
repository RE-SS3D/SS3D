using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The trash room's machines as their prefabs have them (design disposal.md "The trash room").</summary>
    public sealed class TrashRoomPartsTests
    {
        private GameObject _made;

        [TearDown]
        public void Clear() => Object.DestroyImmediate(_made);

        [Test]
        public void FurnitureGoesUpOntoARecyclersBelt_ButNotThroughItsSides()
        {
            Make("Recycler");
            Collider[] solids = _made.GetComponents<Collider>().Where(solid => !solid.isTrigger).ToArray();
            Assert.AreEqual(1, solids.Count(DeckSteps.IsStep), "its belt");
            Assert.AreEqual(2, solids.Count(solid => !DeckSteps.IsStep(solid)), "its sides");
        }

        [TestCase("ConveyorBelt", "conveyor", "{\"inverted\":true,\"cable\":true}")]
        [TestCase("ConveyorBelt", "conveyor", "{\"inverted\":false,\"cable\":true}")]
        [TestCase("ConveyorLever", "conveyor.lever", "{\"tileSeconds\":2.5}")]
        [TestCase("LaunchConsole", "launch.console", "{\"power\":4.0,\"timer\":45}")]
        public void WhatAMapperSets_IsSavedWithTheMap_AndTheUsualIsnt(string prefab, string key, string saved)
        {
            Make(prefab);
            IPersistentSetup part = _made.GetComponents<IPersistentSetup>().Single(each => each.SetupKey == key);
            Assert.IsNull(part.CaptureSetup(), "as it comes");
            part.RestoreSetup(saved);
            Assert.AreEqual(saved, part.CaptureSetup());
            part.RestoreSetup(null);
            Assert.IsNull(part.CaptureSetup());
        }

        [Test]
        public void AMultitoolOnTheConsole_SavesItsLink_BeforeAClickOpensTheWindow()
        {
            Assert.Greater(MachineLink.SavePriority, new OpenMachineInterfaceInteraction().Priority);
        }

        [Test]
        public void EverySheet_IsMarkedForTheStackingMachine()
        {
            string[] marked = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Items" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Where(prefab => prefab.TryGetComponent(out SheetMaterial _)).Select(prefab => prefab.name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "SteelSheet", "SteelReinforcedSheet", "GlassSheet", "GlassReinforcedSheet", "PlasmaSheet", "WoodPlank",
                "SilverSheet", "GoldSheet", "TitaniumSheet", "UraniumSheet", "BluespaceCrystalSheet", "DiamondSheet" }, marked);
        }

        [Test]
        public void ABrainAndAHead_AreMarkedForTheRecyclerToStopAt()
        {
            string[] marked = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Entities" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Where(prefab => prefab.TryGetComponent(out MayHoldMind _)).Select(prefab => prefab.name).ToArray();
            CollectionAssert.AreEquivalent(new[] { "HumanBrain", "HumanHead" }, marked);

            // The marker mustn't keep the item on the head a body wears: it would fall out of everybody.
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab");
            MayHoldMind[] worn = human.GetComponentsInChildren<MayHoldMind>(true).Where(mark => mark.name == "HumanHead").ToArray();
            Assert.AreEqual(1, worn.Length);
            Assert.IsFalse(worn[0].TryGetComponent(out Item _), "the worn head is no loose item");
            Assert.IsFalse(worn[0].TryGetComponent(out Rigidbody _), "nor has it a body of its own");
        }

        [Test]
        public void FurniturePulledOffABelt_IsFreeOfIt()
        {
            _made = new GameObject("Canister");
            FurnitureShove shove = new(_made.AddComponent<Draggable>());
            shove.ServerCarryAlong(Vector3.right, 10f, 5f);
            shove.Stop();
            shove.ServerSetJet(Vector3.forward);
            shove.Tick(0.1f);
            Assert.IsTrue(shove.IsSliding, "its own leak drives it at once");
        }

        private void Make(string prefab)
        {
            string path = AssetDatabase.FindAssets(prefab + " t:Prefab", new[] { "Assets/Content/WorldObjects" })
                .Select(AssetDatabase.GUIDToAssetPath).First(each => each.EndsWith("/" + prefab + ".prefab"));
            _made = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            Physics.SyncTransforms();
        }
    }
}
