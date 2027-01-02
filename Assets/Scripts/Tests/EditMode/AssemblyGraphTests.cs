using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Blind-lane EditMode tests for <see cref="AssemblyRecipes"/> and <see cref="AssemblyEngine"/>
    /// running against a fake <see cref="IAssemblyHost"/> and fake <see cref="IAssemblyInput"/>.
    /// </summary>
    public sealed class AssemblyGraphTests
    {
        private sealed class FakeInput : IAssemblyInput
        {
            public string AssetName;
            public int Count;
            public AssemblyToolKind Tool;

            public FakeInput(string assetName, int count = 1, AssemblyToolKind tool = AssemblyToolKind.None)
            {
                AssetName = assetName;
                Count = count;
                Tool = tool;
            }

            public AssemblyInputInfo Info => new(AssetName, Count, Tool);

            public Item HeldItem => null;

            public bool CanSpend(int count) => count > 0 && Count >= count;

            public bool TrySpend(int count)
            {
                if (!CanSpend(count))
                {
                    return false;
                }

                Count -= count;
                return true;
            }
        }

        private sealed class FakeHost : ITileAssemblyHost
        {
            public readonly Dictionary<string, int> Stored = new(StringComparer.Ordinal);
            public readonly List<(string Asset, int Count)> Released = new();
            public readonly List<(string Asset, int Count)> Crafted = new();
            public readonly List<(string Asset, int Count)> TileReturned = new();

            public string Node { get; set; } = AssemblyNodes.FrameEmpty;
            public string BoardAssetName { get; set; } = string.Empty;
            public bool Anchored { get; set; }
            public bool PanelOpen { get; set; }
            public bool IsOpen { get; set; } = true;
            public bool IsLocked { get; set; }
            public bool IsSurfaceClear { get; set; } = true;
            public bool IsStorageEmpty { get; set; } = true;
            public bool IsRunning { get; set; }
            public string Became { get; private set; }
            public int HostStackCount { get; set; } = 1;
            public Vector3 Position => Vector3.zero;
            public Item HostItem => null;

            public bool AllowStore { get; set; } = true;
            public bool AllowReplace { get; set; } = true;
            public bool FailActualReplace { get; set; }
            public bool AllowTileStep { get; set; } = true;

            public string ReplacedWith { get; private set; }
            public AssemblyBoardRecipe TornDownBoard { get; private set; }
            public string LastPlacedTile { get; private set; }
            public bool TileRemoved { get; private set; }

            public bool IsInHandsOf(IInteractionSource source) => false;

            public bool TryDryRunCraftStack(string resultAssetName, int resultCount, int hostConsumeCount) =>
                AllowReplace && !string.IsNullOrEmpty(resultAssetName) && resultCount > 0 && hostConsumeCount > 0 && HostStackCount >= hostConsumeCount;

            public bool TryCraftStack(string resultAssetName, int resultCount, int hostConsumeCount, Hand actorHand)
            {
                if (!TryDryRunCraftStack(resultAssetName, resultCount, hostConsumeCount) || FailActualReplace)
                {
                    return false;
                }

                HostStackCount -= hostConsumeCount;
                Crafted.Add((resultAssetName, resultCount));
                return true;
            }

            public bool CanApplyTileStep(AssemblyStepRule step, AssemblyInputInfo input) => AllowTileStep;

            public bool TryPlaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand)
            {
                if (!AllowTileStep || FailActualReplace)
                {
                    return false;
                }

                LastPlacedTile = step.ResultAssetName;
                Node = step.ResultAssetName;
                return true;
            }

            public bool TryReplaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand)
            {
                if (!AllowTileStep || FailActualReplace)
                {
                    return false;
                }

                ReplacedWith = step.ResultAssetName;
                Node = step.ResultAssetName;
                if (!string.IsNullOrEmpty(step.ReturnAssetName) && step.ReturnCount > 0)
                {
                    TileReturned.Add((step.ReturnAssetName, step.ReturnCount));
                }

                if (!string.IsNullOrEmpty(step.SecondaryReturnAssetName) && step.SecondaryReturnCount > 0)
                {
                    TileReturned.Add((step.SecondaryReturnAssetName, step.SecondaryReturnCount));
                }

                return true;
            }

            public bool TryRemoveTile(AssemblyStepRule step, Hand actorHand)
            {
                if (!AllowTileStep || FailActualReplace)
                {
                    return false;
                }

                TileRemoved = true;
                if (!string.IsNullOrEmpty(step.ReturnAssetName) && step.ReturnCount > 0)
                {
                    TileReturned.Add((step.ReturnAssetName, step.ReturnCount));
                }

                if (!string.IsNullOrEmpty(step.SecondaryReturnAssetName) && step.SecondaryReturnCount > 0)
                {
                    TileReturned.Add((step.SecondaryReturnAssetName, step.SecondaryReturnCount));
                }

                return true;
            }

            public bool TryRepairTile(AssemblyStepRule step) => AllowTileStep && !FailActualReplace;

            public bool TryClearWreckage(AssemblyStepRule step, Hand actorHand) => AllowTileStep && !FailActualReplace;

            public int GetStoredCount(string assetName) =>
                !string.IsNullOrEmpty(assetName) && Stored.TryGetValue(assetName, out int count) ? count : 0;

            public bool CanStore(string assetName, int count) => AllowStore && count > 0;

            public bool TryStore(string assetName, int count, IAssemblyInput input)
            {
                if (!CanStore(assetName, count) || !input.TrySpend(count))
                {
                    return false;
                }

                // As the frame does: a machine part of any grade counts toward its family's slot.
                string slot = StockPartCatalog.SlotKey(assetName);
                Stored[slot] = GetStoredCount(slot) + count;
                return true;
            }

            public void Release(string assetName, int count, Vector3? toward)
            {
                int have = GetStoredCount(assetName);
                int take = Math.Min(have, count);
                if (take <= 0)
                {
                    return;
                }

                int left = have - take;
                if (left > 0)
                {
                    Stored[assetName] = left;
                }
                else
                {
                    Stored.Remove(assetName);
                }

                Released.Add((assetName, take));
            }

            public void SetNode(string node, string boardAssetName)
            {
                Node = node;
                BoardAssetName = boardAssetName ?? string.Empty;
            }

            public bool TryDryRunReplace(string resultAssetName) => AllowReplace;

            public bool TryReplace(string resultAssetName)
            {
                if (!AllowReplace || FailActualReplace)
                {
                    return false;
                }

                ReplacedWith = resultAssetName;
                return true;
            }

            public bool TryDryRunBecome(string thing) => AllowReplace;

            public bool TryBecome(string thing, Hand actorHand)
            {
                if (!AllowReplace || FailActualReplace)
                {
                    return false;
                }

                Became = thing;
                return true;
            }

            public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward)
            {
                if (!AllowReplace || FailActualReplace)
                {
                    return false;
                }

                TornDownBoard = board;
                Node = AssemblyNodes.FrameWired;
                BoardAssetName = string.Empty;
                return true;
            }
        }

        private static AssemblyStepRule StepNamed(string genericName) =>
            AssemblyRecipes.Steps.Single(s => s.GenericName == genericName);

        [Test]
        public void ACleanbotIsBuilt_OnceFromAnEmptyBucketWithASensorAndAnArmToHand()
        {
            AssemblyStepRule build = StepNamed("AssemblyBuildCleanbot");
            CollectionAssert.AreEquivalent(
                new[] { AssemblyNames.ProximitySensor, AssemblyNames.RobotArm },
                build.NearbyItems.Select(part => part.AssetName));
            Assert.IsTrue(build.MenuOnly, "a plain click on the bucket must not start a build");
            Assert.AreEqual(AssemblyRequirementKind.Nearby, build.Requirement);

            FakeHost bucket = new() { Node = AssemblyNodes.Bucket, IsStorageEmpty = false };
            FakeInput parts = new(string.Empty);
            Assert.IsFalse(AssemblyEngine.TryExecute(bucket, build, parts), "a filled bucket");
            Assert.AreEqual(1, parts.Count);

            bucket.IsStorageEmpty = true;
            FakeInput missing = new(string.Empty, 0);
            Assert.IsFalse(AssemblyEngine.TryExecute(bucket, build, missing), "a part is out of reach");
            Assert.IsNull(bucket.Became);

            Assert.IsTrue(AssemblyEngine.TryExecute(bucket, build, parts));
            Assert.AreEqual(AssemblyNames.Cleanbot, bucket.Became);
            Assert.AreEqual(0, parts.Count, "the parts are used up");
        }

        [Test]
        public void ABuildWithNoRoomForTheThing_SaysSoBeforeItStarts()
        {
            const string thing = "AssemblyGraphTests.Thing";
            bool room = false;
            AssemblySpawns.Register(thing, (_, _) => room, () => room ? null : ActionMessageKeys.AssemblyTooManyBots);
            AssemblyStepRule build = new()
            {
                FromNode = AssemblyNodes.Bucket,
                Requirement = AssemblyRequirementKind.Nearby,
                Outcome = AssemblyOutcomeKind.BecomeThing,
                ResultAssetName = thing,
            };
            FakeHost bucket = new() { Node = AssemblyNodes.Bucket };

            Assert.AreEqual(ActionMessageKeys.AssemblyTooManyBots, AssemblyEngine.BlockedWarning(bucket, build, AssemblyInputInfo.Empty));
            room = true;
            Assert.IsNull(AssemblyEngine.BlockedWarning(bucket, build, AssemblyInputInfo.Empty));
        }

        [Test]
        public void NoStepStillNeedsAHalfBuiltCleanbot()
        {
            CollectionAssert.DoesNotContain(
                AssemblyRecipes.Steps.Select(step => step.GenericName), "AssemblyCleanbotSensor");
            CollectionAssert.DoesNotContain(
                AssemblyRecipes.Steps.Select(step => step.GenericName), "AssemblyCleanbotArm");
        }

        [Test]
        public void EveryReferencedName_ResolvesToACatalogAsset()
        {
            HashSet<string> catalog = new(Resources.LoadAll<GenericObjectSo>("")
                .Where(asset => asset != null && asset.PrefabAsset != null)
                .Select(asset => asset.NameString), StringComparer.Ordinal);
            List<string> missing = AssemblyRecipes.ReferencedNames().Distinct()
                .Where(name => !catalog.Contains(name)).ToList();

            Assert.IsEmpty(missing, "Assembly recipes name assets that do not exist: " + string.Join(", ", missing));
        }

        [Test]
        public void Graph_HasUniqueStepIds_NoDuplicateNodeAndInput_AndEveryNodeIsReachable()
        {
            Assert.AreEqual(AssemblyRecipes.Steps.Count,
                AssemblyRecipes.Steps.Select(s => s.GenericName).Distinct().Count(), "duplicate GenericName");

            // No two steps may share the same (FromNode, Requirement, Tool/ItemAssetName, Priority).
            // Distinct priorities allow intentional radial choices (e.g. ClearFloor + SteelSheet -> girder [35] vs frame [34]).
            HashSet<string> keys = new(StringComparer.Ordinal);
            foreach (AssemblyStepRule step in AssemblyRecipes.Steps)
            {
                string key = $"{step.FromNode}|{step.Requirement}|{step.Tool}|{step.ItemAssetName}|{step.Priority}";
                Assert.IsTrue(keys.Add(key), $"Duplicate node + input + priority step: {key} ({step.GenericName})");
            }

            // Reachability from the entry nodes: tile/cell roots, FrameEmpty, SteelRod, MachineFinished.
            HashSet<string> reachable = new(StringComparer.Ordinal)
            {
                AssemblyNodes.HullHole,
                AssemblyNodes.BarePlating, AssemblyNodes.OpenUnderfloor,
                AssemblyNodes.ClearFloor,
                AssemblyNodes.FloorTurf,
                AssemblyNodes.Wreckage,
                AssemblyNodes.DamagedPlenum,
                AssemblyNodes.DamagedStructure,
                AssemblyNodes.WindowFrame,
                AssemblyNodes.WindowFrameReinforced,
                AssemblyNodes.FrameEmpty,
                AssemblyNodes.SteelSheet,
                AssemblyNodes.SteelRod,
                AssemblyNodes.GlassSheet,
                AssemblyNodes.WoodLog,
                AssemblyNodes.WoodPlank,
                AssemblyNodes.MachineFinished,
                AssemblyNodes.WallFace,
                AssemblyNodes.Bucket,
            };

            foreach (string deconstructOnly in AssemblyFurnitureFamilies.DeconstructOnlyNodes())
            {
                reachable.Add(deconstructOnly);
            }

            bool grew;
            do
            {
                grew = false;
                foreach (AssemblyStepRule step in AssemblyRecipes.Steps)
                {
                    if (!reachable.Contains(step.FromNode))
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(step.NextNode) && reachable.Add(step.NextNode))
                    {
                        grew = true;
                    }

                    if (!string.IsNullOrEmpty(step.ResultAssetName) && reachable.Add(step.ResultAssetName))
                    {
                        grew = true;
                    }
                }
            } while (grew);

            foreach (AssemblyStepRule step in AssemblyRecipes.Steps)
            {
                Assert.IsTrue(reachable.Contains(step.FromNode), $"Unreachable node {step.FromNode} on {step.GenericName}");
            }
        }

        [Test]
        public void FrameSteps_EveryForwardTransitionHasAReverse()
        {
            // Empty -> Wired <-> Wired -> Empty
            Assert.AreEqual(AssemblyNodes.FrameWired, StepNamed("AssemblyWireFrame").NextNode);
            Assert.AreEqual(AssemblyNodes.FrameEmpty, StepNamed("AssemblyUnwireFrame").NextNode);

            // Wired -> Boarded <-> Boarded -> Wired
            Assert.AreEqual(AssemblyNodes.FrameBoarded, StepNamed("AssemblyInstallBoard").NextNode);
            Assert.AreEqual(AssemblyNodes.FrameWired, StepNamed("AssemblyPryBoard").NextNode);

            // Boarded -> Machine <-> MachineFinished -> Wired
            Assert.AreEqual(AssemblyOutcomeKind.BecomeBoardMachine, StepNamed("AssemblyFinishFrame").Outcome);
            Assert.AreEqual(AssemblyNodes.FrameWired, StepNamed("AssemblyTeardownMachine").NextNode);
        }

        [Test]
        public void FrameAndTeardownSteps_HaveBodyWorkAnimation()
        {
            foreach (AssemblyStepRule step in AssemblyRecipes.Steps)
            {
                if (step.FromNode is AssemblyNodes.FrameEmpty or AssemblyNodes.FrameWired
                    or AssemblyNodes.FrameBoarded or AssemblyNodes.MachineFinished)
                {
                    Assert.AreEqual(InteractionAnimation.WallWork, InteractionAnimation.ChooseClip(step.Clip),
                        $"{step.GenericName} should use WallWork");
                }
            }
        }

        [Test]
        public void AnyGradeOfAPart_FillsItsSlot_AndAFullSlotTakesNoMore()
        {
            FakeHost smes = new() { Anchored = true };
            FakeInput cable = new(AssemblyNames.ElectricalCable, 30);
            Assert.IsTrue(AssemblyEngine.TryExecute(smes, StepNamed("AssemblyWireFrame"), cable));
            Assert.IsTrue(AssemblyEngine.TryExecute(smes, StepNamed("AssemblyInstallBoard"), new FakeInput(AssemblyNames.SmesBoard, 1)));

            // Five megacells of mixed grades fill the SMES's five megacell slots (/tg/ takes any power_store/battery).
            string[] cells = { "MegacellHigh", "Megacell", "MegacellBluespace", "MegacellSuper", "MegacellHyper" };
            foreach (string cell in cells)
            {
                Assert.IsTrue(AssemblyEngine.TryExecute(smes, StepNamed("AssemblyInsertPart"), new FakeInput(cell, 1)), cell);
            }

            Assert.AreEqual(5, AssemblyRecipes.GetInstalledPartCount(smes, AssemblyNames.Megacell));
            FakeInput sixth = new("MegacellHigh", 1);
            Assert.IsFalse(AssemblyEngine.CanRun(smes, StepNamed("AssemblyInsertPart"), sixth.Info, out _), "the megacell slots are full");

            // A small power cell is not a megacell, and a quadratic capacitor fills the capacitor slot.
            Assert.IsFalse(AssemblyEngine.CanRun(smes, StepNamed("AssemblyInsertPart"), new FakeInput("PowerCellHigh", 1).Info, out _));
            Assert.IsTrue(AssemblyEngine.TryExecute(smes, StepNamed("AssemblyInsertPart"), new FakeInput("QuadraticCapacitor", 1)));
            Assert.IsTrue(AssemblyEngine.TryExecute(smes, StepNamed("AssemblyInsertPart"), cable), "the board's 5 cable");
            Assert.IsTrue(AssemblyRecipes.HasAllParts(smes), "an SMES of upgraded parts is complete");
        }

        [Test]
        public void ChargerAndMicrowaveBoards_LeadToDifferentMachines_AndRejectWrongParts()
        {
            // Build cell charger loose: 5 cable -> charger board -> 1 capacitor -> screwdriver.
            FakeHost charger = new();
            FakeInput cable = new(AssemblyNames.ElectricalCable, 30);
            Assert.IsTrue(AssemblyEngine.TryExecute(charger, StepNamed("AssemblyWireFrame"), cable));
            Assert.AreEqual(AssemblyNodes.FrameWired, charger.Node);
            Assert.AreEqual(25, cable.Count);
            Assert.AreEqual(5, charger.GetStoredCount(AssemblyNames.ElectricalCable));

            FakeInput chargerBoard = new(AssemblyNames.CellChargerBoard, 1);
            Assert.IsTrue(AssemblyEngine.TryExecute(charger, StepNamed("AssemblyInstallBoard"), chargerBoard));
            Assert.AreEqual(AssemblyNodes.FrameBoarded, charger.Node);
            Assert.AreEqual(AssemblyNames.CellChargerBoard, charger.BoardAssetName);

            // A wrong part (MicroLaser is for microwave, not charger) offers no verb.
            FakeInput wrongPart = new(AssemblyNames.MicroLaser, 1);
            Assert.IsFalse(AssemblyEngine.CanRun(charger, StepNamed("AssemblyInsertPart"), wrongPart.Info, out _));
            Assert.IsFalse(AssemblyEngine.TryExecute(charger, StepNamed("AssemblyInsertPart"), wrongPart));
            Assert.AreEqual(1, wrongPart.Count);

            // Right part: 1 capacitor.
            FakeInput capacitor = new(AssemblyNames.Capacitor, 1);
            Assert.IsTrue(AssemblyEngine.TryExecute(charger, StepNamed("AssemblyInsertPart"), capacitor));
            Assert.AreEqual(0, capacitor.Count);

            // A cell charger board finishes loose (/tg/'s needs_anchored = FALSE).
            FakeInput screwdriver = new("ScrewdriverBlue", 1, AssemblyToolKind.Screwdriver);
            Assert.IsTrue(AssemblyEngine.TryExecute(charger, StepNamed("AssemblyFinishFrame"), screwdriver));
            Assert.AreEqual(AssemblyNames.PowerCellCharger, charger.ReplacedWith);

            // Build microwave in a different order of parts, including partial glass insertion.
            FakeHost microwave = new() { Anchored = true };
            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyWireFrame"), cable));
            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInstallBoard"), new FakeInput(AssemblyNames.MicrowaveBoard, 1)));

            // Insert parts out of order: 1 glass (partial), 2 cable (out of a 20 stack), 1 matter bin, 5 glass (takes only 1 remaining), 1 capacitor, 1 micro laser.
            FakeInput glassOne = new(AssemblyNames.GlassSheet, 1);
            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInsertPart"), glassOne));
            Assert.AreEqual(0, glassOne.Count);

            FakeInput extraGlass = new(AssemblyNames.GlassSheet, 5);
            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInsertPart"), extraGlass));
            Assert.AreEqual(4, extraGlass.Count, "Should only consume the 1 remaining glass sheet needed");

            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInsertPart"), cable));
            Assert.AreEqual(18, cable.Count, "20 - 2 cable parts = 18 left");
            Assert.AreEqual(7, microwave.GetStoredCount(AssemblyNames.ElectricalCable), "5 wiring + 2 board parts = 7 total stored cable");

            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInsertPart"), new FakeInput(AssemblyNames.MatterBin, 1)));
            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInsertPart"), new FakeInput(AssemblyNames.Capacitor, 1)));
            // Missing micro laser still blocks finish.
            Assert.IsFalse(AssemblyEngine.CanRun(microwave, StepNamed("AssemblyFinishFrame"), screwdriver.Info, out _));

            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyInsertPart"), new FakeInput(AssemblyNames.MicroLaser, 1)));
            Assert.IsTrue(AssemblyEngine.TryExecute(microwave, StepNamed("AssemblyFinishFrame"), screwdriver));
            Assert.AreEqual(AssemblyNames.Microwave, microwave.ReplacedWith);
        }

        private static IEnumerable<string> BoardNames() => AssemblyRecipes.Boards.Select(b => b.BoardAssetName);

        [TestCaseSource(nameof(BoardNames))]
        public void EveryBoard_BuildsItsMachineOnlyOnceEveryPartIsIn(string boardAssetName)
        {
            Assert.IsTrue(AssemblyRecipes.TryGetBoard(boardAssetName, out AssemblyBoardRecipe board));
            FakeHost frame = new() { Anchored = true };
            FakeInput screwdriver = new("ScrewdriverBlue", 1, AssemblyToolKind.Screwdriver);
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyWireFrame"), new FakeInput(AssemblyNames.ElectricalCable, 30)));
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInstallBoard"), new FakeInput(boardAssetName, 1)));

            foreach (AssemblyPartRequirement part in board.Parts)
            {
                Assert.IsFalse(AssemblyEngine.CanRun(frame, StepNamed("AssemblyFinishFrame"), screwdriver.Info, out _),
                    $"{board.DisplayName} finished before its {part.AssetName} went in");
                FakeInput stack = new(part.AssetName, part.Count);
                Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInsertPart"), stack), part.AssetName);
                Assert.AreEqual(0, stack.Count, $"{part.AssetName} should be used up in one go");
            }

            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyFinishFrame"), screwdriver));
            Assert.AreEqual(board.MachineAssetName, frame.ReplacedWith);
        }

        [TestCaseSource(nameof(BoardNames))]
        public void LooseFrame_TakesOnlyBoardsThatFinishLoose_AndFinishesWithoutBolting(string boardAssetName)
        {
            Assert.IsTrue(AssemblyRecipes.TryGetBoard(boardAssetName, out AssemblyBoardRecipe board));
            FakeHost frame = new() { Anchored = false };
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyWireFrame"), new FakeInput(AssemblyNames.ElectricalCable, 30)));

            bool installed = AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInstallBoard"), new FakeInput(boardAssetName, 1));
            Assert.AreEqual(board.FinishesLoose, installed, $"{board.DisplayName} board in a loose frame");
            if (!installed)
            {
                return;
            }

            foreach (AssemblyPartRequirement part in board.Parts)
            {
                Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInsertPart"), new FakeInput(part.AssetName, part.Count)));
            }

            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyFinishFrame"), new FakeInput("ScrewdriverBlue", 1, AssemblyToolKind.Screwdriver)));
            Assert.AreEqual(board.MachineAssetName, frame.ReplacedWith);
        }

        [Test]
        public void LooseWiredFrame_OffersABoardThatNeedsBolting_OnlyToSayBoltItFirst()
        {
            FakeHost frame = new() { Anchored = false };
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyWireFrame"), new FakeInput(AssemblyNames.ElectricalCable, 30)));
            AssemblyStepRule install = StepNamed("AssemblyInstallBoard");

            FakeInput jukebox = new(AssemblyNames.JukeboxBoard, 1);
            Assert.IsFalse(AssemblyEngine.CanRun(frame, install, jukebox.Info, out _));
            Assert.AreEqual(ActionMessageKeys.AssemblyBoltFrameFirst, AssemblyEngine.BlockedWarning(frame, install, jukebox.Info));
            Assert.IsNull(AssemblyEngine.BlockedWarning(frame, install, new FakeInput(AssemblyNames.MicrowaveBoard, 1).Info));

            frame.Anchored = true;
            Assert.IsNull(AssemblyEngine.BlockedWarning(frame, install, jukebox.Info));
            Assert.IsTrue(AssemblyEngine.CanRun(frame, install, jukebox.Info, out _));
        }

        [Test]
        public void WelderThatIsOff_OffersItsStep_OnlyToSayItHasToBeOn()
        {
            FakeHost frame = new() { Anchored = false };
            AssemblyStepRule cut = StepNamed("ConstructionWeldMachineFrame");
            AssemblyInputInfo off = new(AssemblyNames.WelderItem, 1, AssemblyToolKind.Welder, switchedOff: true);

            Assert.IsFalse(AssemblyEngine.CanRun(frame, cut, off, out _));
            Assert.AreEqual(ActionMessageKeys.WelderOff, AssemblyEngine.BlockedWarning(frame, cut, off));
            Assert.IsTrue(AssemblyEngine.CanRun(frame, cut, off.SwitchedOn(), out _));
            Assert.IsNull(AssemblyEngine.BlockedWarning(frame, cut, off.SwitchedOn()));

            frame.Anchored = true;
            Assert.IsNull(AssemblyEngine.BlockedWarning(frame, cut, off), "Bolted down, a lit welder couldn't cut it either");
        }

        [Test]
        public void EveryBoardHasItsItem_AndEveryBoardItemHasItsBoard()
        {
            CollectionAssert.AreEquivalent(
                AssemblyRecipes.Boards.Select(board => board.BoardAssetName).ToArray(),
                SS3D.Systems.Assembly.Editor.AssemblyItemRecipe.BoardItems.Keys.ToArray(),
                "AssemblyMachineBoards and AssemblyItemRecipe.BoardItems list the same boards");
        }

        [Test]
        public void SmesBoardsCellSlot_IsTheMegacellFamily_SoEveryGradeCounts()
        {
            // Teardown and the frame count parts by slot; if the board's cell name drifts from the family's base part,
            // kept megacells stop covering the slot and teardown spawns fresh ones on top of them.
            Assert.IsTrue(AssemblyRecipes.TryGetBoard(AssemblyNames.SmesBoard, out AssemblyBoardRecipe board));
            AssemblyPartRequirement cells = board.Parts.Single(part => part.AssetName == StockPartCatalog.BaseAssetName(StockPartFamily.Megacell));
            Assert.AreEqual(SS3D.Systems.Electricity.SmesBattery.CellCount, cells.Count);
            Assert.AreEqual(cells.AssetName, StockPartCatalog.SlotKey("MegacellBluespace"));
        }

        [Test]
        public void BoardsFinishLoose_AsTgNeedsAnchoredSays_ExceptMachinesWithoutFloorBolts()
        {
            string[] loose =
            {
                AssemblyNames.CellChargerBoard, AssemblyNames.MicrowaveBoard, AssemblyNames.PacManGeneratorBoard,
                AssemblyNames.EmitterBoard, AssemblyNames.TeslaCoilBoard, AssemblyNames.GroundingRodBoard,
                AssemblyNames.BlenderBoard, AssemblyNames.BoozeDispenserBoard, AssemblyNames.SodaDispenserBoard,
            };

            foreach (AssemblyBoardRecipe board in AssemblyRecipes.Boards)
            {
                Assert.AreEqual(Array.IndexOf(loose, board.BoardAssetName) >= 0, board.FinishesLoose, board.DisplayName);
            }
        }

        [Test]
        public void MicrowaveCablePartsAndWiringCable_ReleaseSeparatelyAndAccurately()
        {
            FakeHost frame = new();
            FakeInput cable = new(AssemblyNames.ElectricalCable, 30);

            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyWireFrame"), cable));
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInstallBoard"), new FakeInput(AssemblyNames.MicrowaveBoard, 1)));
            // Insert 1 of the 2 cable parts + 1 capacitor.
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInsertPart"), new FakeInput(AssemblyNames.ElectricalCable, 1)));
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInsertPart"), new FakeInput(AssemblyNames.Capacitor, 1)));
            Assert.AreEqual(6, frame.GetStoredCount(AssemblyNames.ElectricalCable));

            // Crowbar pries out board + 1 capacitor + 1 cable part, leaving the 5 wiring cables untouched.
            FakeInput crowbar = new("Crowbar", 1, AssemblyToolKind.Crowbar);
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyPryBoard"), crowbar));
            Assert.AreEqual(AssemblyNodes.FrameWired, frame.Node);
            Assert.AreEqual(string.Empty, frame.BoardAssetName);
            Assert.AreEqual(5, frame.GetStoredCount(AssemblyNames.ElectricalCable), "Wiring cable must remain in wired frame");
            Assert.IsTrue(frame.Released.Contains((AssemblyNames.ElectricalCable, 1)));
            Assert.IsTrue(frame.Released.Contains((AssemblyNames.Capacitor, 1)));
            Assert.IsTrue(frame.Released.Contains((AssemblyNames.MicrowaveBoard, 1)));

            // Wirecutters then release the 5 wiring cables and leave the frame empty.
            frame.Released.Clear();
            FakeInput wirecutters = new("Wirecutters", 1, AssemblyToolKind.Wirecutters);
            Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyUnwireFrame"), wirecutters));
            Assert.AreEqual(AssemblyNodes.FrameEmpty, frame.Node);
            Assert.AreEqual(0, frame.GetStoredCount(AssemblyNames.ElectricalCable));
            Assert.AreEqual(1, frame.Released.Count);
            Assert.AreEqual((AssemblyNames.ElectricalCable, 5), frame.Released[0]);
        }

        [Test]
        public void RefusedPlacementOrLostRace_SpendsNothing()
        {
            // Spear step 1 with refused replacement spends 0 cable.
            FakeHost rod = new() { Node = AssemblyNodes.SteelRod, AllowReplace = false };
            FakeInput cable = new(AssemblyNames.ElectricalCable, 20);
            Assert.IsFalse(AssemblyEngine.TryExecute(rod, StepNamed("AssemblyWireRod"), cable));
            Assert.AreEqual(20, cable.Count, "Refused dry-run replacement must spend nothing");

            // Actual replace failure also spends nothing.
            rod.AllowReplace = true;
            rod.FailActualReplace = true;
            Assert.IsFalse(AssemblyEngine.TryExecute(rod, StepNamed("AssemblyWireRod"), cable));
            Assert.AreEqual(20, cable.Count, "Failed replacement must spend nothing");

            // Lost race on frame wiring (another builder already wired the frame): spends nothing.
            FakeHost racedFrame = new() { Node = AssemblyNodes.FrameWired };
            Assert.IsFalse(AssemblyEngine.TryExecute(racedFrame, StepNamed("AssemblyWireFrame"), cable));
            Assert.AreEqual(20, cable.Count);

            // Lost race on part insertion (part already filled by someone else): spends nothing.
            FakeHost racedBoarded = new()
            {
                Node = AssemblyNodes.FrameBoarded,
                BoardAssetName = AssemblyNames.CellChargerBoard,
            };
            racedBoarded.Stored[AssemblyNames.ElectricalCable] = 5;
            racedBoarded.Stored[AssemblyNames.CellChargerBoard] = 1;
            racedBoarded.Stored[AssemblyNames.Capacitor] = 1;
            FakeInput extraCap = new(AssemblyNames.Capacitor, 1);
            Assert.IsFalse(AssemblyEngine.TryExecute(racedBoarded, StepNamed("AssemblyInsertPart"), extraCap));
            Assert.AreEqual(1, extraCap.Count);
        }

        [Test]
        public void ExactCableSteps_RefuseShortStacks_AndSpearChainCompletes()
        {
            // 5-cable frame step refuses 4 cable.
            FakeHost frame = new();
            Assert.IsFalse(AssemblyEngine.CanRun(frame, StepNamed("AssemblyWireFrame"), new AssemblyInputInfo(AssemblyNames.ElectricalCable, 4), out _));

            // 15-cable rod step refuses 14 cable.
            FakeHost rod = new() { Node = AssemblyNodes.SteelRod };
            Assert.IsFalse(AssemblyEngine.CanRun(rod, StepNamed("AssemblyWireRod"), new AssemblyInputInfo(AssemblyNames.ElectricalCable, 14), out _));

            // 15 cable succeeds and produces WiredRod (2 s).
            FakeInput cable = new(AssemblyNames.ElectricalCable, 15);
            AssemblyStepRule wireRod = StepNamed("AssemblyWireRod");
            Assert.AreEqual(2f, wireRod.Seconds);
            Assert.IsTrue(AssemblyEngine.TryExecute(rod, wireRod, cable));
            Assert.AreEqual(0, cable.Count);
            Assert.AreEqual(AssemblyNames.WiredRod, rod.ReplacedWith);

            // Glass shard on WiredRod is instant (0 s) and produces MakeshiftSpear.
            FakeHost wiredRod = new() { Node = AssemblyNodes.WiredRod };
            FakeInput shard = new(AssemblyNames.GlassShard, 1);
            AssemblyStepRule attachShard = StepNamed("AssemblyAttachSpearHead");
            Assert.AreEqual(0f, attachShard.Seconds);
            Assert.IsTrue(AssemblyEngine.TryExecute(wiredRod, attachShard, shard));
            Assert.AreEqual(0, shard.Count);
            Assert.AreEqual(AssemblyNames.MakeshiftSpear, wiredRod.ReplacedWith);
        }

        [Test]
        public void MachineTeardown_RequiresOpenPanelAndCrowbar()
        {
            FakeHost charger = new()
            {
                Node = AssemblyNodes.MachineFinished,
                BoardAssetName = AssemblyNames.CellChargerBoard,
                PanelOpen = false,
            };
            FakeInput crowbar = new("Crowbar", 1, AssemblyToolKind.Crowbar);

            Assert.IsFalse(AssemblyEngine.CanRun(charger, StepNamed("AssemblyTeardownMachine"), crowbar.Info, out _));
            charger.PanelOpen = true;
            Assert.IsTrue(AssemblyEngine.TryExecute(charger, StepNamed("AssemblyTeardownMachine"), crowbar));
            Assert.AreEqual(AssemblyNodes.FrameWired, charger.Node);
            Assert.IsNotNull(charger.TornDownBoard);
            Assert.AreEqual(AssemblyNames.CellChargerBoard, charger.TornDownBoard.BoardAssetName);
        }

        [Test]
        public void SteelTableChain_BuildsSwapsTabletopAndDismantlesWithMaterialConservation()
        {
            FakeHost cell = new() { Node = AssemblyNodes.ClearFloor };
            FakeInput rods = new(AssemblyNames.SteelRod, 4);
            FakeInput steel = new(AssemblyNames.SteelSheet, 3);
            FakeInput glass = new(AssemblyNames.GlassSheet, 2);
            FakeInput screwdriver = new("Screwdriver", 1, AssemblyToolKind.Screwdriver);
            FakeInput wrench = new("Wrench", 1, AssemblyToolKind.Wrench);

            // 2 steel rods -> TableFrameSteel (/tg/ table_frames.dm).
            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyBuildSteelTableFrame"), rods));
            Assert.AreEqual(2, rods.Count);
            Assert.AreEqual(AssemblyNodes.TableFrameSteel, cell.Node);

            // 1 steel sheet on frame -> TableSteel.
            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableAddSteelTop"), steel));
            Assert.AreEqual(2, steel.Count);
            Assert.AreEqual(AssemblyNodes.TableSteel, cell.Node);

            // Surface clutter blocks tabletop removal and dismantling.
            cell.IsSurfaceClear = false;
            Assert.IsFalse(AssemblyEngine.CanRun(cell, StepNamed("AssemblyTableRemoveSteelTop"), screwdriver.Info, out _));
            Assert.IsFalse(AssemblyEngine.CanRun(cell, StepNamed("AssemblyDismantleSteelTable"), wrench.Info, out _));
            cell.IsSurfaceClear = true;

            // Screwdriver removes steel top -> TableFrameSteel + 1 steel sheet returned.
            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableRemoveSteelTop"), screwdriver));
            Assert.AreEqual(AssemblyNodes.TableFrameSteel, cell.Node);
            Assert.AreEqual((AssemblyNames.SteelSheet, 1), cell.TileReturned[0]);
            cell.TileReturned.Clear();

            // 1 glass sheet on frame -> TableGlass.
            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableAddGlassTop"), glass));
            Assert.AreEqual(1, glass.Count);
            Assert.AreEqual(AssemblyNodes.TableGlass, cell.Node);

            // Wrench dismantles glass table -> returns 1 glass sheet + 2 steel rods.
            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyDismantleGlassTable"), wrench));
            Assert.IsTrue(cell.TileRemoved);
            Assert.IsTrue(cell.TileReturned.Contains((AssemblyNames.GlassSheet, 1)));
            Assert.IsTrue(cell.TileReturned.Contains((AssemblyNames.SteelRod, 2)));
        }

        [Test]
        public void WoodAndPokerTableChain_BuildsSwapsTopAndDismantlesConservingMaterials()
        {
            FakeHost cell = new() { Node = AssemblyNodes.ClearFloor };
            FakeInput planks = new(AssemblyNames.WoodPlank, 3);
            FakeInput carpet = new(AssemblyNames.FloorTileCarpet, 2);
            FakeInput screwdriver = new("Screwdriver", 1, AssemblyToolKind.Screwdriver);
            FakeInput wrench = new("Wrench", 1, AssemblyToolKind.Wrench);

            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyBuildWoodTableFrame"), planks));
            Assert.AreEqual(1, planks.Count);
            Assert.AreEqual(AssemblyNodes.TableFrameWood, cell.Node);

            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableAddWoodTop"), planks));
            Assert.AreEqual(0, planks.Count);
            Assert.AreEqual(AssemblyNodes.TableWood, cell.Node);

            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableRemoveWoodTop"), screwdriver));
            Assert.AreEqual(AssemblyNodes.TableFrameWood, cell.Node);
            Assert.AreEqual((AssemblyNames.WoodPlank, 1), cell.TileReturned[0]);
            cell.TileReturned.Clear();

            // Swap to poker table with 1 red carpet tile, remove top, then reinstall and dismantle whole.
            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableAddPokerTop"), carpet));
            Assert.AreEqual(1, carpet.Count);
            Assert.AreEqual(AssemblyNodes.TablePoker, cell.Node);

            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableRemovePokerTop"), screwdriver));
            Assert.AreEqual(AssemblyNodes.TableFrameWood, cell.Node);
            Assert.AreEqual((AssemblyNames.FloorTileCarpet, 1), cell.TileReturned[0]);
            cell.TileReturned.Clear();

            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyTableAddPokerTop"), carpet));
            Assert.AreEqual(0, carpet.Count);
            Assert.AreEqual(AssemblyNodes.TablePoker, cell.Node);

            Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed("AssemblyDismantlePokerTable"), wrench));
            Assert.IsTrue(cell.TileRemoved);
            Assert.IsTrue(cell.TileReturned.Contains((AssemblyNames.FloorTileCarpet, 1)));
            Assert.IsTrue(cell.TileReturned.Contains((AssemblyNames.WoodPlank, 2)));
        }

        [Test]
        public void OfficeChairsAndDinnerBooth_ConserveSteelOnBuildAndDismantle()
        {
            FakeInput wrench = new("Wrench", 1, AssemblyToolKind.Wrench);
            (string BuildStep, string DismantleStep)[] chairPairs =
            {
                ("AssemblyBuildOfficeChair", "AssemblyDismantleOfficeChair"),
                ("AssemblyBuildOfficeChairBlue", "AssemblyDismantleOfficeChairBlue"),
                ("AssemblyBuildOfficeChairGrey", "AssemblyDismantleOfficeChairGrey"),
            };

            foreach ((string buildStep, string dismantleStep) in chairPairs)
            {
                FakeHost cell = new() { Node = AssemblyNodes.ClearFloor };
                FakeInput steel = new(AssemblyNames.SteelSheet, 5);
                Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed(buildStep), steel), buildStep);
                Assert.AreEqual(0, steel.Count);

                Assert.IsTrue(AssemblyEngine.TryExecute(cell, StepNamed(dismantleStep), wrench), dismantleStep);
                Assert.IsTrue(cell.TileRemoved);
                Assert.AreEqual((AssemblyNames.SteelSheet, 5), cell.TileReturned[0]);
            }

            FakeHost booth = new() { Node = AssemblyNodes.ClearFloor };
            FakeInput boothSteel = new(AssemblyNames.SteelSheet, 2);
            Assert.IsTrue(AssemblyEngine.TryExecute(booth, StepNamed("AssemblyBuildDinnerBooth"), boothSteel));
            Assert.AreEqual(0, boothSteel.Count);
            Assert.AreEqual(AssemblyNodes.DinnerBooth, booth.Node);

            Assert.IsTrue(AssemblyEngine.TryExecute(booth, StepNamed("AssemblyDismantleDinnerBooth"), wrench));
            Assert.AreEqual((AssemblyNames.SteelSheet, 2), booth.TileReturned[0]);
        }

        [Test]
        public void Locker_RequiresOpenUnlockedEmptyAndUnboltedBeforeWelderDismantle()
        {
            FakeHost locker = new() { Node = AssemblyNodes.ClearFloor };
            FakeInput steel = new(AssemblyNames.SteelSheet, 2);
            FakeInput welder = new("Welder", 1, AssemblyToolKind.Welder);

            Assert.IsTrue(AssemblyEngine.TryExecute(locker, StepNamed("AssemblyBuildLocker"), steel));
            Assert.AreEqual(0, steel.Count);
            Assert.AreEqual(AssemblyNodes.Locker, locker.Node);

            AssemblyStepRule dismantle = StepNamed("AssemblyDismantleLocker");

            locker.IsOpen = false;
            locker.IsLocked = false;
            locker.Anchored = false;
            Assert.IsFalse(AssemblyEngine.CanRun(locker, dismantle, welder.Info, out _));

            locker.IsOpen = true;
            locker.IsLocked = true;
            Assert.IsFalse(AssemblyEngine.CanRun(locker, dismantle, welder.Info, out _));

            locker.IsLocked = false;
            locker.Anchored = true;
            Assert.IsFalse(AssemblyEngine.CanRun(locker, dismantle, welder.Info, out _));

            locker.Anchored = false;
            Assert.IsTrue(AssemblyEngine.TryExecute(locker, dismantle, welder));
            Assert.IsTrue(locker.TileRemoved);
            Assert.AreEqual((AssemblyNames.SteelSheet, 2), locker.TileReturned[0]);
        }

        [Test]
        public void NewMachineBoards_CompleteFrameAssemblyAndRefuseTeardownWhileRunning()
        {
            FakeInput cable = new(AssemblyNames.ElectricalCable, 30);
            FakeInput screwdriver = new("Screwdriver", 1, AssemblyToolKind.Screwdriver);
            FakeInput crowbar = new("Crowbar", 1, AssemblyToolKind.Crowbar);

            (string Board, string Machine)[] machines =
            {
                (AssemblyNames.JukeboxBoard, AssemblyNames.JukeboxBlueGreen),
                (AssemblyNames.PacManGeneratorBoard, AssemblyNames.PacManGenerator),
                (AssemblyNames.CargoPadBoard, AssemblyNames.CargoPad),
                (AssemblyNames.BountyPadBoard, AssemblyNames.BountyPad),
            };

            foreach ((string boardName, string machineName) in machines)
            {
                Assert.IsTrue(AssemblyRecipes.TryGetBoard(boardName, out AssemblyBoardRecipe recipe), boardName);
                Assert.AreEqual(machineName, recipe.MachineAssetName);

                FakeHost frame = new() { Anchored = true };
                Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyWireFrame"), new FakeInput(AssemblyNames.ElectricalCable, 30)));
                Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInstallBoard"), new FakeInput(boardName, 1)));
                foreach (AssemblyPartRequirement part in recipe.Parts)
                {
                    Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyInsertPart"), new FakeInput(part.AssetName, part.Count)),
                        $"{machineName} missing part {part.AssetName}");
                }

                Assert.IsTrue(AssemblyEngine.TryExecute(frame, StepNamed("AssemblyFinishFrame"), screwdriver));
                Assert.AreEqual(machineName, frame.ReplacedWith);

                FakeHost finished = new()
                {
                    Node = AssemblyNodes.MachineFinished,
                    BoardAssetName = boardName,
                    PanelOpen = true,
                    IsRunning = true,
                };
                Assert.IsFalse(AssemblyEngine.CanRun(finished, StepNamed("AssemblyTeardownMachine"), crowbar.Info, out _),
                    $"{machineName} must refuse teardown while running");

                finished.IsRunning = false;
                Assert.IsTrue(AssemblyEngine.TryExecute(finished, StepNamed("AssemblyTeardownMachine"), crowbar));
                Assert.AreEqual(AssemblyNodes.FrameWired, finished.Node);
                Assert.AreEqual(boardName, finished.TornDownBoard.BoardAssetName);
            }
        }

        [Test]
        public void MaterialStackConversions_ConserveMaterialsAndRejectShortStacks()
        {
            FakeHost steelStack = new() { Node = AssemblyNodes.SteelSheet, HostStackCount = 5 };
            FakeInput selfSteel = new(AssemblyNames.SteelSheet, 5);
            Assert.IsTrue(AssemblyEngine.TryExecute(steelStack, StepNamed("AssemblyCraftSteelRods"), selfSteel));
            Assert.AreEqual(4, steelStack.HostStackCount);
            Assert.AreEqual((AssemblyNames.SteelRod, 2), steelStack.Crafted[0]);

            Assert.IsTrue(AssemblyEngine.TryExecute(steelStack, StepNamed("AssemblyCraftFloorTiles"), selfSteel));
            Assert.AreEqual(3, steelStack.HostStackCount);
            Assert.AreEqual((AssemblyNames.FloorTileItem, 4), steelStack.Crafted[1]);

            FakeHost rodStack = new() { Node = AssemblyNodes.SteelRod, HostStackCount = 1 };
            FakeInput welder = new("Welder", 1, AssemblyToolKind.Welder);
            Assert.IsFalse(AssemblyEngine.CanRun(rodStack, StepNamed("AssemblyWeldRodsToSteel"), welder.Info, out _));
            rodStack.HostStackCount = 3;
            Assert.IsTrue(AssemblyEngine.TryExecute(rodStack, StepNamed("AssemblyWeldRodsToSteel"), welder));
            Assert.AreEqual(1, rodStack.HostStackCount);
            Assert.AreEqual((AssemblyNames.SteelSheet, 1), rodStack.Crafted[0]);

            FakeHost glassStack = new() { Node = AssemblyNodes.GlassSheet, HostStackCount = 4 };
            FakeInput rodInput = new(AssemblyNames.SteelRod, 2);
            Assert.IsTrue(AssemblyEngine.TryExecute(glassStack, StepNamed("AssemblyReinforceGlassWithRod"), rodInput));
            Assert.AreEqual(3, glassStack.HostStackCount);
            Assert.AreEqual(1, rodInput.Count);
            Assert.AreEqual((AssemblyNames.GlassReinforcedSheet, 1), glassStack.Crafted[0]);

            FakeHost rodsForGlass = new() { Node = AssemblyNodes.SteelRod, HostStackCount = 3 };
            FakeInput glassInput = new(AssemblyNames.GlassSheet, 2);
            Assert.IsTrue(AssemblyEngine.TryExecute(rodsForGlass, StepNamed("AssemblyReinforceRodWithGlass"), glassInput));
            Assert.AreEqual(2, rodsForGlass.HostStackCount);
            Assert.AreEqual(1, glassInput.Count);
            Assert.AreEqual((AssemblyNames.GlassReinforcedSheet, 1), rodsForGlass.Crafted[0]);

            FakeHost logHost = new() { Node = AssemblyNodes.WoodLog, HostStackCount = 1 };
            FakeInput hatchet = new("Hatchet", 1, AssemblyToolKind.Hatchet);
            Assert.IsTrue(AssemblyEngine.TryExecute(logHost, StepNamed("AssemblyChopWoodLog"), hatchet));
            Assert.AreEqual(0, logHost.HostStackCount);
            Assert.AreEqual((AssemblyNames.WoodPlank, 2), logHost.Crafted[0]);

            FakeHost plankHost = new() { Node = AssemblyNodes.WoodPlank, HostStackCount = 2 };
            FakeInput selfPlank = new(AssemblyNames.WoodPlank, 2);
            Assert.IsTrue(AssemblyEngine.TryExecute(plankHost, StepNamed("AssemblyCraftWoodFloorTiles"), selfPlank));
            Assert.AreEqual(1, plankHost.HostStackCount);
            Assert.AreEqual((AssemblyNames.FloorTileWood, 4), plankHost.Crafted[0]);

            FakeHost blocked = new() { Node = AssemblyNodes.GlassSheet, HostStackCount = 2, AllowReplace = false };
            FakeInput untouchedRod = new(AssemblyNames.SteelRod, 2);
            Assert.IsFalse(AssemblyEngine.TryExecute(blocked, StepNamed("AssemblyReinforceGlassWithRod"), untouchedRod));
            Assert.AreEqual(2, blocked.HostStackCount);
            Assert.AreEqual(2, untouchedRod.Count);
        }
    }
}
