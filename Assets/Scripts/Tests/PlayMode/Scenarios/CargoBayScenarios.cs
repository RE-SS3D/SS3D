using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Cargo;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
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

            CargoConsoleController console = Object.FindObjectsByType<CargoConsoleController>(FindObjectsSortMode.None)
                .Single(each => RoomAt(each.transform.position) == "Cargo Bay");
            yield return WaitFor(() => console.IsPowered, "the bay's APC powers its console", 15f);

            HumanInventory inventory = Body.GetComponentInParent<HumanInventory>();
            Assert.IsTrue(DoorAt(-13, -6).TryAuthorizeInventory(inventory, out _), "The bay's door opens to Cargo");
            Assert.IsFalse(DoorAt(-21, -6).TryAuthorizeInventory(inventory, out _), "The office is the Quartermaster's");

            DepartmentBudget budget = SubSystems.Get<EconomySubSystem>().Bank.BudgetOf(Department.Cargo);
            budget.Adjust(1000 - budget.Balance);
            Assert.AreEqual(CargoRefusal.None, console.ServerOrder(0, Body.Owner));
            CargoOrder order = console.Ledger.Orders.Last();
            Assert.AreEqual(CargoOrderState.Approved, order.State, "The technician's own ID spends the budget");
            Assert.AreEqual(1000 - order.Cost, budget.Balance);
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
