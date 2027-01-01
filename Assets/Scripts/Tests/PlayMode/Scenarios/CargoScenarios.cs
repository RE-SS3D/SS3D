using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: cargo's first pass end to end (cargo.md §2–§5): an order is paid as it ships and comes as a crate in its pack's style, its manifest matches the pack, its lid comes off by hand and the open crate shows some of its contents; a wooden crate needs a crowbar; a secure crate opens for the orderer's ID or the department's and not for anyone else's, with its lock lights following; an order without a Cargo ID waits until one approves it; each crate carries a printed packing slip, and stamped and sold it is graded onto the ledger, naming no one; a crate stops a walking body, and dragged off its tile it leaves the tile free for the next · Not cheaper because: the crate is networked furniture, filled through the inventory system, and opened through the server interaction pipeline with held tools and IDs, in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class CargoScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string ItemsDatabase = "c2644d7b34e956743a0bc485e7ca5e37";

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static bool Drawn => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        /// <summary>What the Cargo budget holds for an ordering scenario: it starts a shift nearly empty (economy.md §3).</summary>
        private const int CargoFunds = 3000;

        private static void FundCargo()
        {
            DepartmentBudget budget = SubSystems.Get<EconomySubSystem>().Bank.BudgetOf(Department.Cargo);
            budget.Adjust(CargoFunds - budget.Balance);
        }

        [UnityTest]
        public IEnumerator Order_ComesInItsPacksCrate_OpensByHand_AndShowsItsContents()
        {
            ChangesRoom = true;
            GameObject consoleObject = Place("CargoOrderingConsole", out Vector3 consoleCell);
            Vector3 padCell = FreeCell(consoleCell);
            CargoConsoleController console = consoleObject.GetComponent<CargoConsoleController>();
            Assert.IsNotNull(console, "The console prefab carries its controller");

            MachineScreenVideo screen = consoleObject.GetComponent<MachineScreenVideo>();
            Assert.IsNotNull(screen, "The console plays its screen video");
            Assert.IsNotNull(screen.Clip, "The screen has the supply video");
            Assert.Less(screen.MaterialIndex, consoleObject.GetComponent<MeshRenderer>().sharedMaterials.Length, "The screen slot exists");
            if (Drawn)
            {
                yield return WaitFor(() => console.IsPowered, "the console's APC powers it");
                // A console that was already powered when it spawned never sees the status change (regression guard).
                yield return WaitFor(() => screen.IsLit, "a powered console shows its video", 1f);
            }

            SupplyCatalog shipped = console.Catalog;
            Assert.IsNotNull(shipped, "The console is wired to the supply catalog");
            Assert.IsEmpty(shipped.Validate(CargoConsoleSnapshot.MaxPacks, CargoConsoleSnapshot.MaxCategories), "The shipped catalog is sound");

            SupplyCatalog quick = SupplyCatalog.Create(shipped.Categories, shipped.Packs,
                AccessLevel.None); // whoever is at the console spends the budget
            typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, quick);
            FundCargo();
            CargoLedger.Shared.Sync(int.MinValue + 1, null, null); // forget any earlier binding; the console rebinds to `quick`
            float errorChance = PackingSlipAudit.ErrorChance;
            PackingSlipAudit.ErrorChance = 0f; // packed as ordered: this is about the crate, not the paperwork

            try
            {
                int plain = IndexOf(quick, pack => !pack.IsSecure && !SupplyCrateStyles.NeedsCrowbar(pack.CrateStyle)
                    && pack.CrateStyle != SupplyCrateStyle.Plain && pack.Cost <= CargoFunds);
                Assert.GreaterOrEqual(plain, 0, "The catalog has a styled, unlocked pack");
                SupplyPack pack = quick.At(plain);

                // A console placed this frame is powered on the next electricity tick, not at once.
                yield return WaitFor(() => console.IsPowered, "the console's APC powers it", 2f);
                int before = console.Ledger.Balance;
                Assert.AreEqual(CargoRefusal.None, console.ServerOrder(plain, null), "The order goes through");
                Assert.AreEqual(before, console.Ledger.Balance, "It waits in the cart");
                CargoOrder order = console.Ledger.Orders.Last();
                SupplyCrate crate = Ship(console, order, padCell);
                Assert.AreEqual(before - pack.Cost, console.Ledger.Balance, "It's paid when it ships");
                Assert.AreEqual(CargoOrderState.Delivered, order.State);
                Assert.AreEqual(SupplyManifest.Describe(pack), crate.Manifest, "The manifest is the pack's");
                Assert.AreEqual(pack.CrateStyle, crate.Style, "It ships in the pack's crate style");
                StringAssert.StartsWith(SS3D.Systems.Examine.ExamineCargoKeys.Styles[(int)pack.CrateStyle].English, crate.Describe(string.Empty),
                    "Examine names the crate's style");
                System.Collections.Generic.List<SS3D.Systems.Examine.ExamineSection> lines = new();
                crate.AppendSections(null, lines);
                Assert.AreEqual($"{pack.Name}.", lines[0].Text, "and then its label: the pack (no one ordered it from this test's console)");
                Assert.IsFalse(lines.Any(line => line.Text.Contains(SupplyManifest.Describe(pack))), "never the contents: they're on the slip, and can change");
                Assert.IsFalse(crate.IsSecure, "An unlocked pack ships without the lock topper");
                Assert.IsFalse(crate.IsOpen, "It arrives closed");
                Assert.IsFalse(crate.AllowsStorageAccess, "Its contents can't be reached while closed");
                if (Drawn)
                {
                    StringAssert.Contains(pack.CrateStyle.ToString(), crate.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh.name, "The body is the style's model");
                    StringAssert.Contains(pack.CrateStyle.ToString(), crate.LidMesh.name, "So is the lid");
                }

                EmptyHands(Body);
                Teleport(Body, new Vector3(padCell.x, Body.transform.position.y, padCell.z) + Vector3.back);
                yield return Hold(0.5f);
                Assert.IsNotNull(Run(crate, "PryInteraction"), "An ordinary crate has nothing to pry");
                string refusal = Run(crate, "OpenInteraction");
                Assert.IsNull(refusal, refusal);
                yield return WaitFor(() => crate.IsOpen, "the lid comes off by hand", 2f);
                Assert.IsTrue(crate.AllowsStorageAccess, "Open, its storage is usable");
                AttachedContainer storage = crate.GetComponentsInChildren<AttachedContainer>().First(c => !c.TryGetComponent(out SS3D.Systems.Paper.PaperMount _));
                Assert.Greater(storage.ItemCount, 0, "The pack's items are inside");
                if (Drawn)
                {
                    yield return WaitFor(() => !crate.LidShown, "the lid pops off and vanishes", 2f);
                    Assert.IsTrue(crate.PackingShown, "The open crate shows its packing chips");
                    Assert.Greater(crate.PreviewCount, 0, "The open crate shows some of its contents");
                    Assert.LessOrEqual(crate.PreviewCount, 3, "Only a few of them");
                }

                refusal = Run(crate, "CloseInteraction");
                Assert.IsNull(refusal, refusal);
                yield return WaitFor(() => !crate.IsOpen, "the lid goes back on", 2f);
                Assert.IsFalse(crate.AllowsStorageAccess, "Closed, the contents are shut away again");
                if (Drawn)
                {
                    yield return WaitFor(() => crate.LidShown, "the lid is drawn again", 1f);
                    yield return WaitFor(() => crate.PreviewCount == 0, "the lid lands over the contents", 2f);
                    Assert.IsFalse(crate.PackingShown, "and over the packing");
                }
            }
            finally
            {
                PackingSlipAudit.ErrorChance = errorChance;
                typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, shipped);
                Object.DestroyImmediate(quick);
            }
        }

        [UnityTest]
        public IEnumerator Crate_ComesWithAPackingSlip_AndStampingItSignsForTheOrder()
        {
            ChangesRoom = true;
            GameObject consoleObject = Place("CargoOrderingConsole", out Vector3 consoleCell);
            Vector3 padCell = FreeCell(consoleCell);
            CargoConsoleController console = consoleObject.GetComponent<CargoConsoleController>();
            SupplyCatalog shipped = console.Catalog;
            SupplyCatalog quick = SupplyCatalog.Create(shipped.Categories, shipped.Packs,
                AccessLevel.None); // whoever is at the console spends the budget
            typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, quick);
            FundCargo();
            CargoLedger.Shared.Sync(int.MinValue + 1, null, null);
            float errorChance = PackingSlipAudit.ErrorChance;
            PackingSlipAudit.ErrorChance = 0f; // a correct slip, so APPROVED is the right call

            try
            {
                int plain = IndexOf(quick, pack => !pack.IsSecure && !SupplyCrateStyles.NeedsCrowbar(pack.CrateStyle) && pack.Cost <= CargoFunds);
                SupplyPack pack = quick.At(plain);
                yield return WaitFor(() => console.IsPowered, "the console's APC powers it", 2f);
                Assert.AreEqual(CargoRefusal.None, console.ServerOrder(plain, null));
                CargoOrder order = console.Ledger.Orders.Last();
                SupplyCrate crate = Ship(console, order, padCell);

                // The slip is taped outside the crate, printed with the order and what's in it.
                SS3D.Systems.Paper.PaperMount slipMount = crate.GetComponentInChildren<SS3D.Systems.Paper.PaperMount>();
                Assert.IsNotNull(slipMount, "The crate has a place for its slip");
                SS3D.Systems.Paper.Paper slip = slipMount.Held != null ? slipMount.Held.GetComponent<SS3D.Systems.Paper.Paper>() : null;
                Assert.IsNotNull(slip, "A packing slip is taped to the crate");
                Assert.IsTrue(SS3D.Systems.Cargo.PackingSlipReceipts.TryGetOrder(slip.Canvas, out int slipOrder) && slipOrder == order.Id, "It belongs to the order");
                string printed = string.Join("\n", slip.Canvas.GetOps(0).Where(op => op.Kind == SS3D.Systems.Paper.CanvasOpKind.Text).Select(op => op.Text));
                StringAssert.Contains("PACKING SLIP", printed);
                StringAssert.Contains($"#{order.Id:0000}", printed, "with the order number");
                foreach (System.Collections.Generic.KeyValuePair<string, int> line in SupplyManifest.Count(pack.Contents).Take(SS3D.Systems.Paper.PackingSlip.MaxRows - 1))
                {
                    StringAssert.Contains(line.Key, printed, "and every line of the manifest");
                }

                Assert.IsTrue(slip.Canvas.IsBlank(1), "The back is left for notes");

                // Take it out, stamp it APPROVED in the box: the order is signed for, on the ledger, by name.
                EmptyHands(Body);
                Teleport(Body, new Vector3(padCell.x, Body.transform.position.y, padCell.z) + Vector3.back);
                yield return Hold(0.5f);
                // Tear it off the closed crate with an empty hand: the click takes it before opening the crate.
                Assert.IsNull(Run(crate, "TakeOffInteraction"), "The slip tears off a closed crate");
                Hands hands = Body.GetComponent<HumanInventory>().Hands;
                Hand slipHand = hands.SelectedHand;
                yield return WaitFor(() => slipHand.ItemInHand == slip.GetComponent<Item>(), "the slip comes off into the hand", 2f);
                Assert.IsFalse(crate.IsOpen, "The crate stays shut");
                Hand stampHand = hands.PlayerHands.First(h => h != slipHand);
                hands.CmdSetActiveHand(stampHand.Container);
                yield return WaitFor(() => hands.SelectedHand == stampHand, "the other hand is active", 2f);
                yield return Console.Expect("spawn StampAccepted hand", "spawned in hand");
                SS3D.Systems.Paper.WritingUtensil stamp = stampHand.ItemInHand.GetComponent<SS3D.Systems.Paper.WritingUtensil>();
                // A click with a stamp brings it straight down, into the slip's box.
                Assert.IsTrue(slip.Canvas.ServerQuickStamp(stampHand, stamp, out string stampRefusal), stampRefusal);
                SS3D.Systems.Paper.CanvasOp mark = slip.Canvas.GetOps(0).Last();
                Assert.AreEqual(SS3D.Systems.Paper.CanvasOpKind.Stamp, mark.Kind);
                RectInt box = SS3D.Systems.Paper.PackingSlip.StampBox;
                Assert.IsTrue(mark.X - 120 >= box.xMin && mark.X + 120 <= box.xMax && mark.Y - 120 >= box.yMin && mark.Y + 120 <= box.yMax,
                    $"The stamp lands in the box ({mark.X}, {mark.Y})");
                Assert.AreEqual(CargoOrderState.Delivered, order.State, "Stamping alone settles nothing");
                Assert.IsFalse(slip.Canvas.ServerQuickStamp(stampHand, stamp, out _), "A second stamp straight after is held back");

                // Sent to CentCom: a good stamp job on a correct slip earns the reward, and the slip is gone.
                int before = console.Ledger.Balance;
                System.Collections.Generic.List<string> message = new();
                ExportSale.Sell(new[] { slip.gameObject }, Exports, console.Ledger, 0, message);
                StringAssert.StartsWith($"+{PackingSlipAudit.Reward(order.Cost)} credits", message.Single());
                Assert.AreEqual(CargoOrderState.Received, order.State);
                CargoLedgerEntry entry = console.Ledger.Entries.Last();
                Assert.AreEqual(CargoLedgerKind.Received, entry.Kind);
                Assert.AreEqual(PackingSlipAudit.Reward(order.Cost), entry.Delta, "A correct slip, approved: the reward");
                Assert.AreEqual(before + entry.Delta, console.Ledger.Balance);
                StringAssert.Contains("Good stamp job", entry.Text);
                StringAssert.DoesNotContain(Body.GetComponent<SS3D.Systems.Entities.Entity>().Mind.DisplayName, entry.Text, "The ledger never names who stamped");
                yield return WaitFor(() => slip == null, "the slip is gone", 2f);
            }
            finally
            {
                PackingSlipAudit.ErrorChance = errorChance;
                typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, shipped);
                Object.DestroyImmediate(quick);
            }
        }

        [UnityTest]
        public IEnumerator WoodenCrate_NeedsACrowbar()
        {
            ChangesRoom = true;
            SupplyCrate crate = SpawnPacked(SupplyPack.Create("test-wooden", "Test", "Test planks", 100,
                new[] { ItemReference("Wrench") }, crateStyle: SupplyCrateStyle.Wooden, secure: true));
            yield return null;
            Assert.IsTrue(crate.NeedsCrowbar, "A wooden crate is nailed shut");
            Assert.IsFalse(crate.IsSecure, "A wooden crate never takes the lock topper");

            EmptyHands(Body);
            yield return Hold(0.3f);
            Assert.IsNotNull(Run(crate, "OpenInteraction"), "Its lid doesn't come off by hand");

            // A hovered item carries outline shells (child renderers kept out of the selection pick). Plant one on the
            // packed wrench: the preview must copy the wrench's look, not its outline.
            AttachedContainer storage = crate.GetComponentsInChildren<AttachedContainer>().First(c => !c.TryGetComponent(out SS3D.Systems.Paper.PaperMount _));
            Item wrench = storage.Items.First();
            GameObject shell = new("InteractionOutline");
            shell.transform.SetParent(wrench.transform, false);
            shell.AddComponent<MeshFilter>().sharedMesh = wrench.GetComponentInChildren<MeshFilter>(true).sharedMesh;
            shell.AddComponent<MeshRenderer>().renderingLayerMask = SS3D.Rendering.URP.SelectionRenderingLayers.ExcludeFromSelectionPick;

            yield return Console.Expect("spawn Crowbar hand", "spawned in hand");
            yield return null;
            string refusal = Run(crate, "PryInteraction");
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => crate.IsOpen, "the crowbar pries it open", SupplyCrate.PrySeconds + 3f);
            Assert.IsTrue(crate.AllowsStorageAccess, "Pried open, its storage is usable");
            if (Drawn)
            {
                yield return WaitFor(() => crate.PreviewCount == 1, "the open crate shows the wrench", 2f);
                Assert.IsTrue(crate.PackingShown, "A crate with something in it shows its packing chips");
                Transform preview = crate.transform.Find("Body/ContentsPreview");
                Assert.IsNotNull(preview, "The preview sits on the crate body");
                Assert.AreEqual(wrench.GetComponentsInChildren<MeshRenderer>(true).Length - 1, preview.GetComponentsInChildren<MeshRenderer>().Length,
                    "The preview copies the wrench's own meshes and leaves its outline shell out");

                wrench.Delete();
                yield return WaitFor(() => !crate.PackingShown, "an emptied crate shows no packing chips", 2f);
                Assert.AreEqual(0, crate.PreviewCount, "and no items");
            }
        }

        [UnityTest]
        public IEnumerator SecureCrate_OpensForTheOrderer_OrTheDepartment()
        {
            ChangesRoom = true;
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            CrewRecord orderer = idAccess.CreateCrewRecord("Orderer", "Assistant", Department.Civilian, new AccessMask(AccessLevel.None));
            CrewRecord stranger = idAccess.CreateCrewRecord("Stranger", "Assistant", Department.Civilian, new AccessMask(AccessLevel.None));
            CrewRecord officer = idAccess.CreateCrewRecord("Officer", "Security Officer", Department.Security, new AccessMask(AccessLevel.Security));
            SupplyCrate crate = SpawnPacked(SupplyPack.Create("test-secure", "Test", "Test armour", 100,
                new[] { ItemReference("Wrench") }, AccessLevel.Security, crateStyle: SupplyCrateStyle.Medical), orderer.Name, orderer.Id);
            yield return null;
            Assert.IsTrue(crate.IsSecure, "A locked pack ships with the lock topper");
            Assert.IsTrue(crate.IsLocked, "It arrives locked");
            if (Drawn)
            {
                StringAssert.EndsWith("LidSecure", crate.LidMesh.name, "Its lid wears the lock topper");
                Assert.IsTrue(HasLidMaterial(crate, "CrateLightRedLit"), "Locked, the red light is lit");
            }

            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
                jobCard.Delete();
            EmptyHands(Body);
            yield return Hold(0.3f);
            Assert.IsNotNull(Run(crate, "OpenInteraction"), "A locked lid doesn't come off");
            Assert.IsFalse(crate.ServerTryUnlock(inventory), "No ID, no unlock");

            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
            idAccess.BindIdCard(card, stranger.Id);
            yield return null;
            Assert.IsFalse(crate.ServerTryUnlock(inventory), "Someone else's ID, without the access, doesn't open it");

            idAccess.BindIdCard(card, orderer.Id);
            yield return null;
            string refusal = Run(crate, "UnlockInteraction");
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => !crate.IsLocked, "the orderer's ID unlocks it", 1f);
            if (Drawn)
            {
                yield return null;
                Assert.IsTrue(HasLidMaterial(crate, "CrateLightGreenLit"), "Unlocked, the green light is lit");
                Assert.IsTrue(HasLidMaterial(crate, "CrateLightRedDark"), "and the red one is dark");
            }

            Assert.IsTrue(crate.ServerTryLock(inventory), "The same ID locks it again");
            idAccess.BindIdCard(card, officer.Id);
            yield return null;
            Assert.IsTrue(crate.ServerTryUnlock(inventory), "An ID with the department's access unlocks it");
            refusal = Run(crate, "OpenInteraction");
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => crate.IsOpen, "unlocked, the lid comes off by hand", 2f);
        }

        [UnityTest]
        public IEnumerator WithoutACargoId_AnOrderWaits_AndACargoIdApprovesIt()
        {
            ChangesRoom = true;
            GameObject consoleObject = Place("CargoOrderingConsole", out Vector3 consoleCell);
            Vector3 padCell = FreeCell(consoleCell);
            CargoConsoleController console = consoleObject.GetComponent<CargoConsoleController>();
            SupplyCatalog shipped = console.Catalog;
            SupplyCatalog quick = SupplyCatalog.Create(shipped.Categories, shipped.Packs,
                shipped.ApprovalAccess);
            typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, quick);
            FundCargo();
            CargoLedger.Shared.Sync(int.MinValue + 1, null, null);

            try
            {
                int big = IndexOf(quick, pack => pack.IsSecure && pack.LockAccess != AccessLevel.None && pack.Cost <= CargoFunds);
                Assert.GreaterOrEqual(big, 0, "The catalog has an affordable pack locked to a department");

                yield return WaitFor(() => console.IsPowered, "the console's APC powers it", 2f);
                int before = console.Ledger.Balance;
                Assert.AreEqual(CargoRefusal.None, console.ServerOrder(big, null));
                CargoOrder order = console.Ledger.Orders.Last();
                Assert.AreEqual(CargoOrderState.Pending, order.State, "No Cargo ID ordered it, so it waits");
                Assert.AreEqual(before, console.Ledger.Balance, "Nothing is paid yet");

                // No ID on the body: refused.
                HumanInventory inventory = Body.GetComponent<HumanInventory>();
                while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard jobCard))
                    jobCard.Delete();
                EmptyHands(Body);
                yield return null;
                Assert.AreEqual(CargoRefusal.NoAuthority, console.ServerDecide(order.Id, true, Body.Owner), "No ID, no approval");
                Assert.AreEqual(CargoOrderState.Pending, order.State);

                // A Cargo ID approves it.
                yield return Console.Expect("spawn IDCard hand", "spawned in hand");
                IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
                IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
                CrewRecord record = idAccess.CreateCrewRecord("Scenario", "Cargo Technician", Department.Cargo, new AccessMask(quick.ApprovalAccess));
                idAccess.BindIdCard(card, record.Id);
                yield return null;
                Assert.AreEqual(CargoRefusal.None, console.ServerDecide(order.Id, true, Body.Owner), "A Cargo ID approves");
                Assert.AreEqual(CargoOrderState.Approved, order.State);
                Assert.AreEqual(before, console.Ledger.Balance, "Not paid yet");
                SupplyCrate crate = Ship(console, order, padCell);
                Assert.AreEqual(before - order.Cost, console.Ledger.Balance, "Paid when it ships");
                Assert.AreEqual(quick.At(big).IsSecure, crate.IsLocked, "A secure pack ships in a locked crate");

                // What Cargo orders for itself opens only to the department it is locked to.
                FundCargo();
                Assert.AreEqual(CargoRefusal.None, console.ServerOrder(big, Body.Owner));
                CargoOrder own = console.Ledger.Orders.Last();
                Assert.AreEqual(CargoOrderState.Approved, own.State, "A Cargo ID fills the cart");
                Assert.IsFalse(Ship(console, own, FreeCell(padCell)).ServerAcceptsId(inventory), "The ID that ordered it doesn't open it");
            }
            finally
            {
                typeof(CargoConsoleController).GetField("_catalog", Private).SetValue(console, shipped);
                Object.DestroyImmediate(quick);
            }
        }

        [UnityTest]
        public IEnumerator Crate_StopsAWalkingBody_AndDraggedOffItsTile_LeavesItFree()
        {
            ChangesRoom = true;
            Vector3 padCell = FreeCell(null);
            ObjectAssetReference reference = ItemReference(nameof(SS3D.Data.Generated.Items.SupplyCrate));
            SupplyCrate crate = SupplyCrateSpawner.ServerStand(reference, Tiles.CurrentMap, padCell);
            Assert.IsNotNull(crate, "A crate stands there");
            Assert.Less(Vector2.Distance(Flat(crate.transform.position), Flat(padCell)), 0.1f, "In the middle of it");

            // Walking straight at it gets to its side and no further.
            CharacterController walker = Body.GetComponent<CharacterController>();
            Teleport(Body, new Vector3(padCell.x, Body.transform.position.y, padCell.z - 1.5f));
            yield return null;
            for (int i = 0; i < 30; i++)
            {
                walker.Move(Vector3.forward * 0.1f);
                yield return null;
            }

            Assert.That(crate.transform.position.z - Body.transform.position.z, Is.InRange(0.5f, 1.2f), "The crate stops a walking body");

            // Dragged onto the next tile and let go, it is registered there and its tile takes the next one.
            Draggable drag = crate.GetComponent<Draggable>();
            PlacedTileObject placed = crate.GetComponent<PlacedTileObject>();
            Vector3 aside = new[] { Vector3.right, Vector3.left, Vector3.back }.Select(step => padCell + step)
                .First(cell => TileRelocation.CanStandOn(Tiles.CurrentMap, placed, TileRelocation.CellAt(Tiles.CurrentMap, cell)));
            drag.ServerSetDrag(true, Body.transform);
            Assert.IsTrue(drag.Dragged, "It drags");
            crate.transform.position = aside;
            drag.ServerSetDrag(false, Body.transform);
            Assert.AreEqual(TileRelocation.CellAt(Tiles.CurrentMap, aside), placed.WorldOrigin, "It is registered where it was left");

            SupplyCrate next = SupplyCrateSpawner.ServerStand(reference, Tiles.CurrentMap, padCell);
            Assert.IsNotNull(next, "The tile is free again");
            Assert.Less(Vector2.Distance(Flat(next.transform.position), Flat(padCell)), 0.1f, "The next crate takes it");

            // A map saved when the crate was an item: it loads as furniture, beside the one already on that tile.
            SavedPlacedItemObject saved = new()
            {
                id = reference.Id,
                itemName = "SupplyCrate",
                worldPosition = padCell,
                rotation = Quaternion.Euler(0f, 90f, 0f),
            };
            int before = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None).Length;
            Assert.IsTrue(ItemToFurnitureMigration.TryPlace(Tiles.CurrentMap, Tiles, saved,
                skipped => Assert.Fail("Skipped " + skipped)), "The old entry is placed");
            SupplyCrate[] crates = Object.FindObjectsByType<SupplyCrate>(FindObjectsSortMode.None);
            Assert.AreEqual(before + 1, crates.Length, "As one more crate");
            PlacedTileObject loaded = crates.Select(c => c.GetComponent<PlacedTileObject>())
                .First(p => p != placed && p.gameObject != next.gameObject && p.Direction == Direction.East);
            Assert.Less(Vector2.Distance(Flat(loaded.transform.position), Flat(padCell)), 1.5f, "Next to where it lay");
        }

        [UnityTest]
        public IEnumerator NoCrate_LandsOnSomeoneStandingThere()
        {
            ChangesRoom = true;
            Vector3 padCell = FreeCell(null);
            Teleport(Body, new Vector3(padCell.x, Body.transform.position.y, padCell.z));
            yield return null;

            ObjectAssetReference reference = ItemReference(nameof(SS3D.Data.Generated.Items.SupplyCrate));
            Assert.IsFalse(SupplyCrateSpawner.IsFree(reference, Tiles.CurrentMap, padCell));
            Assert.IsTrue(SupplyCrateSpawner.IsFree(reference, Tiles.CurrentMap, FreeCell(padCell)));
        }

        [UnityTest]
        public IEnumerator BodyThatStartsInsideACrate_WalksOutOfIt()
        {
            ChangesRoom = true;
            Vector3 padCell = FreeCell(null);
            SupplyCrate crate = SupplyCrateSpawner.ServerStand(
                ItemReference(nameof(SS3D.Data.Generated.Items.SupplyCrate)), Tiles.CurrentMap, padCell);
            Assert.IsNotNull(crate, "A crate stands there");

            // As a body spawned on a marker the crate was dragged onto. It is in a corner, so walls are close.
            CharacterController walker = Body.GetComponent<CharacterController>();
            Teleport(Body, new Vector3(padCell.x, Body.transform.position.y, padCell.z));
            yield return null;
            Vector2 middle = ScenarioAtmos.MainRoom.center;
            Vector3 inward = new Vector3(middle.x - padCell.x, 0f, middle.y - padCell.z).normalized;
            for (int i = 0; i < 20; i++)
            {
                walker.Move((inward * 0.1f) + (Vector3.down * 0.05f));
                yield return null;
            }

            Vector3 end = Body.transform.position;
            Assert.Greater(Vector2.Distance(Flat(end), Flat(crate.transform.position)), 0.6f, "It is out of the crate");
            Assert.Less(end.y, crate.transform.position.y + 0.4f, "On the floor, not on top");
            Assert.IsTrue(ScenarioAtmos.MainRoom.Contains(Vector2Int.RoundToInt(Flat(end))), "Still in the room");
        }

        private static ExportCatalog Exports =>
            (ExportCatalog)typeof(CargoShuttleSubSystem).GetField("_exports", Private).GetValue(SubSystems.Get<CargoShuttleSubSystem>());

        /// <summary>Ships the cart and stands the order's crate on <paramref name="cell"/>, as if the shuttle had brought it there (CargoShuttleScenarios has the flight).</summary>
        private static SupplyCrate Ship(CargoConsoleController console, CargoOrder order, Vector3 cell)
        {
            CollectionAssert.Contains(console.Ledger.Ship(0, 0, 30).Shipped, order);
            SupplyPack pack = console.Catalog.At(console.Catalog.IndexOf(order.PackId));
            SupplyCrate crate = SupplyCrateSpawner.ServerStand(ItemReference(nameof(SS3D.Data.Generated.Items.SupplyCrate)), Tiles.CurrentMap, cell);
            Assert.IsNotNull(crate, "There is room for the crate");
            crate.ServerPack(pack, CrateShipment.Of(order, pack));
            console.Ledger.MarkDelivered(order, 0);
            return crate;
        }

        /// <summary>The first free floor cell in the main room, in the order <see cref="Place"/> goes, away from <paramref name="avoid"/>.</summary>
        private static Vector3 FreeCell(Vector3? avoid)
        {
            RectInt room = ScenarioAtmos.MainRoom;
            ObjectAssetReference crate = ItemReference(nameof(SS3D.Data.Generated.Items.SupplyCrate));
            return (from z in Enumerable.Range(room.yMin, room.height).Reverse()
                from x in Enumerable.Range(room.xMin, room.width)
                select new Vector3(x, 0f, z)).First(cell => (!avoid.HasValue || Vector3.Distance(cell, avoid.Value) >= 1.5f)
                    && SupplyCrateSpawner.IsFree(crate, Tiles.CurrentMap, cell));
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

        /// <summary>A crate stood by the body and packed with <paramref name="pack"/>, as the shuttle brings one.</summary>
        private SupplyCrate SpawnPacked(SupplyPack pack, string orderedBy = null, CrewRecordId orderer = default)
        {
            Vector3 point = Body.transform.position + (Body.transform.forward * 1.3f);
            ObjectAssetReference reference = ItemReference(nameof(SS3D.Data.Generated.Items.SupplyCrate));
            Assert.IsTrue(FreeTile.TryFindNear(Tiles.CurrentMap, (TileObjectSo)Tiles.GetAsset(reference), point, Direction.North, out Vector3 cell));
            SupplyCrate crate = SupplyCrateSpawner.ServerStand(reference, Tiles.CurrentMap, cell);
            Assert.IsNotNull(crate, "The supply crate spawns");
            // It takes a tile's middle, so the body comes to it.
            Teleport(Body, new Vector3(crate.transform.position.x, Body.transform.position.y, crate.transform.position.z)
                - (Body.transform.forward * 1.1f));
            // Packed as ordered: these scenarios are about the crate, not the paperwork's deliberate mistakes.
            float errorChance = PackingSlipAudit.ErrorChance;
            PackingSlipAudit.ErrorChance = 0f;
            try
            {
                crate.ServerPack(pack, new CrateShipment
                {
                    OrderId = 9000, OrderedBy = orderedBy ?? string.Empty, Opener = orderer,
                });
            }
            finally
            {
                PackingSlipAudit.ErrorChance = errorChance;
            }

            return crate;
        }

        private static ObjectAssetReference ItemReference(string name)
        {
            ObjectAssetReference reference = ScriptableObject.CreateInstance<ObjectAssetReference>();
            reference.Id = (string)typeof(SS3D.Data.Generated.Items).GetField(name).GetValue(null);
            reference.Database = ItemsDatabase;
            return reference;
        }

        private static bool HasLidMaterial(SupplyCrate crate, string name) => crate.LidMaterials.Any(m => m != null && m.name == name);

        private string Run(SupplyCrate crate, string interaction) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(crate.gameObject,
                crate.transform.position + (Vector3.up * 0.5f), interaction, IntentType.Help);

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

        private static Vector2 Flat(Vector3 v) => new(v.x, v.z);
    }
}
