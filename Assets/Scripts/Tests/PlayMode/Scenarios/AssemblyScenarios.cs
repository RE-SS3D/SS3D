using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Rendering.URP;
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

            // 3. Cannot finish while loose; examine says bolt it down first.
            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            string looseRefusal = TryRunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            Assert.IsNotNull(looseRefusal, "Unbolted frame refuses screwdriver finish");
            Assert.IsTrue(ExamineLines(frameTile.gameObject).Any(line => line.Contains("Bolt it down first")),
                "Examine tells the builder to bolt the frame down first");

            // 4. Bolt down with wrench, then finish with screwdriver into a working cell charger.
            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "FloorBolts");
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
            yield return RunObjectStep(chargerTile.gameObject, "MaintenancePanel");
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
            yield return RunObjectStep(tornTile.gameObject, "FloorBolts");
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
            yield return RunObjectStep(charger, "MaintenancePanel");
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

        private Hand HoldNew(string itemId)
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = hands.SelectedHand;
            Item item = ItemSystem.SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(item), $"{item.name} fits in selected hand");
            return hand;
        }

        private IEnumerator RunObjectStep(GameObject target, string genericName)
        {
            string refusal = TryRunObjectStep(target, genericName);
            Assert.IsNull(refusal, $"{genericName} on {target.name}: {refusal}");
            yield return null;
        }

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
