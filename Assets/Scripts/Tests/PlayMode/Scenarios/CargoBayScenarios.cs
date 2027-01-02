using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Bots;
using SS3D.Systems.Cargo;
using SS3D.Systems.Computers;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Npc;
using SS3D.Systems.Roles;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>A Cargo Technician's start in the disposal test station's cargo bay (Tools/generate_disposal_test_station.py).</summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public sealed class CargoBayScenarios : ScenarioFixture
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/disposaltest.json";

        protected override bool ChecksRoomAir => false;

        protected override bool FreshBodyPerScenario => false;

        protected override string Job => "Cargo Technician";

        // Guards: the round start gives the technician the bay, and the ID they start with runs it but not the office.
        [UnityTest]
        public IEnumerator Technician_StartsInThePoweredBay_AndTheirIdOrdersACrate()
        {
            Assert.IsTrue(SubSystems.Get<RoleSubSystem>().TryGetRole(Host, out RoleData role));
            Assert.AreEqual("Cargo Technician", role.Name);
            Assert.AreEqual("Cargo Bay", RoomAt(Body.transform.position));

            CargoConsole console = Object.FindObjectsByType<CargoConsole>(FindObjectsSortMode.None)
                .Single(each => RoomAt(each.transform.position) == "Cargo Bay");
            yield return WaitFor(() => console.IsPowered, "the bay's APC powers its console", 15f);

            HumanInventory inventory = Body.GetComponentInParent<HumanInventory>();
            Assert.IsTrue(DoorAt(-13, -6).TryAuthorizeInventory(inventory, out _), "The bay's door opens to Cargo");
            Assert.IsFalse(DoorAt(-21, -6).TryAuthorizeInventory(inventory, out _), "The office is the Quartermaster's");

            DepartmentBudget budget = SubSystems.Get<EconomySubSystem>().Bank.BudgetOf(Department.Cargo);
            budget.Adjust(1000 - budget.Balance);
            Assert.AreEqual(CargoRefusal.None, console.ServerOrder(0, CargoShuttleTrip.CardOf(Body.Owner)));
            CargoOrder order = console.Ledger.Orders.Last();
            Assert.AreEqual(CargoOrderState.Approved, order.State, "It goes in the cart");
            yield return CargoShuttleTrip.Fetch(console);
            Assert.AreEqual((CargoOrderState.Delivered, 1000 - order.Cost), (order.State, budget.Balance), "It comes to the bay's dock");
        }

        // Guards: Engineering's computer comes up with its orders and takes them only by the card in it, and the crate opens nowhere but in Engineering, where it pays Cargo (cargo.md §3)
        [UnityTest]
        public IEnumerator EngineeringOrdersFree_ByTheCardInItsComputer_AndOnlyOpensTheCrateAtHome()
        {
            ComputerDevice computer = Object.FindObjectsByType<DepartmentConsole>(FindObjectsSortMode.None)
                .Single(each => each.Department == Department.Engineering).GetComponent<ComputerDevice>();
            CargoConsole console = Object.FindObjectsByType<CargoConsole>(FindObjectsSortMode.None)
                .Single(each => RoomAt(each.transform.position) == "Cargo Bay");
            CargoLedger ledger = console.Ledger;
            yield return WaitFor(() => console.IsPowered && computer.ServerTurnOn(), "both have power, and the computer comes on", 15f);
            Assert.AreEqual(DepartmentOrdersApp.AppId, computer.OpenAppId, "It comes up with its orders");

            int before = ledger.Orders.Count;
            Ask(computer, DepartmentOrdersApp.Order, 0, "engineering-tools");
            yield return Hold(1.1f);
            CrewRecord other = ComputerDeviceScenarios.GiveCard(computer, "Bo Reis", "Doctor", AccessLevel.Medical);
            yield return WaitFor(() => computer.Card != null && computer.Card.OwnerName == other.Name, "a doctor's card is in");
            Ask(computer, DepartmentOrdersApp.Order, 0, "engineering-tools");
            Assert.AreEqual(before, ledger.Orders.Count, "Neither without a card nor by another department's");

            computer.Slots.ServerTakeOut(DeviceSlotKind.Card, null);
            yield return Hold(1.1f);
            CrewRecord engineer = ComputerDeviceScenarios.GiveCard(computer, "Ana Lima", "Engineer", AccessLevel.Engineering);
            yield return WaitFor(() => computer.Card != null && computer.Card.OwnerName == engineer.Name, "an engineer's card is in");
            int balance = ledger.Balance;
            Ask(computer, DepartmentOrdersApp.Order, 0, "medical-basic");
            Assert.AreEqual(before, ledger.Orders.Count, "Not Medical's things");
            yield return Hold(1.1f);
            Ask(computer, DepartmentOrdersApp.Order, 0, "engineering-tools");
            CargoOrder order = ledger.Orders.Last();
            Assert.AreEqual((before + 1, Department.Engineering, balance), (ledger.Orders.Count, order.Department, ledger.Balance));
            yield return Hold(1.1f);
            Ask(computer, DepartmentOrdersApp.Cancel, order.Id, string.Empty);
            Assert.AreEqual(CargoOrderState.Approved, order.State, "An engineer is no head of staff");

            yield return CargoShuttleTrip.Fetch(console);
            SupplyCrate crate = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None).Single(each => each.OrderId == order.Id);
            Assert.AreEqual(CargoRefusal.UnsafeCargo, console.ServerSendShuttle(), "It can't be sold");
            CrateDeliveryLock delivery = crate.GetComponent<CrateDeliveryLock>();
            HumanInventory technician = Body.GetComponentInParent<HumanInventory>();
            Assert.IsTrue(delivery.IsLocked);
            Assert.IsFalse(crate.ServerOpen(technician), "Not in the bay");
            float floor = crate.transform.position.y;
            crate.transform.position = new Vector3(-11f, floor, -12f);
            yield return Hold(0.3f);
            Assert.AreEqual("Engineering", RoomAt(crate.transform.position));
            Assert.IsTrue(crate.ServerOpen(technician));
            Assert.IsFalse(delivery.IsLocked);
            Assert.AreEqual(balance + CargoLedger.DepartmentReward(order.Cost), ledger.Balance, "Cargo is paid for bringing it");
        }

        // Guards: the map's delivery line, from the bay's chute to the department a wrapped crate is tagged for; without a tag it comes out at the far end
        [UnityTest]
        public IEnumerator AWrappedCrate_DownTheBaysChute_ComesOutAtTheDepartmentItIsTaggedFor()
        {
            DisposalUnit chute = Object.FindObjectsByType<DisposalUnit>(FindObjectsSortMode.None)
                .Single(each => each.IsChute && RoomAt(each.transform.position) == "Cargo Bay");
            FurnitureParcel crate = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None)
                .Select(each => each.GetComponent<FurnitureParcel>()).First(each => !each.Wrapped && !each.Stowed);
            crate.ServerWrap();
            (DisposalDestination Tag, string Room)[] deliveries =
            {
                (DisposalDestination.Security, "Security"), (DisposalDestination.Engineering, "Engineering"),
                (DisposalDestination.Medbay, "Medical"), (DisposalDestination.Research, "Science"),
                (DisposalDestination.Bar, "Service"), (DisposalDestination.None, "Service"),
            };
            foreach ((DisposalDestination tag, string room) in deliveries)
            {
                crate.ServerSetDestination(tag);
                Assert.IsTrue(chute.ServerCatch(crate), $"The chute takes it for {tag}");
                yield return WaitFor(() => !crate.Stowed, $"it comes out for {tag}", 30f);
                yield return Hold(1f);
                Assert.AreEqual(room, RoomAt(crate.transform.position), $"tagged {tag}, at {crate.transform.position}");
            }
        }

        // Guards: a MULEbot deleted with a crate on it used to leave the crate lifted for good: on no tile, in no save, and no MULEbot would take it
        [UnityTest]
        public IEnumerator ADeletedMulebot_LeavesItsCrateStandingOnATile()
        {
            SupplyCrate crate = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None)
                .First(each => MuleLoad.Takes(each.gameObject, false) && !each.GetComponent<FurnitureParcel>().Stowed && RoomAt(each.transform.position) != null);
            PlacedTileObject placed = crate.GetComponent<PlacedTileObject>();
            Assert.IsTrue(SupplyCrateSpawner.ServerSpawnBeside("mulebot", crate));
            MuleLoad mule = Object.FindObjectsByType<MuleLoad>(FindObjectsSortMode.None)
                .OrderBy(each => (each.transform.position - crate.transform.position).sqrMagnitude).First();
            yield return Hold(0.3f);
            Assert.IsTrue(mule.ServerTake(crate.gameObject));
            yield return Hold(0.3f);
            Assert.IsTrue(placed.IsLifted, "It is off its tile while it is carried");

            NpcSubSystem.ServerDespawn(mule.GetComponent<NpcActor>());
            yield return Hold(0.3f);
            Assert.IsTrue(mule == null && crate != null, "Only the bot is gone");
            Assert.IsFalse(placed.IsLifted);
            Vector3 at = TileMaps.FrameOf(placed.MapId).ToMap(crate.transform.position);
            Assert.Less(Vector2.Distance(new Vector2(at.x, at.z), placed.WorldOrigin), 0.3f, "It stands where the map has it");
            Assert.IsTrue(MuleLoad.Takes(crate.gameObject, false), "and another MULEbot can take it");
        }

        private static void Ask(ComputerDevice computer, byte action, int value, string text)
        {
            Assert.IsTrue(computer.OpenAppId == DepartmentOrdersApp.AppId || computer.ServerOpenApp(DepartmentOrdersApp.AppId));
            computer.ServerInput(DepartmentOrdersApp.AppId, new ComputerInput(action, value, text));
        }

        private static AirLockAccessGate DoorAt(int x, int z) =>
            Object.FindObjectsByType<AirLockAccessGate>(FindObjectsSortMode.None)
                .Single(door => Mathf.RoundToInt(door.transform.position.x) == x && Mathf.RoundToInt(door.transform.position.z) == z);

        private static string RoomAt(Vector3 position)
        {
            TileCoord tile = SubSystems.Get<TileSubSystem>().QueryService.WorldToTile(position);
            return SubSystems.Get<AreaSubSystem>().TryGetAreaForTile(tile, out AreaRecord area) ? area.DisplayName : null;
        }
    }
}
