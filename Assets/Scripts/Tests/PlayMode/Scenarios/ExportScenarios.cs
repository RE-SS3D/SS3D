using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Cargo;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: selling off the export pads end to end (cargo.md §7): only a Cargo ID sells, nothing goes while somebody stands on a pad, a crate sells with what is packed in it and frees its tile, what nobody buys is set down, the budget gets what the scanner quoted, and a parcel's barcode pays its owner's account their cut · Not cheaper because: pads read physics triggers, crates leave the tile map and items leave their containers over the network, in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class ExportScenarios : ScenarioFixture
    {
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator Pads_SellCratesAndParcels_AndPayTheBarcode()
        {
            ChangesRoom = true;
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            EconomySubSystem economy = SubSystems.Get<EconomySubSystem>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            RectInt room = ScenarioAtmos.MainRoom;
            Vector3 consoleCell = new(room.xMin, 0f, room.yMax - 1);
            Vector3 crateCell = new(room.xMin + 2, 0f, room.yMin + 2);
            Vector3 parcelCell = crateCell + Vector3.right;
            CargoConsoleController console = Place("CargoOrderingConsole", consoleCell).GetComponent<CargoConsoleController>();
            Place("ExportPad", crateCell);
            Place("ExportPad", parcelCell);
            Assert.IsNotNull(console.Exports, "The console is wired to the export prices");
            CargoLedger.Shared.Sync(int.MinValue + 1, null, null); // forget any earlier binding

            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
                jobCard.Delete();
            EmptyHands(Body);
            Teleport(Body, new Vector3(consoleCell.x, Body.transform.position.y, consoleCell.z - 1f));

            // A crate with something to sell and something nobody buys, and a wrapped vest beside it.
            SupplyCrate crate = SupplyCrateSpawner.ServerSpawn(Reference(Items.SupplyCrate), crateCell);
            crate.ServerPack(SupplyPack.Create("test", "Test", "Test", 100, new[] { Reference(Items.HelmetSecurity), Reference(Items.Mop) }), new CrateShipment { OrderId = 9100 });
            Item helmet = Stored(crate, "HelmetSecurity");
            Item mop = Stored(crate, "Mop");
            Item paper = items.SpawnItem(Items.Parcel, parcelCell + (Vector3.up * 0.1f), Quaternion.identity);
            Item vest = items.SpawnItem(Items.ArmorVestSecurity, Body.transform.position, Quaternion.identity);
            Parcel parcel = paper.GetComponent<Parcel>();
            Assert.IsTrue(parcel.Contents.AddItem(vest), "The vest goes in the parcel");

            // Ada's barcode on the parcel.
            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
            CrewRecord ada = idAccess.CreateCrewRecord("Ada", "Assistant", Department.Civilian, new AccessMask(AccessLevel.None));
            economy.Bank.Open(ada.Id, "Ada", Department.Civilian, PayGrade.Assistant);
            idAccess.BindIdCard(card, ada.Id);
            UniversalScanner scanner = items.SpawnItem(Items.UniversalScanner, Body.transform.position, Quaternion.identity).GetComponent<UniversalScanner>();
            yield return null;
            Assert.IsFalse(scanner.ServerTag(parcel.gameObject, inventory), "No ID registered yet");
            Assert.IsTrue(scanner.ServerRegister(inventory));
            Assert.IsTrue(scanner.ServerTag(parcel.gameObject, inventory));
            Assert.IsFalse(scanner.ServerTag(parcel.gameObject, inventory), "One barcode a package");
            Assert.AreEqual(UniversalScanner.StartingPaper - 1, scanner.PaperCount);
            yield return Hold(0.5f);

            Assert.AreEqual(CargoRefusal.NoExportAuthority, console.ServerSendExports(Body.Owner), "Ada isn't Cargo");
            yield return WaitFor(() => console.IsPowered, "the console's APC powers it", 3f);
            CrewRecord cargo = idAccess.CreateCrewRecord("Bo", "Cargo Technician", Department.Cargo, new AccessMask(AccessLevel.Cargo));
            idAccess.BindIdCard(card, cargo.Id);
            yield return null;

            Vector3 away = Body.transform.position;
            Teleport(Body, new Vector3(parcelCell.x, away.y, parcelCell.z));
            yield return Hold(0.3f);
            Assert.AreEqual(CargoRefusal.UnsafeCargo, console.ServerSendExports(Body.Owner), "Nobody is sold");
            Assert.IsTrue(crate != null && helmet != null && vest != null, "and nothing else goes meanwhile");
            Teleport(Body, away);
            yield return Hold(0.3f);

            // Quoted one after the other each is at the full price; sold together they still are, being different goods.
            int crateWorth = scanner.ServerScan(crate.gameObject, inventory).Total;
            int parcelWorth = scanner.ServerScan(parcel.gameObject, inventory).Total;
            Assert.AreEqual(300, crateWorth, "/tg/'s 200 for the crate and 100 for the helmet");
            Assert.AreEqual(100, parcelWorth);

            int budget = console.Ledger.Balance;
            Assert.IsTrue(economy.Bank.TryGetAccount(ada.Id, out BankAccount account));
            int savings = account.Balance;
            Assert.AreEqual(CargoRefusal.None, console.ServerSendExports(Body.Owner));
            Assert.AreEqual(budget + crateWorth + (parcelWorth / 2), console.Ledger.Balance, "The budget gets the price less Ada's half");
            Assert.AreEqual(savings + (parcelWorth / 2), account.Balance, "and Ada gets hers");
            Assert.AreEqual(3, console.Ledger.Entries.Count(entry => entry.Kind == CargoLedgerKind.Export), "A line each for crates, helmets and vests");

            yield return Hold(0.3f);
            Assert.IsTrue(crate == null && helmet == null && vest == null && parcel == null, "What was sold is gone, the parcel's paper too");
            Assert.IsTrue(mop != null && mop.Container == null, "The mop nobody buys is left");
            Assert.Less(Vector2.Distance(Flat(mop.transform.position), Flat(crateCell)), 1f, "where the crate stood");
            Assert.AreEqual(CargoRefusal.NothingToSell, console.ServerSendExports(Body.Owner));
            Assert.IsNotNull(SupplyCrateSpawner.ServerSpawn(Reference(Items.SupplyCrate), crateCell), "The crate's tile is free again");
        }

        private static Item Stored(SupplyCrate crate, string prefab) => crate.GetComponentsInChildren<AttachedContainer>(true)
            .SelectMany(container => container.Items).First(item => item.Asset.Id == (string)typeof(Items).GetField(prefab).GetValue(null));

        private static GameObject Place(string soName, Vector3 cell)
        {
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(soName), cell, Direction.South, true, false, false,
                out GameObject placed), soName + " is placed");
            return placed;
        }

        private static ObjectAssetReference Reference(string id)
        {
            ObjectAssetReference reference = ScriptableObject.CreateInstance<ObjectAssetReference>();
            reference.Id = id;
            reference.Database = "c2644d7b34e956743a0bc485e7ca5e37";
            return reference;
        }

        private static Vector2 Flat(Vector3 v) => new(v.x, v.z);
    }
}
