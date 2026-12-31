using System.Collections.Generic;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Declarative construction and deconstruction steps for freestanding furniture:
    /// material-driven steel, glass, wood, and poker table chains (/tg/ <c>table_frames.dm</c> +
    /// <c>tables_racks.dm</c>), concatenated with all declarative furniture families and variants
    /// from <see cref="AssemblyFurnitureFamilies"/>.
    /// </summary>
    public static class AssemblyFurnitureRecipes
    {
        public static readonly IReadOnlyList<AssemblyStepRule> TableSteps = new[]
        {
            // Steel table frame from 2 steel rods (/tg/ rods.dm + table_frames.dm).
            new AssemblyStepRule
            {
                GenericName = "AssemblyBuildSteelTableFrame",
                Verb = "Steel table frame",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelRod,
                Count = 2,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.TableFrameSteel,
                Layer = TileLayer.FurnitureBase,
                Priority = 35,
                Facing = AssemblyFacing.TowardBuilder,
                CategoryPath = AssemblyRadialCategories.BuildFurniture,
            },

            // Wooden table frame from 2 wood planks (/tg/ sheet_types.dm + table_frames.dm).
            new AssemblyStepRule
            {
                GenericName = "AssemblyBuildWoodTableFrame",
                Verb = "Wood table frame",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.WoodPlank,
                Count = 2,
                Seconds = 1.5f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.TableFrameWood,
                Layer = TileLayer.FurnitureBase,
                Priority = 35,
                Facing = AssemblyFacing.TowardBuilder,
                CategoryPath = AssemblyRadialCategories.BuildFurniture,
            },

            // Steel table reversible chain (2 steel rods + 1 steel or glass sheet).
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableAddSteelTop",
                Verb = "Add steel top",
                FromNode = AssemblyNodes.TableFrameSteel,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableSteel,
                Layer = TileLayer.FurnitureBase,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableAddGlassTop",
                Verb = "Add glass top",
                FromNode = AssemblyNodes.TableFrameSteel,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.GlassSheet,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableGlass,
                Layer = TileLayer.FurnitureBase,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyDismantleSteelTableFrame",
                Verb = "Dismantle frame",
                FromNode = AssemblyNodes.TableFrameSteel,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 3f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.SteelRod,
                ReturnCount = 2,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableRemoveSteelTop",
                Verb = "Remove tabletop",
                FromNode = AssemblyNodes.TableSteel,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Screwdriver,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableFrameSteel,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 1,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyDismantleSteelTable",
                Verb = "Dismantle table",
                FromNode = AssemblyNodes.TableSteel,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 4f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.SteelSheet,
                ReturnCount = 1,
                SecondaryReturnAssetName = AssemblyNames.SteelRod,
                SecondaryReturnCount = 2,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableRemoveGlassTop",
                Verb = "Remove glass top",
                FromNode = AssemblyNodes.TableGlass,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Screwdriver,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableFrameSteel,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.GlassSheet,
                ReturnCount = 1,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyDismantleGlassTable",
                Verb = "Dismantle table",
                FromNode = AssemblyNodes.TableGlass,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 4f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.GlassSheet,
                ReturnCount = 1,
                SecondaryReturnAssetName = AssemblyNames.SteelRod,
                SecondaryReturnCount = 2,
                RequiresClearSurface = true,
                Priority = 36,
            },

            // Wooden & poker table reversible chains (2 wood planks + 1 wood plank or 1 red carpet tile).
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableAddWoodTop",
                Verb = "Add wood top",
                FromNode = AssemblyNodes.TableFrameWood,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.WoodPlank,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableWood,
                Layer = TileLayer.FurnitureBase,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableAddPokerTop",
                Verb = "Add carpet top",
                FromNode = AssemblyNodes.TableFrameWood,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.FloorTileCarpet,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TablePoker,
                Layer = TileLayer.FurnitureBase,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyDismantleWoodTableFrame",
                Verb = "Dismantle frame",
                FromNode = AssemblyNodes.TableFrameWood,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 3f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.WoodPlank,
                ReturnCount = 2,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableRemoveWoodTop",
                Verb = "Remove tabletop",
                FromNode = AssemblyNodes.TableWood,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Screwdriver,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableFrameWood,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.WoodPlank,
                ReturnCount = 1,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyDismantleWoodTable",
                Verb = "Dismantle table",
                FromNode = AssemblyNodes.TableWood,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 4f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.WoodPlank,
                ReturnCount = 3,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyTableRemovePokerTop",
                Verb = "Remove carpet top",
                FromNode = AssemblyNodes.TablePoker,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Screwdriver,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ReplaceTile,
                ResultAssetName = AssemblyNames.TableFrameWood,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.FloorTileCarpet,
                ReturnCount = 1,
                RequiresClearSurface = true,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyDismantlePokerTable",
                Verb = "Dismantle table",
                FromNode = AssemblyNodes.TablePoker,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Wrench,
                Seconds = 4f,
                Outcome = AssemblyOutcomeKind.RemoveTile,
                Layer = TileLayer.FurnitureBase,
                ReturnAssetName = AssemblyNames.FloorTileCarpet,
                ReturnCount = 1,
                SecondaryReturnAssetName = AssemblyNames.WoodPlank,
                SecondaryReturnCount = 2,
                RequiresClearSurface = true,
                Priority = 36,
            },
        };

        public static readonly IReadOnlyList<AssemblyStepRule> Steps = BuildAllSteps();

        private static readonly Dictionary<string, (string Key, string Fallback, bool CheckClutter)> TableExamineHints =
            new(System.StringComparer.Ordinal)
            {
                [AssemblyNodes.TableFrameSteel] = (AssemblyExamineKeys.TableFrameSteelHint, AssemblyExamineKeys.TableFrameSteelHintFallback, false),
                [AssemblyNodes.TableFrameWood] = (AssemblyExamineKeys.TableFrameWoodHint, AssemblyExamineKeys.TableFrameWoodHintFallback, false),
                [AssemblyNodes.TableSteel] = (AssemblyExamineKeys.TableDeconstructHint, AssemblyExamineKeys.TableDeconstructHintFallback, true),
                [AssemblyNodes.TableGlass] = (AssemblyExamineKeys.TableDeconstructHint, AssemblyExamineKeys.TableDeconstructHintFallback, true),
                [AssemblyNodes.TableWood] = (AssemblyExamineKeys.TableDeconstructHint, AssemblyExamineKeys.TableDeconstructHintFallback, true),
                [AssemblyNodes.TablePoker] = (AssemblyExamineKeys.TableDeconstructHint, AssemblyExamineKeys.TableDeconstructHintFallback, true),
            };

        /// <summary>Declarative examine hint lookup for table frames and finished tables.</summary>
        public static bool TryGetTableExamineHint(string node, out string key, out string fallback, out bool checkClutter)
        {
            if (!string.IsNullOrEmpty(node) && TableExamineHints.TryGetValue(node, out var entry))
            {
                key = entry.Key;
                fallback = entry.Fallback;
                checkClutter = entry.CheckClutter;
                return true;
            }

            key = null;
            fallback = null;
            checkClutter = false;
            return false;
        }

        private static AssemblyStepRule[] BuildAllSteps()
        {
            List<AssemblyStepRule> all = new(TableSteps.Count + 64);
            all.AddRange(TableSteps);
            all.AddRange(AssemblyFurnitureFamilies.ExpandSteps());
            return all.ToArray();
        }
    }
}
