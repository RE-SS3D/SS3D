using System.Collections.Generic;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Every construction rule, as one reviewable table (D4 of 2026-11_construction-mvp1). Timings follow
    /// construction.md §10 feel targets; costs are first guesses for the balancing pass. Move to SO assets
    /// if balancing needs the Inspector.
    /// </summary>
    public static class ConstructionRecipes
    {
        public static readonly IReadOnlyList<ConstructionRule> Rules = new[]
        {
            // Floors and hull (S2)
            new ConstructionRule
            {
                Step = ConstructionStep.PlacePlating, GenericName = "ConstructionPlacePlating", Verb = "Patch hull",
                Input = ConstructionInput.SteelSheet, Target = ConstructionTargetKind.HullHole, Layer = TileLayer.Plenum,
                Cost = 1, Seconds = 3f, Outcome = ConstructionOutcome.Place, ResultName = ConstructionNames.Plenum,
                IsCellAction = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.PlaceFloorTile, GenericName = "ConstructionPlaceFloorTile", Verb = "Lay floor tile",
                Input = ConstructionInput.FloorTile, Target = ConstructionTargetKind.BarePlating, Layer = TileLayer.Turf,
                Cost = 1, Seconds = 1f, Outcome = ConstructionOutcome.Place, ResultName = ConstructionNames.FloorTurf,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.PryFloorTile, GenericName = "ConstructionPryTile", Verb = "Pry tile",
                Input = ConstructionInput.Crowbar, Target = ConstructionTargetKind.FloorTurf, Layer = TileLayer.Turf,
                Seconds = 1f, Outcome = ConstructionOutcome.Remove,
                // A damaged tile is replaced by prying it up and laying a new one; a Cracked one is scrap.
                ReturnItemName = ConstructionNames.FloorTileItem, ReturnCount = 1, NoReturnWhenCracked = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.RepairPlating, GenericName = "ConstructionRepairPlating", Verb = "Repair",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.DamagedPlenum, Layer = TileLayer.Plenum,
                Seconds = 4f, Outcome = ConstructionOutcome.Repair,
            },

            // Weld repair (S3)
            new ConstructionRule
            {
                Step = ConstructionStep.RepairStructure, GenericName = "ConstructionRepairStructure", Verb = "Repair",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.DamagedStructure, Layer = TileLayer.Turf,
                Seconds = 4f, Outcome = ConstructionOutcome.Repair,
            },

            // Girder ladder and windows (S4). Girder to sealed is about 15 s across three steps (§10).
            new ConstructionRule
            {
                Step = ConstructionStep.PlaceGirder, GenericName = "ConstructionPlaceGirder", Verb = "Construct girder",
                Input = ConstructionInput.SteelSheet, Target = ConstructionTargetKind.ClearFloor, Layer = TileLayer.Turf,
                Cost = 2, Seconds = 5f, Outcome = ConstructionOutcome.Place, ResultName = ConstructionNames.Girder,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.PlateGirder, GenericName = "ConstructionPlateGirder", Verb = "Plate girder",
                Input = ConstructionInput.SteelSheet, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.Girder,
                Layer = TileLayer.Turf, Cost = 2, Seconds = 5f, Outcome = ConstructionOutcome.Replace,
                ResultName = ConstructionNames.GirderPlated,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.WeldPlated, GenericName = "ConstructionWeldSeams", Verb = "Weld seams",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.GirderPlated,
                Layer = TileLayer.Turf, Seconds = 5f, Outcome = ConstructionOutcome.Replace, ResultName = ConstructionNames.Wall,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.GlazeGirder, GenericName = "ConstructionGlazeGirder", Verb = "Fit pane",
                Input = ConstructionInput.GlassSheet, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.Girder,
                Layer = TileLayer.Turf, Cost = 2, Seconds = 7f, Outcome = ConstructionOutcome.Replace,
                ResultName = ConstructionNames.Window,
            },
            // A dual-grid window whose glass broke stands as its empty frame (WindowFrameRules): glazing it is the girder's
            // step, at the girder's cost, and gives the window back. It names the classic window, which a tagged map (the
            // only one with frames) builds as its dual-grid one (ExperimentalWallRules.ForMap). The reinforced frame takes no
            // glass, since no step builds a reinforced window; it is cut away instead (DismantleFrameReinforced).
            new ConstructionRule
            {
                Step = ConstructionStep.GlazeFrame, GenericName = "ConstructionGlazeFrame", Verb = "Fit pane",
                Input = ConstructionInput.GlassSheet, Target = ConstructionTargetKind.NamedTile, TargetName = WindowFrameRules.Frame,
                Layer = TileLayer.Turf, Cost = 2, Seconds = 7f, Outcome = ConstructionOutcome.Replace,
                ResultName = ConstructionNames.Window,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.ClearWreckage, GenericName = "ConstructionClearWreckage", Verb = "Clear wreckage",
                Input = ConstructionInput.Crowbar, Target = ConstructionTargetKind.Wreckage, Layer = TileLayer.Turf,
                Seconds = 3f, Outcome = ConstructionOutcome.ClearWreckage,
                ReturnItemName = ConstructionNames.SteelSheetItem, ReturnCount = 2,
            },

            // Deconstruction (S5): the ladder backwards, from Intact only, about twice the build time,
            // never on reinforced (§9). No debris.
            new ConstructionRule
            {
                Step = ConstructionStep.CutSeams, GenericName = "ConstructionCutSeams", Verb = "Cut seams",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.Wall,
                Layer = TileLayer.Turf, Seconds = 10f, Outcome = ConstructionOutcome.Replace,
                ResultName = ConstructionNames.GirderPlated, RequiresIntact = true, RefusesReinforced = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.PullPlate, GenericName = "ConstructionPullPlate", Verb = "Pull plate",
                Input = ConstructionInput.Crowbar, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.GirderPlated,
                Layer = TileLayer.Turf, Seconds = 10f, Outcome = ConstructionOutcome.Replace, ResultName = ConstructionNames.Girder,
                ReturnItemName = ConstructionNames.SteelSheetItem, ReturnCount = 2, RequiresIntact = true, RefusesReinforced = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.LiftPane, GenericName = "ConstructionLiftPane", Verb = "Lift pane",
                Input = ConstructionInput.Crowbar, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.Window,
                Layer = TileLayer.Turf, Seconds = 14f, Outcome = ConstructionOutcome.Replace, ResultName = ConstructionNames.Girder,
                ReturnItemName = ConstructionNames.GlassSheetItem, ReturnCount = 2, RequiresIntact = true, RefusesReinforced = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.DismantleFrame, GenericName = "ConstructionDismantleFrame", Verb = "Dismantle frame",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.NamedTile, TargetName = WindowFrameRules.Frame,
                Layer = TileLayer.Turf, Seconds = 10f, Outcome = ConstructionOutcome.Remove,
                ReturnItemName = ConstructionNames.SteelSheetItem, ReturnCount = 2, RequiresIntact = true, RefusesReinforced = true,
            },
            // The one step on a reinforced tile (owner, 2026-12-06, review of #1639): a shot-out reinforced window's empty
            // frame is wreckage, not a reinforced wall, and nothing else seals the breach it leaves. Like cutting the
            // grille a broken /tg/ reinforced window leaves; the engineer then builds a plain window from a girder.
            new ConstructionRule
            {
                Step = ConstructionStep.DismantleFrameReinforced, GenericName = "ConstructionDismantleFrameReinforced",
                Verb = "Dismantle frame", Input = ConstructionInput.Welder, Target = ConstructionTargetKind.NamedTile,
                TargetName = WindowFrameRules.FrameReinforced, Layer = TileLayer.Turf, Seconds = 20f,
                Outcome = ConstructionOutcome.Remove, ReturnItemName = ConstructionNames.SteelSheetItem, ReturnCount = 2,
                RequiresIntact = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.DismantleGirder, GenericName = "ConstructionDismantleGirder", Verb = "Dismantle girder",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.Girder,
                Layer = TileLayer.Turf, Seconds = 10f, Outcome = ConstructionOutcome.Remove,
                ReturnItemName = ConstructionNames.SteelSheetItem, ReturnCount = 2, RequiresIntact = true, RefusesReinforced = true,
            },

            // Machine frames (construction.md §9a): girder stays the plain click (priority 35), frame is second on the radial (34).
            new ConstructionRule
            {
                Step = ConstructionStep.BuildMachineFrame, GenericName = "ConstructionBuildMachineFrame", Verb = "Build machine frame",
                Input = ConstructionInput.SteelSheet, Target = ConstructionTargetKind.ClearFloor, Layer = TileLayer.FurnitureBase,
                Cost = 5, Seconds = 2.5f, Outcome = ConstructionOutcome.Place, ResultName = ConstructionNames.AssemblyFrame,
                Priority = 34, FacesBuilder = true,
            },
            new ConstructionRule
            {
                Step = ConstructionStep.WeldMachineFrame, GenericName = "ConstructionWeldMachineFrame", Verb = "Weld apart",
                Input = ConstructionInput.Welder, Target = ConstructionTargetKind.NamedTile, TargetName = ConstructionNames.AssemblyFrame,
                Layer = TileLayer.FurnitureBase, Seconds = 2f, Outcome = ConstructionOutcome.Remove,
                ReturnItemName = ConstructionNames.SteelSheetItem, ReturnCount = 5, RequiresIntact = false,
            },
        };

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

        public static ConstructionRule Get(ConstructionStep step)
        {
            for (int i = 0; i < Rules.Count; i++)
            {
                if (Rules[i].Step == step)
                {
                    return Rules[i];
                }
            }

            return null;
        }

        /// <summary>Rules this input can run, in table order. Cell actions or object steps only.</summary>
        public static void ForInput(ConstructionInput input, bool cellActions, List<ConstructionRule> into)
        {
            into.Clear();
            for (int i = 0; i < Rules.Count; i++)
            {
                ConstructionRule rule = Rules[i];
                if (rule.Input == input && rule.IsCellAction == cellActions)
                {
                    into.Add(rule);
                }
            }
        }

        /// <summary>Every catalog name the table refers to, for the resolve-all test.</summary>
        public static IEnumerable<string> ReferencedNames()
        {
            foreach (ConstructionRule rule in Rules)
            {
                if (!string.IsNullOrEmpty(rule.TargetName)) yield return rule.TargetName;
                if (!string.IsNullOrEmpty(rule.ResultName))
                {
                    yield return rule.ResultName;

                    // A map tagged experimental_walls builds the dual-grid counterpart instead.
                    string dualGrid = ExperimentalWallRules.ForMap(rule.ResultName, experimentalWallsMap: true);
                    if (dualGrid != rule.ResultName) yield return dualGrid;
                }
                if (!string.IsNullOrEmpty(rule.ReturnItemName)) yield return rule.ReturnItemName;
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
    }
}
