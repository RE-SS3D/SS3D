using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    /// <summary>
    /// End-to-end PlayMode scenarios for nested radial menus, freestanding furniture assembly/deconstruction
    /// (steel tables, wooden tables, office chairs, lockers), newly supported machine frame boards (PacManGenerator),
    /// and material stack conversions.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Assembly)]
    public sealed class FurnitureAndCraftingAssemblyScenarios : ScenarioFixture
    {
        private static readonly Vector3 BuildCell = new(0f, 0f, -2f);
        private static readonly Vector3 StandCell = new(0f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();
        private static ItemSubSystem ItemSystem => SubSystems.Get<ItemSubSystem>();

        // Guards: nested radial navigation (Build -> Furniture -> Office chairs -> Back -> Steel table frame), tabletop install/swap, clutter guard, and full material recovery with orientation preserved
        [UnityTest]
        public IEnumerator SteelTable_NestedRadialBuildSwapAndDismantle_PreservesOrientationAndGuardsClutter()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            Hand hand = HoldNew(Items.SteelSheet);
            Item sheets = hand.ItemInHand;
            sheets.SetStackCount(10);
            yield return Hold(0.2f);

            PlacedTileObject floor = GetTurf(BuildCell);
            Assert.IsNotNull(floor, "BuildCell has a floor tile");

            // Discover real viable interactions on clear floor with SteelSheet in hand and open the live RadialInteractionSubSystem.
            IInteractionSource source = InteractionDiscovery.GetActiveInteractionSource(Body);
            List<InteractionEntry> entries = InteractionDiscovery.GetViableInteractionsFromTarget(
                source, floor.gameObject, BuildCell + Vector3.up * 0.1f, IntentType.Help, out InteractionEvent floorEvent);
            List<IInteraction> radialInteractions = entries.Select(e => e.Interaction).ToList();
            Assert.IsTrue(radialInteractions.Count > 1, "Clear floor with steel sheets offers multiple interactions");

            RadialInteractionSubSystem radial = SubSystems.Get<RadialInteractionSubSystem>();
            IInteraction picked = null;
            void CapturePick(IInteraction interaction) => picked = interaction;
            radial.OnInteractionSelected += CapturePick;
            try
            {
                radial.SetInteractions(radialInteractions, floorEvent, Vector3.zero);
                radial.ShowInteractionsMenu();
                yield return null;

                Assert.IsTrue(radial.IsOpen, "Radial menu opens");
                Assert.AreEqual(0, radial.NavigationDepth, "Starts at root level");
                int buildIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Build.Id);
                Assert.GreaterOrEqual(buildIndex, 0, "Root exposes Build category");

                // Click Build category -> opens submenu in place without firing any gameplay interaction.
                Assert.IsTrue(radial.TrySelectPetalForTesting(buildIndex));
                Assert.IsNull(picked, "Clicking Build category must not execute an interaction");
                Assert.IsTrue(radial.IsOpen);
                Assert.AreEqual(1, radial.NavigationDepth);
                Assert.AreEqual("Build", radial.CurrentCategoryLabel);
                Assert.AreEqual(10, sheets.StackCount, "Navigating categories spends no materials");

                // Build -> Furniture -> Seating -> Office chairs -> Hub Back -> Hub Back -> Lockers -> Wardrobes -> Classic.
                int furnitureIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Furniture.Id);
                Assert.GreaterOrEqual(furnitureIndex, 0, "Build exposes Furniture category");
                Assert.IsTrue(radial.TrySelectPetalForTesting(furnitureIndex));
                Assert.AreEqual(2, radial.NavigationDepth);
                Assert.AreEqual("Furniture", radial.CurrentCategoryLabel);

                int seatingIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Seating.Id);
                Assert.GreaterOrEqual(seatingIndex, 0, "Furniture exposes Seating subcategory");
                Assert.IsTrue(radial.TrySelectPetalForTesting(seatingIndex));
                Assert.AreEqual(3, radial.NavigationDepth);

                int chairsIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.OfficeChairs.Id);
                Assert.GreaterOrEqual(chairsIndex, 0, "Seating exposes Office chairs subcategory");
                Assert.IsTrue(radial.TrySelectPetalForTesting(chairsIndex));
                Assert.AreEqual(4, radial.NavigationDepth);
                Assert.AreEqual("Office chairs", radial.CurrentCategoryLabel);
                Assert.AreEqual(3, radial.CurrentNodes.Count, "Office chairs shows all 3 color variants");

                // Hub back twice to Furniture, then drill down 4 levels into Lockers -> Wardrobes -> Classic.
                Assert.IsTrue(radial.TryClickHubForTesting());
                Assert.AreEqual(3, radial.NavigationDepth);
                Assert.IsTrue(radial.TryClickHubForTesting());
                Assert.AreEqual(2, radial.NavigationDepth);
                Assert.AreEqual("Furniture", radial.CurrentCategoryLabel);

                int lockersIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Lockers.Id);
                Assert.GreaterOrEqual(lockersIndex, 0, "Furniture exposes Lockers subcategory");
                Assert.IsTrue(radial.TrySelectPetalForTesting(lockersIndex));
                int wardrobesIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Wardrobes.Id);
                Assert.GreaterOrEqual(wardrobesIndex, 0, "Lockers exposes Wardrobes subcategory");
                Assert.IsTrue(radial.TrySelectPetalForTesting(wardrobesIndex));
                int classicIndex = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.WardrobesClassic.Id);
                Assert.GreaterOrEqual(classicIndex, 0, "Wardrobes exposes Classic color wheel");
                Assert.IsTrue(radial.TrySelectPetalForTesting(classicIndex));
                Assert.AreEqual(5, radial.NavigationDepth, "Supports arbitrary 5-level submenu depth");

                int redWardrobeIndex = FindNodeIndex(radial.CurrentNodes, "AssemblyBuildLockerWardrobeRed");
                Assert.GreaterOrEqual(redWardrobeIndex, 0, "Classic wardrobes exposes Red wardrobe leaf");
                Assert.IsTrue(radial.TrySelectPetalForTesting(redWardrobeIndex));
                Assert.IsNotNull(picked);
                Assert.AreEqual("AssemblyBuildLockerWardrobeRed", picked.GetGenericName());
            }
            finally
            {
                radial.OnInteractionSelected -= CapturePick;
                radial.Close();
            }

            // Build steel table frame from 2 steel rods (/tg/ rods.dm + table_frames.dm).
            Hand rodHand = HoldNew(Items.SteelRod);
            Item rods = rodHand.ItemInHand;
            rods.SetStackCount(4);
            yield return Hold(0.2f);
            yield return RunObjectStep(floor.gameObject, "AssemblyBuildSteelTableFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameSteel,
                "Steel table frame places on BuildCell from 2 steel rods", 5f);
            Assert.AreEqual(2, rods.StackCount, "Steel table frame spends 2 steel rods");
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            Direction builtDirection = frameTile.Direction;
            Assert.AreEqual(Direction.North, builtDirection, "Table frame faces builder");

            // Install steel tabletop (1 steel sheet).
            Hand steelTopHand = HoldNew(Items.SteelSheet);
            steelTopHand.ItemInHand.SetStackCount(3);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyTableAddSteelTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableSteel,
                "Steel table finishes", 5f);
            Assert.AreEqual(2, steelTopHand.ItemInHand.StackCount, "Steel tabletop spends 1 steel sheet");
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject steelTable));
            Assert.AreEqual(builtDirection, steelTable.Direction, "Steel table preserves frame orientation");

            // Place an item resting on the tabletop -> clutter blocks removal and dismantle.
            Item clutter = ItemSystem.SpawnItemAtRest(Items.Capacitor, steelTable.transform.position + Vector3.up * 0.9f);
            Assert.IsNotNull(clutter);
            yield return Hold(0.25f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(steelTable.gameObject, "AssemblyTableRemoveSteelTop"),
                "Cluttered table refuses tabletop removal");

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(steelTable.gameObject, "AssemblyDismantleSteelTable"),
                "Cluttered table refuses wrench dismantle");

            // Clear clutter -> screwdriver removes steel tabletop, returning 1 steel sheet and keeping orientation.
            clutter.Delete();
            yield return Hold(0.2f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(steelTable.gameObject, "AssemblyTableRemoveSteelTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameSteel,
                "Screwdriver removes steel tabletop back to TableFrameSteel", 5f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameAgain));
            Assert.AreEqual(builtDirection, frameAgain.Direction, "Table frame preserves orientation after top removal");
            Assert.AreEqual(1, CountOwnedAndNearby(AssemblyNames.SteelSheet), "Removing steel tabletop returns 1 steel sheet");
            ClearLooseItemsNear(BuildCell, 2.5f);

            // Install glass tabletop (1 glass sheet), then dismantle full glass table with wrench -> returns 1 glass + 2 steel.
            Hand glassHand = HoldNew(Items.GlassSheet);
            glassHand.ItemInHand.SetStackCount(2);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameAgain.gameObject, "AssemblyTableAddGlassTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableGlass,
                "Glass tabletop installs", 5f);
            Assert.AreEqual(1, glassHand.ItemInHand.StackCount);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject glassTable));
            Assert.AreEqual(builtDirection, glassTable.Direction, "Glass table preserves orientation");

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(glassTable.gameObject, "AssemblyDismantleGlassTable");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "Wrench dismantles glass table", 6f);
            yield return Hold(0.25f);
            Assert.AreEqual(1, CountOwnedAndNearby(AssemblyNames.GlassSheet), "Dismantling glass table returns 1 glass sheet");
            Assert.AreEqual(2, CountOwnedAndNearby(AssemblyNames.SteelRod), "Dismantling glass table returns 2 steel rods");
        }

        // Guards: wood log -> planks -> wood table chain; office chair variant build/dismantle; locker starts empty and guards closed/non-empty dismantle
        [UnityTest]
        public IEnumerator WoodTableOfficeChairAndLocker_BuildGuardAndDismantle_ConserveMaterials()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            // 1. Chop WoodLog with Hatchet -> 2 WoodPlank.
            Item log = ItemSystem.SpawnItemAtRest(Items.WoodLog, BuildCell + Vector3.up * 0.1f);
            Assert.IsNotNull(log);
            yield return Hold(0.2f);
            HoldNew(Items.Hatchet);
            yield return Hold(0.2f);
            yield return RunObjectStep(log.gameObject, "AssemblyChopWoodLog");
            yield return WaitFor(() => CountNearby(AssemblyNames.WoodPlank) >= 2, "Hatchet chops WoodLog into 2 WoodPlanks", 5f);
            ClearLooseItemsNear(BuildCell, 2.5f);

            // 2. Wooden table chain: 2 planks -> frame, 1 plank -> TableWood, screwdriver -> frame (+1), wrench -> cleared (+2).
            Hand plankHand = HoldNew(Items.WoodPlank);
            plankHand.ItemInHand.SetStackCount(4);
            yield return Hold(0.2f);
            PlacedTileObject floor = GetTurf(BuildCell);
            yield return RunObjectStep(floor.gameObject, "AssemblyBuildWoodTableFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameWood,
                "Wood table frame built", 5f);
            Assert.AreEqual(2, plankHand.ItemInHand.StackCount);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject woodFrame));
            yield return RunObjectStep(woodFrame.gameObject, "AssemblyTableAddWoodTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableWood,
                "Wood table finished", 5f);
            Assert.AreEqual(1, plankHand.ItemInHand.StackCount);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject woodTable));
            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(woodTable.gameObject, "AssemblyTableRemoveWoodTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameWood,
                "Wood tabletop removed", 5f);
            yield return Hold(0.2f);
            Assert.AreEqual(1, CountOwnedAndNearby(AssemblyNames.WoodPlank), "Removing wood tabletop returns 1 wood plank");
            ClearLooseItemsNear(BuildCell, 2.5f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject woodFrame2));
            // Swap wooden frame to poker table using red carpet tile, remove top, then dismantle frame.
            Hand carpetHand = HoldNew(Items.FloorTileCarpet);
            carpetHand.ItemInHand.SetStackCount(2);
            yield return Hold(0.2f);
            yield return RunObjectStep(woodFrame2.gameObject, "AssemblyTableAddPokerTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TablePoker,
                "Poker table finished from wood frame + red carpet tile", 5f);
            Assert.AreEqual(1, carpetHand.ItemInHand.StackCount);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject pokerTable));
            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(pokerTable.gameObject, "AssemblyTableRemovePokerTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameWood,
                "Poker tabletop removed back to wood frame", 5f);
            yield return Hold(0.2f);
            Assert.AreEqual(1, CountOwnedAndNearby(AssemblyNames.FloorTileCarpet), "Removing poker top returns 1 red carpet tile");
            ClearLooseItemsNear(BuildCell, 2.5f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject woodFrame3));
            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(woodFrame3.gameObject, "AssemblyDismantleWoodTableFrame");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "Wood table frame dismantled", 5f);
            yield return Hold(0.2f);
            Assert.AreEqual(2, CountOwnedAndNearby(AssemblyNames.WoodPlank), "Dismantling wood table frame returns 2 wood planks");
            ClearLooseItemsNear(BuildCell, 2.5f);

            // 3. Office chair color variant: 5 steel -> OfficeChairBlue -> wrench returns 5 steel.
            Hand steelHand = HoldNew(Items.SteelSheet);
            steelHand.ItemInHand.SetStackCount(10);
            yield return Hold(0.2f);
            yield return RunObjectStep(floor.gameObject, "AssemblyBuildOfficeChairBlue");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.OfficeChairBlue,
                "Blue office chair built", 5f);
            Assert.AreEqual(5, steelHand.ItemInHand.StackCount);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject chairTile));
            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(chairTile.gameObject, "AssemblyDismantleOfficeChairBlue");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "Office chair dismantled", 5f);
            yield return Hold(0.2f);
            Assert.AreEqual(5, CountOwnedAndNearby(AssemblyNames.SteelSheet), "Office chair returns 5 steel sheets");
            ClearLooseItemsNear(BuildCell, 2.5f);

            // 4. Cosmetic wardrobe variant (LockerWardrobeRed): starts empty, guards closed/non-empty dismantle, welds apart for 2 steel.
            steelHand = HoldNew(Items.SteelSheet);
            steelHand.ItemInHand.SetStackCount(4);
            yield return Hold(0.2f);
            yield return RunObjectStep(floor.gameObject, "AssemblyBuildLockerWardrobeRed");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == "LockerWardrobeRed",
                "Red wardrobe locker built", 5f);
            Assert.AreEqual(2, steelHand.ItemInHand.StackCount);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject lockerTile));
            Locker locker = lockerTile.GetComponent<Locker>();
            AttachedContainer lockerStorage = lockerTile.GetComponentInChildren<AttachedContainer>(true);
            Assert.IsNotNull(locker);
            Assert.IsNotNull(lockerStorage);
            Assert.IsTrue(lockerStorage.Empty, "Newly constructed locker starts empty");

            // Closed locker refuses welder dismantle.
            locker.ServerSetOpen(false);
            HoldNew(Items.Welder);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(lockerTile.gameObject, "AssemblyDismantleLockerWardrobeRed"),
                "Closed locker refuses welder dismantle");

            // Open locker with an item inside refuses welder dismantle and preserves the item.
            locker.ServerSetOpen(true);
            Item storedItem = ItemSystem.SpawnItemInContainer(Items.Capacitor, lockerStorage);
            Assert.IsNotNull(storedItem);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(lockerTile.gameObject, "AssemblyDismantleLockerWardrobeRed"),
                "Non-empty locker refuses welder dismantle");
            Assert.IsFalse(lockerStorage.Empty, "Refused locker dismantle preserves stored items");

            // Empty open unlocked unbolted locker dismantles cleanly for 2 steel sheets.
            storedItem.Delete();
            yield return Hold(0.2f);
            yield return RunObjectStep(lockerTile.gameObject, "AssemblyDismantleLockerWardrobeRed");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "Open empty wardrobe dismantles with welder", 6f);
            yield return Hold(0.2f);
            Assert.AreEqual(2, CountOwnedAndNearby(AssemblyNames.SteelSheet), "Wardrobe locker returns 2 steel sheets");
        }

        // Guards: PacManGenerator assembled from frame refuses teardown while running, then tears down cleanly when stopped
        [UnityTest]
        public IEnumerator PacManGenerator_AssembledFromFrame_RefusesTeardownWhileRunning_ThenTearsDown()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.2f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();

            // Wire frame (5 cable), install PacMan board, insert 5 cable + 5 steel, bolt, finish.
            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "frame wired", 5f);

            HoldNew(Items.CircuitBoardPacManGenerator);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "PacMan board installed", 4f);

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.ElectricalCable) == 10, "5 cable parts inserted", 4f);

            Hand steelHand = HoldNew(Items.SteelSheet);
            steelHand.ItemInHand.SetStackCount(5);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "5 steel parts inserted", 4f);

            HoldNew(Items.Wrench);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "FloorBolts");
            yield return WaitFor(() => frame.Anchored, "frame bolted", 5f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.2f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject m) && m.NameString == AssemblyNames.PacManGenerator,
                "PacManGenerator finished", 5f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject genTile));
            yield return RunObjectStep(genTile.gameObject, "MaintenancePanel");
            yield return WaitFor(() => genTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opened", 3f);

            // Switch generator ON -> teardown must be refused while running.
            GenericToggleInteractionTarget toggle = genTile.GetComponent<GenericToggleInteractionTarget>();
            Assert.IsNotNull(toggle);
            if (!toggle.GetState())
            {
                toggle.Toggle();
            }

            yield return Hold(0.2f);
            Assert.IsTrue(toggle.GetState(), "PacManGenerator is running");

            HoldNew(Items.Crowbar);
            yield return Hold(0.2f);
            Assert.IsNotNull(TryRunObjectStep(genTile.gameObject, "AssemblyTeardownMachine"),
                "Running PacManGenerator must refuse crowbar teardown");

            // Switch generator OFF -> teardown succeeds back to bolted wired AssemblyFrame and drops board + parts.
            toggle.Toggle();
            yield return Hold(0.2f);
            Assert.IsFalse(toggle.GetState(), "PacManGenerator is stopped");

            yield return RunObjectStep(genTile.gameObject, "AssemblyTeardownMachine");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.AssemblyFrame,
                "Stopped PacManGenerator tears down to AssemblyFrame", 5f);
            yield return Hold(0.3f);

            Assert.AreEqual(1, CountNearby(AssemblyNames.PacManGeneratorBoard), "Board returned on teardown");
            Assert.AreEqual(5, CountNearby(AssemblyNames.SteelSheet), "5 steel sheets returned on teardown");
            Assert.AreEqual(5, CountNearby(AssemblyNames.ElectricalCable), "5 cable parts returned on teardown");
        }

        // Guards: in-hand radial material conversions (steel -> rods & tiles, rods + welder -> steel, glass + rod -> r-glass, planks -> wood tiles)
        [UnityTest]
        public IEnumerator MaterialStackConversions_CraftMergeAndConserveMaterials()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            // 1. Open in-hand radial menu on held SteelSheet (stack 5) -> Build -> Steel rods (1 sheet -> 2 rods).
            Hand hand = HoldNew(Items.SteelSheet);
            Item sheets = hand.ItemInHand;
            sheets.SetStackCount(5);
            yield return Hold(0.2f);

            InteractionController interactions = Body.GetComponent<InteractionController>();
            interactions.ShowInventoryItemInteractions(sheets);
            yield return null;

            RadialInteractionSubSystem radial = SubSystems.Get<RadialInteractionSubSystem>();
            Assert.IsTrue(radial.IsOpen, "In-hand radial menu opens for SteelSheet");
            int buildIdx = FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Build.Id);
            Assert.GreaterOrEqual(buildIdx, 0, "In-hand root exposes Build category");
            Assert.IsTrue(radial.TrySelectPetalForTesting(buildIdx));
            Assert.AreEqual(1, radial.NavigationDepth);

            int rodsIdx = FindNodeIndex(radial.CurrentNodes, "AssemblyCraftSteelRods");
            Assert.GreaterOrEqual(rodsIdx, 0, "Build exposes Steel rods conversion");
            Assert.IsTrue(radial.TrySelectPetalForTesting(rodsIdx));

            yield return WaitFor(() => sheets.StackCount == 4 && CountOwnedAndNearby(AssemblyNames.SteelRod) == 2,
                "1 steel sheet converts into 2 steel rods", 5f);

            // 2. Floor tiles conversion via in-hand radial (1 sheet -> 4 floor tiles).
            interactions.ShowInventoryItemInteractions(sheets);
            yield return null;
            Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Build.Id)));
            int tilesIdx = FindNodeIndex(radial.CurrentNodes, "AssemblyCraftFloorTiles");
            Assert.GreaterOrEqual(tilesIdx, 0, "Build exposes Floor tiles conversion");
            Assert.IsTrue(radial.TrySelectPetalForTesting(tilesIdx));

            yield return WaitFor(() => sheets.StackCount == 3 && CountOwnedAndNearby(AssemblyNames.FloorTileItem) == 4,
                "1 steel sheet converts into 4 floor tiles", 5f);

            // 3. Reverse conversion: 2 steel rods on floor + Welder -> 1 steel sheet (exact conservation).
            ClearLooseItemsNear(BuildCell, 2.5f);
            EmptyHands(Body);
            Item floorRods = ItemSystem.SpawnItemAtRest(Items.SteelRod, BuildCell + Vector3.up * 0.1f);
            floorRods.SetStackCount(2);
            yield return Hold(0.2f);

            HoldNew(Items.Welder);
            yield return Hold(0.2f);
            yield return RunObjectStep(floorRods.gameObject, "AssemblyWeldRodsToSteel");
            yield return WaitFor(() => CountOwnedAndNearby(AssemblyNames.SteelSheet) == 1,
                "2 steel rods weld back into 1 steel sheet", 5f);
            Assert.AreEqual(0, CountOwnedAndNearby(AssemblyNames.SteelRod), "Both rods were consumed");

            // 4. Reinforced glass: GlassSheet (stack 3) on floor + SteelRod (stack 2) in hand -> 1 GlassReinforcedSheet + remaining stacks intact.
            ClearLooseItemsNear(BuildCell, 2.5f);
            Item floorGlass = ItemSystem.SpawnItemAtRest(Items.GlassSheet, BuildCell + Vector3.up * 0.1f);
            floorGlass.SetStackCount(3);
            Hand rodHand = HoldNew(Items.SteelRod);
            rodHand.ItemInHand.SetStackCount(2);
            yield return Hold(0.2f);

            yield return RunObjectStep(floorGlass.gameObject, "AssemblyReinforceGlassWithRod");
            yield return WaitFor(() => CountOwnedAndNearby(AssemblyNames.GlassReinforcedSheet) == 1,
                "Glass sheet + steel rod produces reinforced glass sheet", 5f);
            Assert.AreEqual(2, floorGlass.StackCount, "Only 1 glass sheet consumed from stack of 3");
            Assert.AreEqual(1, rodHand.ItemInHand.StackCount, "Only 1 steel rod consumed from stack of 2");

            // 5. WoodPlank -> 4 FloorTileWood via in-hand radial.
            ClearLooseItemsNear(BuildCell, 2.5f);
            Hand plankHand = HoldNew(Items.WoodPlank);
            Item planks = plankHand.ItemInHand;
            planks.SetStackCount(2);
            yield return Hold(0.2f);

            interactions.ShowInventoryItemInteractions(planks);
            yield return null;
            int woodTilesIdx = FindNodeIndex(radial.CurrentNodes, "AssemblyCraftWoodFloorTiles");
            Assert.GreaterOrEqual(woodTilesIdx, 0, "Single wood craft flattens directly onto root wheel");
            Assert.IsTrue(radial.TrySelectPetalForTesting(woodTilesIdx));

            yield return WaitFor(() => planks.StackCount == 1 && CountOwnedAndNearby(AssemblyNames.FloorTileWood) == 4,
                "1 wood plank converts into 4 wooden floor tiles", 5f);
        }

        // Guards: nested radial UI renders finite geometry, visible category/back hub labels, and live 3D preview sprites across UI scales (0.75, 1.0, 1.5)
        [UnityTest]
        public IEnumerator NestedRadialMenu_RendersFiniteGeometryAndPreviewIconsAcrossScales()
        {
            ChangesRoom = false;
            yield return StandAt(StandCell, BuildCell);

            Hand hand = HoldNew(Items.SteelSheet);
            Item sheets = hand.ItemInHand;
            sheets.SetStackCount(10);
            yield return Hold(0.2f);

            PlacedTileObject floor = GetTurf(BuildCell);
            IInteractionSource source = InteractionDiscovery.GetActiveInteractionSource(Body);
            List<InteractionEntry> entries = InteractionDiscovery.GetViableInteractionsFromTarget(
                source, floor.gameObject, BuildCell + Vector3.up * 0.1f, IntentType.Help, out InteractionEvent floorEvent);
            List<IInteraction> radialInteractions = entries.Select(e => e.Interaction).ToList();

            UiShellSubSystem shell = SubSystems.Get<UiShellSubSystem>();
            PanelSettings panelSettings = shell.Document.panelSettings;
            PanelScaleMode originalScaleMode = panelSettings.scaleMode;
            float originalScale = panelSettings.scale;
            RadialInteractionSubSystem radial = SubSystems.Get<RadialInteractionSubSystem>();

            string captureDir = Environment.GetEnvironmentVariable("SS3D_CAPTURE_RADIAL_DIR");
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(captureDir))
            {
                captureDir = UnityEditor.EditorPrefs.GetString("SS3D_CAPTURE_RADIAL_DIR", string.Empty);
            }
#endif
            if (!string.IsNullOrEmpty(captureDir))
            {
                Directory.CreateDirectory(captureDir);
            }

            try
            {
                float[] scales = { 0.75f, 1.0f, 1.5f };
                foreach (float scale in scales)
                {
                    panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                    panelSettings.scale = scale;

                    radial.SetInteractions(radialInteractions, floorEvent, new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
                    radial.ShowInteractionsMenu();
                    yield return WaitFor(() =>
                    {
                        VisualElement menu = shell.Document.rootVisualElement.Q(className: "radial-interaction-menu");
                        return menu != null && menu.worldBound.width > 150f && menu.worldBound.height > 150f;
                    }, $"Radial menu opens with finite bounds at scale {scale}", 2f);
                    yield return Hold(0.25f);

                    AssertRadialGeometry(shell.Document.rootVisualElement, expectSubmenu: false, scale);
                    yield return MaybeCapture(captureDir, $"radial_scale{scale:0.00}_0_root.png");

                    // Level 1: Build (Steel girder, Furniture, Machine frame).
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Build.Id)));
                    yield return Hold(0.15f);
                    AssertRadialGeometry(shell.Document.rootVisualElement, expectSubmenu: true, scale);
                    Assert.IsNotNull(radial.CurrentNodes[0].Icon, "Steel girder petal renders an icon");
                    Assert.IsTrue(radial.CurrentNodes[0].IsPreviewIcon, "Steel girder uses rendered item preview icon");
                    yield return MaybeCapture(captureDir, $"radial_scale{scale:0.00}_1_build.png");

                    // Level 2: Furniture (Seating, Lockers).
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Furniture.Id)));
                    yield return Hold(0.15f);
                    AssertRadialGeometry(shell.Document.rootVisualElement, expectSubmenu: true, scale);
                    yield return MaybeCapture(captureDir, $"radial_scale{scale:0.00}_2_furniture.png");

                    // Level 3 -> 4: Seating -> Office chairs (3 variants with preview icons).
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Seating.Id)));
                    yield return Hold(0.1f);
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.OfficeChairs.Id)));
                    yield return Hold(0.15f);
                    AssertRadialGeometry(shell.Document.rootVisualElement, expectSubmenu: true, scale);
                    Assert.AreEqual(3, radial.CurrentNodes.Count);
                    foreach (RadialMenuNode chairNode in radial.CurrentNodes)
                    {
                        Assert.IsNotNull(chairNode.Icon, $"Office chair '{chairNode.Label}' renders a preview sprite");
                        Assert.IsTrue(chairNode.IsPreviewIcon, $"Office chair '{chairNode.Label}' uses preview icon styling");
                    }

                    yield return MaybeCapture(captureDir, $"radial_scale{scale:0.00}_3_chairs.png");

                    radial.Close();
                    yield return Hold(0.25f);
                }
            }
            finally
            {
                radial.Close();
                panelSettings.scaleMode = originalScaleMode;
                panelSettings.scale = originalScale;
            }
        }

        private static void AssertRadialGeometry(VisualElement root, bool expectSubmenu, float scale)
        {
            VisualElement menu = root.Q(className: "radial-interaction-menu");
            Assert.IsNotNull(menu, $"Radial menu element missing at scale {scale}");
            Rect menuBounds = menu.worldBound;
            Assert.Greater(menuBounds.width, 100f, $"Radial menu width invalid at scale {scale}");
            Assert.Greater(menuBounds.height, 100f, $"Radial menu height invalid at scale {scale}");

            VisualElement hub = root.Q(className: "radial-interaction-menu__hub");
            Assert.IsNotNull(hub);
            Label categoryLabel = root.Q<Label>(className: "radial-interaction-menu__hub-category");
            Label backLabel = root.Q<Label>(className: "radial-interaction-menu__hub-back");
            Assert.IsNotNull(categoryLabel);
            Assert.IsNotNull(backLabel);

            if (expectSubmenu)
            {
                Assert.AreEqual(DisplayStyle.Flex, categoryLabel.resolvedStyle.display, $"Category label visible in submenu at scale {scale}");
                Assert.AreEqual(DisplayStyle.Flex, backLabel.resolvedStyle.display, $"Back label visible in submenu at scale {scale}");
                Assert.Greater(categoryLabel.worldBound.width, 1f, $"Category label has non-zero width at scale {scale} (check -unity-text-generator: standard)");
                Assert.Greater(backLabel.worldBound.width, 1f, $"Back label has non-zero width at scale {scale}");
                Assert.Greater(categoryLabel.worldBound.height, 1f, $"Category label has non-zero height at scale {scale}");
            }
            else
            {
                Assert.AreEqual(DisplayStyle.None, categoryLabel.resolvedStyle.display, $"Category label hidden at root at scale {scale}");
                Assert.AreEqual(DisplayStyle.None, backLabel.resolvedStyle.display, $"Back label hidden at root at scale {scale}");
            }
        }

        private static IEnumerator MaybeCapture(string dir, string fileName)
        {
            if (string.IsNullOrEmpty(dir))
            {
                yield break;
            }

            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, fileName));
            yield return null;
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
            if (!Tiles.QueryService.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant occupant))
            {
                return false;
            }

            placed = occupant as PlacedTileObject;
            return placed != null;
        }

        private static int FindNodeIndex(IReadOnlyList<RadialMenuNode> nodes, string id)
        {
            if (nodes == null)
            {
                return -1;
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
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

        private int CountNearby(string assetName) =>
            LooseItemsNear(BuildCell, 2.5f)
                .Where(i => AssemblyToolCheck.ResolveAssetName(i) == assetName)
                .Sum(i => i.IsStackable ? i.StackCount : 1);

        private int CountOwnedAndNearby(string assetName) =>
            LooseItemsNear(BuildCell, 2.5f)
                .Concat(Body.GetComponent<Hands>().PlayerHands.Select(h => h.ItemInHand).Where(i => i != null))
                .Distinct()
                .Where(i => AssemblyToolCheck.ResolveAssetName(i) == assetName)
                .Sum(i => i.IsStackable ? i.StackCount : 1);

        private static void ClearLooseItemsNear(Vector3 center, float radius)
        {
            foreach (Item item in LooseItemsNear(center, radius))
            {
                item.Delete();
            }
        }
    }
}
