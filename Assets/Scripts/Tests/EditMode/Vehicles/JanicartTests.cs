using System.Linq;
using NUnit.Framework;
using SS3D.Data.Generated;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Vehicles
{
    /// <summary>The janicart's hook, buffer and vacuum (cleaning.md §4a).</summary>
    public sealed class JanicartTests
    {
        private const byte Water = 1;
        private const byte Lube = 2;
        private const byte Blood = 3;

        private const string Custodial = "Assets/Content/WorldObjects/Items/Functional/Tools/Custodial/";

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(), Traits(FloorLiquidSlip.Water), Traits(FloorLiquidSlip.Lube), Traits(FloorLiquidSlip.None),
        };

        [Test]
        public void WhereItStarts_IsNoTileEntered()
        {
            TilesEntered tiles = new();

            Assert.IsEmpty(tiles.MoveTo(new Vector3(4f, 0f, 7f)));
            Assert.IsEmpty(tiles.MoveTo(new Vector3(4.2f, 0f, 7f)), "It is still on it");
        }

        [Test]
        public void DrivenAlongARow_EachTileIsEnteredOnce_AndNoOther()
        {
            TilesEntered tiles = new();
            tiles.MoveTo(Vector3.zero);

            // Copied at each step: it gives the same list every time, and SelectMany reads them all at the end.
            Vector2Int[] entered = Enumerable.Range(1, 100).SelectMany(step => tiles.MoveTo(new Vector3(step * 0.05f, 0f, 0.1f)).ToArray()).ToArray();

            CollectionAssert.AreEqual(Enumerable.Range(1, 5).Select(x => new Vector2Int(x, 0)), entered);
        }

        [Test]
        public void NearASeam_ItIsOnBothSides()
        {
            TilesEntered tiles = new();
            tiles.MoveTo(Vector3.zero);

            Assert.IsEmpty(tiles.MoveTo(new Vector3(0.34f, 0f, 0f)));
            CollectionAssert.AreEqual(new[] { new Vector2Int(1, 0) }, tiles.MoveTo(new Vector3(0.36f, 0f, 0f)));
            Assert.IsEmpty(tiles.MoveTo(new Vector3(0.6f, 0f, 0f)), "It was on that one already");
        }

        [Test]
        public void OnceForgotten_ItStartsAnew()
        {
            TilesEntered tiles = new();
            tiles.MoveTo(new Vector3(-1f, 0f, -1f));
            CollectionAssert.AreEqual(new[] { new Vector2Int(0, -1) }, tiles.MoveTo(new Vector3(0f, 0f, -1f)));

            tiles.Forget();

            Assert.IsEmpty(tiles.MoveTo(new Vector3(9f, 0f, 9f)));
        }

        [TestCase(Water, true)]
        [TestCase(Lube, true)]
        [TestCase(Blood, false)]
        public void TheBufferLeavesAWetFloor_AndTakesAMess(byte kind, bool leaves) =>
            Assert.AreEqual(leaves, WetFloor.IsOnlyWet(Kinds, new FloorLiquidMix(kind, 2f)));

        [Test]
        public void WhatThereIsMostOfDecides_AndADryTileIsNotWet()
        {
            FloorLiquidMix mix = new(Blood, 0.6f);
            mix.TryAdd(Water, 0.4f);
            Assert.IsFalse(WetFloor.IsOnlyWet(Kinds, mix), "Bloody water is a mess");

            mix.TryAdd(Water, 0.4f);
            Assert.IsTrue(WetFloor.IsOnlyWet(Kinds, mix));
            Assert.IsFalse(WetFloor.IsOnlyWet(Kinds, default));
        }

        [TestCase("JanicartBuffer", JanicartUpgradeKind.Buffer)]
        [TestCase("JanicartVacuum", JanicartUpgradeKind.Vacuum)]
        public void AnUpgrade_FitsTheCartsPlace_AndMountsByItsOwnPoint(string asset, JanicartUpgradeKind kind)
        {
            GameObject upgrade = AssetDatabase.LoadAssetAtPath<GameObject>(Custodial + asset + ".prefab");
            Janicart cart = Cart();
            AttachedContainer place = (AttachedContainer)Reference(cart, "_upgradeSlot");

            Assert.AreEqual(kind, upgrade.GetComponent<JanicartUpgrade>().Kind);
            Assert.LessOrEqual(upgrade.GetComponent<Item>().SizeClass, place.MaxSizeClass);
            Assert.IsNotNull(upgrade.transform.Find(place.ContainerItemDisplay.ItemPoint), "or it hangs in the cart by its hand grip");
            Assert.IsFalse(place.HideItems, "it shows under the cart");
        }

        [Test]
        public void TheHook_HoldsOneTrashBag_ThatGrowsWithItsKnotOnTheRing()
        {
            CartSlot hook = Cart().BagSlot;
            GameObject bag = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(Items.TrashBag));

            Assert.IsTrue(hook.Takes(bag.GetComponent<Item>()));
            Assert.AreEqual(Vector2Int.one, hook.Container.Size);
            SerializedProperty here = new SerializedObject(hook).FindProperty("_bagShapes");
            SerializedProperty own = new SerializedObject(bag.GetComponent<TrashBag>()).FindProperty("_fillMeshes");
            Assert.AreEqual(own.arraySize, here.arraySize, "One for each of the bag's own");
            float width = 0f;
            for (int fill = 0; fill < here.arraySize; fill++)
            {
                Bounds shape = ((Mesh)here.GetArrayElementAtIndex(fill).objectReferenceValue).bounds;
                Bounds itsOwn = ((Mesh)own.GetArrayElementAtIndex(fill).objectReferenceValue).bounds;
                Assert.AreEqual(itsOwn.max.y, shape.max.y, 0.005f, "The knot stays on the ring");
                Assert.Greater(shape.size.x, width, "It grows as it fills");
                width = shape.size.x;
            }
        }

        private static Janicart Cart() =>
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Generic/Janicart.prefab").GetComponent<Janicart>();

        private static Object Reference(Object owner, string field) => new SerializedObject(owner).FindProperty(field).objectReferenceValue;

        private static FloorLiquidTraits Traits(FloorLiquidSlip slip) => new(1f, 1f, FloorLiquidDrying.Stays, 300f, slip);
    }
}
