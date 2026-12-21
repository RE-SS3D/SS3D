using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: carrying a tabletop machine (construction.md, Carrying a machine): bolted it can't be lifted; loose it can, with
    // both hands free, and keeps its cell; the hands then do nothing but put it down, on a table or the floor; it is bolted
    // down and charges again; a knockdown puts it on a tile; a map save writes it in on a tile and leaves it in the hands ·
    // Not cheaper because: the interaction path, the hands' rules, the synced carrier and the power grid only meet on
    // spawned, networked objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Drag)]
    public sealed class CarryMachineScenarios : ScenarioFixture
    {
        private static readonly Vector3 Home = new(0f, 0f, -2f);
        private static readonly Vector3 Stand = new(0f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator Charger_IsUnbolted_CarriedToATable_AndChargesThere()
        {
            ChangesRoom = true;
            CarriedMachine machine = PlaceCharger();
            FloorBolts bolts = machine.GetComponent<FloorBolts>();
            PowerCellCharger charger = machine.GetComponent<PowerCellCharger>();
            Item cell = HoldNew(Items.PowerCell); // It goes in from a hand only.
            PowerCellItem power = cell.GetComponent<PowerCellItem>();
            yield return Hold(0.3f);
            power.ServerSetStoredEnergyKwh(0f);
            Assert.IsTrue(charger.ServerInsertCell(cell));
            StandFacing(Stand, Home);
            yield return Hold(0.3f);

            EmptyHands(Body);
            Assert.IsNotNull(Run(machine.gameObject, "LiftMachineInteraction"), "bolted down, it stays");
            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            Assert.IsNull(Run(machine.gameObject, "WrenchInteraction"));
            yield return WaitFor(() => !bolts.Anchored, "the wrench loosens it", 5f);
            Assert.IsNotNull(Run(machine.gameObject, "LiftMachineInteraction"), "with a wrench in hand there is no room for it");
            yield return Hold(0.5f);
            float loose = power.StoredEnergyKwh;
            yield return Hold(1f);
            Assert.AreEqual(loose, power.StoredEnergyKwh, 0.00001f, "loose, it has no power");

            EmptyHands(Body);
            yield return Hold(0.2f);
            Assert.IsNull(Run(machine.gameObject, "LiftMachineInteraction"));
            yield return WaitFor(() => machine.Carrier == Body.NetworkObject, "it is in both hands");

            Hands hands = Body.GetComponent<Hands>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Wrench, Stand, Quaternion.identity);
            foreach (Hand hand in hands.PlayerHands)
                Assert.IsFalse(hand.Container.CanContainItem(wrench), "neither hand takes anything else");
            wrench.Delete();
            Assert.IsFalse(controller.IsRunning, "no sprinting with it");
            Assert.AreSame(charger, cell.GetComponentInParent<PowerCellCharger>(), "its cell comes along");
            Assert.IsTrue(CanBuildAt(Home), "its old tile is free");
            yield return Hold(0.2f);
            Assert.That(Vector3.Distance(machine.transform.position, Body.transform.position), Is.InRange(0.7f, 1.5f), "it is held in front");

            PlacedTileObject table = Place(AssemblyNames.TableSteel, Home);
            Assert.IsNotNull(Run(table.gameObject, "AssemblyTableRemoveSteelTop"), "full hands do nothing else");
            yield return Hold(0.2f);
            Assert.IsNull(Run(table.gameObject, "PutDownMachineInteraction", Home + (Vector3.up * table.tileObjectSO.surfaceHeight)));
            yield return WaitFor(() => !machine.IsCarried, "it is put down");
            Assert.That(Vector3.Distance(machine.transform.position, Home + (Vector3.up * table.tileObjectSO.surfaceHeight)), Is.LessThan(0.01f));
            Assert.IsTrue(machine.GetComponent<Collider>().enabled, "and can be touched again");
            Assert.IsFalse(CarryHands.IsCarrying(Body.NetworkObject));
            Assert.IsFalse(bolts.Anchored, "still loose");

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            Assert.IsNull(Run(machine.gameObject, "WrenchInteraction"));
            yield return WaitFor(() => bolts.Anchored, "it is bolted to the table", 5f);
            Assert.AreEqual(table.tileObjectSO.surfaceHeight, machine.transform.position.y, 0.001f, "where it stays");
            float before = power.StoredEnergyKwh;
            yield return WaitFor(() => power.StoredEnergyKwh > before, "it charges again", 10f);
        }

        [UnityTest]
        public IEnumerator FallingOver_AndSavingTheMap_PutItOnATile()
        {
            ChangesRoom = true;
            CarriedMachine machine = PlaceCharger();
            PlacedTileObject placed = machine.GetComponent<PlacedTileObject>();
            Assert.IsTrue(machine.GetComponent<FloorBolts>().ServerSetBolted(Tiles.CurrentMap, false));
            StandFacing(Stand, Home);
            EmptyHands(Body);
            yield return Hold(0.3f);
            Assert.IsNull(Run(machine.gameObject, "LiftMachineInteraction"));
            yield return WaitFor(() => machine.IsCarried, "it is carried");

            SavedTileMap saved = (SavedTileMap)new TileMapPersistenceContributor(() => Tiles).Capture();
            Assert.IsTrue(machine.IsCarried && placed.IsLifted, "a save leaves it in their hands");
            Assert.IsTrue(saved.savedChunkList.SelectMany(chunk => chunk.savedTiles).OfType<SavedTileSingleLocation>().Any(
                tile => tile.Layer == TileLayer.FurnitureTop && tile._placedSaveObject.tileObjectSOName == placed.tileObjectSO.NameString),
                "and writes it in on a tile");
            CarriedMachine.ServerSettleAll(mapGoes: false);
            Assert.IsFalse(machine.IsCarried || placed.IsLifted, "clearing the map would put it on a tile");
            yield return Hold(0.2f);

            StandFacing(new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y + 1f), machine.transform.position);
            yield return Hold(0.3f);
            Assert.IsTrue(machine.ServerLift(Body.GetComponent<Hands>().SelectedHand));
            yield return Hold(0.2f);
            Body.GetComponent<Ragdoll>().ServerKnockdown(1f);
            yield return WaitFor(() => !machine.IsCarried, "it falls from their hands");
            Assert.IsFalse(placed.IsLifted);
            Assert.AreEqual(0f, machine.transform.position.y, 0.001f);
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(
                Tiles.QueryService.WorldToTile(machine.transform.position, Tiles.CurrentMap.MapId), TileLayer.FurnitureTop, Direction.North, out ITileOccupant there));
            Assert.AreSame(placed, there);
            yield return WaitFor(() => !Body.GetComponent<Ragdoll>().IsKnockedDown, "they get up", 10f);
        }

        private static CarriedMachine PlaceCharger() => Place(AssemblyNames.PowerCellCharger, Home).GetComponent<CarriedMachine>();

        private static PlacedTileObject Place(string asset, Vector3 cell)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset(asset), cell, Direction.North, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{asset} is placed at {cell}");
            return placed.Instance.GetComponent<PlacedTileObject>();
        }

        private static bool CanBuildAt(Vector3 cell) => Tiles.CurrentMap.EvaluateBuild(
            (TileObjectSo)Tiles.GetAsset(AssemblyNames.PowerCellCharger), cell, Direction.North, replaceExisting: false).Length == 0;

        private void StandFacing(Vector3 at, Vector3 point)
        {
            Teleport(Body, new Vector3(at.x, Body.transform.position.y, at.z));
            Vector3 look = point - at;
            look.y = 0f;
            Body.transform.rotation = Quaternion.LookRotation(look);
            Physics.SyncTransforms();
        }

        private Item HoldNew(string itemId)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(item));
            return item;
        }

        private string Run(GameObject target, string genericName) => Run(target, genericName, target.transform.position + (Vector3.up * 0.1f));

        private string Run(GameObject target, string genericName, Vector3 point) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(target, point, genericName, IntentType.Help);
    }
}
