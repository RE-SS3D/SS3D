using System.Collections.Generic;
using SS3D.Systems.Assembly;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Typed index into the tile/construction steps of the unified <see cref="AssemblyRecipes.Steps"/> graph.
    /// Kept as a <c>byte</c> enum so <see cref="ConstructionPlacementSubSystem"/>'s hull-hole cell RPC keeps
    /// its compact wire format.
    /// </summary>
    public enum ConstructionStep : byte
    {
        PlacePlating = 0,
        PlaceFloorTile = 1,
        PryFloorTile = 2,
        RepairPlating = 3,
        RepairStructure = 4,
        PlaceGirder = 5,
        PlateGirder = 6,
        WeldPlated = 7,
        GlazeGirder = 8,
        ClearWreckage = 9,
        CutSeams = 10,
        PullPlate = 11,
        LiftPane = 12,
        DismantleGirder = 13,
        GlazeFrame = 14,
        DismantleFrame = 15,
        DismantleFrameReinforced = 16,
        BuildMachineFrame = 17,
        WeldMachineFrame = 18,
        LayCable = 19,
        ReinforceFloor = 20,
        TakeUpReinforcedFloor = 21,
    }

    /// <summary>
    /// Construction view over the unified <see cref="AssemblyRecipes.Steps"/> graph: holds no rule definitions
    /// of its own, only typed lookup by <see cref="ConstructionStep"/> and <see cref="NotDeconstructible"/> wall
    /// coverage notes.
    /// </summary>
    public static class ConstructionRecipes
    {
        private static readonly (ConstructionStep Step, string GenericName)[] StepMap =
        {
            (ConstructionStep.PlacePlating, "ConstructionPlacePlating"),
            (ConstructionStep.PlaceFloorTile, "ConstructionPlaceFloorTile"),
            (ConstructionStep.PryFloorTile, "ConstructionPryTile"),
            (ConstructionStep.RepairPlating, "ConstructionRepairPlating"),
            (ConstructionStep.RepairStructure, "ConstructionRepairStructure"),
            (ConstructionStep.PlaceGirder, "ConstructionPlaceGirder"),
            (ConstructionStep.PlateGirder, "ConstructionPlateGirder"),
            (ConstructionStep.WeldPlated, "ConstructionWeldSeams"),
            (ConstructionStep.GlazeGirder, "ConstructionGlazeGirder"),
            (ConstructionStep.GlazeFrame, "ConstructionGlazeFrame"),
            (ConstructionStep.ClearWreckage, "ConstructionClearWreckage"),
            (ConstructionStep.CutSeams, "ConstructionCutSeams"),
            (ConstructionStep.PullPlate, "ConstructionPullPlate"),
            (ConstructionStep.LiftPane, "ConstructionLiftPane"),
            (ConstructionStep.DismantleFrame, "ConstructionDismantleFrame"),
            (ConstructionStep.DismantleFrameReinforced, "ConstructionDismantleFrameReinforced"),
            (ConstructionStep.DismantleGirder, "ConstructionDismantleGirder"),
            (ConstructionStep.BuildMachineFrame, "ConstructionBuildMachineFrame"),
            (ConstructionStep.WeldMachineFrame, "ConstructionWeldMachineFrame"),
            (ConstructionStep.LayCable, "ConstructionLayCable"),
            (ConstructionStep.ReinforceFloor, "ConstructionReinforceFloor"),
            (ConstructionStep.TakeUpReinforcedFloor, "ConstructionTakeUpReinforcedFloor"),
        };

        private static readonly AssemblyStepRule[] ConstructionRules = BuildRules();

        /// <summary>All construction steps, read straight from <see cref="AssemblyRecipes.Steps"/>.</summary>
        public static IReadOnlyList<AssemblyStepRule> Rules => ConstructionRules;

        /// <summary>
        /// Wall tiles that are not reinforced yet have no deconstruction rule, each with why. The dual-grid wall and
        /// window are on the ladder under their classic names (<see cref="ExperimentalWallRules.ClassicFor"/>); the
        /// experimental glass panel is not. <c>ConstructionCoverageTests</c> fails for a new wall tile that is neither
        /// on the ladder, reinforced, nor listed here.
        /// </summary>
        public static readonly (string Tile, string Reason)[] NotDeconstructible =
        {
            (GlassPanelRules.GlassPanel, "Experimental glass panel: taking it off its grille is not built yet, and no step builds one"),
            (GlassPanelRules.Set, "The map editor's glass + grille set: placing it places the glass panel and the grille, so it never stands in a round"),
        };

        public static AssemblyStepRule Get(ConstructionStep step)
        {
            for (int i = 0; i < StepMap.Length; i++)
            {
                if (StepMap[i].Step == step)
                {
                    return AssemblyRecipes.GetByGenericName(StepMap[i].GenericName);
                }
            }

            return null;
        }

        public static bool TryGetStep(AssemblyStepRule rule, out ConstructionStep step)
        {
            if (rule != null)
            {
                for (int i = 0; i < StepMap.Length; i++)
                {
                    if (StepMap[i].GenericName == rule.GenericName)
                    {
                        step = StepMap[i].Step;
                        return true;
                    }
                }
            }

            step = default;
            return false;
        }

        /// <summary>Construction rules this input can run, in table order. Cell actions or object steps only.</summary>
        public static void ForInput(ConstructionInput input, bool cellActions, List<AssemblyStepRule> into)
        {
            into.Clear();
            for (int i = 0; i < ConstructionRules.Length; i++)
            {
                AssemblyStepRule rule = ConstructionRules[i];
                if (rule != null && rule.IsCellAction == cellActions && ConstructionInputs.MatchesStep(input, rule))
                {
                    into.Add(rule);
                }
            }
        }

        /// <summary>Every catalog name the construction steps refer to, for the resolve-all test.</summary>
        public static IEnumerable<string> ReferencedNames()
        {
            foreach (AssemblyStepRule rule in ConstructionRules)
            {
                if (rule == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(rule.ResultAssetName))
                {
                    yield return rule.ResultAssetName;

                    // A map tagged experimental_walls builds the dual-grid counterpart instead.
                    string dualGrid = ExperimentalWallRules.ForMap(rule.ResultAssetName, experimentalWallsMap: true);
                    if (dualGrid != rule.ResultAssetName) yield return dualGrid;
                }

                if (!string.IsNullOrEmpty(rule.ReturnAssetName)) yield return rule.ReturnAssetName;
            }

            yield return ConstructionNames.SteelSheetItem;
            yield return ConstructionNames.GlassSheetItem;
            yield return ConstructionNames.FloorTileItem;
            foreach ((string turf, string item, string _, bool _) in ConstructionFloorTiles.Kinds)
            {
                yield return turf;
                yield return item;
            }

            yield return ConstructionNames.WelderItem;
            yield return ConstructionNames.CrowbarItem;
        }

        private static AssemblyStepRule[] BuildRules()
        {
            AssemblyStepRule[] result = new AssemblyStepRule[StepMap.Length];
            for (int i = 0; i < StepMap.Length; i++)
            {
                result[i] = AssemblyRecipes.GetByGenericName(StepMap[i].GenericName);
            }

            return result;
        }
    }
}
