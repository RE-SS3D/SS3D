using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the Security vendor sells nothing without an ID read, refuses an ID without Security or without a bank account, takes its price from that account into Security's budget, checks the ID again on every sale but not when the goods are taken, and locks again when the buyer walks off (id-access CheckAccess, economy.md §5, VendingMachineController) · Not cheaper because: crosses the vendor prefab's access and prices, a powered placed machine, inventory credential lookup, the bank on the network hub, the per-viewer interface RPCs and the electricity tick in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class VendingScenarios : ScenarioFixture
    {
        private const int FirstProduct = 0;

        /// <summary>A flashlight at SecTech, for someone Security doesn't pay.</summary>
        private const int FirstProductPrice = 50;

        /// <summary>The JaniDrobe's push broom, its biggest goods.</summary>
        private const int PushBroom = 5;

        /// <summary>A column of the main room with nothing standing in it, so a spot past a wall there is free.</summary>
        private const int ClearColumn = 0;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator SecurityVendor_SellsOnlyToAReadSecurityId()
        {
            ChangesRoom = true;
            VendingMachineController vendor = PlaceVendor("VendorSecTech", out Vector3 cell);
            yield return WaitFor(() => ((SS3D.Systems.Engineering.IWiredMachine)vendor).WiringPowered, "the area's APC powers the vendor", 10f);

            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
            {
                jobCard.Delete();
                yield return null;
            }

            EmptyHands(Body);
            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            CrewRecord record = idAccess.CreateCrewRecord("Scenario", "Engineer", Department.Engineering,
                new AccessMask(AccessLevel.Engineering));
            idAccess.BindIdCard(card, record.Id);

            Vector3 beside = new(cell.x, Body.transform.position.y, cell.z - 1f);
            Teleport(Body, beside);
            yield return Hold(0.5f);
            yield return Open(vendor);
            Assert.AreEqual(VendingIdState.Locked, vendor.ServerIdStateFor(Body.Owner), "Opening the screen reads nothing");

            int stock = vendor.StockOf(FirstProduct);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct);
            Assert.AreEqual(stock, vendor.StockOf(FirstProduct), "Nothing vends before the ID is read");

            yield return ReadId(vendor, VendingIdState.Denied);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct);
            Assert.AreEqual(stock, vendor.StockOf(FirstProduct), "An Engineering ID buys nothing from Security");

            yield return Console.Expect("accessgrant me Security", "Granted");
            yield return ReadId(vendor, VendingIdState.Granted);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct);
            Assert.AreEqual(stock, vendor.StockOf(FirstProduct), "A card with no bank account buys nothing");

            EconomySubSystem economy = SubSystems.Get<EconomySubSystem>();
            economy.ServerOpenAccount(record.Id, record.Name, Department.Engineering, PayGrade.Crew, "scenario", Body.Owner);
            Assert.IsTrue(economy.Bank.TryGetAccount(record.Id, out BankAccount account));
            int balance = account.Balance;
            Assert.IsTrue(economy.TryGetBudget(Department.Security, out int budget));

            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct);
            yield return WaitFor(() => vendor.TrayCount == 1, "the granted ID vends to the tray", 3f);
            Assert.AreEqual(stock - 1, vendor.StockOf(FirstProduct));
            Assert.AreEqual(balance - FirstProductPrice, account.Balance, "Charged as it was chosen");
            Assert.AreEqual(account.Balance, card.AccountBalance, "The card shows the account behind it");
            Assert.IsTrue(economy.TryGetBudget(Department.Security, out int after));
            Assert.AreEqual(budget + FirstProductPrice, after);

            yield return Console.Expect("accessrevoke me Security", "Revoked");
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct);
            Assert.AreEqual(stock - 1, vendor.StockOf(FirstProduct), "Access revoked since the read: it sells nothing more");
            Assert.AreEqual(VendingIdState.Denied, vendor.ServerIdStateFor(Body.Owner));

            // It lies before the machine, so taking it needs a free hand.
            EmptyHands(Body);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, vendor.TrayIdAt(0));
            yield return WaitFor(() => vendor.TrayCount == 0, "what is bought is anyone's to take, whatever their ID", 3f);
            Assert.AreEqual(balance - FirstProductPrice, account.Balance, "Taking it costs nothing more");

            Teleport(Body, new Vector3(beside.x, beside.y, beside.z - 4f));
            yield return WaitFor(() => vendor.ServerIdStateFor(Body.Owner) == VendingIdState.Locked,
                "walking off closes the screen and forgets the read", 3f);
        }

        // Guards: the JaniDrobe works once placed: it draws power, sells to any crew ID, gives Service's staff their discount and hands the goods over (economy.md §5) · Not cheaper because: the machine is a prefab whose power, stock, prices and tray only meet once it is placed and spawned
        [UnityTest]
        public IEnumerator JaniDrobe_SellsAJanitorABelt_AtTheStaffPrice()
        {
            ChangesRoom = true;
            const int janibelt = 3;
            const int staffPrice = 10;
            VendingMachineController vendor = PlaceVendor("VendorJaniDrobe", out Vector3 cell);
            yield return WaitFor(() => ((SS3D.Systems.Engineering.IWiredMachine)vendor).WiringPowered, "the area's APC powers the vendor", 10f);

            yield return HoldServiceId();
            EconomySubSystem economy = SubSystems.Get<EconomySubSystem>();
            Assert.IsTrue(AccessCredentialResolver.TryResolveBoundRecord(Body.GetComponent<HumanInventory>(), out CrewRecordId id, out _));
            Assert.IsTrue(economy.Bank.TryGetAccount(id, out BankAccount account));
            Assert.IsTrue(economy.TryGetBudget(Department.Service, out int budget));
            int balance = account.Balance;

            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z - 1f));
            yield return Hold(0.5f);
            yield return Open(vendor);
            yield return ReadId(vendor, VendingIdState.Granted);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct, janibelt);
            yield return WaitFor(() => vendor.TrayCount == 1, "the belt vends to the tray", 3f);
            Assert.AreEqual(1, vendor.StockOf(janibelt));
            Assert.AreEqual(balance - staffPrice, account.Balance, "Service's staff pay a fifth");
            Assert.IsTrue(economy.TryGetBudget(Department.Service, out int after));
            Assert.AreEqual(budget + staffPrice, after);

            // It lies before the machine, so taking it needs a free hand.
            EmptyHands(Body);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, vendor.TrayIdAt(0));
            yield return WaitFor(() => vendor.TrayCount == 0, "the belt is handed over", 3f);
            Assert.AreEqual(balance - staffPrice, account.Balance, "Taking it costs nothing more");
        }

        // Guards: a bottle bought with no free hand is left whole, upright and full at the Booze-O-Mat's slot (economy.md §5) · Not cheaper because: where it comes to rest is the placed prefab's slot, its collider, the bottle's own and the physics between them
        [UnityTest]
        public IEnumerator BoozeOMat_LeavesABottleFullAtTheSlot_WhenTheHandIsTaken()
        {
            ChangesRoom = true;
            const int cognac = 0;
            VendingMachineController vendor = PlaceVendor("VendorBoozeOMat", out Vector3 cell);
            yield return WaitFor(() => ((SS3D.Systems.Engineering.IWiredMachine)vendor).WiringPowered, "the area's APC powers the vendor", 10f);
            yield return HoldServiceId();

            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z - 1.2f));
            yield return Hold(0.5f);
            yield return Open(vendor);
            yield return ReadId(vendor, VendingIdState.Granted);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct, cognac);
            yield return WaitFor(() => vendor.TrayCount == 1, "the bottle vends to the tray", 3f);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, vendor.TrayIdAt(0));
            yield return WaitFor(() => vendor.TrayCount == 0, "the bottle is handed over", 3f);
            yield return Hold(1.5f);

            BreakableBottle bottle = Object.FindAnyObjectByType<BreakableBottle>();
            Assert.IsNotNull(bottle, "It stands at the slot");
            Assert.IsNull(bottle.GetComponent<Item>().Container, "The hand held the ID");
            Assert.AreEqual(750f, bottle.GetComponent<SubstanceContainer>().CurrentVolumeMl, 0.5f, "Nothing spilled");
            Assert.Less(Vector3.Angle(bottle.transform.up, Vector3.up), 10f, "It stands upright");
        }

        // Guards: goods bought one after another with no free hand each stand full at the slot, not in each other (economy.md §5) · Not cheaper because: whether they touch is the placed prefab's slot, the items' own colliders and the physics between them
        [UnityTest]
        public IEnumerator Vendor_StandsEachItemClearOfTheLast_WhenTheHandIsTaken([Values("VendorBoozeOMat", "VendorHotDrinks")] string vendorName)
        {
            ChangesRoom = true;
            const int bought = 3;
            VendingMachineController vendor = PlaceVendor(vendorName, out Vector3 cell);
            yield return WaitFor(() => ((SS3D.Systems.Engineering.IWiredMachine)vendor).WiringPowered, "the area's APC powers the vendor", 10f);
            yield return HoldServiceId();
            HashSet<Item> before = new(Object.FindObjectsByType<Item>(FindObjectsSortMode.None));

            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z - 1.2f));
            yield return Hold(0.5f);
            yield return Open(vendor);
            yield return ReadId(vendor, VendingIdState.Granted);
            for (int i = 1; i <= bought; i++)
            {
                int wanted = i;
                yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct, 0);
                yield return WaitFor(() => vendor.TrayCount == wanted, "it vends to the tray", 3f);
            }

            for (int i = 0; i < bought; i++)
            {
                yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, vendor.TrayIdAt(0));
            }

            yield return Hold(1.5f);
            Item[] stood = Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Where(item => !before.Contains(item)).ToArray();
            string seen = string.Join("; ", stood.Select(item => $"{item.name} at {item.transform.position - cell:F2}, "
                + $"{Vector3.Angle(item.transform.up, Vector3.up):F0} deg, {item.GetComponent<SubstanceContainer>().CurrentVolumeMl:F0} mL"));
            Assert.AreEqual(bought, stood.Length, seen);
            foreach (Item item in stood)
            {
                Assert.Less(Vector3.Angle(item.transform.up, Vector3.up), 10f, "Each stands upright: " + seen);
                SubstanceContainer container = item.GetComponent<SubstanceContainer>();
                Assert.AreEqual(container.CapacityMl, container.CurrentVolumeMl, 0.5f, "Nothing spilled: " + seen);
            }
        }

        // Guards: goods too big for the free tile before a vendor stay on its side of the wall behind that tile (AssemblyDropSpots, economy.md §5) · Not cheaper because: the way there is blocked by the placed wall's colliders and the size comes from the broom's model
        [UnityTest]
        public IEnumerator JaniDrobe_KeepsBroomsOnItsSideOfAWall_WhenTheHandIsTaken()
        {
            ChangesRoom = true;
            const int brooms = 2;
            VendingMachineController vendor = PlaceVendor("VendorJaniDrobe", out Vector3 cell, ClearColumn);
            TileObjectSo wall = (TileObjectSo)Tiles.GetAsset("SteelWall");
            for (int x = ScenarioAtmos.MainRoom.xMin; x < ScenarioAtmos.MainRoom.xMax; x++)
            {
                Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(wall, new Vector3(x, 0f, cell.z - 2f), Direction.North, true, true, false, out _));
            }

            yield return WaitFor(() => ((SS3D.Systems.Engineering.IWiredMachine)vendor).WiringPowered, "the area's APC powers the vendor", 10f);
            yield return HoldServiceId();
            HashSet<Item> before = new(Object.FindObjectsByType<Item>(FindObjectsSortMode.None));
            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z - 1f));
            yield return Hold(0.5f);
            yield return Open(vendor);
            yield return ReadId(vendor, VendingIdState.Granted);
            for (int i = 1; i <= brooms; i++)
            {
                int wanted = i;
                yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct, PushBroom);
                yield return WaitFor(() => vendor.TrayCount == wanted, "it vends to the tray", 3f);
            }

            for (int i = 0; i < brooms; i++)
            {
                yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, vendor.TrayIdAt(0));
            }

            yield return Hold(1f);
            Item[] stood = Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Where(item => !before.Contains(item)).ToArray();
            string seen = string.Join("; ", stood.Select(item => $"{item.name} at {item.transform.position - cell:F2}"));
            Assert.AreEqual(brooms, stood.Length, seen);
            foreach (Item item in stood)
            {
                StringAssert.Contains("PushBroom", item.name);
                Assert.Greater(item.transform.position.z, cell.z - 1.5f, "On the vendor's side of the wall: " + seen);
            }
        }

        // Guards: a bottle the cut feed wire flings is a thrown one: it leaves the machine full and breaks where it lands (chemistry.md §3) · Not cheaper because: it starts in the placed prefab's slot, against the machine's own collider, at a random angle
        [UnityTest]
        public IEnumerator BoozeOMat_FlungBottles_KeepTheirDrinkUntilTheyLand()
        {
            ChangesRoom = true;
            const int flings = 8;
            VendingMachineController vendor = PlaceVendor("VendorBoozeOMat", out Vector3 cell);
            Teleport(Body, new Vector3(cell.x + 2f, Body.transform.position.y, cell.z - 3f));
            yield return Hold(0.5f);
            HashSet<BreakableBottle> before = new();
            for (int i = 0; i < flings; i++)
            {
                Assert.IsTrue(vendor.ServerFlingAt(new Vector3(cell.x, 1.1f, cell.z - 3f)));
                BreakableBottle flung = Object.FindObjectsByType<BreakableBottle>(FindObjectsSortMode.None).Single(bottle => before.Add(bottle));
                SubstanceContainer drink = flung.GetComponent<SubstanceContainer>();
                Vector3 from = flung.transform.position;
                for (float waited = 0f; waited < 4f && !flung.IsBroken; waited += Time.deltaTime)
                {
                    Assert.IsTrue(flung.IsBroken || !drink.IsEmpty, $"Fling {i}: it spills nothing in the air");
                    yield return null;
                }

                Assert.IsTrue(flung.IsBroken, $"Fling {i}: it breaks where it lands, now at {flung.transform.position - cell:F2}");
                Assert.Greater(Vector3.Distance(from, flung.transform.position), 0.7f, $"Fling {i}: away from the machine, not in its slot");
            }
        }

        // Guards: what Getmore sells is thrown onto the floor before it and stays on its tray, so Take still hands over that same item, from beyond arm's reach but not past a wall, and a second click on it takes nothing else, and one somebody has picked up is off the tray for good, also when it is set down by the slot again with the screen shut (economy.md §5) · Not cheaper because: it crosses the purchase, a spawned item's physics, the taker's hand and the server's list
        [UnityTest]
        public IEnumerator Getmore_ThrowsOutWhatIsBought_AndTakeHandsItOver()
        {
            ChangesRoom = true;
            VendingMachineController vendor = PlaceVendor("VendorGetmore", out Vector3 cell, ClearColumn);
            yield return WaitFor(() => ((SS3D.Systems.Engineering.IWiredMachine)vendor).WiringPowered, "the area's APC powers the vendor", 10f);
            yield return HoldServiceId();
            HashSet<Item> before = new(Object.FindObjectsByType<Item>(FindObjectsSortMode.None));
            Item[] Sold() => Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Where(item => !before.Contains(item)).ToArray();

            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z - 1.2f));
            yield return Hold(0.5f);
            yield return Open(vendor);
            yield return ReadId(vendor, VendingIdState.Granted);
            int stocked = vendor.StockOf(0);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct, 0);
            yield return WaitFor(() => vendor.TrayCount == 1, "it vends", 3f);
            yield return Hold(1f);

            Item[] thrown = Sold();
            Assert.AreEqual(1, thrown.Length, "The item itself is out of the machine");
            Assert.AreEqual(stocked - 1, vendor.StockOf(0), "and out of stock, once");
            Assert.Less(thrown[0].transform.position.z, cell.z - 0.3f, "It lies before the machine");
            Assert.AreEqual(1, vendor.TrayCount, "and can still be taken from the tray");

            yield return Press(vendor, MachineInterfaceControlIds.Vending.SelectProduct, 0);
            yield return WaitFor(() => vendor.TrayCount == 2, "it vends another", 3f);
            EmptyHands(Body);
            int first = vendor.TrayIdAt(0);

            // The first one rolls out of arm's reach, and a wall goes up between it and the buyer.
            Item second = Sold().Single(item => item != thrown[0]);
            Lay(second, new Vector3(cell.x + 0.4f, 0.15f, cell.z - 0.75f));
            Lay(thrown[0], new Vector3(cell.x, 0.15f, cell.z - 3f));
            Vector3 between = new(cell.x, 0f, cell.z - 2f);
            TileObjectSo wall = (TileObjectSo)Tiles.GetAsset("SteelWall");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(wall, between, Direction.North, true, true, false, out _));
            yield return Hold(0.3f);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, first);
            Assert.AreEqual(2, vendor.TrayCount, "Not past the wall");
            Assert.IsTrue(Tiles.Construction.TryClearTile(between, wall.layer, Direction.North).Success);
            yield return Hold(0.3f);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, first);
            yield return WaitFor(() => vendor.TrayCount == 1, "Take hands the first one over", 3f);
            Hand hand = Body.GetComponent<HumanInventory>().Hands.SelectedHand;
            Assert.AreEqual(2, Sold().Length, "It is the same item, not one more");
            Assert.AreSame(thrown[0], hand.ItemInHand);

            EmptyHands(Body);
            yield return Press(vendor, MachineInterfaceControlIds.Vending.TakeTrayItem, first);
            Assert.AreEqual(1, vendor.TrayCount, "The first one is gone, and a click on it doesn't take the second");
            vendor.RequestClose();
            EmptyHands(Body);
            yield return Hold(0.3f);
            hand.Pickup(second);
            Assert.AreSame(second, hand.ItemInHand, "Picked up off the floor, with the screen shut");
            yield return Hold(0.3f);
            hand.Container.Dump();
            yield return Hold(0.5f);
            Assert.IsTrue(second.Holder.Kind == HolderKind.None && Vector3.Distance(second.transform.position, cell) < 2f, "It lies by the slot again");
            yield return Open(vendor);
            Assert.AreEqual(0, vendor.TrayCount, "but it is off the tray: somebody has had it");
        }

        // Guards: the hit that breaks Getmore's window, a blast included, and each one after it make one or two goods fall out before the machine and take them out of stock; the rest stay for sale (furniture.md) · Not cheaper because: it crosses the tile's integrity, the replicated stage, the placed prefab's window and shelves, spawned items and their physics
        [UnityTest]
        public IEnumerator Getmore_LosesGoodsThroughItsBrokenWindow_HitByHit()
        {
            ChangesRoom = true;
            VendingMachineController vendor = PlaceVendor("VendorGetmore", out Vector3 cell);
            Teleport(Body, new Vector3(cell.x + 2f, Body.transform.position.y, cell.z - 3f));
            yield return Hold(0.5f);
            int stocked = StockIn(vendor);
            HashSet<Item> before = new(Object.FindObjectsByType<Item>(FindObjectsSortMode.None));
            StructuralDamageSubSystem damage = SubSystems.Get<StructuralDamageSubSystem>();
            TileCoord coord = Tiles.QueryService.WorldToTile(vendor.transform.position);
            StructuralIntegrityStage stage = StructuralIntegrityStage.Intact;
            for (int hit = 0; hit < 60 && stage < StructuralIntegrityStage.Damaged; hit++)
            {
                Assert.AreEqual(stocked, StockIn(vendor), $"Hit {hit}: the glass still holds");
                damage.TryApplyStructuralDamage(coord, 3f, StructuralDamageSource.Console);
                Assert.IsTrue(damage.TryGetIntegrity(coord, out stage, out _, out _), $"Hit {hit}: it still stands");
            }

            Assert.AreEqual(StructuralIntegrityStage.Damaged, stage);
            Assert.That(stocked - StockIn(vendor), Is.InRange(1, 2), "The hit that breaks the glass drops one or two");
            for (int hit = 0; hit < 5; hit++)
            {
                int left = StockIn(vendor);
                damage.TryApplyStructuralDamage(coord, 1f, StructuralDamageSource.Console);
                Assert.That(left - StockIn(vendor), Is.InRange(1, 2), $"Hit {hit} after it drops one or two more");
                yield return Hold(0.4f);
            }

            yield return Hold(2f);

            List<Item> fallen = Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Where(item => !before.Contains(item)).ToList();
            Assert.Greater(fallen.Count, 0);
            Assert.AreEqual(stocked - fallen.Count, StockIn(vendor), "What fell is no longer for sale, and the rest is");
            foreach (Item item in fallen)
            {
                Vector3 from = item.transform.position - cell;
                Assert.Less(from.y, 0.5f, $"{item.name} lies on the floor");
                Assert.Less(from.z, -0.3f, $"{item.name} is before the machine, not in it");
                Assert.Less(new Vector2(from.x, from.z).magnitude, 2.5f, $"{item.name} stays near the machine");
            }

            // A blast too weak to reach the next tile, and to wreck the machine on its own.
            VendingMachineController blasted = PlaceVendor("VendorGetmore", out _);
            yield return Hold(0.5f);
            stocked = StockIn(blasted);
            coord = Tiles.QueryService.WorldToTile(blasted.transform.position);
            damage.ResolveBlast(coord, 14f, 14f);
            Assert.IsTrue(damage.TryGetIntegrity(coord, out stage, out _, out _), "It survives the blast");
            Assert.AreEqual(StructuralIntegrityStage.Damaged, stage);
            Assert.That(stocked - StockIn(blasted), Is.InRange(1, 2), "A blast that breaks the glass drops one or two as well");
        }

        private static void Lay(Item item, Vector3 at)
        {
            Rigidbody body = item.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.zero;
            body.position = item.transform.position = at;
        }

        private static int StockIn(VendingMachineController vendor) => Enumerable.Range(0, vendor.ProductCount).Sum(vendor.StockOf);

        /// <summary>Leaves the body holding only an ID of Service's staff, with a bank account behind it.</summary>
        private IEnumerator HoldServiceId()
        {
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
            {
                jobCard.Delete();
                yield return null;
            }

            EmptyHands(Body);
            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            CrewRecord record = idAccess.CreateCrewRecord("Scenario", "Janitor", Department.Service, new AccessMask(AccessLevel.Service));
            idAccess.BindIdCard(inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>(), record.Id);
            SubSystems.Get<EconomySubSystem>().ServerOpenAccount(record.Id, record.Name, Department.Service, PayGrade.Crew, "scenario", Body.Owner);
        }

        private static VendingMachineController PlaceVendor(string soName, out Vector3 cell, int? fromX = null)
        {
            TileObjectSo so = (TileObjectSo)Tiles.GetAsset(soName);
            Assert.IsNotNull(so, soName + " is a registered tile object");
            RectInt room = ScenarioAtmos.MainRoom;
            for (int z = room.yMax - 1; z > room.yMin; z--)
            {
                for (int x = fromX ?? room.xMin; x < room.xMax; x++)
                {
                    cell = new Vector3(x, 0f, z);
                    if (Tiles.CurrentMap.PlaceTileObject(so, cell, Direction.South, true, false, false, out GameObject placed))
                    {
                        return placed.GetComponent<VendingMachineController>();
                    }
                }
            }

            Assert.Fail("No free cell in the main room for " + soName);
            cell = default;
            return null;
        }

        private IEnumerator Open(VendingMachineController vendor)
        {
            InteractionController interactions = Body.GetComponent<InteractionController>();
            string refusal = interactions.RunInteractionForTesting(vendor.gameObject, vendor.transform.position + Vector3.up,
                "OpenMachineInterfaceInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return Hold(0.3f);
        }

        /// <summary>Presses a button on the open screen, as the client sends it, and gives the server a moment.</summary>
        private static IEnumerator Press(VendingMachineController vendor, byte control, int value = 0)
        {
            vendor.CmdSetActionControl(control, value);
            yield return Hold(0.3f);
        }

        private IEnumerator ReadId(VendingMachineController vendor, VendingIdState expected)
        {
            vendor.CmdSetActionControl(MachineInterfaceControlIds.Vending.ReadId, 0);
            yield return WaitFor(() => vendor.ServerIdStateFor(Body.Owner) == expected, "the reader answers " + expected, 3f);
        }
    }
}
