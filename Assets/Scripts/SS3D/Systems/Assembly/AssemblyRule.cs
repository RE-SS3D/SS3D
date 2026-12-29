using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    public enum AssemblyRequirementKind : byte
    {
        Tool = 0,
        Item = 1,
        CircuitBoard = 2,
        BoardPart = 3,
        /// <summary>Any stackable floor tile item (<see cref="AssemblyToolCheck.IsFloorTileAsset"/>).</summary>
        FloorTile = 4,
        /// <summary>Self-conversion on a held stack (e.g. steel sheet -> rods or floor tiles); consumes <see cref="AssemblyStepRule.HostConsumeCount"/> from the host stack.</summary>
        SelfStack = 5,
        /// <summary>
        /// Nothing in hand: the builder has every item of <see cref="AssemblyStepRule.NearbyItems"/> in a hand, carried or
        /// lying within <see cref="AssemblyNearby.Reach"/>, and all of them are used up.
        /// </summary>
        Nearby = 6,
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

        /// <summary>Places <see cref="AssemblyStepRule.ResultAssetName"/> (or matching floor turf) on a tile cell.</summary>
        PlaceTile = 6,

        /// <summary>Replaces a placed tile with <see cref="AssemblyStepRule.ResultAssetName"/>, carrying setup and optional returns.</summary>
        ReplaceTile = 7,

        /// <summary>Clears a placed tile from <see cref="AssemblyStepRule.Layer"/> and gives optional returns.</summary>
        RemoveTile = 8,

        /// <summary>Repairs a damaged/cracked placed tile back to Intact.</summary>
        RepairTile = 9,

        /// <summary>Clears turf wreckage on a tile cell and gives optional returns.</summary>
        ClearWreckage = 10,

        /// <summary>Consumes <see cref="AssemblyStepRule.HostConsumeCount"/> from an item stack (plus optional held input) and produces <see cref="AssemblyStepRule.ResultCount"/> of <see cref="AssemblyStepRule.ResultAssetName"/>.</summary>
        CraftStack = 11,

        /// <summary>The host is used up and a thing that isn't an item stands where it was (<see cref="AssemblySpawns"/>).</summary>
        BecomeThing = 12,
    }

    /// <summary>Which way a step turns what it places.</summary>
    public enum AssemblyFacing : byte
    {
        North = 0,

        /// <summary>Its front toward the builder.</summary>
        TowardBuilder = 1,

        /// <summary>On the side of the tile nearest where they clicked.</summary>
        ClickedSide = 2,

        /// <summary>On the face of a wall the builder stands straight in front of.</summary>
        WallFace = 3,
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

        /// <summary>
        /// /tg/'s <c>needs_anchored = FALSE</c>: the board goes into a loose frame, and the machine comes out as bolted as
        /// its frame was. Otherwise the frame must be bolted before the board goes in, and stays bolted while it is in.
        /// </summary>
        public bool FinishesLoose { get; init; }
    }

    /// <summary>One edge of the assembly recipe graph: (node, requirement, seconds, outcome).</summary>
    public sealed class AssemblyStepRule
    {
        /// <summary>Stable RPC identifier (the variant of <see cref="AssemblyStepInteraction"/>'s id). Never a display string.</summary>
        public string GenericName { get; init; }

        /// <summary>The body's gesture for the step: both hands at the work unless the step says otherwise.</summary>
        public InteractionClip Clip { get; init; } = InteractionClip.WallWork;

        /// <summary>Default radial verb / item display name.</summary>
        public string Verb { get; init; }

        /// <summary>Graph node this step leaves.</summary>
        public string FromNode { get; init; }

        public AssemblyRequirementKind Requirement { get; init; }

        public AssemblyToolKind Tool { get; init; }

        public string ItemAssetName { get; init; }

        /// <summary>Required count for <see cref="AssemblyRequirementKind.Item"/> steps.</summary>
        public int Count { get; init; }

        /// <summary>
        /// What the builder needs to hand besides the host (<see cref="AssemblyRequirementKind.Nearby"/>) or the held material
        /// (<see cref="AssemblyRequirementKind.Item"/>), counted in stack units.
        /// </summary>
        public IReadOnlyList<AssemblyPartRequirement> NearbyItems { get; init; }

        /// <summary>Units consumed from the target item stack on <see cref="AssemblyOutcomeKind.CraftStack"/> or <see cref="AssemblyOutcomeKind.ConsumeAndBecome"/>.</summary>
        public int HostConsumeCount { get; init; } = 1;

        /// <summary>Units produced on <see cref="AssemblyOutcomeKind.CraftStack"/>.</summary>
        public int ResultCount { get; init; } = 1;

        /// <summary>True for in-hand self-conversion steps where the held item is also the target host.</summary>
        public bool AllowSelfTarget { get; init; }

        /// <summary>True when this step must only run from the radial menu (never on plain click or Use key).</summary>
        public bool MenuOnly { get; init; }

        /// <summary>
        /// True when one action inserts <c>min(held, missing)</c> (board parts).
        /// False when the full <see cref="Count"/> must be held at once (5 cable, 15 cable, board, shard).
        /// </summary>
        public bool AllowPartial { get; init; }

        /// <summary>Duration in seconds; 0 executes immediately without a timer.</summary>
        public float Seconds { get; init; }

        /// <summary>Interaction priority. Assembly defaults to 36; construction steps sit at 35, secondary cell options sit below 35.</summary>
        public int Priority { get; init; } = AssemblyStepInteraction.StepPriority;

        /// <summary>Tile layer a tile/cell step acts on.</summary>
        public TileLayer Layer { get; init; }

        /// <summary>True only for empty-cell placement under a hologram ghost (hull holes).</summary>
        public bool IsCellAction { get; init; }

        /// <summary>True for tile steps that act on the cell under a hovered floor or plating.</summary>
        public bool ActsOnCell => !IsCellAction && FromNode is AssemblyNodes.BarePlating
            or AssemblyNodes.ClearFloor or AssemblyNodes.Wreckage;

        /// <summary>Which way a placed result is turned.</summary>
        public AssemblyFacing Facing { get; init; }

        public bool RequiresAllParts { get; init; }

        public bool RequiresAnchored { get; init; }

        public bool RequiresUnanchored { get; init; }

        public bool RequiresEmptyStorage { get; init; }

        public bool RequiresPanelOpen { get; init; }

        /// <summary>True when a door/lid (e.g. a locker) must be open before this step runs.</summary>
        public bool RequiresOpen { get; init; }

        /// <summary>True when a lockable object (e.g. a locker) must be unlocked before this step runs.</summary>
        public bool RequiresUnlocked { get; init; }

        /// <summary>True when no loose items may be resting on the furniture's surface (e.g. tables).</summary>
        public bool RequiresClearSurface { get; init; }

        /// <summary>Deconstruction runs from Intact and unpanelled only (construction.md §9).</summary>
        public bool RequiresIntact { get; init; }

        /// <summary>Reinforced walls and windows can be repaired but not taken apart.</summary>
        public bool RefusesReinforced { get; init; }

        /// <summary>A Cracked target yields no return item (e.g. a broken floor tile).</summary>
        public bool NoReturnWhenCracked { get; init; }

        /// <summary>
        /// Set on a step that never runs: it is offered to say what the target needs instead (an <c>ActionMessageKeys</c>
        /// key), as a crowbar on a reinforced floor.
        /// </summary>
        public string Refusal { get; init; }

        public AssemblyOutcomeKind Outcome { get; init; }

        public string NextNode { get; init; }

        public string ResultAssetName { get; init; }

        public string ReleaseAssetName { get; init; }

        public int ReleaseCount { get; init; }

        public bool ReleaseBoardAndParts { get; init; }

        /// <summary>Primary item handed back on completion of a tile Replace/Remove/ClearWreckage step.</summary>
        public string ReturnAssetName { get; init; }

        public int ReturnCount { get; init; }

        /// <summary>Optional second item stack returned on dismantling composite furniture (e.g. glass table -> glass + steel).</summary>
        public string SecondaryReturnAssetName { get; init; }

        public int SecondaryReturnCount { get; init; }

        /// <summary>When true, plays repeating welder sparks/hiss or crowbar scrape cues via <see cref="AssemblyToolAudio"/>.</summary>
        public bool UsesWorkCue { get; init; }

        /// <summary>Optional nested radial category path for client presentation; null leaves the verb at the root.</summary>
        public IReadOnlyList<RadialCategorySegment> CategoryPath { get; init; }

        /// <summary>Optional asset name whose rendered 3D preview icon represents this step on the radial wheel (defaults to <see cref="ResultAssetName"/>).</summary>
        public string PreviewIconAssetName { get; init; }

        /// <summary>True when this step consumes a material stack rather than keeping a tool.</summary>
        public bool ConsumesMaterial => Requirement is AssemblyRequirementKind.Item
            or AssemblyRequirementKind.CircuitBoard or AssemblyRequirementKind.BoardPart
            or AssemblyRequirementKind.FloorTile or AssemblyRequirementKind.SelfStack;
    }
}
