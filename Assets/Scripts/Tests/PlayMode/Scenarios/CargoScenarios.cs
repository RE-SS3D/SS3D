using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Cargo;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: cargo's first pass end to end (cargo.md §2–§5): an order under the threshold is paid and arrives as a crate on the cargo pad, its manifest matches the pack, and a crowbar pries it open onto its contents; an order over the threshold is refused approval without an ID and approved with a Command one, then delivered · Not cheaper because: the crate is a networked item spawned by the console's server tick, filled through the inventory system, and opened through the server interaction pipeline with a held crowbar, in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class CargoScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator Order_ArrivesOnThePad_AndPriesOpenOntoItsManifest()
        {
            ChangesRoom = true;
            GameObject consoleObject = Place("CargoOrderingConsole", out Vector3 consoleCell);
            GameObject padObject = Place("CargoPad", out Vector3 padCell, consoleCell);
            CargoConsoleController console = consoleObject.GetComponent<CargoConsoleController>();
            Assert.IsNotNull(console, "The console prefab carries its controller");
            Assert.IsNotNull(padObject.GetComponent<CargoPad>(), "The pad prefab carries CargoPad");

            MachineScreenVideo screen = consoleObject.GetComponent<MachineScreenVideo>();
            Assert.IsNotNull(screen, "The console plays its screen video");
            Assert.IsNotNull(screen.Clip, "The screen has the supply video");
            Assert.Less(screen.MaterialIndex, consoleObject.GetComponent<MeshRenderer>().sharedMaterials.Length, "The screen slot exists");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                yield return WaitFor(() => console.IsPowered, "the console's APC powers it");
                // A console that was already powered when it spawned never sees the status change (regression guard).
                yield return WaitFor(() => screen.IsLit, "a powered console shows its video", 1f);
            }

            SupplyCatalog shipped = console.Catalog;
            Assert.IsNotNull(shipped, "The console is wired to the supply catalog");
            Assert.IsEmpty(shipped.Validate(CargoConsoleSnapshot.MaxPacks, CargoConsoleSnapshot.MaxCategories), "The shipped catalog is sound");

            // The shipped catalog with a one-second delivery, so the scenario doesn't wait a minute.
            SupplyCatalog quick = SupplyCatalog.Create(shipped.Categories, shipped.Packs, shipped.StartingBudget,
                shipped.ApprovalThreshold, shipped.Stipend, shipped.StipendIntervalSeconds, 1, shipped.ApprovalAccess);
            typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, quick);
            CargoLedger.Shared.Sync(int.MinValue + 1, null); // forget any earlier binding; the console rebinds to `quick`

            try
            {
                int plain = IndexOf(quick, pack => !pack.IsLocked && pack.Cost <= quick.ApprovalThreshold);
                Assert.GreaterOrEqual(plain, 0, "The catalog has an unlocked pack under the threshold");
                SupplyPack pack = quick.At(plain);

                yield return null;
                int before = console.Ledger.Balance;
                Assert.AreEqual(CargoRefusal.None, console.ServerOrder(plain, null), "The order goes through");
                Assert.AreEqual(before - pack.Cost, console.Ledger.Balance, "It's paid at once, under the threshold");
                CargoOrder order = console.Ledger.Orders.Last();

                SupplyCrate crate = null;
                yield return WaitFor(() => (crate = CrateFor(order.Id)) != null, "the crate arrives", 6f);
                Assert.Less(Vector2.Distance(Flat(crate.transform.position), Flat(padCell)), 1f, "It arrives on the pad");
                Assert.AreEqual(CargoOrderState.Delivered, order.State);
                Assert.AreEqual(SupplyManifest.Describe(pack), crate.Manifest, "The manifest is the pack's");
                Assert.IsFalse(crate.IsOpen, "It arrives sealed");
                Assert.IsFalse(crate.AllowsStorageAccess, "Its contents can't be reached while sealed");

                EmptyHands(Body);
                yield return null;
                yield return Console.Expect("spawn Crowbar hand", "spawned in hand");
                Teleport(Body, new Vector3(padCell.x, Body.transform.position.y, padCell.z) + Vector3.back);
                yield return Hold(0.5f);
                string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(crate.gameObject,
                    crate.transform.position + (Vector3.up * 0.5f), "SupplyCratePry", IntentType.Help);
                Assert.IsNull(refusal, refusal);
                yield return WaitFor(() => crate.IsOpen, "the crowbar pries it open", SupplyCrate.PrySeconds + 3f);
                Assert.IsTrue(crate.AllowsStorageAccess, "Open, its storage is usable");
                AttachedContainer storage = crate.GetComponentsInChildren<AttachedContainer>().First();
                Assert.Greater(storage.ItemCount, 0, "The pack's items are inside");
            }
            finally
            {
                typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, shipped);
                Object.DestroyImmediate(quick);
            }
        }

        [UnityTest]
        public IEnumerator OverThreshold_NeedsACommandId_ThenShips()
        {
            ChangesRoom = true;
            GameObject consoleObject = Place("CargoOrderingConsole", out Vector3 consoleCell);
            Place("CargoPad", out _, consoleCell);
            CargoConsoleController console = consoleObject.GetComponent<CargoConsoleController>();
            SupplyCatalog shipped = console.Catalog;
            SupplyCatalog quick = SupplyCatalog.Create(shipped.Categories, shipped.Packs, shipped.StartingBudget,
                shipped.ApprovalThreshold, shipped.Stipend, shipped.StipendIntervalSeconds, 1, shipped.ApprovalAccess);
            typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, quick);
            CargoLedger.Shared.Sync(int.MinValue + 1, null);

            try
            {
                int big = IndexOf(quick, pack => pack.Cost > quick.ApprovalThreshold && pack.Cost <= quick.StartingBudget);
                Assert.GreaterOrEqual(big, 0, "The catalog has an affordable pack over the threshold");

                yield return null;
                int before = console.Ledger.Balance;
                Assert.AreEqual(CargoRefusal.None, console.ServerOrder(big, null));
                CargoOrder order = console.Ledger.Orders.Last();
                Assert.AreEqual(CargoOrderState.Pending, order.State, "Over the threshold it waits");
                Assert.AreEqual(before, console.Ledger.Balance, "Nothing is paid yet");

                // No ID on the body: refused.
                HumanInventory inventory = Body.GetComponent<HumanInventory>();
                while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
                    jobCard.Delete();
                EmptyHands(Body);
                yield return null;
                Assert.AreEqual(CargoRefusal.NoAuthority, console.ServerDecide(order.Id, true, Body.Owner), "No ID, no approval");
                Assert.AreEqual(CargoOrderState.Pending, order.State);

                // A Command ID approves it.
                yield return Console.Expect("spawn IDCard hand", "spawned in hand");
                IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
                IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
                CrewRecord record = idAccess.CreateCrewRecord("Scenario", "Captain", Department.Command, new AccessMask(quick.ApprovalAccess));
                idAccess.BindIdCard(card, record.Id);
                yield return null;
                Assert.AreEqual(CargoRefusal.None, console.ServerDecide(order.Id, true, Body.Owner), "A Command ID approves");
                Assert.AreEqual(CargoOrderState.Approved, order.State);
                Assert.AreEqual(before - order.Cost, console.Ledger.Balance, "Paid on approval");

                yield return WaitFor(() => CrateFor(order.Id) != null, "the approved crate arrives", 6f);
                Assert.AreEqual(quick.At(big).IsLocked, CrateFor(order.Id).IsLocked, "A locked pack ships in a locked crate");
            }
            finally
            {
                typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, shipped);
                Object.DestroyImmediate(quick);
            }
        }

        /// <summary>Places tile object <paramref name="soName"/> on the first free floor cell in the main room.</summary>
        private static GameObject Place(string soName, out Vector3 cell, Vector3? avoid = null)
        {
            var so = (TileObjectSo)Tiles.GetAsset(soName);
            Assert.IsNotNull(so, soName + " is a registered tile object");
            RectInt room = ScenarioAtmos.MainRoom;
            for (int z = room.yMax - 1; z >= room.yMin; z--)
            {
                for (int x = room.xMin; x < room.xMax; x++)
                {
                    Vector3 candidate = new(x, 0f, z);
                    if (avoid.HasValue && Vector3.Distance(candidate, avoid.Value) < 1.5f)
                    {
                        continue;
                    }

                    if (Tiles.CurrentMap.PlaceTileObject(so, candidate, Direction.South, true, false, false, out GameObject placed))
                    {
                        cell = candidate;
                        return placed;
                    }
                }
            }

            Assert.Fail("No free cell in the main room for " + soName);
            cell = default;
            return null;
        }

        private static int IndexOf(SupplyCatalog catalog, System.Func<SupplyPack, bool> match)
        {
            for (int i = 0; i < catalog.Packs.Count; i++)
            {
                if (match(catalog.Packs[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        private static SupplyCrate CrateFor(int orderId) =>
            Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None).FirstOrDefault(c => c.OrderId == orderId);

        private static Vector2 Flat(Vector3 v) => new(v.x, v.z);
    }
}
