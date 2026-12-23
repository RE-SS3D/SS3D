using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Rendering.URP;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// End-to-end PlayMode scenarios for <c>Documents/plans/assembly-crafting.plan.md</c>:
    /// machine frame build (loose, facing builder, bolting gate, finish into working cell charger),
    /// teardown and weld-apart, destruction drop, save/load persistence with stack counts, and
    /// makeshift spear crafting on the floor and in the other hand.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Assembly)]
    public sealed class AssemblyScenarios : ScenarioFixture
    {
        private static readonly Vector3 BuildCell = new(0f, 0f, -2f);
        private static readonly Vector3 StandCell = new(0f, 0f, -1f);

        private string _warning;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static ItemSubSystem ItemSystem => SubSystems.Get<ItemSubSystem>();

        // Guards: 5 steel → loose frame facing builder → bolt gate → wired/boarded/parts → working cell charger → teardown drops cell+board+parts → unwire → unbolt → weld apart returns 5 steel
        [UnityTest]
        public IEnumerator Frame_BuiltLooseBoltedAndFinished_ChargesCell_ThenTearsDownAndCutsApart()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            // 1. Build machine frame from 5 steel sheets on clear floor.
            Hand hand = HoldNew(Items.SteelSheet);
            Item sheets = hand.ItemInHand;
            sheets.SetStackCount(10);
            yield return Hold(0.2f);

            PlacedTileObject floor = GetTurf(BuildCell);
            Assert.IsNotNull(floor, "BuildCell has a floor tile");
            Renderer sheetRenderer = sheets.GetComponentsInChildren<Renderer>().First(r => !InteractionOutlineView.IsOutlineRenderer(r));
            Assert.IsNotNull(sheetRenderer, "Steel sheets have a world renderer");
            yield return RunObjectStep(floor.gameObject, "ConstructionBuildMachineFrame");
            yield return WaitFor(() => RendererHiding.IsHidden(sheetRenderer, RendererHiding.Reason.InUse),
                "Consumable steel sheets hide in hand while building machine frame", 2f);
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.AssemblyFrame,
                "Build machine frame places AssemblyFrame", 6f);
            Assert.IsFalse(RendererHiding.IsHidden(sheetRenderer, RendererHiding.Reason.InUse),
                "Remaining steel sheets reappear in hand once build completes");
            Assert.AreEqual(5, sheets.StackCount, "Building a machine frame spends 5 steel sheets");

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();
            FloorBolts bolts = frameTile.GetComponent<FloorBolts>();
            Assert.IsNotNull(frame);
            Assert.IsNotNull(bolts);
            Assert.IsFalse(bolts.Anchored, "A new frame starts loose");
            Assert.IsNotNull(frameTile.GetComponent<Draggable>(), "A new frame can be pulled");
            // Builder stood at (0, 0, -1), north of BuildCell (0, 0, -2) -> frame faces North toward builder.
            Assert.AreEqual(Direction.North, frameTile.Direction, "A new frame faces the builder");
            Assert.IsFalse(frameTile.transform.Find("Wires").gameObject.activeSelf, "Empty frame hides Wires mesh");
            Assert.IsFalse(frameTile.transform.Find("CircuitBoard").gameObject.activeSelf, "Empty frame hides CircuitBoard mesh");

            // 2. Wire (5 cable), install charger board (1 s), install capacitor (1 s).
            hand = HoldNew(Items.ElectricalCable);
            Item cable = hand.ItemInHand;
            yield return Hold(0.2f);
            Assert.AreEqual(30, cable.StackCount, "Cable coil starts full at 30");
            Assert.AreEqual(0.3f, ItemWeight.WithContents(cable), 1e-3f, "Full cable coil weighs 0.3");

            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "frame wires", 5f);
            Assert.AreEqual(25, cable.StackCount, "Wiring spends 5 cable");
            Assert.IsTrue(frameTile.transform.Find("Wires").gameObject.activeSelf, "Wired frame shows Wires mesh");
            Assert.IsFalse(frameTile.transform.Find("CircuitBoard").gameObject.activeSelf, "Wired frame hides CircuitBoard mesh");

            HoldNew(Items.CircuitBoardJukebox);
            yield return Hold(0.2f);
            yield return RunExpectingWarning(frameTile.gameObject, "AssemblyInstallBoard");
            StringAssert.Contains("Bolt the frame down", _warning, "A loose frame offers a board that needs bolting, and says to bolt it");
            Assert.AreEqual(AssemblyNodes.FrameWired, frame.Node, "That board stays out of the loose frame");

            HoldNew(Items.CircuitBoardCellCharger);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "board installs", 4f);
            Assert.AreEqual(AssemblyNames.CellChargerBoard, frame.BoardAssetName);
            Assert.IsTrue(frameTile.transform.Find("Wires").gameObject.activeSelf, "Boarded frame keeps Wires mesh");
            Assert.IsTrue(frameTile.transform.Find("CircuitBoard").gameObject.activeSelf, "Boarded frame shows CircuitBoard mesh");

            HoldNew(Items.Capacitor);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "capacitor installs", 4f);

            // 3. A cell charger board finishes loose (/tg/'s needs_anchored = FALSE), so examine says it is ready.
            Assert.IsTrue(ExamineLines(frameTile.gameObject).Any(line => line.Contains("Use a screwdriver to finish")),
                "Examine says a loose frame with a cell charger board is ready to finish");

            // 4. Bolt down with wrench, so the charger gets power, then finish with screwdriver into a working cell charger.
            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "WrenchInteraction");
            yield return WaitFor(() => bolts.Anchored, "wrench bolts frame down", 5f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject m) && m.NameString == AssemblyNames.PowerCellCharger,
                "screwdriver finishes the cell charger", 4f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject chargerTile));
            Assert.AreEqual(Direction.North, chargerTile.Direction, "Finished machine keeps the frame's facing");
            PowerCellCharger charger = chargerTile.GetComponent<PowerCellCharger>();
            Assert.IsNotNull(charger);

            // 5. Built charger charges a half-empty power cell.
            Hand cellHand = HoldNew(Items.PowerCell);
            PowerCellItem cell = cellHand.ItemInHand.GetComponent<PowerCellItem>();
            cell.ServerSetStoredEnergyKwh(cell.MaxCapacityKwh * 0.25f);
            float beforeCharge = cell.StoredEnergyKwh;
            yield return Hold(0.2f);
            Assert.IsTrue(charger.ServerInsertCell(cellHand.ItemInHand), "Built charger accepts a power cell");
            yield return WaitFor(() => cell.StoredEnergyKwh > beforeCharge + 0.0001f, "built charger charges the cell", 6f);

            // 6. Teardown: screwdriver opens maintenance panel, crowbar tears down to bolted wired frame and drops cell, board, capacitor.
            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(chargerTile.gameObject, "ScrewPanelInteraction");
            yield return WaitFor(() => chargerTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);

            Hand crowbarHand = HoldNew(Items.Crowbar);
            Renderer crowbarRenderer = crowbarHand.ItemInHand.GetComponentsInChildren<Renderer>().First(r => !InteractionOutlineView.IsOutlineRenderer(r));
            yield return Hold(0.2f);
            yield return RunObjectStep(chargerTile.gameObject, "AssemblyTeardownMachine");
            yield return Hold(0.5f);
            Assert.IsFalse(RendererHiding.IsHidden(crowbarRenderer, RendererHiding.Reason.InUse),
                "Tools like crowbar must stay visible in hand during teardown");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject torn) && torn.NameString == AssemblyNames.AssemblyFrame,
                "crowbar tears down charger to AssemblyFrame", 5f);
            yield return Hold(0.3f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject tornTile));
            FrameAssembly tornFrame = tornTile.GetComponent<FrameAssembly>();
            FloorBolts tornBolts = tornTile.GetComponent<FloorBolts>();
            Assert.AreEqual(AssemblyNodes.FrameWired, tornFrame.Node, "Teardown leaves a wired frame");
            Assert.IsTrue(tornBolts.Anchored, "Teardown leaves the frame bolted");
            Assert.AreEqual(5, tornFrame.GetStoredCount(AssemblyNames.ElectricalCable), "Teardown frame holds 5 wiring cable");
            Assert.IsTrue(tornTile.transform.Find("Wires").gameObject.activeSelf, "Teardown wired frame shows Wires mesh");
            Assert.IsFalse(tornTile.transform.Find("CircuitBoard").gameObject.activeSelf, "Teardown wired frame hides CircuitBoard mesh");

            // Check dropped cell, board and capacitor on the floor near BuildCell.
            List<Item> looseNear = LooseItemsNear(BuildCell, 2f);
            Assert.IsTrue(looseNear.Any(i => i.GetComponent<PowerCellItem>() == cell), "Charger's cell dropped on teardown");
            Assert.IsTrue(looseNear.Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.CellChargerBoard), "Board dropped on teardown");
            Assert.IsTrue(looseNear.Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.Capacitor), "Capacitor dropped on teardown");

            // 7. Wirecutters unwire frame -> Empty; welder refused while bolted; unbolt -> welder cuts frame apart for 5 steel.
            HoldNew(Items.Wirecutters);
            yield return Hold(0.2f);
            yield return RunObjectStep(tornTile.gameObject, "AssemblyUnwireFrame");
            yield return WaitFor(() => tornFrame.Node == AssemblyNodes.FrameEmpty, "wirecutters unwire frame", 5f);
            Assert.AreEqual(0, tornFrame.GetStoredCount(AssemblyNames.ElectricalCable));
            Assert.IsFalse(tornTile.transform.Find("Wires").gameObject.activeSelf, "Unwired frame hides Wires mesh");

            HoldNew(Items.Welder);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(tornTile.gameObject, "ConstructionWeldMachineFrame"),
                "Bolted frame refuses weld apart");

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(tornTile.gameObject, "WrenchInteraction");
            yield return WaitFor(() => !tornBolts.Anchored, "wrench unbolts frame", 5f);

            HoldNew(Items.Welder);
            yield return Hold(0.2f);
            yield return RunObjectStep(tornTile.gameObject, "ConstructionWeldMachineFrame");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "welder cuts empty loose frame apart", 5f);
            yield return Hold(0.3f);

            int steelReturned = LooseItemsNear(BuildCell, 2f)
                .Concat(Body.GetComponent<Hands>().PlayerHands.Select(h => h.ItemInHand).Where(i => i != null))
                .Where(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.SteelSheet)
                .Sum(i => i.StackCount);
            Assert.AreEqual(5, steelReturned, "Cutting the frame apart returns 5 steel sheets");
        }

        // Guards: a frame-built SMES keeps the very parts put in it, any grade (construction.md §9a): its capacity is the sum of its
        // cells, its rates scale with its capacitor's grade, and teardown drops those parts, not fresh basic ones
        [UnityTest]
        public IEnumerator SmesBuiltFromUpgradedParts_KeepsThem_AndTeardownDropsThemBack()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();
            frameTile.GetComponent<FloorBolts>().ServerSetBolted(Tiles.CurrentMap, true);

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "wired", 5f);

            HoldNew(Items.CircuitBoardSMES);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "boarded", 4f);

            // Four basic megacells and one bluespace megacell, each a quarter charged, so the SMES's charge and capacity can be
            // told from free full cells.
            float storedKwh = 0f;
            float capacityKwh = 0f;
            for (int i = 0; i < SmesBattery.CellCount; i++)
            {
                PowerCellItem megacell = HoldNew(i == 0 ? Items.MegacellBluespace : Items.Megacell).ItemInHand.GetComponent<PowerCellItem>();
                capacityKwh += megacell.MaxCapacityKwh;
                storedKwh += megacell.MaxCapacityKwh * 0.25f;
                megacell.ServerSetStoredEnergyKwh(megacell.MaxCapacityKwh * 0.25f);
                yield return Hold(0.2f);
                int expected = i + 1;
                yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
                yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.Megacell) == expected, $"megacell {expected} in", 4f);
            }

            HoldNew(Items.SuperCapacitor);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.Capacitor) == 1, "super capacitor fills the capacitor slot", 4f);
            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "every SMES part in", 4f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject m) && m.NameString == AssemblyNames.Smes,
                "screwdriver finishes the SMES", 4f);
            yield return Hold(0.3f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject smesTile));
            SmesBattery smes = smesTile.GetComponent<SmesBattery>();
            List<string> kept = smesTile.GetComponentInChildren<MachineComponentParts>(true).PartNames.ToList();
            Assert.AreEqual(1, kept.Count(n => n == "MegacellBluespace"), "The SMES keeps its bluespace megacell");
            Assert.AreEqual(4, kept.Count(n => n == AssemblyNames.Megacell), "and its four basic ones, no free high-capacity cells");
            Assert.Contains("SuperCapacitor", kept);
            Assert.Contains(AssemblyNames.SmesBoard, kept);
            Assert.AreEqual(capacityKwh, smes.MaxCapacityKwh, 0.01f, "Capacity is the sum of its cells, as /tg/");
            Assert.AreEqual(storedKwh, smes.StoredEnergyKwh, 0.01f, "It keeps the cells' charge, not a full one");

            // Its panel sets its limits and the capacitor's grade multiplies them (/tg/ RefreshParts): a super capacitor, grade 3,
            // makes the panel's 50 kW 150. Input switched off on the panel means no charging, whatever its parts.
            SmesController panel = smesTile.GetComponent<SmesController>();
            Assert.AreEqual(150f, smes.MaxDischargeRateKw, 0.01f, "the panel's output times the capacitor's grade");
            Assert.AreEqual(150f, smes.MaxChargeRateKw, 0.01f, "the panel's input times the capacitor's grade");
            PrivateFields.Set(panel, "_inputEnabled", false);
            yield return Hold(0.2f);
            Assert.AreEqual(0f, smes.MaxChargeRateKw, 0.001f, "input off: no charging");

            // A station save keeps the parts it holds (its parts container is saved) and how full it is (its panel's
            // chargePercent): reloaded, it has the same cells, capacitor and board, a quarter full, not five free
            // high-capacity cells.
            SavedSetupEntry[] saved = ObjectSetup.Capture(smesTile.gameObject);
            TileObjectSo smesSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.Smes);
            Direction facing = smesTile.Direction;
            Assert.IsTrue(Tiles.Construction.TryClearTile(BuildCell, smesTile.Layer, facing).Success);
            yield return Hold(0.2f);
            PlaceResult reloaded = Tiles.Construction.TryPlaceTile(smesSo, BuildCell, facing, replaceExisting: false, setup: saved);
            Assert.IsTrue(reloaded.Success, "The saved SMES places again");
            yield return Hold(0.3f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out smesTile));
            smes = smesTile.GetComponent<SmesBattery>();
            MachineComponentParts reloadedParts = smesTile.GetComponentInChildren<MachineComponentParts>(true);
            yield return WaitFor(() => reloadedParts.PartNames.Count == kept.Count, "the reloaded SMES restores its parts", 3f);
            CollectionAssert.AreEquivalent(kept, reloadedParts.PartNames.ToList(), "Reloaded, it holds the parts it was built with");
            Assert.AreEqual(capacityKwh, smes.MaxCapacityKwh, 0.01f, "Its capacity is its cells'");
            Assert.AreEqual(storedKwh, smes.StoredEnergyKwh, 0.01f, "Its saved charge is set once its cells arrive");

            // The reload restores its parts, a part change as an RPED swap is: the panel's settings still hold.
            Assert.IsFalse((bool)PrivateFields.Get(smesTile.GetComponent<SmesController>(), "_inputEnabled"), "its input is still off");
            Assert.AreEqual(0f, smes.MaxChargeRateKw, 0.001f, "a part change doesn't switch charging back on");
            Assert.AreEqual(150f, smes.MaxDischargeRateKw, 0.01f, "and the reloaded capacitor still triples the output");

            // Teardown: the kept parts drop; no fresh basic parts are spawned on top.
            MachineTeardown teardown = smesTile.GetComponent<MachineTeardown>();
            if (teardown.IsRunning)
            {
                smesTile.GetComponent<GenericToggleInteractionTarget>().Toggle();
                yield return WaitFor(() => !teardown.IsRunning, "SMES switched off", 2f);
            }

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(smesTile.gameObject, "ScrewPanelInteraction");
            yield return WaitFor(() => smesTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);
            HoldNew(Items.Crowbar);
            yield return Hold(0.2f);
            yield return RunObjectStep(smesTile.gameObject, "AssemblyTeardownMachine");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject torn) && torn.NameString == AssemblyNames.AssemblyFrame,
                "crowbar tears the SMES down", 5f);
            yield return Hold(0.3f);

            List<Item> dropped = LooseItemsNear(BuildCell, 2.5f);
            Assert.AreEqual(SmesBattery.CellCount, dropped.Count(i => i.GetComponent<PowerCellItem>() != null),
                "Teardown drops the five megacells and no more");
            Assert.AreEqual(1, dropped.Count(i => AssemblyToolCheck.ResolveAssetName(i) == "MegacellBluespace"), "The bluespace cell comes back");
            Assert.IsTrue(dropped.Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.SmesBoard), "Board dropped");
            Assert.IsTrue(dropped.Any(i => AssemblyToolCheck.ResolveAssetName(i) == "SuperCapacitor"), "The super capacitor comes back");
            Assert.IsFalse(dropped.Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.Capacitor), "No fresh basic capacitor");
        }

        // Guards: a schema 8 save's SMES cell list (smesCells) still loads: those cells take the megacell slots of its parts
        // container, beside its board and capacitor (PersistenceEnvelope 9)
        [UnityTest]
        public IEnumerator SchemaEightSmesCells_TakeTheMegacellSlots_BesideTheBoardAndCapacitor()
        {
            ChangesRoom = true;
            TileObjectSo smesSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.Smes);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(smesSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.3f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject smesTile));
            MachineComponentParts parts = smesTile.GetComponentInChildren<MachineComponentParts>(true);
            yield return WaitFor(() => parts.Count(StockPartFamily.Megacell) == SmesBattery.CellCount, "the mapped SMES gets its cells", 3f);

            string saved = "{\"cells\":[" + string.Join(",", Enumerable.Repeat("\"" + Items.MegacellBluespace + "\"", SmesBattery.CellCount)) + "]}";
            SmesBattery smes = smesTile.GetComponent<SmesBattery>();
            ((IPersistentSetup)smes).RestoreSetup(saved);
            yield return WaitFor(() => parts.PartNames.Count(n => n == "MegacellBluespace") == SmesBattery.CellCount,
                "the saved cells take the megacell slots", 3f);

            Assert.AreEqual(SmesBattery.CellCount, parts.Count(StockPartFamily.Megacell), "five cells, the mapped ones gone");
            Assert.AreEqual(1, parts.Count(StockPartFamily.Capacitor), "its capacitor stays");
            Assert.Contains(AssemblyNames.SmesBoard, parts.PartNames.ToList(), "its board stays");
            float cellsKwh = parts.Container.Items.Where(i => i != null && i.GetComponent<PowerCellItem>() != null)
                .Sum(i => i.GetComponent<PowerCellItem>().MaxCapacityKwh);
            Assert.AreEqual(cellsKwh, smes.MaxCapacityKwh, 0.01f, "its capacity is the saved cells'");
        }

        // Guards: a mapped SMES keeps the charge its map sets (Firststation's are 14%) once its cells arrive a frame later;
        // it doesn't start full
        [UnityTest]
        public IEnumerator MappedSmes_SetAtFourteenPercent_HoldsItOnceItsCellsArrive()
        {
            ChangesRoom = true;
            TileObjectSo smesSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.Smes);
            SavedSetupEntry[] setup = { new("smes", "{\"chargePercent\":14}") };
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(smesSo, BuildCell, Direction.North, replaceExisting: false, setup: setup).Success);
            yield return Hold(0.3f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject smesTile));
            MachineComponentParts parts = smesTile.GetComponentInChildren<MachineComponentParts>(true);
            yield return WaitFor(() => parts.Count(StockPartFamily.Megacell) == SmesBattery.CellCount, "the mapped SMES gets its cells", 3f);
            yield return Hold(0.2f);

            SmesBattery smes = smesTile.GetComponent<SmesBattery>();
            Assert.IsTrue(smes.HasAllCells);
            Assert.AreEqual(0.14f, smes.StoredEnergyKwh / smes.MaxCapacityKwh, 0.005f, "14% once its five cells are in, not full");
        }

        // Guards: a mapped SMES torn down drops exactly the five high-capacity megacells it holds, not ten
        [UnityTest]
        public IEnumerator MappedSmes_TornDown_DropsExactlyItsFiveHighCapacityCells()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);
            TileObjectSo smesSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.Smes);
            PlaceResult placed = Tiles.Construction.TryPlaceTile(smesSo, BuildCell, Direction.North, replaceExisting: false);
            Assert.IsTrue(placed.Success, "The SMES places as a map would");
            yield return Hold(0.3f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject smesTile));
            // Its parts container holds its board and capacitor too; the cells are what this is about.
            List<Item> bank = smesTile.GetComponentsInChildren<AttachedContainer>(true).SelectMany(c => c.Items)
                .Where(i => i != null && i.GetComponent<PowerCellItem>() != null).ToList();
            Assert.AreEqual(SmesBattery.CellCount, bank.Count, "A mapped SMES holds five cells");

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(smesTile.gameObject, "ScrewPanelInteraction");
            yield return WaitFor(() => smesTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);
            HoldNew(Items.Crowbar);
            yield return Hold(0.2f);
            yield return RunObjectStep(smesTile.gameObject, "AssemblyTeardownMachine");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject torn) && torn.NameString == AssemblyNames.AssemblyFrame,
                "crowbar tears the SMES down", 5f);
            yield return Hold(0.3f);

            List<Item> cells = LooseItemsNear(BuildCell, 2.5f).Where(i => i.GetComponent<PowerCellItem>() != null).ToList();
            Assert.AreEqual(SmesBattery.CellCount, cells.Count, "Teardown drops the five cells it held and no more");
            Assert.IsTrue(cells.All(i => AssemblyToolCheck.ResolveAssetName(i) == "MegacellHigh"),
                "They are its high-capacity megacells, not fresh basic ones from the board's part list");
        }

        // Guards: a dispenser keeps the power cell put into its frame, and teardown hands back that cell with its charge, not a
        // fresh full one, so building and tearing down can't recharge a cell
        [UnityTest]
        public IEnumerator BoozeDispenser_KeepsItsFramesCell_AndTeardownReturnsItAtTheSameCharge()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "wired", 5f);
            HoldNew(Items.CircuitBoardBoozeDispenser);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "boarded while loose", 4f);

            (string item, string part, int count)[] parts =
            {
                (Items.MatterBin, AssemblyNames.MatterBin, 1), (Items.MatterBin, AssemblyNames.MatterBin, 2),
                (Items.Capacitor, AssemblyNames.Capacitor, 1), (Items.Manipulator, AssemblyNames.Manipulator, 1),
                (Items.GlassSheet, AssemblyNames.GlassSheet, 1),
            };
            foreach ((string item, string part, int count) in parts)
            {
                HoldNew(item);
                yield return Hold(0.2f);
                yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
                yield return WaitFor(() => frame.GetStoredCount(part) == count, $"{part} {count} in", 4f);
            }

            // A cell at a tenth of its charge, so a fresh full one would show.
            PowerCellItem cell = HoldNew(Items.PowerCell).ItemInHand.GetComponent<PowerCellItem>();
            float charge = cell.MaxCapacityKwh * 0.1f;
            cell.ServerSetStoredEnergyKwh(charge);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "every part in", 4f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject m) && m.NameString == AssemblyNames.BoozeDispenser,
                "screwdriver finishes the booze dispenser", 4f);
            yield return Hold(0.3f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject dispenser));
            MachineComponentParts stock = dispenser.GetComponentInChildren<MachineComponentParts>(true);
            Assert.IsNotNull(stock, "The booze dispenser keeps its board's parts, the cell among them");
            Item kept = stock.Container.Items.SingleOrDefault(i => i != null && i.GetComponent<PowerCellItem>() != null);
            Assert.IsNotNull(kept, "It holds one cell");
            Assert.AreEqual(charge, kept.GetComponent<PowerCellItem>().StoredEnergyKwh, 0.001f, "It is the frame's cell, at its charge");

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(dispenser.gameObject, "ScrewPanelInteraction");
            yield return WaitFor(() => dispenser.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);
            HoldNew(Items.Crowbar);
            yield return Hold(0.2f);
            yield return RunObjectStep(dispenser.gameObject, "AssemblyTeardownMachine");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject torn) && torn.NameString == AssemblyNames.AssemblyFrame,
                "crowbar tears the dispenser down", 5f);
            yield return Hold(0.3f);

            List<PowerCellItem> cells = LooseItemsNear(BuildCell, 2.5f).Select(i => i.GetComponent<PowerCellItem>()).Where(c => c != null).ToList();
            Assert.AreEqual(1, cells.Count, "Teardown drops one cell, no fresh one on top");
            Assert.AreEqual(charge, cells[0].StoredEnergyKwh, 0.001f, "The cell comes back at the charge it went in with");
        }

        // Guards: a loose frame finishes a loose microwave; teardown leaves a loose frame and drops everything clear of it, on
        // the builder's side and not on one spot; a board that needs bolting goes only into a bolted frame and keeps it bolted
        [UnityTest]
        public IEnumerator LooseFrame_FinishesLooseMicrowave_AndTeardownDropsLandClearOnTheBuildersSide()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();
            Assert.IsFalse(frameTile.GetComponent<FloorBolts>().Anchored, "A new frame starts loose");

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "wired", 5f);

            HoldNew(Items.CircuitBoardMicrowave);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "boarded while loose", 4f);

            (string Item, string Part, int Stored)[] parts =
            {
                (Items.MicroLaser, AssemblyNames.MicroLaser, 1),
                (Items.MatterBin, AssemblyNames.MatterBin, 1),
                (Items.Capacitor, AssemblyNames.Capacitor, 1),
                (Items.ElectricalCable, AssemblyNames.ElectricalCable, 7),
                (Items.GlassSheet, AssemblyNames.GlassSheet, 2),
            };
            foreach ((string itemId, string part, int stored) in parts)
            {
                Item held = HoldNew(itemId).ItemInHand;
                if (held.IsStackable)
                {
                    held.SetStackCount(Mathf.Max(held.StackCount, 2));
                }

                yield return Hold(0.2f);
                yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
                yield return WaitFor(() => frame.GetStoredCount(part) == stored, $"{part} in", 4f);
            }

            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "every microwave part in", 4f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject m) && m.NameString == AssemblyNames.Microwave,
                "screwdriver finishes the loose frame", 4f);
            yield return Hold(0.3f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject microwaveTile));
            Assert.IsFalse(microwaveTile.GetComponent<FloorBolts>().Anchored, "A loose frame gives a loose microwave");

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(microwaveTile.gameObject, "ScrewPanelInteraction");
            yield return WaitFor(() => microwaveTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);
            HoldNew(Items.Crowbar);
            yield return Hold(0.2f);
            HashSet<Item> lyingAround = new(LooseItemsNear(BuildCell, 2.5f));
            yield return RunObjectStep(microwaveTile.gameObject, "AssemblyTeardownMachine");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject torn) && torn.NameString == AssemblyNames.AssemblyFrame,
                "crowbar tears the microwave down", 5f);
            yield return Hold(0.5f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject tornTile));
            FloorBolts tornBolts = tornTile.GetComponent<FloorBolts>();
            Assert.IsFalse(tornBolts.Anchored, "A loose machine leaves a loose frame");

            List<Item> dropped = LooseItemsNear(BuildCell, 2.5f).Where(i => !lyingAround.Contains(i)).ToList();
            Assert.GreaterOrEqual(dropped.Count, 5, "Board and parts dropped");
            foreach (Item item in dropped)
            {
                Vector3 at = item.transform.position;
                Assert.IsTrue(Mathf.Abs(at.x - BuildCell.x) > 0.5f || Mathf.Abs(at.z - BuildCell.z) > 0.5f,
                    $"{item.name} landed clear of the frame's tile, at {at}");
                Assert.Greater(at.z, BuildCell.z, $"{item.name} landed on the builder's side, at {at}");
                Assert.Greater(at.y, -0.05f, $"{item.name} is not under the floor, at {at}");
            }

            for (int i = 0; i < dropped.Count; i++)
            {
                for (int j = i + 1; j < dropped.Count; j++)
                {
                    Vector3 a = dropped[i].transform.position;
                    Vector3 b = dropped[j].transform.position;
                    Assert.Greater(new Vector2(a.x - b.x, a.z - b.z).magnitude, 0.1f, $"{dropped[i].name} and {dropped[j].name} on one spot");
                }
            }

            // A jukebox board needs the frame bolted, and keeps it bolted while it is in.
            FrameAssembly tornFrame = tornTile.GetComponent<FrameAssembly>();
            HoldNew(Items.CircuitBoardJukebox);
            yield return Hold(0.2f);
            yield return RunExpectingWarning(tornTile.gameObject, "AssemblyInstallBoard");
            StringAssert.Contains("Bolt the frame down", _warning, "A loose frame says to bolt it before the jukebox board");
            Assert.AreEqual(AssemblyNodes.FrameWired, tornFrame.Node, "The jukebox board stays out of the loose frame");

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(tornTile.gameObject, "WrenchInteraction");
            yield return WaitFor(() => tornBolts.Anchored, "wrench bolts the frame down", 5f);

            HoldNew(Items.CircuitBoardJukebox);
            yield return Hold(0.2f);
            yield return RunObjectStep(tornTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => tornFrame.Node == AssemblyNodes.FrameBoarded, "jukebox board goes into the bolted frame", 4f);

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(tornTile.gameObject, "WrenchInteraction"), "The jukebox board keeps the frame bolted");
            Assert.IsTrue(tornBolts.Anchored);
        }

        // Guards: a loose frame pulled to another tile finishes there, not on the tile it was first placed on
        [UnityTest]
        public IEnumerator LooseFrame_PulledToAnotherTile_FinishesThere()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);
            // The first floor tile beside the build cell with nothing on it, within reach of the stand cell.
            Vector3[] beside = { Vector3.right, Vector3.left, Vector3.right + Vector3.forward, Vector3.left + Vector3.forward };
            Vector3 pulledTo = beside.Select(offset => BuildCell + offset)
                .FirstOrDefault(cell => GetTurf(cell) != null && !TryGetFurniture(cell, out _));
            Assert.AreNotEqual(Vector3.zero, pulledTo, "A free floor tile beside the build cell to pull the frame to");

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "wired", 5f);
            HoldNew(Items.CircuitBoardCellCharger);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "boarded while loose", 4f);
            HoldNew(Items.Capacitor);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "capacitor in", 4f);

            // Pulling moves the frame but leaves it registered where it was put down (TileRelocation).
            Vector3 moved = new(pulledTo.x, frameTile.transform.position.y, pulledTo.z);
            frameTile.transform.position = moved;
            if (frameTile.TryGetComponent(out Rigidbody body))
            {
                body.position = moved;
            }

            yield return Hold(0.2f);
            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(pulledTo, out PlacedTileObject m) && m.NameString == AssemblyNames.PowerCellCharger,
                "the cell charger is finished on the tile the frame was pulled to", 4f);
            Assert.IsFalse(TryGetFurniture(BuildCell, out _), "Nothing is left registered on the tile the frame was first put down on");
        }

        // Guards: a half-built frame destroyed by structural damage drops every cable, board and part inside it
        [UnityTest]
        public IEnumerator HalfBuiltFrame_Destroyed_DropsItsContents()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "wired", 5f);

            HoldNew(Items.CircuitBoardMicrowave);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "boarded", 4f);

            HoldNew(Items.Capacitor);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.Capacitor) == 1, "capacitor stored", 4f);

            // Destroy the half-built frame.
            TileCoord coord = Tiles.QueryService.WorldToTile(BuildCell, Tiles.CurrentMap.MapId);
            StructuralDamageSubSystem damage = SubSystems.Get<StructuralDamageSubSystem>();
            for (int hit = 0; hit < 10 && TryGetFurniture(BuildCell, out _); hit++)
            {
                damage.TryApplyStructuralDamage(coord, 2000f, StructuralDamageSource.Console);
            }

            yield return Hold(0.3f);
            Assert.IsFalse(TryGetFurniture(BuildCell, out _), "Frame was destroyed");

            List<Item> dropped = LooseItemsNear(BuildCell, 2.5f);
            Assert.IsTrue(dropped.Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.MicrowaveBoard), "Board dropped");
            Assert.IsTrue(dropped.Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.Capacitor), "Capacitor dropped");
            int cableCount = dropped.Where(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.ElectricalCable).Sum(i => i.StackCount);
            Assert.AreEqual(5, cableCount, "Wiring cable dropped with its stack count");
        }

        // Guards: a half-built frame survives ObjectSetup capture + restore (station save/load) with node, board and stack counts intact
        [UnityTest]
        public IEnumerator HalfBuiltFrame_SurvivesSetupCaptureAndRestore_WithStackCounts()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.East, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "wired", 5f);

            HoldNew(Items.CircuitBoardMicrowave);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "boarded", 4f);

            // Insert 2 microwave cable parts (merges to 7 cable) and 2 glass sheets.
            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.ElectricalCable) == 7, "2 microwave cable parts stored", 4f);

            HoldNew(Items.GlassSheet);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.GlassSheet) == 2, "2 glass sheets stored", 4f);

            // Capture full ObjectSetup (frame node/board + hidden container contents with stack counts), clear and re-place from setup.
            SavedSetupEntry[] saved = ObjectSetup.Capture(frameTile.gameObject);
            Assert.IsNotEmpty(saved, "Half-built frame captures setup entries");

            Assert.IsTrue(Tiles.Construction.TryClearTile(BuildCell, TileLayer.FurnitureBase, Direction.East).Success);
            yield return Hold(0.2f);
            PlaceResult restored = Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.East, replaceExisting: false, setup: saved);
            Assert.IsTrue(restored.Success, "Restored frame places cleanly");
            yield return Hold(0.3f);

            FrameAssembly restoredFrame = restored.Instance.GetComponent<FrameAssembly>();
            Assert.AreEqual(AssemblyNodes.FrameBoarded, restoredFrame.Node);
            Assert.AreEqual(AssemblyNames.MicrowaveBoard, restoredFrame.BoardAssetName);
            Assert.AreEqual(7, restoredFrame.GetStoredCount(AssemblyNames.ElectricalCable), "Cable stack count (5 + 2) survived save/load");
            Assert.AreEqual(2, restoredFrame.GetStoredCount(AssemblyNames.GlassSheet), "Glass stack count survived save/load");

            string examine = string.Join(" | ", ExamineLines(restored.Instance));
            StringAssert.Contains("1 micro laser", examine);
            StringAssert.Contains("1 matter bin", examine);
            StringAssert.Contains("1 capacitor", examine);
            Assert.IsFalse(examine.Contains("glass"), "Already-installed glass sheets must not be listed as missing");
            Assert.IsFalse(examine.Contains("2 cable"), "Already-installed microwave cable must not be listed as missing");
        }

        // Guards: steel rod + 15 cable -> wired rod, then + glass shard (instant) -> makeshift spear, both on the floor and in the other hand
        [UnityTest]
        public IEnumerator MakeshiftSpear_CraftedOnFloor_AndInOtherHand()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            // Part A: On the floor.
            Vector3 floorSpot = BuildCell + Vector3.up * 0.1f;
            Item floorRod = ItemSystem.SpawnItemAtRest(Items.SteelRod, floorSpot);
            Assert.IsNotNull(floorRod);
            yield return Hold(0.2f);

            Hand hand = HoldNew(Items.ElectricalCable);
            Item cable = hand.ItemInHand;
            yield return Hold(0.2f);
            yield return RunObjectStep(floorRod.gameObject, "AssemblyWireRod");
            yield return WaitFor(() => LooseItemsNear(BuildCell, 1.5f).Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.WiredRod),
                "floor rod becomes WiredRod", 5f);
            Assert.AreEqual(15, cable.StackCount, "Wrapping rod spends 15 cable");

            Item floorWired = LooseItemsNear(BuildCell, 1.5f).First(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.WiredRod);
            HoldNew(Items.GlassShard);
            yield return Hold(0.2f);
            yield return RunObjectStep(floorWired.gameObject, "AssemblyAttachSpearHead");
            yield return WaitFor(() => LooseItemsNear(BuildCell, 1.5f).Any(i => AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.MakeshiftSpear),
                "floor wired rod immediately becomes MakeshiftSpear", 2f);
            Assert.IsNull(hand.ItemInHand, "Glass shard was consumed");

            // Part B: In the other hand (HUD radial / InteractInHand path).
            EmptyHands(Body);
            yield return Hold(0.2f);
            Hands hands = Body.GetComponent<Hands>();
            Hand rightHand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            Hand leftHand = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            hands.ServerSelectHand(rightHand);

            Item handRod = ItemSystem.SpawnItemInContainer(Items.SteelRod, leftHand.Container);
            Item handCable = ItemSystem.SpawnItemInContainer(Items.ElectricalCable, rightHand.Container);
            Assert.IsNotNull(handRod);
            Assert.IsNotNull(handCable);
            yield return Hold(0.3f);

            InteractionController interactions = Body.GetComponent<InteractionController>();
            Assert.IsTrue(interactions.InteractInHand(handRod.gameObject, rightHand.gameObject, showMenu: false, includeSourceOnly: false),
                "InteractInHand starts AssemblyWireRod on the rod in the off-hand");
            yield return WaitFor(() => leftHand.ItemInHand != null && AssemblyToolCheck.ResolveAssetName(leftHand.ItemInHand) == AssemblyNames.WiredRod,
                "off-hand rod becomes WiredRod", 5f);
            Assert.AreEqual(15, handCable.StackCount, "Off-hand wrap spends 15 cable");

            handCable.Delete();
            yield return Hold(0.2f);
            Item handShard = ItemSystem.SpawnItemInContainer(Items.GlassShard, rightHand.Container);
            Assert.IsNotNull(handShard);
            yield return Hold(0.2f);

            Item offhandWired = leftHand.ItemInHand;
            Assert.IsTrue(interactions.InteractInHand(offhandWired.gameObject, rightHand.gameObject, showMenu: false, includeSourceOnly: false),
                "InteractInHand immediately runs AssemblyAttachSpearHead on WiredRod in the off-hand");
            yield return WaitFor(() => leftHand.ItemInHand != null && AssemblyToolCheck.ResolveAssetName(leftHand.ItemInHand) == AssemblyNames.MakeshiftSpear,
                "off-hand wired rod becomes MakeshiftSpear", 2f);

            Item spear = leftHand.ItemInHand;
            MeleeWeaponItemExtension melee = spear.GetComponent<MeleeWeaponItemExtension>();
            Assert.IsNotNull(melee, "MakeshiftSpear carries MeleeWeaponItemExtension");
            Assert.AreEqual(12f, melee.Profile.BruteDamage, 0.01f);
            Assert.AreEqual(0.35f, melee.Profile.WindupSeconds, 0.01f);
            Assert.AreEqual(0.8f, melee.Profile.RecoverySeconds, 0.01f);
        }

        // Guards: a cell charger on a table stands on its top, keeps the table from being taken apart, comes apart into
        // loose parts (no room for a frame) with the table left standing, and drops to the floor when the table breaks.
        // Not cheaper because: teardown spawns and despawns live FishNet objects from the real prefabs.
        [UnityTest]
        public IEnumerator ChargerOnATable_StandsOnIt_ComesApartOnIt_AndDropsWhenItBreaks()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);
            TileObjectSo tableSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.TableSteel);
            TileObjectSo chargerSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.PowerCellCharger);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(tableSo, BuildCell, Direction.North, replaceExisting: false).Success);
            PlaceResult placed = Tiles.Construction.TryPlaceTile(chargerSo, BuildCell, Direction.South, replaceExisting: false);
            Assert.IsTrue(placed.Success, "the charger goes on the table");
            GameObject charger = placed.Instance;
            Assert.AreEqual(tableSo.surfaceHeight, charger.transform.position.y, 0.001f, "and stands on its top");
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject table));

            HoldNew(Items.Wrench);
            yield return Hold(0.3f);
            Assert.IsFalse(table.GetComponent<FurnitureAssembly>().IsSurfaceClear, "the table is in use");
            Assert.IsNotNull(TryRunObjectStep(table.gameObject, "AssemblyDismantleSteelTable"), "a table with a machine on it stays whole");

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(charger, "ScrewPanelInteraction");
            yield return WaitFor(() => charger.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);
            HoldNew(Items.Crowbar);
            yield return Hold(0.2f);
            yield return RunObjectStep(charger, "AssemblyTeardownMachine");
            yield return WaitFor(() => charger == null, "the charger comes apart", 5f);
            yield return Hold(0.3f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject left));
            Assert.AreSame(table, left, "the table is still there, with no frame in its place");
            List<string> loose = LooseItemsNear(BuildCell, 2f).Select(AssemblyToolCheck.ResolveAssetName).ToList();
            foreach (string part in new[] { AssemblyNames.CellChargerBoard, AssemblyNames.Capacitor, AssemblyNames.SteelSheet, AssemblyNames.ElectricalCable })
                CollectionAssert.Contains(loose, part);

            GameObject second = Tiles.Construction.TryPlaceTile(chargerSo, BuildCell, Direction.South, replaceExisting: false).Instance;
            TileCoord coord = Tiles.QueryService.WorldToTile(BuildCell, Tiles.CurrentMap.MapId);
            Assert.IsTrue(SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(coord, 1000f, StructuralDamageSource.Console));
            yield return WaitFor(() => table == null, "the table breaks", 3f);
            Assert.IsTrue(second != null, "the charger doesn't go with it");
            Assert.AreEqual(0f, second.transform.position.y, 0.001f, "it drops to the floor");
            Assert.IsFalse(second.GetComponent<FloorBolts>().Anchored, "with its bolts torn out");
        }

        private IEnumerator StandAt(Vector3 stand, Vector3 lookAt)
        {
            Teleport(Body, new Vector3(stand.x, Body.transform.position.y, stand.z));
            Vector3 dir = lookAt - stand;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
            {
                Body.transform.rotation = Quaternion.LookRotation(dir);
            }

            yield return Hold(0.4f);
            Physics.SyncTransforms();
        }

        // Guards: the RPED lists a mapped machine's parts with its panel shut, and with it open swaps in a better part of the same
        // family, taking the old one back (/tg/'s exchange_parts); the charger then charges at its capacitor's grade (construction.md §9a)
        [UnityTest]
        public IEnumerator Rped_SwapsAMappedChargersCapacitorForABetterOne()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo chargerSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.PowerCellCharger);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(chargerSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject chargerTile));
            MachineComponentParts parts = chargerTile.GetComponentInChildren<MachineComponentParts>(true);
            yield return WaitFor(() => parts.PartNames.Contains(AssemblyNames.Capacitor), "a mapped charger starts with its board and capacitor", 3f);
            Assert.Contains(AssemblyNames.CellChargerBoard, parts.PartNames.ToList());
            PowerCellCharger charger = chargerTile.GetComponent<PowerCellCharger>();
            Assert.AreEqual(1f, charger.InUseScale, 0.001f);

            Hand rpedHand = HoldNew(Items.RapidPartExchangeDevice);
            PartReplacer rped = rpedHand.ItemInHand.GetComponent<PartReplacer>();
            // Clicking a loose part with the RPED in hand stores it; a steel sheet isn't offered.
            Vector3 floorSpot = Body.transform.position + Body.transform.forward * 0.6f;
            Item better = ItemSystem.SpawnItemAtRest(Items.AdvancedCapacitor, floorSpot);
            Item stray = ItemSystem.SpawnItemAtRest(Items.SteelSheet, floorSpot + Body.transform.right * 0.3f);
            yield return Hold(0.3f);
            Assert.IsNotNull(TryRunObjectStep(stray.gameObject, "StorePartInteraction"), "The RPED takes no steel sheet");
            yield return RunObjectStep(better.gameObject, "StorePartInteraction");
            yield return WaitFor(() => rped.Storage.ContainsItem(better), "the RPED scoops up the loose capacitor", 3f);
            stray.Delete();
            yield return Hold(0.2f);

            // Like /tg/'s, the RPED opens in hand like a box: its panel shows the parts it carries.
            ContainerViewer viewer = Body.GetComponent<ContainerViewer>();
            yield return RunObjectStep(rped.gameObject, "View:" + rped.Storage.ContainerName);
            yield return WaitFor(() => viewer.HasContainer(rped.Storage), "the RPED's storage panel opens", 3f);
            yield return RunObjectStep(rped.gameObject, "View:" + rped.Storage.ContainerName);
            yield return WaitFor(() => !viewer.HasContainer(rped.Storage), "and closes again", 3f);

            // Panel shut: the RPED only lists the parts.
            yield return RunObjectStep(chargerTile.gameObject, "ExchangePartsInteraction");
            yield return Hold(0.3f);
            Assert.Contains(AssemblyNames.Capacitor, parts.PartNames.ToList(), "nothing is swapped with the panel shut");

            // Open the panel directly: swapping to a screwdriver would delete the RPED (HoldNew empties the hands).
            chargerTile.GetComponent<MaintenancePanel>().ServerSetOpen(true);
            yield return WaitFor(() => chargerTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opens", 3f);

            yield return RunObjectStep(chargerTile.gameObject, "ExchangePartsInteraction");
            yield return WaitFor(() => parts.PartNames.Contains("AdvancedCapacitor"), "the RPED swaps in the advanced capacitor", 3f);
            Assert.IsFalse(parts.PartNames.Contains(AssemblyNames.Capacitor), "the old capacitor is out");
            Assert.IsTrue(rped.Storage.Items.Any(i => i != null && AssemblyToolCheck.ResolveAssetName(i) == AssemblyNames.Capacitor),
                "the old capacitor goes into the RPED");
            Assert.AreEqual(2f, charger.InUseScale, 0.001f, "a grade 2 capacitor doubles the charge rate, as /tg/");
        }

        private Hand HoldNew(string itemId)
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = hands.SelectedHand;
            Item item = ItemSystem.SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(item), $"{item.name} fits in selected hand");
            LightIfWelder(item);
            return hand;
        }

        private IEnumerator RunObjectStep(GameObject target, string genericName)
        {
            string refusal = TryRunObjectStep(target, genericName);
            Assert.IsNull(refusal, $"{genericName} on {target.name}: {refusal}");
            yield return null;
        }

        // Runs a step that is offered only to warn, and keeps the warning the actor got in _warning.
        private IEnumerator RunExpectingWarning(GameObject target, string genericName)
        {
            _warning = null;
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            messages.ClientWarningReceived += RecordWarning;
            try
            {
                yield return RunObjectStep(target, genericName);
                yield return WaitFor(() => _warning != null, $"{genericName} warns the actor", 3f);
            }
            finally
            {
                messages.ClientWarningReceived -= RecordWarning;
            }
        }

        private void RecordWarning(string text) => _warning = text;

        private string TryRunObjectStep(GameObject target, string genericName)
        {
            InteractionController interactions = Body.GetComponent<InteractionController>();
            Vector3 point = target.transform.position + Vector3.up * 0.25f;
            return interactions.RunInteractionForTesting(target, point, genericName, IntentType.Help);
        }

        private static PlacedTileObject GetTurf(Vector3 cell)
        {
            TileCoord coord = Tiles.QueryService.WorldToTile(cell, Tiles.CurrentMap.MapId);
            return Tiles.QueryService.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                ? occupant as PlacedTileObject
                : null;
        }

        private static bool TryGetFurniture(Vector3 cell, out PlacedTileObject placed)
        {
            placed = null;
            TileCoord coord = Tiles.QueryService.WorldToTile(cell, Tiles.CurrentMap.MapId);
            // A cell charger or microwave built on the floor is a tabletop machine, on the upper layer.
            if (!Tiles.QueryService.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant occupant)
                && !Tiles.QueryService.TryGetOccupant(coord, TileLayer.FurnitureTop, Direction.North, out occupant))
            {
                return false;
            }

            placed = occupant as PlacedTileObject;
            return placed != null;
        }

        private static List<Item> LooseItemsNear(Vector3 center, float radius)
        {
            List<Item> result = new();
            List<Item> all = new();
            SceneRegistry<Item>.CopyTo(all);
            foreach (Item item in all)
            {
                if (item != null && !item.IsInContainer() && Vector3.Distance(item.transform.position, center) <= radius)
                {
                    result.Add(item);
                }
            }

            return result;
        }

        private static List<string> ExamineLines(GameObject target)
        {
            List<ExamineSection> sections = new();
            foreach (IExamineContentProvider provider in target.GetComponents<IExamineContentProvider>())
            {
                provider.AppendSections(null, sections);
            }

            return sections.Select(s => s.Text).ToList();
        }
    }
}
