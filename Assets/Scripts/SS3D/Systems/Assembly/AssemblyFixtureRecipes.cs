using System.Collections.Generic;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// The conveyor belt, its lever, the door button and the glass pane, each built in one step from material in hand and
    /// taken apart with a crowbar, as /tg/ pries up a belt or a switch. A belt is two sheets, /tg/'s one and a half rounded up,
    /// and runs toward its builder. The belt and the lever carry the rest of /tg/'s rules themselves.
    /// </summary>
    public static class AssemblyFixtureRecipes
    {
        internal const int SheetsPerBelt = 2;

        public static readonly IReadOnlyList<AssemblyStepRule> Steps = new[]
        {
            // Below the furniture made of steel, whose steps count down from 33.
            new AssemblyStepRule
            {
                GenericName = "ConstructionBuildConveyorBelt",
                Verb = "Conveyor belt",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = SheetsPerBelt,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.ConveyorBelt,
                Layer = TileLayer.FurnitureBase,
                Priority = 9,
                Facing = AssemblyFacing.TowardBuilder,
                CategoryPath = AssemblyRadialCategories.BuildMachines,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionBuildConveyorLever",
                Verb = "Conveyor lever",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 1,
                NearbyItems = new[] { new AssemblyPartRequirement(AssemblyNames.ElectricalCable, 2) },
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.ConveyorLever,
                Layer = TileLayer.FurnitureBase,
                Priority = 8,
                Facing = AssemblyFacing.TowardBuilder,
                CategoryPath = AssemblyRadialCategories.BuildMachines,
            },

            // From the menu only: steel used on a wall by a plain click is no wish for a button.
            new AssemblyStepRule
            {
                GenericName = "ConstructionBuildDoorButton",
                Verb = "Door button",
                FromNode = AssemblyNodes.WallFace,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelSheet,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.DoorButton,
                Layer = TileLayer.WallMountHigh,
                Priority = 32,
                MenuOnly = true,
                Facing = AssemblyFacing.WallFace,
                CategoryPath = AssemblyRadialCategories.BuildMachines,
            },
            new AssemblyStepRule
            {
                GenericName = "ConstructionBuildGlassPane",
                Verb = "Glass pane",
                FromNode = AssemblyNodes.ClearFloor,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.GlassSheet,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.PlaceTile,
                ResultAssetName = AssemblyNames.GlassPane,
                Layer = TileLayer.GlassPane,
                Priority = 34,
                Facing = AssemblyFacing.ClickedSide,
                CategoryPath = AssemblyRadialCategories.BuildStructures,
            },

            Dismantle("AssemblyDismantleConveyorBelt", "Pry up belt", AssemblyNodes.ConveyorBelt, TileLayer.FurnitureBase, 4f, AssemblyNames.SteelSheet,
                SheetsPerBelt),
            Dismantle("AssemblyDismantleConveyorLever", "Pry up lever", AssemblyNodes.ConveyorLever, TileLayer.FurnitureBase, 0f, AssemblyNames.SteelSheet, 1,
                AssemblyNames.ElectricalCable, 2),
            Dismantle("AssemblyDismantleDoorButton", "Pry off button", AssemblyNodes.DoorButton, TileLayer.WallMountHigh, 2f, AssemblyNames.SteelSheet, 1),
            Dismantle("AssemblyDismantleGlassPane", "Lift out pane", AssemblyNodes.GlassPane, TileLayer.GlassPane, 4f, AssemblyNames.GlassSheet, 1),
        };

        private static AssemblyStepRule Dismantle(string genericName, string verb, string node, TileLayer layer, float seconds,
            string material, int count, string second = null, int secondCount = 0) => new()
        {
            GenericName = genericName,
            Verb = verb,
            FromNode = node,
            Requirement = AssemblyRequirementKind.Tool,
            Tool = AssemblyToolKind.Crowbar,
            Seconds = seconds,
            Outcome = AssemblyOutcomeKind.RemoveTile,
            Layer = layer,
            ReturnAssetName = material,
            ReturnCount = count,
            SecondaryReturnAssetName = second,
            SecondaryReturnCount = secondCount,
            NoReturnWhenCracked = layer == TileLayer.GlassPane,
        };
    }
}
