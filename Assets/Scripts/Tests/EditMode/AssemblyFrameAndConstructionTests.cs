using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Assembly;
using SS3D.Systems.Combat;
using SS3D.Systems.Construction;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Blind-lane EditMode tests for construction frame rules, facing, layer replacement,
    /// <see cref="FixedStackWeight"/>, examine text, and <see cref="AssemblyVisuals"/>.
    /// </summary>
    public sealed class AssemblyFrameAndConstructionTests
    {
        [Test]
        public void BuildMachineFrame_IsSecondaryToGirder_AndNeverReplacesExistingFurniture()
        {
            AssemblyStepRule girder = ConstructionRecipes.Get(ConstructionStep.PlaceGirder);
            AssemblyStepRule frame = ConstructionRecipes.Get(ConstructionStep.BuildMachineFrame);
            AssemblyStepRule weldApart = ConstructionRecipes.Get(ConstructionStep.WeldMachineFrame);

            Assert.IsNotNull(girder);
            Assert.IsNotNull(frame);
            Assert.IsNotNull(weldApart);

            Assert.Greater(girder.Priority, frame.Priority, "Construct girder must outrank Build machine frame so plain click stays girder");
            Assert.AreEqual(5, frame.Count);
            Assert.AreEqual(2.5f, frame.Seconds);
            Assert.AreEqual(TileLayer.FurnitureBase, frame.Layer);
            Assert.AreEqual(AssemblyFacing.TowardBuilder, frame.Facing);

            Assert.IsFalse(weldApart.RequiresIntact, "Welding a machine frame apart must not require Intact");
            Assert.IsTrue(weldApart.RequiresUnanchored, "Welding a machine frame apart requires it to be unbolted");
            Assert.IsTrue(weldApart.RequiresEmptyStorage, "Welding a machine frame apart requires an empty frame");
            Assert.AreEqual(AssemblyNodes.FrameEmpty, weldApart.FromNode);
            Assert.AreEqual(2f, weldApart.Seconds);
            Assert.AreEqual(5, weldApart.ReturnCount);
            Assert.AreEqual(ConstructionNames.SteelSheetItem, weldApart.ReturnAssetName);
            Assert.AreEqual(TileLayer.FurnitureBase, weldApart.Layer);
        }

        [Test]
        public void ReplacesExisting_AppliesToTurfLayerOnly()
        {
            List<GameObject> objects = new();
            try
            {
                TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(objects);
                Vector3 floored = new(1f, 0f, 0f);
                TileMapTestUtilities.PlacePlenum(context, floored);
                TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestFloor");
                Assert.IsTrue(context.Map.PlaceTileObject(floor, floored, Direction.North, true, false, false, out _));

                AssemblyStepRule girderRule = ConstructionRecipes.Get(ConstructionStep.PlaceGirder);
                AssemblyStepRule frameRule = ConstructionRecipes.Get(ConstructionStep.BuildMachineFrame);

                Assert.IsTrue(ConstructionCellRules.ReplacesExisting(context.Map, girderRule, floored),
                    "Girder on a floored cell replaces the floor tile");
                Assert.IsFalse(ConstructionCellRules.ReplacesExisting(context.Map, frameRule, floored),
                    "FurnitureBase placement on a floored cell must never set replaceExisting");
            }
            finally
            {
                foreach (GameObject go in objects)
                {
                    if (go != null)
                    {
                        Object.DestroyImmediate(go);
                    }
                }
            }
        }

        [Test]
        public void FacingTowards_FacesBuilderInAllFourCardinals_AndFallsBackToOppositeForward()
        {
            Vector3 cell = new(5f, 0f, 5f);

            Assert.AreEqual(Direction.North, ConstructionApply.FacingTowards(cell, cell + new Vector3(0f, 0f, 1f), Vector3.back));
            Assert.AreEqual(Direction.South, ConstructionApply.FacingTowards(cell, cell + new Vector3(0f, 0f, -1f), Vector3.forward));
            Assert.AreEqual(Direction.East, ConstructionApply.FacingTowards(cell, cell + new Vector3(1f, 0f, 0f), Vector3.left));
            Assert.AreEqual(Direction.West, ConstructionApply.FacingTowards(cell, cell + new Vector3(-1f, 0f, 0f), Vector3.right));

            // Standing on the same cell: face opposite the builder's forward vector.
            Assert.AreEqual(Direction.South, ConstructionApply.FacingTowards(cell, cell, Vector3.forward));
            Assert.AreEqual(Direction.West, ConstructionApply.FacingTowards(cell, cell, Vector3.right));
        }

        [Test]
        public void FixedStackWeight_KeepsCoilWeightConstantAcrossStackCounts()
        {
            GameObject go = new("CableCoilTest");
            try
            {
                Item item = go.AddComponent<Item>();
                item.Init("ElectricalCable", 0.3f, new List<Trait>());

                // Use reflection to set private stack count/max for EditMode verification without FishNet server start.
                var maxStackField = typeof(Item).GetField("_maxStackSize", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                maxStackField.SetValue(item, 30);
                item.SetStackCount(30);

                Assert.AreEqual(9.0f, ItemWeight.WithContents(item), 1e-3f, "Without FixedStackWeight, stack weight multiplies");

                go.AddComponent<FixedStackWeight>();
                Assert.AreEqual(0.3f, ItemWeight.WithContents(item), 1e-3f, "With FixedStackWeight, a 30-coil still weighs 0.3");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MakeshiftSpearProfile_MatchesDecision23()
        {
            MeleeWeaponProfile spear = MeleeWeaponProfile.MakeshiftSpear;
            Assert.AreEqual(MeleeWeaponProfile.KitchenKnife.BruteDamage, spear.BruteDamage);
            Assert.AreEqual(BruteType.Slash, spear.BruteType);
            Assert.AreEqual(0.15f, spear.WindupSeconds, 1e-4f);
            Assert.AreEqual(1f, spear.RecoverySeconds, 1e-4f);
        }

        [Test]
        public void CircuitBoardExamine_ListsRequiredParts()
        {
            GameObject go = new("BoardExamineTest");
            try
            {
                AssemblyCircuitBoard board = go.AddComponent<AssemblyCircuitBoard>();
                var field = typeof(AssemblyCircuitBoard).GetField("_boardAssetName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                field.SetValue(board, AssemblyNames.MicrowaveBoard);

                List<ExamineSection> sections = new();
                board.AppendSections(null, sections);

                Assert.AreEqual(1, sections.Count);
                StringAssert.Contains("1 micro laser", sections[0].Text);
                StringAssert.Contains("1 matter bin", sections[0].Text);
                StringAssert.Contains("1 capacitor", sections[0].Text);
                StringAssert.Contains("2 cable", sections[0].Text);
                StringAssert.Contains("2 glass sheets", sections[0].Text);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FrameExamineAndVisuals_ReportStagesAndToggleEntries()
        {
            GameObject go = new("FrameExamineTest");
            GameObject wiredVisual = new("Wires");
            wiredVisual.transform.SetParent(go.transform);
            wiredVisual.SetActive(false);
            GameObject boardVisual = new("CircuitBoard");
            boardVisual.transform.SetParent(go.transform);
            boardVisual.SetActive(false);

            try
            {
                go.AddComponent<PlacedTileObject>();
                FrameAssembly frame = go.AddComponent<FrameAssembly>();
                AssemblyVisuals visuals = go.AddComponent<AssemblyVisuals>();

                var entriesField = typeof(AssemblyVisuals).GetField("_entries", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                entriesField.SetValue(visuals, new[]
                {
                    new AssemblyVisuals.Entry
                    {
                        Kind = AssemblyVisuals.VisualMatchKind.Node,
                        Key = $"{AssemblyNodes.FrameWired}|{AssemblyNodes.FrameBoarded}",
                        Target = wiredVisual,
                    },
                    new AssemblyVisuals.Entry
                    {
                        Kind = AssemblyVisuals.VisualMatchKind.Node,
                        Key = AssemblyNodes.FrameBoarded,
                        Target = boardVisual,
                    },
                });
                var frameField = typeof(AssemblyVisuals).GetField("_frame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                frameField.SetValue(visuals, frame);

                // Empty frame examine & visuals.
                visuals.Refresh();
                Assert.IsFalse(wiredVisual.activeSelf);
                Assert.IsFalse(boardVisual.activeSelf);
                List<ExamineSection> sections = new();
                frame.AppendSections(null, sections);
                Assert.IsTrue(sections.Any(s => s.Text.Contains("5 cable")));

                // Transition to Wired turns Wires on and leaves CircuitBoard off.
                frame.SetNode(AssemblyNodes.FrameWired, string.Empty);
                visuals.Refresh();
                Assert.IsTrue(wiredVisual.activeSelf);
                Assert.IsFalse(boardVisual.activeSelf);

                sections.Clear();
                frame.AppendSections(null, sections);
                Assert.IsTrue(sections.Any(s => s.Text.Contains("circuit board")));

                // Transition to Boarded keeps Wires on, turns CircuitBoard on, and reports missing capacitor.
                frame.SetNode(AssemblyNodes.FrameBoarded, AssemblyNames.CellChargerBoard);
                visuals.Refresh();
                Assert.IsTrue(wiredVisual.activeSelf);
                Assert.IsTrue(boardVisual.activeSelf);

                sections.Clear();
                frame.AppendSections(null, sections);
                Assert.IsTrue(sections.Any(s => s.Text.Contains("1 capacitor")));

                // Reversing back to Empty hides both meshes.
                frame.SetNode(AssemblyNodes.FrameEmpty, string.Empty);
                visuals.Refresh();
                Assert.IsFalse(wiredVisual.activeSelf);
                Assert.IsFalse(boardVisual.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SpearSteps_MapToStandingInteractionAnimations()
        {
            Assert.AreEqual(SS3D.Systems.Entities.Humanoid.Body.InteractionAnimation.WallWork,
                SS3D.Systems.Entities.Humanoid.Body.InteractionAnimation.ChooseClip(AssemblyRecipes.GetByGenericName("AssemblyWireRod").Clip));
            Assert.AreEqual(SS3D.Systems.Entities.Humanoid.Body.InteractionAnimation.DoorReach,
                SS3D.Systems.Entities.Humanoid.Body.InteractionAnimation.ChooseClip(AssemblyRecipes.GetByGenericName("AssemblyAttachSpearHead").Clip));
        }

        [Test]
        public void TileAssemblyHost_EvaluatesWallLadderAndDeconstructionGatesThroughAssemblyEngine()
        {
            List<GameObject> objects = new();
            try
            {
                TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(objects);
                Vector3 cell = new(2f, 0f, 2f);
                TileMapTestUtilities.PlacePlenum(context, cell);

                TileObjectSo girderSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, AssemblyNames.Girder);
                girderSo.genericType = TileObjectGenericType.Wall;
                Assert.IsTrue(context.Map.PlaceTileObject(girderSo, cell, Direction.North, true, false, false, out GameObject girderGo));
                PlacedTileObject girder = girderGo.GetComponent<PlacedTileObject>();

                List<string> nodes = new();
                TileAssemblyHost.CollectNodes(girder, context.Map, null, nodes);
                CollectionAssert.Contains(nodes, AssemblyNodes.SteelGirder);

                TileAssemblyHost girderHost = new(AssemblyNodes.SteelGirder, girder, context.Map);
                AssemblyStepRule plate = AssemblyRecipes.GetByGenericName("ConstructionPlateGirder");
                AssemblyStepRule glaze = AssemblyRecipes.GetByGenericName("ConstructionGlazeGirder");
                AssemblyStepRule weld = AssemblyRecipes.GetByGenericName("ConstructionWeldSeams");

                Assert.IsTrue(AssemblyEngine.CanRun(girderHost, plate, new AssemblyInputInfo(AssemblyNames.SteelSheet, 2), out int spend));
                Assert.AreEqual(2, spend);
                Assert.IsFalse(AssemblyEngine.CanRun(girderHost, plate, new AssemblyInputInfo(AssemblyNames.SteelSheet, 1), out _));
                Assert.IsTrue(AssemblyEngine.CanRun(girderHost, glaze, new AssemblyInputInfo(AssemblyNames.GlassSheet, 2), out _));
                Assert.IsFalse(AssemblyEngine.CanRun(girderHost, weld, new AssemblyInputInfo(string.Empty, 1, AssemblyToolKind.Welder), out _));

                // Dual-grid wall presents its classic node and enforces intact + reinforced gates through AssemblyEngine.
                TileObjectSo wallSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "DualGridSteelWall");
                wallSo.genericType = TileObjectGenericType.Wall;
                Assert.IsTrue(context.Map.PlaceTileObject(wallSo, cell, Direction.North, true, false, false, out GameObject wallGo));
                PlacedTileObject wall = wallGo.GetComponent<PlacedTileObject>();

                TileAssemblyHost.CollectNodes(wall, context.Map, null, nodes);
                CollectionAssert.Contains(nodes, AssemblyNodes.SteelWall);

                // A door button goes on a finished wall, but only from the menu.
                TileAssemblyHost.CollectNodes(wall, null, null, nodes);
                CollectionAssert.Contains(nodes, AssemblyNodes.WallFace);
                Assert.IsNull(ConstructionInteractions.BuildStepOn(ConstructionInput.SteelSheet, wall), "Steel shows no ghost on it");

                TileAssemblyHost wallHost = new(AssemblyNodes.SteelWall, wall, context.Map);
                AssemblyStepRule cut = AssemblyRecipes.GetByGenericName("ConstructionCutSeams");
                AssemblyInputInfo welder = new(string.Empty, 1, AssemblyToolKind.Welder);
                Assert.IsTrue(AssemblyEngine.CanRun(wallHost, cut, welder, out _));

                wall.ServerSetIntegrity(40f, StructuralIntegrityStage.Damaged);
                Assert.IsFalse(AssemblyEngine.CanRun(wallHost, cut, welder, out _), "Damaged wall refuses cut seams");
                TileAssemblyHost.CollectNodes(wall, context.Map, null, nodes);
                CollectionAssert.Contains(nodes, AssemblyNodes.DamagedStructure);
                Assert.IsTrue(AssemblyEngine.CanRun(new TileAssemblyHost(AssemblyNodes.DamagedStructure, wall, context.Map),
                    AssemblyRecipes.GetByGenericName("ConstructionRepairStructure"), welder, out _));

                wall.ServerSetIntegrity(100f, StructuralIntegrityStage.Intact);
                wallSo.reinforced = true;
                Assert.IsFalse(AssemblyEngine.CanRun(wallHost, cut, welder, out _), "Reinforced wall refuses cut seams");
            }
            finally
            {
                foreach (GameObject go in objects)
                {
                    if (go != null)
                    {
                        Object.DestroyImmediate(go);
                    }
                }
            }
        }

        [Test]
        public void NestedRadialTree_ClearFloorWithSteel_StartsWithBuildThenOrderedCategoriesAndSubcategories()
        {
            List<AssemblyStepRule> clearSteps = new();
            AssemblyRecipes.StepsFrom(AssemblyNodes.ClearFloor, clearSteps);

            List<SS3D.Interactions.Interfaces.IInteraction> viable = new();
            foreach (AssemblyStepRule step in clearSteps)
            {
                if (step.Requirement == AssemblyRequirementKind.Item
                    && step.ItemAssetName == AssemblyNames.SteelSheet)
                {
                    viable.Add(AssemblyStepInteraction.Create(null, step));
                }
            }

            SS3D.Systems.Interactions.UI.RadialMenuNode root =
                SS3D.Systems.Interactions.UI.RadialMenuTreeBuilder.Build(viable, null);

            // First level is just Build with the Construct icon.
            Assert.AreEqual(1, root.Children.Count);
            SS3D.Systems.Interactions.UI.RadialMenuNode build = root.Children[0];
            Assert.IsTrue(build.IsCategory);
            Assert.AreEqual(AssemblyRadialCategories.Build.Id, build.Id);
            Assert.AreEqual("Build", build.Label);

            // Second level: flattened Steel girder (Structures, Order 10), Furniture (Order 20), Machines (Order 30).
            Assert.AreEqual(3, build.Children.Count);
            Assert.IsFalse(build.Children[0].IsCategory);
            Assert.AreEqual("Steel girder", build.Children[0].Label);

            SS3D.Systems.Interactions.UI.RadialMenuNode furniture = build.Children[1];
            Assert.IsTrue(furniture.IsCategory);
            Assert.AreEqual(AssemblyRadialCategories.Furniture.Id, furniture.Id);
            Assert.AreEqual("Furniture", furniture.Label);

            Assert.AreEqual(AssemblyRadialCategories.Machines.Id, build.Children[2].Id);
            CollectionAssert.AreEqual(new[] { "Machine frame", "Conveyor belt", "Conveyor lever" }, build.Children[2].Children.Select(c => c.Label));

            // Furniture level contains Seating and Lockers subcategories.
            SS3D.Systems.Interactions.UI.RadialMenuNode seating = furniture.Children.FirstOrDefault(c => c.Id == AssemblyRadialCategories.Seating.Id);
            Assert.IsNotNull(seating);
            Assert.IsTrue(seating.IsCategory);

            SS3D.Systems.Interactions.UI.RadialMenuNode chairs = seating.Children.FirstOrDefault(c => c.Id == AssemblyRadialCategories.OfficeChairs.Id);
            Assert.IsNotNull(chairs);
            Assert.IsTrue(chairs.IsCategory);
            Assert.AreEqual(3, chairs.Children.Count);
            Assert.IsTrue(chairs.Children.All(c => !c.IsCategory));
            Assert.IsTrue(chairs.Children.All(c => c.Interaction is AssemblyStepInteraction step && !string.IsNullOrEmpty(step.Step.ResultAssetName)));

            SS3D.Systems.Interactions.UI.RadialMenuNode lockers = furniture.Children.FirstOrDefault(c => c.Id == AssemblyRadialCategories.Lockers.Id);
            Assert.IsNotNull(lockers);
            Assert.IsTrue(lockers.IsCategory);
            Assert.IsNotNull(lockers.Children.FirstOrDefault(c => c.Id == AssemblyRadialCategories.Wardrobes.Id));
            Assert.IsNotNull(lockers.Children.FirstOrDefault(c => c.Id == AssemblyRadialCategories.UtilityLockers.Id));
        }

        [Test]
        public void FurnitureAssemblyExamine_ReportsBuildAndDismantleHints()
        {
            GameObject go = new("FurnitureExamineTest");
            try
            {
                go.AddComponent<PlacedTileObject>();
                FurnitureAssembly furniture = go.AddComponent<FurnitureAssembly>();
                var nodeField = typeof(FurnitureAssembly).GetField("_nodeOverride",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                nodeField.SetValue(furniture, AssemblyNodes.TableFrameSteel);
                List<ExamineSection> sections = new();
                furniture.AppendSections(null, sections);
                Assert.IsTrue(sections.Any(s => s.Text.Contains("steel") && s.Text.Contains("glass")));

                sections.Clear();
                nodeField.SetValue(furniture, AssemblyNodes.TableFrameWood);
                furniture.AppendSections(null, sections);
                Assert.IsTrue(sections.Any(s => s.Text.Contains("wood plank")));

                sections.Clear();
                nodeField.SetValue(furniture, AssemblyNodes.Locker);
                furniture.AppendSections(null, sections);
                Assert.IsTrue(sections.Any(s => s.Text.Contains("welder")));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FurnitureAndCraftingSteps_MapToStandingInteractionAnimations()
        {
            string[] wallWorkSteps =
            {
                "AssemblyBuildSteelTableFrame",
                "AssemblyTableAddSteelTop",
                "AssemblyTableRemoveSteelTop",
                "AssemblyDismantleGlassTable",
                "AssemblyBuildWoodTableFrame",
                "AssemblyBuildOfficeChair",
                "AssemblyBuildLocker",
                "AssemblyDismantleLocker",
                "AssemblyBuildDinnerBooth",
                "AssemblyCraftSteelRods",
                "AssemblyWeldRodsToSteel",
                "AssemblyChopWoodLog",
            };

            foreach (string stepName in wallWorkSteps)
            {
                Assert.AreEqual(SS3D.Systems.Entities.Humanoid.Body.InteractionAnimation.WallWork,
                    SS3D.Systems.Entities.Humanoid.Body.InteractionAnimation.ChooseClip(AssemblyRecipes.GetByGenericName(stepName).Clip),
                    stepName);
            }
        }
    }
}
