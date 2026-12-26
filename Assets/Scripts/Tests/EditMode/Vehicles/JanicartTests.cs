using System.Linq;
using NUnit.Framework;
using SS3D.Data.Generated;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Vehicles;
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
            TileCoord[] entered = Enumerable.Range(1, 100).SelectMany(step => tiles.MoveTo(new Vector3(step * 0.05f, 0f, 0.1f)).ToArray()).ToArray();

            CollectionAssert.AreEqual(Enumerable.Range(1, 5).Select(x => new TileCoord(TileMapRegistry.StationId, x, 0)), entered);
        }

        [Test]
        public void NearASeam_ItIsOnBothSides()
        {
            TilesEntered tiles = new();
            tiles.MoveTo(Vector3.zero);

            Assert.IsEmpty(tiles.MoveTo(new Vector3(0.34f, 0f, 0f)));
            CollectionAssert.AreEqual(new[] { new TileCoord(TileMapRegistry.StationId, 1, 0) }, tiles.MoveTo(new Vector3(0.36f, 0f, 0f)));
            Assert.IsEmpty(tiles.MoveTo(new Vector3(0.6f, 0f, 0f)), "It was on that one already");
        }

        [Test]
        public void OntoAShuttle_TheTileOfTheSameNumbersIsAnotherOne()
        {
            TilesEntered tiles = new();
            tiles.MoveTo(Vector3.zero);
            CollectionAssert.AreEqual(new[] { new TileCoord(3, 0, 0) }, tiles.MoveTo(Vector3.zero, 3));
        }

        [Test]
        public void OnceForgotten_ItStartsAnew()
        {
            TilesEntered tiles = new();
            tiles.MoveTo(new Vector3(-1f, 0f, -1f));
            CollectionAssert.AreEqual(new[] { new TileCoord(TileMapRegistry.StationId, 0, -1) }, tiles.MoveTo(new Vector3(0f, 0f, -1f)));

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

        [TestCase(FloorLiquidSlip.Water, false)]
        [TestCase(FloorLiquidSlip.Lube, true)]
        [TestCase(FloorLiquidSlip.Ice, true)]
        public void ARider_SlipsOnlyOnLubeAndIce(FloorLiquidSlip floor, bool slips)
        {
            Assert.AreEqual(slips, BodySoles.MaySlip(false, true, floor));
            Assert.IsTrue(BodySoles.MaySlip(true, false, floor), "On their own feet, on any of them");
            Assert.IsFalse(BodySoles.MaySlip(false, false, floor), "Not lying, nor in a chair");
        }

        [Test]
        public void TheKeyAndTheUpgrade_AreShutToContainerCommands_ButTheBagIsNot()
        {
            Janicart cart = Cart();
            AttachedContainer key = (AttachedContainer)Reference(cart.GetComponent<VehicleIgnition>(), "_slot");
            AttachedContainer upgrade = (AttachedContainer)Reference(cart, "_upgradeSlot");

            Assert.IsFalse(key.GetComponentInParent<IStorageAccessGate>(true).AllowsStorageAccess, "Or anyone takes the key, and a pen starts it");
            Assert.IsFalse(upgrade.GetComponentInParent<IStorageAccessGate>(true).AllowsStorageAccess, "Or it comes out without a screwdriver");
            Assert.IsNull(cart.BagSlot.GetComponentInParent<IStorageAccessGate>(true), "Anyone may take the bag");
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

        [Test]
        public void WithItsKeyIn_ItShakesALittle_AndWithoutItNotAtAll()
        {
            float most = 0f;
            for (float time = 0f; time < VehicleEngineShake.Period; time += 0.01f)
            {
                (Vector3 hop, Vector3 lean) = VehicleEngineShake.At(time, 1f);
                most = Mathf.Max(most, Mathf.Abs(lean.x));
                Assert.LessOrEqual(Mathf.Max(Mathf.Abs(lean.x), Mathf.Abs(lean.z)), VehicleEngineShake.Lean + 0.001f);
                Assert.LessOrEqual(hop.y, VehicleEngineShake.Hop + 0.0001f);
                Assert.AreEqual((Vector3.zero, Vector3.zero), VehicleEngineShake.At(time, 0f));
            }

            Assert.Greater(most, VehicleEngineShake.Lean * 0.5f);
            Assert.Less(Vector3.Distance(VehicleEngineShake.At(0f, 1f).Lean, VehicleEngineShake.At(VehicleEngineShake.Period, 1f).Lean), 0.01f, "No jump where it starts over");
        }

        [Test]
        public void TheBrush_RunsUpAsTheCartMoves_AndDownToAStop()
        {
            float speed = 0f;
            for (int frame = 0; frame < 120; frame++)
            {
                float next = BufferBrush.SpeedAfter(speed, 2f, 1f / 60f);
                Assert.Less(next - speed, BufferBrush.FullSpeed * 0.1f, "Smoothly");
                speed = next;
            }

            Assert.Greater(speed, BufferBrush.FullSpeed * 0.95f);
            Assert.Greater(BufferBrush.SpeedAfter(speed, 0f, 1f / 60f), BufferBrush.FullSpeed * 0.8f, "It doesn't stop dead");
            for (int frame = 0; frame < 180; frame++)
            {
                speed = BufferBrush.SpeedAfter(speed, 0f, 1f / 60f);
            }

            Assert.AreEqual(0f, speed);
        }

        [Test]
        public void TheShakeAndTheBrush_HaveTheirParts()
        {
            GameObject cart = Cart().gameObject;
            Transform body = (Transform)Reference(cart.GetComponent<VehicleEngineShake>(), "_body");
            Assert.IsNotNull(body.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsNull(cart.GetComponent<MeshFilter>(), "The root is where the vehicle is, and doesn't shake");
            Assert.IsTrue(Cart().BagSlot.transform.IsChildOf(body), "The bag goes with it");
            Transform bars = (Transform)Reference(cart.GetComponent<VehicleSteering>(), "_bars");
            Assert.IsFalse(bars.IsChildOf(body), "The bars don't, or they shake into the rider's hands");

            GameObject buffer = AssetDatabase.LoadAssetAtPath<GameObject>(Custodial + "JanicartBuffer.prefab");
            Transform brush = (Transform)Reference(buffer.GetComponent<BufferBrush>(), "_brush");
            Assert.IsNotNull(brush.GetComponent<MeshFilter>().sharedMesh, "Tools/export_janicart.py cuts it off the buffer");
        }

        private static Janicart Cart() =>
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Generic/Janicart.prefab").GetComponent<Janicart>();

        private static Object Reference(Object owner, string field) => new SerializedObject(owner).FindProperty(field).objectReferenceValue;

        private static FloorLiquidTraits Traits(FloorLiquidSlip slip) => new(1f, 1f, FloorLiquidDrying.Stays, 300f, slip);
    }
}
