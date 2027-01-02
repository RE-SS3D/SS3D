using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Mail;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Economy;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the cargo shuttle there and back (cargo.md §2, §7): it buys the cart as it leaves CentCom and docks with the crate aboard, it won't leave with somebody aboard and CentCom puts back whoever steps on later, and at CentCom a crate sells with what is packed in it, a parcel's barcode pays its owner, what nobody buys is gone too and CentCom says what it got; waiting mail comes in a crate of its own, a letter opens for whoever it is for and nobody else, and its money goes on their card (cargo.md §6a) · Not cheaper because: it needs a flying grid, doors, spawned bodies and containers over the network, in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class CargoShuttleScenarios : ScenarioFixture
    {
        /// <summary>The middle window of the room's west wall, which becomes the airlock.</summary>
        private static readonly Vector3 DockTile = new(-3f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static CargoShuttleSubSystem Shuttle => SubSystems.Get<CargoShuttleSubSystem>();

        private static ShuttleGrid Grid => Shuttle.ServerGrid;

        [UnityTest]
        public IEnumerator Shuttle_BringsTheCart_AndSellsWhatItTakesAway()
        {
            ChangesRoom = true;
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            EconomySubSystem economy = SubSystems.Get<EconomySubSystem>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            ExportMarket.Shared.IsSteady = true; // nothing sells for more than its price
            RectInt room = ScenarioAtmos.MainRoom;
            Vector3 consoleCell = new(room.xMax - 1, 0f, room.yMax - 1);
            CargoConsole console = Place("CargoOrderingConsole", consoleCell, Direction.South).GetComponent<CargoConsole>();
            CargoLedger.Shared.Sync(int.MinValue + 1, null, null); // forget any earlier binding
            yield return WaitFor(() => console.IsPowered, "the console's APC powers it", 3f);

            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
                jobCard.Delete();
            EmptyHands(Body);
            Vector3 home = new(consoleCell.x, Body.transform.position.y, consoleCell.z - 1f);
            Teleport(Body, home);
            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
            CrewRecord ada = idAccess.CreateCrewRecord("Ada", "Assistant", Department.Civilian, new AccessMask(AccessLevel.None));
            economy.Bank.Open(ada.Id, "Ada", Department.Civilian, PayGrade.Assistant);
            idAccess.BindIdCard(card, ada.Id);
            yield return null;

            // A vest in a parcel with Ada's barcode on it.
            Item paper = items.SpawnItem(Items.Parcel, home, Quaternion.identity);
            Item vest = items.SpawnItem(Items.ArmorVestSecurity, home, Quaternion.identity);
            Parcel parcel = paper.GetComponent<Parcel>();
            Assert.IsTrue(parcel.Contents.AddItem(vest), "The vest goes in the parcel");
            UniversalScanner scanner = items.SpawnItem(Items.UniversalScanner, home, Quaternion.identity).GetComponent<UniversalScanner>();
            yield return null;
            Assert.IsFalse(scanner.ServerTag(parcel.gameObject, inventory), "No ID registered yet");
            Assert.IsTrue(scanner.ServerRegister(inventory));
            Assert.IsTrue(scanner.ServerTag(parcel.gameObject, inventory));
            Assert.IsFalse(scanner.ServerTag(parcel.gameObject, inventory), "One barcode a package");
            Assert.AreEqual(UniversalScanner.StartingPaper - 1, scanner.PaperCount);

            Assert.AreEqual(CargoRefusal.NoDock, console.ServerSendShuttle(), "The test room has no airlock for it");
            MakeDock();

            // It is paid as it leaves CentCom, and comes with it.
            DepartmentBudget budget = economy.Bank.BudgetOf(Department.Cargo);
            budget.Adjust(3000 - budget.Balance);
            Assert.AreEqual(CargoRefusal.None, console.ServerOrder(0, CargoShuttleTrip.CardOf(Body.Owner)));
            CargoOrder order = console.Ledger.Orders.Last();
            yield return CargoShuttleTrip.Fetch(console);
            Assert.AreEqual((CargoOrderState.Delivered, 3000 - order.Price), (order.State, console.Ledger.Balance));
            SupplyCrate brought = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None).Single(each => each.OrderId == order.Id);
            Assert.AreEqual(Grid.Id, brought.GetComponent<PlacedTileObject>().MapId);
            Assert.IsTrue(Shuttle.ServerIsAboard(brought));

            // Nobody is sent to CentCom.
            Teleport(Body, Aboard(3, 7, home.y));
            yield return Hold(0.3f);
            Assert.AreEqual(CargoRefusal.UnsafeCargo, console.ServerSendShuttle());
            Assert.AreEqual(CargoShuttlePlace.Station, Shuttle.ServerPlace);
            Teleport(Body, home);

            // Nor what CentCom won't have, in a locker wrenched to the deck. Guards: bolted pieces used to be skipped unseen.
            Assert.IsTrue(Tiles.TryGetMap(Grid.Id, out TileMap hull));
            Vector3 free = Enumerable.Range(1, 5).Select(x => new Vector3(x, 0f, 5f)).First(tile => SupplyCrateSpawner.IsFree(Reference(Items.SupplyCrate), hull, tile));
            Assert.IsTrue(hull.PlaceTileObject((TileObjectSo)Tiles.GetAsset("Locker"), free, Direction.North, true, false, false, out GameObject locker));
            FloorBolts bolts = locker.GetComponent<FloorBolts>();
            Assert.IsTrue(bolts.Anchored || bolts.ServerSetBolted(hull, true));
            Item smuggled = items.SpawnItem(Items.MailLetter, home, Quaternion.identity);
            Assert.IsTrue(locker.GetComponentInChildren<AttachedContainer>(true).AddItem(smuggled));
            yield return Hold(0.3f);
            Assert.AreEqual(CargoRefusal.UnsafeCargo, console.ServerSendShuttle());
            smuggled.Delete();
            hull.ClearTileObject(free, locker.GetComponent<PlacedTileObject>().Layer, Direction.North);
            yield return Hold(0.3f);

            // A crate with something to sell and something nobody buys, and the parcel beside it. The other crate goes back full.
            SupplyCrate crate = SupplyCrateSpawner.ServerStand(Reference(Items.SupplyCrate), hull, free);
            float errorChance = PackingSlipAudit.ErrorChance;
            PackingSlipAudit.ErrorChance = 0f; // nothing missing from it
            crate.ServerPack(SupplyPack.Create("test", "Test", "Test", 100, new[] { Reference(Items.HelmetSecurity), Reference(Items.Mop) }), new CrateShipment { OrderId = 9100 });
            PackingSlipAudit.ErrorChance = errorChance;
            Item helmet = Stored(crate, Items.HelmetSecurity);
            Item mop = Stored(crate, Items.Mop);
            parcel.transform.position = Aboard(3, 8, Grid.transform.position.y + 0.3f);
            Physics.SyncTransforms();
            brought.transform.position = home + Vector3.left + (Vector3.down * (home.y - brought.transform.position.y));
            yield return Hold(0.5f);
            Assert.IsTrue(Shuttle.ServerIsAboard(parcel));
            int crateWorth = scanner.ServerScan(crate.gameObject, inventory).Total;
            int parcelWorth = scanner.ServerScan(parcel.gameObject, inventory).Total;
            Assert.AreEqual((300, 100), (crateWorth, parcelWorth), "/tg/'s 200 for the crate and 100 each for the helmet and the vest");

            Assert.IsTrue(economy.Bank.TryGetAccount(ada.Id, out BankAccount account));
            int held = console.Ledger.Balance;
            int savings = account.Balance;
            Assert.AreEqual(CargoRefusal.None, console.ServerSendShuttle());
            Teleport(Body, Aboard(3, 7, home.y)); // once it is leaving
            yield return CargoShuttleTrip.Leave(() => Assert.IsTrue(Grid.HasDeckUnder(Body.transform.position), "Whoever stepped on rides along"));
            Assert.Less(Vector2.Distance(Flat(Body.transform.position), Flat(DockTile)), 9f, "and CentCom puts them back");
            Assert.AreEqual(held + crateWorth + (parcelWorth / 2), console.Ledger.Balance, "The budget gets the price less Ada's half");
            Assert.AreEqual(savings + (parcelWorth / 2), account.Balance, "and Ada gets hers");
            Assert.AreEqual(3, console.Ledger.Entries.Count(entry => entry.Kind == CargoLedgerKind.Export), "A line each for crates, helmets and vests");
            StringAssert.Contains("Contraband found", Shuttle.ServerMessage);
            StringAssert.Contains("+200 credits: Received crates (1).", Shuttle.ServerMessage);

            yield return Hold(0.3f);
            Assert.IsTrue(crate == null && helmet == null && vest == null && parcel == null, "What was sold is gone, the parcel's paper too");
            Assert.IsTrue(mop == null, "and so is the mop nobody buys");
            Assert.IsNotNull(brought, "What was unloaded stays");

            // Guards: a hull whose parts stayed behind in space once the host lost sight of them, so that only the crates came.
            PlacedTileObject[] parts = Object.FindObjectsByType<PlacedTileObject>(FindObjectsSortMode.None)
                .Where(part => part.MapId == Grid.Id && !part.TryGetComponent(out Draggable _)).ToArray();
            Assert.IsNotEmpty(parts);
            yield return WaitFor(() => parts.All(part => !part.NetworkObject.Observers.Contains(Body.Owner)), "the hull is out of sight", 30f);
            yield return Hold(0.3f);
            Assert.IsTrue(parts.All(part => part.transform.IsChildOf(Grid.transform)), "It is still one hull");

            // The same hull comes again, empty this time.
            ShuttleGrid same = Grid;
            Shuttle.ServerMail.Tick(MailRoom.IntervalSeconds, System.DayOfWeek.Monday, () => 3);
            yield return CargoShuttleTrip.Fetch(console);
            Assert.AreSame(same, Grid);
            Assert.AreEqual(DockPhase.Docked, Grid.ServerDockPhase);

            // With the mail, which isn't for sale and nobody else's to read.
            SupplyCrate post = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None).Single(each => each.IsMail);
            MailPiece[] mail = post.GetComponentsInChildren<AttachedContainer>(true).SelectMany(container => container.Items)
                .Select(item => item.GetComponent<MailPiece>()).Where(piece => piece != null).ToArray();
            Assert.AreEqual(6, mail.Length);
            Assert.IsTrue(mail.All(piece => piece.Title.Length > 0 && piece.Contents.ItemCount > 0), "Each says who it is for and has something in it");
            Assert.AreEqual(CargoRefusal.UnsafeCargo, console.ServerSendShuttle(), "CentCom won't have it back");

            Mind mind = Body.GetComponent<Entity>().Mind;
            int opened = Shuttle.ServerMail.Opened;
            MailPiece letter = items.SpawnItem(Items.MailLetter, home, Quaternion.identity).GetComponent<MailPiece>();
            letter.ServerAddress(new MailAddressee(mind, "Ada", "Assistant", Department.Civilian));
            Assert.AreEqual("mail for Ada (Assistant)", letter.Title);
            Assert.IsTrue(letter.ServerMayOpen(mind));
            Assert.IsFalse(letter.ServerMayOpen(null), "It is somebody else's");
            Item inside = letter.Contents.Items.Single();
            letter.ServerOpen(Body.NetworkObject);
            yield return Hold(0.3f);
            Assert.IsTrue(letter == null && inside != null && inside.Container == null, "The letter is gone and what was in it is out");
            Assert.AreEqual(opened + 1, Shuttle.ServerMail.Opened);

            SpaceCash cash = items.SpawnItem(Items.SpaceCash, home, Quaternion.identity).GetComponent<SpaceCash>();
            cash.ServerSetCredits(500);
            savings = account.Balance;
            Assert.IsTrue(cash.ServerDeposit(card));
            Assert.IsFalse(cash.ServerDeposit(card), "once");
            Assert.AreEqual(savings + 500, account.Balance);
        }

        [TearDown]
        public void LetThePricesMoveAgain() => ExportMarket.Shared.IsSteady = false;

        /// <summary>An airlock in the west wall, with the cargo dock's marker in it.</summary>
        private static void MakeDock()
        {
            Tiles.CurrentMap.ClearTileObject(DockTile, TileLayer.Turf, Direction.North);
            Place("ExternalAirlock", DockTile, Direction.East);
            Assert.IsTrue(Tiles.SpawnPoints.TryPlace(SpawnPointRecord.ForCargoDock(DockTile, Direction.West)));
        }

        /// <summary>A tile of the shuttle as it stands now, at height <paramref name="y"/>.</summary>
        private static Vector3 Aboard(int x, int z, float y)
        {
            Vector3 world = Grid.Shown.PointToWorld(new Vector3(x, 0f, z));
            return new Vector3(world.x, y, world.z);
        }

        private static Item Stored(SupplyCrate crate, string id) => crate.GetComponentsInChildren<AttachedContainer>(true)
            .SelectMany(container => container.Items).First(item => item.Asset.Id == id);

        private static GameObject Place(string soName, Vector3 cell, Direction direction)
        {
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(soName), cell, direction, true, false, false,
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
