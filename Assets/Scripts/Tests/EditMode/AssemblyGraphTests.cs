using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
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

        private sealed class FakeHost : IAssemblyHost
        {
            public readonly Dictionary<string, int> Stored = new(StringComparer.Ordinal);
            public readonly List<(string Asset, int Count)> Released = new();

            public string Node { get; set; } = AssemblyNodes.FrameEmpty;
            public string BoardAssetName { get; set; } = string.Empty;
            public bool Anchored { get; set; }
            public bool PanelOpen { get; set; }
            public Vector3 Position => Vector3.zero;
            public Item HostItem => null;

            public bool AllowStore { get; set; } = true;
            public bool AllowReplace { get; set; } = true;
            public bool FailActualReplace { get; set; }

            public string ReplacedWith { get; private set; }
            public AssemblyBoardRecipe TornDownBoard { get; private set; }

            public bool IsInHandsOf(IInteractionSource source) => false;

            public int GetStoredCount(string assetName) =>
                !string.IsNullOrEmpty(assetName) && Stored.TryGetValue(assetName, out int count) ? count : 0;

            public bool CanStore(string assetName, int count) => AllowStore && count > 0;

            public bool TryStore(string assetName, int count, IAssemblyInput input)
            {
                if (!CanStore(assetName, count) || !input.TrySpend(count))
                {
                    return false;
                }

                Stored[assetName] = GetStoredCount(assetName) + count;
                return true;
            }

            public void Release(string assetName, int count)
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

            public bool TryTeardown(AssemblyBoardRecipe board)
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
                AssemblyNodes.BarePlating,
                AssemblyNodes.ClearFloor,
                AssemblyNodes.FloorTurf,
                AssemblyNodes.Wreckage,
                AssemblyNodes.DamagedPlenum,
                AssemblyNodes.DamagedStructure,
                AssemblyNodes.WindowFrame,
                AssemblyNodes.WindowFrameReinforced,
                AssemblyNodes.FrameEmpty,
                AssemblyNodes.SteelRod,
                AssemblyNodes.MachineFinished,
            };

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
                    Assert.AreEqual(InteractionAnimation.WallWork, InteractionAnimation.ChooseClip(step.GenericName),
                        $"{step.GenericName} should use WallWork");
                }
            }
        }

        [Test]
        public void ChargerAndMicrowaveBoards_LeadToDifferentMachines_AndRejectWrongParts()
        {
            // Build cell charger: 5 cable -> charger board -> 1 capacitor -> bolt -> screwdriver.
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

            // Unbolted frame refuses screwdriver finish.
            FakeInput screwdriver = new("ScrewdriverBlue", 1, AssemblyToolKind.Screwdriver);
            Assert.IsFalse(AssemblyEngine.CanRun(charger, StepNamed("AssemblyFinishFrame"), screwdriver.Info, out _));
            charger.Anchored = true;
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
    }
}
