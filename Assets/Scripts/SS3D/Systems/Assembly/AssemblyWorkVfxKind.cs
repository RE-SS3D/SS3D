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
        Metal = 1,
        Glass = 2,
        Wood = 3,
        Electronics = 4,
        Wiring = 5,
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
        /// </summary>
        public static AssemblyWorkVfxKind ClassifyVfx(AssemblyStepRule step, string heldItemAssetName = null,
            string targetAssetName = null)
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

            return AssemblyWorkVfxKind.Metal;
        }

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
