using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Single unified recipe graph for all assembly and construction: walls, windows, girders, floors,
    /// hull holes, wreckage, machine frames, machine teardown, and item-on-item hand recipes.
    /// </summary>
    public static class AssemblyRecipes
    {
        /// <summary>Cable stored inside a frame when wiring it (Empty -> Wired).</summary>
        public const int WiringCableCount = 5;

        /// <summary>Cable consumed when wrapping a steel rod into a wired rod (decision 22).</summary>
        public const int SpearCableCount = 15;

        /// <summary>Machine circuit boards and their /tg/ part lists (<see cref="AssemblyMachineBoards"/>).</summary>
        public static IReadOnlyList<AssemblyBoardRecipe> Boards => AssemblyMachineBoards.All;

        private static readonly AssemblyStepRule[] CoreSteps =
        {
            // Floors, hull holes, repairs and wreckage (construction.md §4–§8).
            new AssemblyStepRule
            {
                GenericName = "ConstructionPlacePlating",
                Clip = InteractionClip.Kneel,
                Verb = "Patch hull",
                FromNode = AssemblyNodes.HullHole,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 1,
                Seconds = 3f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.Plenum,
                Layer = TileLayer.Plenum,
                IsCellAction = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionPlaceFloorTile",
                Clip = InteractionClip.Kneel,
                Verb = "Lay floor tile",
                FromNode = AssemblyNodes.BarePlating,
                Requirement = AssemblyRequirementKind.FloorTile,
                Count = 1,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.FloorTurf,
                Layer = TileLayer.Turf,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionLayCable",
                Clip = InteractionClip.Kneel,
                Verb = "Lay cable",
                FromNode = AssemblyNodes.OpenUnderfloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.ElectricalCable,
                Count = 1,
                Seconds = 0.5f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.CableTile,
                Layer = TileLayer.Wire,
                IsCellAction = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionPryTile",
                Clip = InteractionClip.Kneel,
                Verb = "Pry tile",
                FromNode = AssemblyNodes.FloorTurf,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.FloorTileItem,
                ReturnCount = 1,
                NoReturnWhenCracked = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            // Reinforced floor (/tg/ plating.dm item_interaction with rods, reinforced_floor.dm wrench_act: 3 s and two rods each way).
            new AssemblyStepRule
            {
                GenericName = "ConstructionReinforceFloor",
                Clip = InteractionClip.Kneel,
                Verb = "Reinforce floor",
                FromNode = AssemblyNodes.BarePlating,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelRod,
                Count = 2,
                Seconds = 3f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.ReinforcedFloor,
                Layer = TileLayer.Turf,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionTakeUpReinforcedFloor",
                Clip = InteractionClip.Kneel,
                Verb = "Undo rods",
                FromNode = AssemblyNodes.ReinforcedFloor,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 3f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.SteelRod,
                ReturnCount = 2,
                NoReturnWhenCracked = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionPryReinforcedFloor",
                Clip = InteractionClip.Kneel,
                Verb = "Pry tile",
                FromNode = AssemblyNodes.ReinforcedFloor,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Refusal = ActionMessageKeys.FloorNeedsWrench,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.Turf,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionRepairPlating",
                Clip = InteractionClip.Kneel,
                Verb = "Repair",
                FromNode = AssemblyNodes.DamagedPlenum,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 4f,
                Outcome = AssemblyOutcomeKind.RepairTile,
                Layer = TileLayer.Plenum,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionRepairStructure",
                Verb = "Repair",
                FromNode = AssemblyNodes.DamagedStructure,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 4f,
                Outcome = AssemblyOutcomeKind.RepairTile,
                Layer = TileLayer.Turf,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionClearWreckage",
                Clip = InteractionClip.Kneel,
                Verb = "Clear wreckage",
                FromNode = AssemblyNodes.Wreckage,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Seconds = 3f,
                Outcome = AssemblyOutcomeKind.ClearWreckage,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                UsesWorkCue = true,
                Priority = 35,
            },

            // Girder ladder and windows forward (construction.md §6–§7, ~15 s girder to sealed).
            new AssemblyStepRule
            {
                GenericName = "ConstructionPlaceGirder",
                Verb = "Steel girder",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 2,
                Seconds = 5f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.Girder,
                Layer = TileLayer.Turf,
                Priority = 35,
                CategoryPath = AssemblyRadialCategories.BuildStructures,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionBuildMachineFrame",
                Verb = "Machine frame",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 5,
                Seconds = 2.5f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.AssemblyFrame,
                Layer = TileLayer.FurnitureBase,
                Priority = 34,
                Facing = AssemblyFacing.TowardBuilder,
                CategoryPath = AssemblyRadialCategories.BuildMachines,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionPlateGirder",
                Verb = "Plate girder",
                FromNode = AssemblyNodes.SteelGirder,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 2,
                Seconds = 5f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.GirderPlated,
                Layer = TileLayer.Turf,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionWeldSeams",
                Verb = "Weld seams",
                FromNode = AssemblyNodes.SteelGirderPlated,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 5f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.Wall,
                Layer = TileLayer.Turf,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionGlazeGirder",
                Verb = "Fit pane",
                FromNode = AssemblyNodes.SteelGirder,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.GlassSheet,
                Count = 2,
                Seconds = 7f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.Window,
                Layer = TileLayer.Turf,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionGlazeFrame",
                Verb = "Fit pane",
                FromNode = AssemblyNodes.WindowFrame,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.GlassSheet,
                Count = 2,
                Seconds = 7f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.Window,
                Layer = TileLayer.Turf,
                Priority = 35,
            },

            // Wall and window deconstruction backwards (construction.md §9, Intact and unpanelled only).
            new AssemblyStepRule
            {
                GenericName = "ConstructionCutSeams",
                Verb = "Cut seams",
                FromNode = AssemblyNodes.SteelWall,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 10f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.GirderPlated,
                Layer = TileLayer.Turf,
                RequiresIntact = true,
                RefusesReinforced = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionPullPlate",
                Verb = "Pull plate",
                FromNode = AssemblyNodes.SteelGirderPlated,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Seconds = 10f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.Girder,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                RequiresIntact = true,
                RefusesReinforced = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionLiftPane",
                Verb = "Lift pane",
                FromNode = AssemblyNodes.SteelWindow,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Seconds = 14f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.Girder,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.GlassSheet,
                ReturnCount = 2,
                RequiresIntact = true,
                RefusesReinforced = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionDismantleFrame",
                Verb = "Dismantle frame",
                FromNode = AssemblyNodes.WindowFrame,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 10f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                RequiresIntact = true,
                RefusesReinforced = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionDismantleFrameReinforced",
                Verb = "Dismantle frame",
                FromNode = AssemblyNodes.WindowFrameReinforced,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 20f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                RequiresIntact = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionDismantleGirder",
                Verb = "Dismantle girder",
                FromNode = AssemblyNodes.SteelGirder,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 10f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.Turf,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 2,
                RequiresIntact = true,
                RefusesReinforced = true,
                UsesWorkCue = true,
                Priority = 35,
            },

            // Machine frame forward + reverse steps (construction.md §9a).
            new AssemblyStepRule
            {
                GenericName = "ConstructionWeldMachineFrame",
                Verb = "Weld apart",
                FromNode = AssemblyNodes.FrameEmpty,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 5,
                RequiresUnanchored = true,
                RequiresEmptyStorage = true,
                UsesWorkCue = true,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyWireFrame",
                Verb = "Wire frame",
                FromNode = AssemblyNodes.FrameEmpty,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.ElectricalCable,
                Count = WiringCableCount,
                AllowPartial = false,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.TransitionAndStore,
                NextNode = AssemblyNodes.FrameWired,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyUnwireFrame",
                Verb = "Cut wires",
                FromNode = AssemblyNodes.FrameWired,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wirecutters,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReleaseAndTransition,
                NextNode = AssemblyNodes.FrameEmpty,
                ReleaseAssetName = AssemblyNames.ElectricalCable,
                ReleaseCount = WiringCableCount,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyInstallBoard",
                Verb = "Install circuit board",
                FromNode = AssemblyNodes.FrameWired,
                Requirement = AssemblyRequirementKind.CircuitBoard,
                Count = 1,
                AllowPartial = false,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.TransitionAndStore,
                NextNode = AssemblyNodes.FrameBoarded,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyPryBoard",
                Verb = "Pry out board",
                FromNode = AssemblyNodes.FrameBoarded,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReleaseAndTransition,
                NextNode = AssemblyNodes.FrameWired,
                ReleaseBoardAndParts = true,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyInsertPart",
                Verb = "Install part",
                FromNode = AssemblyNodes.FrameBoarded,
                Requirement = AssemblyRequirementKind.BoardPart,
                AllowPartial = true,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.StorePart,
                NextNode = AssemblyNodes.FrameBoarded,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyFinishFrame",
                Verb = "Finish machine",
                FromNode = AssemblyNodes.FrameBoarded,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Screwdriver,
                Seconds = 0.5f,
                RequiresAllParts = true,
                Outcome = AssemblyOutcomeKind.BecomeBoardMachine,
            },

            // Finished machine teardown (construction.md §9a, decision 15).
            new AssemblyStepRule
            {
                GenericName = "AssemblyTeardownMachine",
                Verb = "Deconstruct machine",
                FromNode = AssemblyNodes.MachineFinished,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Crowbar,
                Seconds = 2f,
                RequiresPanelOpen = true,
                Outcome = AssemblyOutcomeKind.TeardownToWiredFrame,
                NextNode = AssemblyNodes.FrameWired,
            },
        };

        public static readonly IReadOnlyList<AssemblyStepRule> Steps = BuildAllSteps();

        private static AssemblyStepRule[] BuildAllSteps()
        {
            List<AssemblyStepRule> all = new(CoreSteps.Length + AssemblyFurnitureRecipes.Steps.Count + AssemblyCraftingRecipes.Steps.Count
                + AssemblyFixtureRecipes.Steps.Count);
            all.AddRange(CoreSteps);
            all.AddRange(AssemblyFurnitureRecipes.Steps);
            all.AddRange(AssemblyCraftingRecipes.Steps);
            all.AddRange(AssemblyFixtureRecipes.Steps);
            return all.ToArray();
        }

        public static bool TryGetBoard(string boardAssetName, out AssemblyBoardRecipe board)
        {
            if (!string.IsNullOrEmpty(boardAssetName))
            {
                for (int i = 0; i < Boards.Count; i++)
                {
                    if (string.Equals(Boards[i].BoardAssetName, boardAssetName, StringComparison.Ordinal))
                    {
                        board = Boards[i];
                        return true;
                    }
                }
            }

            board = null;
            return false;
        }

        public static bool TryGetBoardForMachine(string machineAssetName, out AssemblyBoardRecipe board)
        {
            if (!string.IsNullOrEmpty(machineAssetName))
            {
                for (int i = 0; i < Boards.Count; i++)
                {
                    if (string.Equals(Boards[i].MachineAssetName, machineAssetName, StringComparison.Ordinal))
                    {
                        board = Boards[i];
                        return true;
                    }
                }
            }

            board = null;
            return false;
        }

        public static bool IsCircuitBoard(string assetName) => TryGetBoard(assetName, out _);

        public static AssemblyStepRule GetByGenericName(string genericName)
        {
            if (string.IsNullOrEmpty(genericName))
            {
                return null;
            }

            for (int i = 0; i < Steps.Count; i++)
            {
                if (string.Equals(Steps[i].GenericName, genericName, StringComparison.Ordinal))
                {
                    return Steps[i];
                }
            }

            return null;
        }

        public static void StepsFrom(string node, List<AssemblyStepRule> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(node))
            {
                return;
            }

            for (int i = 0; i < Steps.Count; i++)
            {
                if (string.Equals(Steps[i].FromNode, node, StringComparison.Ordinal))
                {
                    into.Add(Steps[i]);
                }
            }
        }

        public static void CellActionSteps(List<AssemblyStepRule> into)
        {
            into.Clear();
            for (int i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].IsCellAction)
                {
                    into.Add(Steps[i]);
                }
            }
        }

        /// <summary>
        /// Materials already committed to the host by an earlier stage (the 5 wiring cables in a boarded frame).
        /// Containers merge equal stacks, so board part counts subtract this baseline (e.g. microwave's 2 cable
        /// parts stack onto the frame's 5 wiring cables).
        /// </summary>
        public static int BaseStoredCount(string node, string assetName)
        {
            if (string.Equals(node, AssemblyNodes.FrameBoarded, StringComparison.Ordinal)
                && string.Equals(assetName, AssemblyNames.ElectricalCable, StringComparison.Ordinal))
            {
                return WiringCableCount;
            }

            return 0;
        }

        /// <summary>How many units of <paramref name="partAssetName"/> are installed toward the board's requirement.</summary>
        public static int GetInstalledPartCount(IAssemblyHost host, string partAssetName)
        {
            if (host == null || string.IsNullOrEmpty(partAssetName))
            {
                return 0;
            }

            int total = host.GetStoredCount(partAssetName);
            int baseline = BaseStoredCount(host.Node, partAssetName);
            return Math.Max(0, total - baseline);
        }

        /// <summary>How many units of <paramref name="partAssetName"/> the host's board still needs (0 if not listed or full).</summary>
        public static int GetMissingPartCount(IAssemblyHost host, AssemblyBoardRecipe board, string partAssetName)
        {
            if (host == null || board == null || string.IsNullOrEmpty(partAssetName))
            {
                return 0;
            }

            int required = 0;
            for (int i = 0; i < board.Parts.Count; i++)
            {
                if (string.Equals(board.Parts[i].AssetName, partAssetName, StringComparison.Ordinal))
                {
                    required += board.Parts[i].Count;
                }
            }

            if (required <= 0)
            {
                return 0;
            }

            int installed = GetInstalledPartCount(host, partAssetName);
            return Math.Max(0, required - installed);
        }

        /// <summary>True when the host has a valid board and every part it lists is installed.</summary>
        public static bool HasAllParts(IAssemblyHost host)
        {
            if (host == null || !TryGetBoard(host.BoardAssetName, out AssemblyBoardRecipe board))
            {
                return false;
            }

            for (int i = 0; i < board.Parts.Count; i++)
            {
                AssemblyPartRequirement part = board.Parts[i];
                if (GetMissingPartCount(host, board, part.AssetName) > 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Fills <paramref name="into"/> with every part still missing from the host's board.</summary>
        public static void GetMissingParts(IAssemblyHost host, List<AssemblyPartRequirement> into)
        {
            into.Clear();
            if (host == null || !TryGetBoard(host.BoardAssetName, out AssemblyBoardRecipe board))
            {
                return;
            }

            for (int i = 0; i < board.Parts.Count; i++)
            {
                AssemblyPartRequirement part = board.Parts[i];
                int missing = GetMissingPartCount(host, board, part.AssetName);
                if (missing > 0)
                {
                    into.Add(new AssemblyPartRequirement(part.AssetName, missing));
                }
            }
        }

        /// <summary>Every catalog asset name referenced by boards and steps, for asset audit tests.</summary>
        public static IEnumerable<string> ReferencedNames()
        {
            yield return AssemblyNames.AssemblyFrame;
            yield return AssemblyNames.SteelRod;

            foreach (AssemblyBoardRecipe board in Boards)
            {
                yield return board.BoardAssetName;
                yield return board.MachineAssetName;
                foreach (AssemblyPartRequirement part in board.Parts)
                {
                    yield return part.AssetName;
                }
            }

            foreach (AssemblyStepRule step in Steps)
            {
                if (!string.IsNullOrEmpty(step.ItemAssetName))
                {
                    yield return step.ItemAssetName;
                }

                if (step.NearbyItems != null)
                {
                    foreach (AssemblyPartRequirement part in step.NearbyItems)
                    {
                        yield return part.AssetName;
                    }
                }

                // A BecomeThing step's result is no catalog asset (AssemblySpawns).
                if (!string.IsNullOrEmpty(step.ResultAssetName) && step.Outcome != AssemblyOutcomeKind.BecomeThing)
                {
                    yield return step.ResultAssetName;

                    string dualGrid = ExperimentalWallRules.ForMap(step.ResultAssetName, experimentalWallsMap: true);
                    if (dualGrid != step.ResultAssetName)
                    {
                        yield return dualGrid;
                    }
                }

                if (!string.IsNullOrEmpty(step.ReleaseAssetName))
                {
                    yield return step.ReleaseAssetName;
                }

                if (!string.IsNullOrEmpty(step.ReturnAssetName))
                {
                    yield return step.ReturnAssetName;
                }

                if (!string.IsNullOrEmpty(step.SecondaryReturnAssetName))
                {
                    yield return step.SecondaryReturnAssetName;
                }
            }
        }
    }
}
