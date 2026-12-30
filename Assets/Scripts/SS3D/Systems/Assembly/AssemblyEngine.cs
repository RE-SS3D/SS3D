using System;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Pure evaluation and execution of <see cref="AssemblyStepRule"/>s against any <see cref="IAssemblyHost"/>.
    /// Every mutation rechecks node, missing count, held input and dry-run placement before spending anything.
    /// </summary>
    public static class AssemblyEngine
    {
        /// <summary>
        /// Whether <paramref name="step"/> can run on <paramref name="host"/> with <paramref name="input"/>,
        /// and how many units of the held input it will consume/store (<paramref name="spendCount"/>).
        /// </summary>
        public static bool CanRun(IAssemblyHost host, AssemblyStepRule step, AssemblyInputInfo input, out int spendCount)
        {
            spendCount = 0;
            if (host == null || step == null || step.Refusal != null)
            {
                return false;
            }

            if (!string.Equals(host.Node, step.FromNode, StringComparison.Ordinal))
            {
                return false;
            }

            if (step.RequiresAnchored && !host.Anchored)
            {
                return false;
            }

            if (step.RequiresUnanchored && host.Anchored)
            {
                return false;
            }

            if (step.RequiresEmptyStorage && !host.IsStorageEmpty)
            {
                return false;
            }

            if (step.RequiresPanelOpen && !host.PanelOpen)
            {
                return false;
            }

            if (step.RequiresOpen && !host.IsOpen)
            {
                return false;
            }

            if (step.RequiresUnlocked && host.IsLocked)
            {
                return false;
            }

            if (step.RequiresClearSurface && !host.IsSurfaceClear)
            {
                return false;
            }

            if (step.Outcome == AssemblyOutcomeKind.TeardownToWiredFrame && host.IsRunning)
            {
                return false;
            }

            if (step.Outcome is AssemblyOutcomeKind.CraftStack or AssemblyOutcomeKind.ConsumeAndBecome
                && step.HostConsumeCount > 0 && host.HostStackCount < step.HostConsumeCount)
            {
                return false;
            }

            if (step.RequiresIntact && !host.IsIntact)
            {
                return false;
            }

            if (step.RefusesReinforced && host.IsReinforced)
            {
                return false;
            }

            if (step.RequiresAllParts && !AssemblyRecipes.HasAllParts(host))
            {
                return false;
            }

            bool matched = MatchRequirement(host, step, input, out spendCount);
            if (!matched)
            {
                return false;
            }

            if (host is ITileAssemblyHost tileHost && !tileHost.CanApplyTileStep(step, input))
            {
                spendCount = 0;
                return false;
            }

            return true;
        }

        private static bool MatchRequirement(IAssemblyHost host, AssemblyStepRule step, AssemblyInputInfo input, out int spendCount)
        {
            spendCount = 0;
            switch (step.Requirement)
            {
                case AssemblyRequirementKind.Tool:
                    return step.Tool != AssemblyToolKind.None && input.Tool == step.Tool && !input.SwitchedOff;

                case AssemblyRequirementKind.Item:
                    if (string.IsNullOrEmpty(step.ItemAssetName)
                        || !string.Equals(input.AssetName, step.ItemAssetName, StringComparison.Ordinal)
                        || step.Count <= 0)
                    {
                        return false;
                    }

                    if (step.AllowPartial)
                    {
                        if (input.Count <= 0)
                        {
                            return false;
                        }

                        spendCount = Math.Min(input.Count, step.Count);
                        return true;
                    }

                    if (input.Count < step.Count)
                    {
                        return false;
                    }

                    spendCount = step.Count;
                    return true;

                case AssemblyRequirementKind.FloorTile:
                    if (!input.IsFloorTile || step.Count <= 0 || input.Count < step.Count)
                    {
                        return false;
                    }

                    spendCount = step.Count;
                    return true;

                case AssemblyRequirementKind.CircuitBoard:
                    if (!AssemblyRecipes.IsCircuitBoard(input.AssetName) || input.Count < 1)
                    {
                        return false;
                    }

                    if (!host.Anchored && !(AssemblyRecipes.TryGetBoard(input.AssetName, out AssemblyBoardRecipe loose) && loose.FinishesLoose))
                    {
                        return false;
                    }

                    spendCount = 1;
                    return true;

                case AssemblyRequirementKind.BoardPart:
                    if (string.IsNullOrEmpty(input.AssetName) || input.Count <= 0)
                    {
                        return false;
                    }

                    if (!AssemblyRecipes.TryGetBoard(host.BoardAssetName, out AssemblyBoardRecipe board))
                    {
                        return false;
                    }

                    // Any grade of a machine part fills its family's slot (/tg/ req_components take subtypes).
                    int missing = AssemblyRecipes.GetMissingPartCount(host, board, StockPartCatalog.SlotKey(input.AssetName));
                    if (missing <= 0)
                    {
                        return false;
                    }

                    spendCount = step.AllowPartial ? Math.Min(input.Count, missing) : (input.Count >= missing ? missing : 0);
                    return spendCount > 0;

                case AssemblyRequirementKind.SelfStack:
                    return step.HostConsumeCount > 0 && host.HostStackCount >= step.HostConsumeCount;

                // Whether the parts are to hand is the input's to say (CanSpend), as it holds them.
                case AssemblyRequirementKind.Nearby:
                    spendCount = 1;
                    return step.NearbyItems is { Count: > 0 };

                default:
                    return false;
            }
        }

        /// <summary>
        /// A step that is offered but can't run yet, and the warning that says why (an <c>ActionMessageKeys</c> key); null when
        /// it can run or isn't offered at all. A board that needs bolting, held at a loose wired frame, offers to go in and
        /// says to bolt the frame down first, rather than not showing up. So does a step for a welder that is off.
        /// </summary>
        public static string BlockedWarning(IAssemblyHost host, AssemblyStepRule step, AssemblyInputInfo input)
        {
            if (step is { Refusal: not null })
            {
                return host != null && string.Equals(host.Node, step.FromNode, StringComparison.Ordinal)
                    && MatchRequirement(host, step, input, out _) ? step.Refusal : null;
            }

            // A welder that is off offers what it could do lit, to say it has to be on.
            if (input.SwitchedOff && CanRun(host, step, input.SwitchedOn(), out _))
            {
                return ActionMessageKeys.WelderOff;
            }

            if (host is ITileAssemblyHost tile && CanRun(host, step, input, out _) && tile.RefusalOf(step) is { } tileRefusal)
            {
                return tileRefusal;
            }

            // Said before the work starts, so nobody spends the time on a thing that can't be made, such as a bot past the cap (bots.md §2).
            if (step is { Outcome: AssemblyOutcomeKind.BecomeThing } && AssemblySpawns.Refusal(step.ResultAssetName) is { } refusal)
            {
                return refusal;
            }

            if (host == null || step == null || step.Requirement != AssemblyRequirementKind.CircuitBoard || host.Anchored
                || !string.Equals(host.Node, step.FromNode, StringComparison.Ordinal) || input.Count < 1)
            {
                return null;
            }

            return AssemblyRecipes.TryGetBoard(input.AssetName, out AssemblyBoardRecipe board) && !board.FinishesLoose
                ? ActionMessageKeys.AssemblyBoltFrameFirst
                : null;
        }

        /// <summary>
        /// Server: rechecks every precondition and dry-runs any placement before spending materials.
        /// A refused placement or a lost race spends nothing and returns false.
        /// </summary>
        public static bool TryExecute(IAssemblyHost host, AssemblyStepRule step, IAssemblyInput input, Hand actorHand = null)
        {
            if (host == null || step == null || input == null)
            {
                return false;
            }

            AssemblyInputInfo info = input.Info;
            if (!CanRun(host, step, info, out int spendCount))
            {
                return false;
            }

            // What comes out lands on the actor's side (AssemblyDropSpots).
            Vector3? toward = actorHand != null ? actorHand.transform.position : null;

            switch (step.Outcome)
            {
                case AssemblyOutcomeKind.TransitionAndStore:
                {
                    if (!input.CanSpend(spendCount) || !host.CanStore(info.AssetName, spendCount))
                    {
                        return false;
                    }

                    if (!host.TryStore(info.AssetName, spendCount, input))
                    {
                        return false;
                    }

                    string nextBoard = step.Requirement == AssemblyRequirementKind.CircuitBoard
                        ? info.AssetName
                        : host.BoardAssetName;
                    host.SetNode(step.NextNode, nextBoard);
                    return true;
                }

                case AssemblyOutcomeKind.StorePart:
                {
                    if (!input.CanSpend(spendCount) || !host.CanStore(info.AssetName, spendCount))
                    {
                        return false;
                    }

                    return host.TryStore(info.AssetName, spendCount, input);
                }

                case AssemblyOutcomeKind.ReleaseAndTransition:
                {
                    if (step.ReleaseBoardAndParts)
                    {
                        string boardName = host.BoardAssetName;
                        if (AssemblyRecipes.TryGetBoard(boardName, out AssemblyBoardRecipe board))
                        {
                            // Release installed parts first (subtracting baseline wiring cable), then the board.
                            for (int i = 0; i < board.Parts.Count; i++)
                            {
                                AssemblyPartRequirement part = board.Parts[i];
                                int installed = AssemblyRecipes.GetInstalledPartCount(host, part.AssetName);
                                if (installed > 0)
                                {
                                    host.Release(part.AssetName, installed, toward);
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(boardName) && host.GetStoredCount(boardName) > 0)
                        {
                            host.Release(boardName, 1, toward);
                        }

                        host.SetNode(step.NextNode, string.Empty);
                        return true;
                    }

                    if (!string.IsNullOrEmpty(step.ReleaseAssetName) && step.ReleaseCount > 0)
                    {
                        int available = host.GetStoredCount(step.ReleaseAssetName);
                        int toRelease = Math.Min(step.ReleaseCount, available);
                        if (toRelease > 0)
                        {
                            host.Release(step.ReleaseAssetName, toRelease, toward);
                        }
                    }

                    host.SetNode(step.NextNode, string.Empty);
                    return true;
                }

                case AssemblyOutcomeKind.BecomeBoardMachine:
                {
                    if (!AssemblyRecipes.TryGetBoard(host.BoardAssetName, out AssemblyBoardRecipe board))
                    {
                        return false;
                    }

                    if (!host.TryDryRunReplace(board.MachineAssetName))
                    {
                        return false;
                    }

                    return host.TryReplace(board.MachineAssetName);
                }

                case AssemblyOutcomeKind.TeardownToWiredFrame:
                {
                    if (!AssemblyRecipes.TryGetBoard(host.BoardAssetName, out AssemblyBoardRecipe board))
                    {
                        return false;
                    }

                    if (!host.TryDryRunReplace(AssemblyNames.AssemblyFrame))
                    {
                        return false;
                    }

                    return host.TryTeardown(board, toward);
                }

                case AssemblyOutcomeKind.ConsumeAndBecome:
                {
                    if (string.IsNullOrEmpty(step.ResultAssetName)
                        || (spendCount > 0 && !input.CanSpend(spendCount)))
                    {
                        return false;
                    }

                    int consume = Math.Max(1, step.HostConsumeCount);
                    if (host.HostStackCount > consume)
                    {
                        if (!host.TryDryRunCraftStack(step.ResultAssetName, 1, consume)
                            || !host.TryCraftStack(step.ResultAssetName, 1, consume, actorHand))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (!host.TryDryRunReplace(step.ResultAssetName)
                            || !host.TryReplace(step.ResultAssetName))
                        {
                            return false;
                        }
                    }

                    if (spendCount > 0)
                    {
                        input.TrySpend(spendCount);
                    }

                    return true;
                }

                case AssemblyOutcomeKind.BecomeThing:
                {
                    if ((spendCount > 0 && !input.CanSpend(spendCount)) || !host.TryDryRunBecome(step.ResultAssetName)
                        || !host.TryBecome(step.ResultAssetName, actorHand))
                    {
                        return false;
                    }

                    if (spendCount > 0)
                    {
                        input.TrySpend(spendCount);
                    }

                    return true;
                }

                case AssemblyOutcomeKind.CraftStack:
                {
                    int consume = Math.Max(1, step.HostConsumeCount);
                    int produce = Math.Max(1, step.ResultCount);
                    if (string.IsNullOrEmpty(step.ResultAssetName)
                        || (spendCount > 0 && !input.CanSpend(spendCount))
                        || !host.TryDryRunCraftStack(step.ResultAssetName, produce, consume))
                    {
                        return false;
                    }

                    if (!host.TryCraftStack(step.ResultAssetName, produce, consume, actorHand))
                    {
                        return false;
                    }

                    if (spendCount > 0)
                    {
                        input.TrySpend(spendCount);
                    }

                    return true;
                }

                case AssemblyOutcomeKind.PlaceTile:
                {
                    if (host is not ITileAssemblyHost tileHost)
                    {
                        return false;
                    }

                    if (spendCount > 0 && !input.CanSpend(spendCount))
                    {
                        return false;
                    }

                    if (!tileHost.TryPlaceTile(step, input, actorHand))
                    {
                        return false;
                    }

                    if (spendCount > 0)
                    {
                        input.TrySpend(spendCount);
                    }

                    return true;
                }

                case AssemblyOutcomeKind.ReplaceTile:
                {
                    if (host is not ITileAssemblyHost tileHost)
                    {
                        return false;
                    }

                    if (spendCount > 0 && !input.CanSpend(spendCount))
                    {
                        return false;
                    }

                    if (!tileHost.TryReplaceTile(step, input, actorHand))
                    {
                        return false;
                    }

                    if (spendCount > 0)
                    {
                        input.TrySpend(spendCount);
                    }

                    return true;
                }

                case AssemblyOutcomeKind.RemoveTile:
                    return host is ITileAssemblyHost removeHost && removeHost.TryRemoveTile(step, actorHand);

                case AssemblyOutcomeKind.RepairTile:
                    return host is ITileAssemblyHost repairHost && repairHost.TryRepairTile(step);

                case AssemblyOutcomeKind.ClearWreckage:
                    return host is ITileAssemblyHost wreckageHost && wreckageHost.TryClearWreckage(step, actorHand);

                default:
                    return false;
            }
        }
    }
}
