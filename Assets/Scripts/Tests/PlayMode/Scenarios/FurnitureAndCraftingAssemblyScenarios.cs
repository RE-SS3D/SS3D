using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Engineering;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    /// <summary>
    /// Consolidated end-to-end PlayMode scenarios for nested radial menus, freestanding furniture
    /// assembly/deconstruction, stack-limit crafting delivery, and machine frame running-teardown guards.
    /// Kept to two scenarios so the PlayMode budget stays lean while pure graph/variant rules live in EditMode.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Assembly)]
    public sealed class FurnitureAndCraftingAssemblyScenarios : ScenarioFixture
    {
        private static readonly Vector3 BuildCell = new(0f, 0f, -2f);
        private static readonly Vector3 StandCell = new(0f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();
        private static ItemSubSystem ItemSystem => SubSystems.Get<ItemSubSystem>();

        // Guards: live 5-level nested radial UI layout across scales (0.75/1.0/1.5), in-hand stack crafting + 49-of-50 DeliverStack overflow,
        //         2-SteelRod table build/clutter/swap/dismantle, TablePoker with FloorTileCarpet, and Wardrobe locker empty-start/guards/dismantle
        // Not cheaper because: requires live UiShellSubSystem panel layout, FishNet tile replacement, SceneRegistry surface clutter bounds, and ItemSubSystem stack spawning.
        [UnityTest]
        public IEnumerator NestedRadial_FurnitureAndStackCrafting_EndToEnd()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            Hand hand = HoldNew(Items.SteelSheet);
            Item sheets = hand.ItemInHand;
            sheets.SetStackCount(10);
            yield return Hold(0.2f);

            PlacedTileObject floor = GetTurf(BuildCell);
            Assert.IsNotNull(floor, "BuildCell has a floor tile");

            // 1. Live nested radial UI: verify finite bounds across UI scales, 5-level drill-down, hub Back, and no accidental execution on category clicks.
            IInteractionSource source = InteractionDiscovery.GetActiveInteractionSource(Body);
            List<InteractionEntry> entries = InteractionDiscovery.GetViableInteractionsFromTarget(
                source, floor.gameObject, BuildCell + Vector3.up * 0.1f, IntentType.Help, out InteractionEvent floorEvent);
            List<IInteraction> radialInteractions = entries.Select(e => e.Interaction).ToList();
            Assert.IsTrue(radialInteractions.Count > 1, "Clear floor with steel sheets offers multiple interactions");

            UiShellSubSystem shell = SubSystems.Get<UiShellSubSystem>();
            PanelSettings panelSettings = shell.Document.panelSettings;
            PanelScaleMode originalScaleMode = panelSettings.scaleMode;
            float originalScale = panelSettings.scale;
            RadialInteractionSubSystem radial = SubSystems.Get<RadialInteractionSubSystem>();
            bool expectRenderedPreviews = !UnityEngine.Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

            IInteraction picked = null;
            void CapturePick(IInteraction interaction) => picked = interaction;
            radial.OnInteractionSelected += CapturePick;
            try
            {
                float[] scales = { 0.75f, 1.0f, 1.5f };
                foreach (float scale in scales)
                {
                    picked = null;
                    panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                    panelSettings.scale = scale;

                    radial.SetInteractions(radialInteractions, floorEvent, new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
                    radial.ShowInteractionsMenu();
                    yield return WaitFor(() =>
                    {
                        VisualElement menu = shell.Document.rootVisualElement.Q(className: "radial-interaction-menu");
                        return menu != null && menu.worldBound.width > 150f && menu.worldBound.height > 150f;
                    }, $"Radial menu opens with finite bounds at scale {scale}", 2f);
                    yield return null;

                    Assert.AreEqual(0, radial.NavigationDepth);
                    AssertRadialGeometry(shell.Document.rootVisualElement, expectSubmenu: false, scale);

                    // Level 1: Build (no materials spent, no interaction fired).
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Build.Id)));
                    Assert.IsNull(picked, "Clicking Build category must not execute an interaction");
                    Assert.AreEqual(1, radial.NavigationDepth);
                    Assert.AreEqual("Build", radial.CurrentCategoryLabel);
                    Assert.AreEqual(10, sheets.StackCount, "Navigating categories spends no materials");
                    Assert.IsNotNull(radial.CurrentNodes[0].Icon, "Steel girder petal renders an icon");
                    if (expectRenderedPreviews)
                    {
                        Assert.IsTrue(radial.CurrentNodes[0].IsPreviewIcon, "Steel girder uses rendered item preview icon");
                    }

                    yield return null;
                    AssertRadialGeometry(shell.Document.rootVisualElement, expectSubmenu: true, scale);

                    // Level 2 -> 3 -> 4: Furniture -> Seating -> Office chairs (3 variants), then Hub Back x2 -> Lockers -> Wardrobes -> Classic (level 5).
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Furniture.Id)));
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Seating.Id)));
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.OfficeChairs.Id)));
                    Assert.AreEqual(4, radial.NavigationDepth);
                    Assert.AreEqual(3, radial.CurrentNodes.Count, "Office chairs shows all 3 color variants");
                    foreach (RadialMenuNode chairNode in radial.CurrentNodes)
                    {
                        Assert.IsNotNull(chairNode.Icon, $"Office chair '{chairNode.Label}' renders an icon");
                        if (expectRenderedPreviews)
                        {
                            Assert.IsTrue(chairNode.IsPreviewIcon, $"Office chair '{chairNode.Label}' uses preview icon styling");
                        }
                    }

                    Assert.IsTrue(radial.TryClickHubForTesting());
                    Assert.AreEqual(3, radial.NavigationDepth);
                    Assert.IsTrue(radial.TryClickHubForTesting());
                    Assert.AreEqual(2, radial.NavigationDepth);
                    Assert.AreEqual("Furniture", radial.CurrentCategoryLabel);

                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Lockers.Id)));
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Wardrobes.Id)));
                    Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.WardrobesClassic.Id)));
                    Assert.AreEqual(5, radial.NavigationDepth, "Supports arbitrary 5-level submenu depth");

                    int redWardrobeIndex = FindNodeIndex(radial.CurrentNodes, "AssemblyBuildLockerWardrobeRed");
                    Assert.GreaterOrEqual(redWardrobeIndex, 0);
                    Assert.IsTrue(radial.TrySelectPetalForTesting(redWardrobeIndex));
                    Assert.IsNotNull(picked);
                    Assert.AreEqual("AssemblyBuildLockerWardrobeRed", picked.Id.Name);

                    radial.Close();
                    yield return Hold(0.2f);
                }
            }
            finally
            {
                radial.OnInteractionSelected -= CapturePick;
                radial.Close();
                panelSettings.scaleMode = originalScaleMode;
                panelSettings.scale = originalScale;
            }

            // 2. In-hand nested radial stack conversion + DeliverStack 49-of-50 overflow split:
            //    49 SteelRod in off-hand + 1 SteelSheet -> 2 SteelRod tops off-hand up to 50 and spawns a new stack of 1.
            Hands hands = Body.GetComponent<Hands>();
            Hand offHand = hands.PlayerHands.First(h => h != hand);
            Item existingRods = ItemSystem.SpawnItemInContainer(Items.SteelRod, offHand.Container);
            Assert.IsNotNull(existingRods);
            existingRods.SetStackCount(49);
            yield return Hold(0.15f);

            InteractionController interactions = Body.GetComponent<InteractionController>();
            interactions.ShowInventoryItemInteractions(sheets);
            yield return null;
            Assert.IsTrue(radial.IsOpen, "In-hand radial opens for SteelSheet");
            Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, AssemblyRadialCategories.Build.Id)));
            Assert.IsTrue(radial.TrySelectPetalForTesting(FindNodeIndex(radial.CurrentNodes, "AssemblyCraftSteelRods")));

            yield return WaitFor(() => sheets.StackCount == 9 && existingRods.StackCount == 50 && CountOwnedAndNearby(AssemblyNames.SteelRod) == 51,
                "1 steel sheet converts into 2 rods, topping up 49->50 and spawning 1 overflow rod", 5f);
            ClearLooseItemsNear(BuildCell, 2.5f);

            // 3. Steel table chain from 2 SteelRod: build frame -> add steel top -> clutter refuses removal/dismantle -> screwdriver removes top -> wrench dismantles frame.
            Hand rodHand = HoldNew(Items.SteelRod);
            rodHand.ItemInHand.SetStackCount(4);
            yield return Hold(0.15f);
            yield return RunObjectStep(floor.gameObject, "AssemblyBuildSteelTableFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameSteel,
                "Steel table frame built from 2 steel rods", 5f);
            Assert.AreEqual(2, rodHand.ItemInHand.StackCount);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            Direction builtDirection = frameTile.Direction;
            Assert.AreEqual(Direction.North, builtDirection, "Table frame faces builder");

            Hand steelTopHand = HoldNew(Items.SteelSheet);
            steelTopHand.ItemInHand.SetStackCount(3);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyTableAddSteelTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableSteel,
                "Steel tabletop installed", 5f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject steelTable));
            Assert.AreEqual(builtDirection, steelTable.Direction, "Steel table preserves orientation");

            Item clutter = ItemSystem.SpawnItemAtRest(Items.Capacitor, steelTable.transform.position + Vector3.up * 0.9f);
            yield return Hold(0.2f);
            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.15f);
            Assert.IsNotNull(TryRunObjectStep(steelTable.gameObject, "AssemblyTableRemoveSteelTop"),
                "Cluttered table refuses tabletop removal");
            clutter.Delete();
            yield return Hold(0.15f);

            yield return RunObjectStep(steelTable.gameObject, "AssemblyTableRemoveSteelTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TableFrameSteel,
                "Screwdriver removes steel tabletop back to frame", 5f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameAgain));
            Assert.AreEqual(builtDirection, frameAgain.Direction, "Orientation preserved after tabletop removal");
            ClearLooseItemsNear(BuildCell, 2.5f);
            EmptyHands(Body);

            HoldNew(Items.Wrench);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameAgain.gameObject, "AssemblyDismantleSteelTableFrame");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "Wrench dismantles steel table frame", 5f);
            yield return Hold(0.15f);
            Assert.AreEqual(2, CountOwnedAndNearby(AssemblyNames.SteelRod), "Dismantling steel table frame returns 2 steel rods");
            ClearLooseItemsNear(BuildCell, 2.5f);

            // 4. TablePoker from TableFrameWood + FloorTileCarpet (verifies FloorTileCarpet prefab & TablePoker FurnitureAssembly).
            TileObjectSo woodFrameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.TableFrameWood);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(woodFrameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.15f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject woodFrame));
            Hand carpetHand = HoldNew(Items.FloorTileCarpet);
            carpetHand.ItemInHand.SetStackCount(2);
            yield return Hold(0.15f);
            yield return RunObjectStep(woodFrame.gameObject, "AssemblyTableAddPokerTop");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.TablePoker,
                "Poker table finished from wood frame + red carpet tile", 5f);
            Assert.AreEqual(1, carpetHand.ItemInHand.StackCount);
            Assert.IsTrue(Tiles.Construction.TryClearTile(BuildCell, TileLayer.FurnitureBase, Direction.North).Success);
            yield return Hold(0.15f);

            // 5. Cosmetic wardrobe variant (LockerWardrobeRed): starts empty, guards closed/non-empty dismantle, welds apart for 2 steel.
            Hand lockerSteel = HoldNew(Items.SteelSheet);
            lockerSteel.ItemInHand.SetStackCount(4);
            yield return Hold(0.15f);
            yield return RunObjectStep(floor.gameObject, "AssemblyBuildLockerWardrobeRed");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == "LockerWardrobeRed",
                "Red wardrobe locker built", 5f);
            Assert.AreEqual(2, lockerSteel.ItemInHand.StackCount);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject lockerTile));
            Locker locker = lockerTile.GetComponent<Locker>();
            AttachedContainer lockerStorage = lockerTile.GetComponentInChildren<AttachedContainer>(true);
            Assert.IsTrue(lockerStorage.Empty, "Newly constructed locker starts empty");

            locker.ServerSetOpen(false);
            EmptyHands(Body);
            HoldNew(Items.Welder);
            yield return Hold(0.15f);
            Assert.IsNotNull(TryRunObjectStep(lockerTile.gameObject, "AssemblyDismantleLockerWardrobeRed"),
                "Closed locker refuses welder dismantle");

            locker.ServerSetOpen(true);
            Item storedItem = ItemSystem.SpawnItemInContainer(Items.Capacitor, lockerStorage);
            yield return Hold(0.15f);
            Assert.IsNotNull(TryRunObjectStep(lockerTile.gameObject, "AssemblyDismantleLockerWardrobeRed"),
                "Non-empty locker refuses welder dismantle");
            Assert.IsFalse(lockerStorage.Empty, "Refused locker dismantle preserves stored items");

            storedItem.Delete();
            yield return Hold(0.15f);
            yield return RunObjectStep(lockerTile.gameObject, "AssemblyDismantleLockerWardrobeRed");
            yield return WaitFor(() => !TryGetFurniture(BuildCell, out _), "Open empty wardrobe dismantles with welder", 6f);
            yield return Hold(0.15f);
            Assert.AreEqual(2, CountOwnedAndNearby(AssemblyNames.SteelSheet), "Wardrobe locker returns 2 steel sheets");
        }

        // Guards: PacManGenerator assembled from AssemblyFrame refuses teardown while running, then tears down cleanly when stopped
        // Not cheaper because: requires live FishNet FrameAssembly/MachineTeardown prefab replacement, MaintenancePanel, and GenericToggleInteractionTarget state.
        [UnityTest]
        public IEnumerator PacManGenerator_AssembledFromFrame_RefusesTeardownWhileRunning_ThenTearsDown()
        {
            ChangesRoom = true;
            yield return StandAt(StandCell, BuildCell);

            TileObjectSo frameSo = (TileObjectSo)Tiles.GetAsset(AssemblyNames.AssemblyFrame);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(frameSo, BuildCell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.15f);
            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject frameTile));
            FrameAssembly frame = frameTile.GetComponent<FrameAssembly>();

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyWireFrame");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameWired, "frame wired", 5f);

            HoldNew(Items.CircuitBoardPacManGenerator);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInstallBoard");
            yield return WaitFor(() => frame.Node == AssemblyNodes.FrameBoarded, "PacMan board installed", 4f);

            HoldNew(Items.ElectricalCable);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => frame.GetStoredCount(AssemblyNames.ElectricalCable) == 10, "5 cable parts inserted", 4f);

            Hand steelHand = HoldNew(Items.SteelSheet);
            steelHand.ItemInHand.SetStackCount(5);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyInsertPart");
            yield return WaitFor(() => AssemblyRecipes.HasAllParts(frame), "5 steel parts inserted", 4f);

            HoldNew(Items.Wrench);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "WrenchInteraction");
            yield return WaitFor(() => frame.Anchored, "frame bolted", 5f);

            HoldNew(Items.ScrewdriverBlue);
            yield return Hold(0.15f);
            yield return RunObjectStep(frameTile.gameObject, "AssemblyFinishFrame");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject m) && m.NameString == AssemblyNames.PacManGenerator,
                "PacManGenerator finished", 5f);

            Assert.IsTrue(TryGetFurniture(BuildCell, out PlacedTileObject genTile));
            yield return RunObjectStep(genTile.gameObject, "ScrewPanelInteraction");
            yield return WaitFor(() => genTile.GetComponent<MaintenancePanel>().IsOpen, "maintenance panel opened", 3f);

            GenericToggleInteractionTarget toggle = genTile.GetComponent<GenericToggleInteractionTarget>();
            Assert.IsNotNull(toggle);
            FuelPowerGenerator generator = genTile.GetComponent<FuelPowerGenerator>();
            Assert.AreEqual(0, generator.Sheets, "one built from a frame starts without fuel");
            Assert.IsFalse(generator.MayTurnOn, "so it can't start");
            Hand fuelHand = HoldNew(Items.PlasmaSheet);
            Assert.AreEqual(10, generator.ServerLoadFuel(fuelHand.ItemInHand));
            Assert.IsTrue(generator.ServerSetRunning(true));

            yield return Hold(0.15f);
            Assert.IsTrue(toggle.GetState(), "PacManGenerator is running");

            HoldNew(Items.Crowbar);
            yield return Hold(0.15f);
            Assert.IsNotNull(TryRunObjectStep(genTile.gameObject, "AssemblyTeardownMachine"),
                "Running PacManGenerator must refuse crowbar teardown");

            toggle.Toggle();
            yield return Hold(0.15f);
            Assert.IsFalse(toggle.GetState(), "PacManGenerator is stopped");

            yield return RunObjectStep(genTile.gameObject, "AssemblyTeardownMachine");
            yield return WaitFor(() => TryGetFurniture(BuildCell, out PlacedTileObject f) && f.NameString == AssemblyNames.AssemblyFrame,
                "Stopped PacManGenerator tears down to AssemblyFrame", 5f);
            yield return Hold(0.25f);

            Assert.AreEqual(1, CountNearby(AssemblyNames.PacManGeneratorBoard), "Board returned on teardown");
            Assert.AreEqual(5, CountNearby(AssemblyNames.SteelSheet), "5 steel sheets returned on teardown");
            Assert.AreEqual(5, CountNearby(AssemblyNames.ElectricalCable), "5 cable parts returned on teardown");
            Assert.AreEqual(9, CountNearby("PlasmaSheet"), "the fuel comes out too, less the sheet it was burning");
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
            LightIfWelder(item);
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
