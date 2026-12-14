using System.Collections.Generic;

namespace SS3D.Systems.Assembly
{
    public enum AssemblyRequirementKind : byte
    {
        Tool = 0,
        Item = 1,
        CircuitBoard = 2,
        BoardPart = 3,
    }

    public enum AssemblyOutcomeKind : byte
    {
        /// <summary>Stores the required item/board inside the host and moves to <see cref="AssemblyStepRule.NextNode"/>.</summary>
        TransitionAndStore = 0,

        /// <summary>Releases stored items from the host and moves to <see cref="AssemblyStepRule.NextNode"/>.</summary>
        ReleaseAndTransition = 1,

        /// <summary>Stores one or more missing board parts while staying on the current node.</summary>
        StorePart = 2,

        /// <summary>Replaces the host with the machine named by the host's installed board.</summary>
        BecomeBoardMachine = 3,

        /// <summary>Tears down a finished machine back into a bolted wired frame, releasing contents, board and parts.</summary>
        TeardownToWiredFrame = 4,

        /// <summary>Consumes the required held material and replaces the host with <see cref="AssemblyStepRule.ResultAssetName"/>.</summary>
        ConsumeAndBecome = 5,
    }

    /// <summary>One required component on a circuit board's parts list.</summary>
    public readonly struct AssemblyPartRequirement
    {
        public readonly string AssetName;
        public readonly int Count;

        public AssemblyPartRequirement(string assetName, int count)
        {
            AssetName = assetName;
            Count = count;
        }
    }

    /// <summary>What machine a circuit board builds and which parts it needs (in any order).</summary>
    public sealed class AssemblyBoardRecipe
    {
        public string BoardAssetName { get; init; }
        public string MachineAssetName { get; init; }
        public string DisplayName { get; init; }
        public IReadOnlyList<AssemblyPartRequirement> Parts { get; init; }
    }

    /// <summary>One edge of the assembly recipe graph: (node, requirement, seconds, outcome).</summary>
    public sealed class AssemblyStepRule
    {
        /// <summary>Stable RPC identifier. Never a display string.</summary>
        public string GenericName { get; init; }

        /// <summary>Default radial verb.</summary>
        public string Verb { get; init; }

        /// <summary>Graph node this step leaves.</summary>
        public string FromNode { get; init; }

        public AssemblyRequirementKind Requirement { get; init; }

        public AssemblyToolKind Tool { get; init; }

        public string ItemAssetName { get; init; }

        /// <summary>Required count for <see cref="AssemblyRequirementKind.Item"/> steps.</summary>
        public int Count { get; init; }

        /// <summary>
        /// True when one action inserts <c>min(held, missing)</c> (board parts).
        /// False when the full <see cref="Count"/> must be held at once (5 cable, 15 cable, board, shard).
        /// </summary>
        public bool AllowPartial { get; init; }

        /// <summary>Duration in seconds; 0 executes immediately without a timer.</summary>
        public float Seconds { get; init; }

        public bool RequiresAllParts { get; init; }

        public bool RequiresAnchored { get; init; }

        public bool RequiresPanelOpen { get; init; }

        public AssemblyOutcomeKind Outcome { get; init; }

        public string NextNode { get; init; }

        public string ResultAssetName { get; init; }

        public string ReleaseAssetName { get; init; }

        public int ReleaseCount { get; init; }

        public bool ReleaseBoardAndParts { get; init; }
    }
}
