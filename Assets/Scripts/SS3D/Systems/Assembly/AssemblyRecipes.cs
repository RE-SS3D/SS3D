using System;
using System.Collections.Generic;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Static recipe graph for assembly (machine frames, machine teardown, and item-on-item hand recipes).
    /// Decisions 2, 5–11, 13–15, 22 of <c>Documents/plans/assembly-crafting.plan.md</c>.
    /// </summary>
    public static class AssemblyRecipes
    {
        /// <summary>Cable stored inside a frame when wiring it (Empty -> Wired).</summary>
        public const int WiringCableCount = 5;

        /// <summary>Cable consumed when wrapping a steel rod into a wired rod (decision 22).</summary>
        public const int SpearCableCount = 15;

        public static readonly IReadOnlyList<AssemblyBoardRecipe> Boards = new[]
        {
            new AssemblyBoardRecipe
            {
                BoardAssetName = AssemblyNames.CellChargerBoard,
                MachineAssetName = AssemblyNames.PowerCellCharger,
                DisplayName = "cell charger",
                Parts = new[]
                {
                    new AssemblyPartRequirement(AssemblyNames.Capacitor, 1),
                },
            },
            new AssemblyBoardRecipe
            {
                BoardAssetName = AssemblyNames.MicrowaveBoard,
                MachineAssetName = AssemblyNames.Microwave,
                DisplayName = "microwave",
                Parts = new[]
                {
                    new AssemblyPartRequirement(AssemblyNames.MicroLaser, 1),
                    new AssemblyPartRequirement(AssemblyNames.MatterBin, 1),
                    new AssemblyPartRequirement(AssemblyNames.Capacitor, 1),
                    new AssemblyPartRequirement(AssemblyNames.ElectricalCable, 2),
                    new AssemblyPartRequirement(AssemblyNames.GlassSheet, 2),
                },
            },
        };

        public static readonly IReadOnlyList<AssemblyStepRule> Steps = new[]
        {
            // Machine frame forward + reverse steps (construction.md §9a).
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
                RequiresAnchored = true,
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

            // Hand-assembled makeshift spear (crafting.md §2a, decision 22).
            new AssemblyStepRule
            {
                GenericName = "AssemblyWireRod",
                Verb = "Wrap with cable",
                FromNode = AssemblyNodes.SteelRod,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.ElectricalCable,
                Count = SpearCableCount,
                AllowPartial = false,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ConsumeAndBecome,
                ResultAssetName = AssemblyNames.WiredRod,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyAttachSpearHead",
                Verb = "Attach glass shard",
                FromNode = AssemblyNodes.WiredRod,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.GlassShard,
                Count = 1,
                AllowPartial = false,
                Seconds = 0f,
                Outcome = AssemblyOutcomeKind.ConsumeAndBecome,
                ResultAssetName = AssemblyNames.MakeshiftSpear,
            },
        };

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

                if (!string.IsNullOrEmpty(step.ResultAssetName))
                {
                    yield return step.ResultAssetName;
                }

                if (!string.IsNullOrEmpty(step.ReleaseAssetName))
                {
                    yield return step.ReleaseAssetName;
                }
            }
        }
    }
}
