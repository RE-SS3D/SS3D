using System;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Material flavor for construction/assembly work smoke and sprite debris bursts.
    /// Packed as a single byte across work-cue RPCs.
    /// </summary>
    public enum AssemblyWorkVfxKind : byte
    {
        None = 0,

        /// <summary>Plain steel: sheet scraps, no hardware.</summary>
        Metal = 1,
        Glass = 2,
        Wood = 3,
        Electronics = 4,
        Wiring = 5,

        /// <summary>Steel with a mechanism in it: plates, bolts, nuts, gears and springs.</summary>
        Machinery = 6,
    }

    /// <summary>
    /// Pure rules for assembly/construction work feedback: which steps hide the held consumable item
    /// in hand (never tools) and which particle material flavor each step emits.
    /// </summary>
    public static class AssemblyWorkCueClassifier
    {
        /// <summary>
        /// True only for timed steps that consume a material/part/board/tile from hand.
        /// Tools (welder, crowbar, wirecutters, screwdriver, wrench) always stay visible.
        /// </summary>
        public static bool ShouldHideHeldItem(AssemblyStepRule step) =>
            step != null && step.Seconds > 0f && step.ConsumesMaterial;

        /// <summary>
        /// Picks the particle flavor for <paramref name="step"/>, optionally refined by the held item or
        /// target floor/tile asset name (e.g. wood floor tiles, glass vs cable board parts).
        /// <paramref name="mechanism"/> says the thing worked on has one (<see cref="IAssemblyHost.HasMechanism"/>).
        /// </summary>
        public static AssemblyWorkVfxKind ClassifyVfx(AssemblyStepRule step, string heldItemAssetName = null,
            string targetAssetName = null, bool mechanism = false)
        {
            if (step == null)
            {
                return AssemblyWorkVfxKind.None;
            }

            if (step.Requirement == AssemblyRequirementKind.BoardPart && !string.IsNullOrEmpty(heldItemAssetName))
            {
                if (IsGlassAsset(heldItemAssetName))
                {
                    return AssemblyWorkVfxKind.Glass;
                }

                if (IsCableAsset(heldItemAssetName))
                {
                    return AssemblyWorkVfxKind.Wiring;
                }

                return AssemblyWorkVfxKind.Electronics;
            }

            if (step.Requirement == AssemblyRequirementKind.FloorTile)
            {
                return IsWoodAsset(heldItemAssetName) ? AssemblyWorkVfxKind.Wood : AssemblyWorkVfxKind.Metal;
            }

            if (step.Outcome == AssemblyOutcomeKind.RemoveTile
                && string.Equals(step.ReturnAssetName, AssemblyNames.FloorTileItem, StringComparison.Ordinal))
            {
                return IsWoodAsset(targetAssetName) ? AssemblyWorkVfxKind.Wood : AssemblyWorkVfxKind.Metal;
            }

            if (IsCableAsset(step.ItemAssetName) || IsCableAsset(step.ReleaseAssetName))
            {
                return AssemblyWorkVfxKind.Wiring;
            }

            if (step.Requirement == AssemblyRequirementKind.CircuitBoard
                || step.Outcome is AssemblyOutcomeKind.BecomeBoardMachine or AssemblyOutcomeKind.TeardownToWiredFrame
                || step.ReleaseBoardAndParts)
            {
                return AssemblyWorkVfxKind.Electronics;
            }

            if (IsGlassAsset(step.ItemAssetName) || IsGlassAsset(step.ResultAssetName)
                || IsGlassAsset(step.ReturnAssetName) || IsGlassAsset(step.FromNode))
            {
                return AssemblyWorkVfxKind.Glass;
            }

            if (IsWoodAsset(step.ItemAssetName) || IsWoodAsset(step.ResultAssetName)
                || IsWoodAsset(step.ReturnAssetName) || IsWoodAsset(step.FromNode))
            {
                return AssemblyWorkVfxKind.Wood;
            }

            return mechanism || IsMachineFrameStep(step) ? AssemblyWorkVfxKind.Machinery : AssemblyWorkVfxKind.Metal;
        }

        /// <summary>
        /// Building or cutting apart a machine frame, which the step acts on as a floor cell with no host to ask.
        /// Wiring and boards are picked up before this.
        /// </summary>
        private static bool IsMachineFrameStep(AssemblyStepRule step) =>
            string.Equals(step.FromNode, AssemblyNodes.FrameEmpty, StringComparison.Ordinal)
            || string.Equals(step.ResultAssetName, AssemblyNames.AssemblyFrame, StringComparison.Ordinal);

        public static bool IsWoodAsset(string assetName) =>
            !string.IsNullOrEmpty(assetName)
            && (assetName.IndexOf("Wood", StringComparison.OrdinalIgnoreCase) >= 0
                || assetName.IndexOf("Poker", StringComparison.OrdinalIgnoreCase) >= 0
                || assetName.IndexOf("Carpet", StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool IsGlassAsset(string assetName) =>
            !string.IsNullOrEmpty(assetName)
            && (assetName.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(assetName, AssemblyNames.Window, StringComparison.Ordinal));

        private static bool IsCableAsset(string assetName) =>
            string.Equals(assetName, AssemblyNames.ElectricalCable, StringComparison.Ordinal);
    }
}
