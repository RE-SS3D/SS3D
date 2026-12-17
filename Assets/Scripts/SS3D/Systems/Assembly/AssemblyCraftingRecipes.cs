using System.Collections.Generic;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Declarative item-on-item and material stack conversion recipes (/tg/ <c>sheet_types.dm</c>,
    /// <c>rods.dm</c>, <c>glass.dm</c>, <c>log.dm</c>, and makeshift spear). Concatenated into
    /// <see cref="AssemblyRecipes.Steps"/>.
    /// </summary>
    public static class AssemblyCraftingRecipes
    {
        public static readonly IReadOnlyList<AssemblyStepRule> Steps = new[]
        {
            // In-hand material stack conversions (right-click held stack -> Build / Materials).
            new AssemblyStepRule
            {
                GenericName = "AssemblyCraftSteelRods",
                Verb = "Steel rods (x2)",
                FromNode = AssemblyNodes.SteelSheet,
                Requirement = AssemblyRequirementKind.SelfStack,
                HostConsumeCount = 1,
                ResultCount = 2,
                AllowSelfTarget = true,
                MenuOnly = true,
                Seconds = 0.5f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.SteelRod,
                CategoryPath = AssemblyRadialCategories.BuildMaterials,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyCraftFloorTiles",
                Verb = "Floor tiles (x4)",
                FromNode = AssemblyNodes.SteelSheet,
                Requirement = AssemblyRequirementKind.SelfStack,
                HostConsumeCount = 1,
                ResultCount = 4,
                AllowSelfTarget = true,
                MenuOnly = true,
                Seconds = 0.5f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.FloorTileItem,
                CategoryPath = AssemblyRadialCategories.BuildMaterials,
                Priority = 35,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyCraftWoodFloorTiles",
                Verb = "Wood tiles (x4)",
                FromNode = AssemblyNodes.WoodPlank,
                Requirement = AssemblyRequirementKind.SelfStack,
                HostConsumeCount = 1,
                ResultCount = 4,
                AllowSelfTarget = true,
                MenuOnly = true,
                Seconds = 0.5f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.FloorTileWood,
                CategoryPath = AssemblyRadialCategories.BuildMaterials,
                Priority = 35,
            },

            // Reverse steel rod conversion (/tg/ rods.dm welder_act: 2 rods + welder -> 1 steel sheet; exact 1:2 conservation).
            new AssemblyStepRule
            {
                GenericName = "AssemblyWeldRodsToSteel",
                Verb = "Weld steel sheet",
                FromNode = AssemblyNodes.SteelRod,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Welder,
                HostConsumeCount = 2,
                ResultCount = 1,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.SteelSheet,
                UsesWorkCue = true,
                Priority = 36,
            },

            // Reinforced glass (/tg/ glass.dm: 1 glass sheet + 1 steel rod -> 1 reinforced glass sheet; works either way).
            new AssemblyStepRule
            {
                GenericName = "AssemblyReinforceGlassWithRod",
                Verb = "Reinforce glass",
                FromNode = AssemblyNodes.GlassSheet,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.SteelRod,
                Count = 1,
                HostConsumeCount = 1,
                ResultCount = 1,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.GlassReinforcedSheet,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyReinforceRodWithGlass",
                Verb = "Reinforce glass",
                FromNode = AssemblyNodes.SteelRod,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.GlassSheet,
                Count = 1,
                HostConsumeCount = 1,
                ResultCount = 1,
                Seconds = 1f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.GlassReinforcedSheet,
                Priority = 36,
            },

            // Wood log -> 2 wooden planks with a hatchet (/tg/ grown/log).
            new AssemblyStepRule
            {
                GenericName = "AssemblyChopWoodLog",
                Verb = "Chop into planks",
                FromNode = AssemblyNodes.WoodLog,
                Requirement = AssemblyRequirementKind.Tool,
                Tool = AssemblyToolKind.Hatchet,
                HostConsumeCount = 1,
                ResultCount = 2,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.CraftStack,
                ResultAssetName = AssemblyNames.WoodPlank,
                Priority = 36,
            },

            // Hand-assembled makeshift spear (crafting.md §2a, decision 22).
            new AssemblyStepRule
            {
                GenericName = "AssemblyWireRod",
                Verb = "Wrap with cable",
                FromNode = AssemblyNodes.SteelRod,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.ElectricalCable,
                Count = AssemblyRecipes.SpearCableCount,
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

            // The Cleanbot (bots.md §4, /tg/ construction.dm): a proximity sensor on an empty bucket, then a robot arm.
            new AssemblyStepRule
            {
                GenericName = "AssemblyCleanbotSensor",
                Verb = "Add proximity sensor",
                FromNode = AssemblyNodes.Bucket,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.ProximitySensor,
                Count = 1,
                RequiresEmptyStorage = true,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.ConsumeAndBecome,
                ResultAssetName = AssemblyNames.CleanbotAssembly,
                Priority = 36,
            },
            new AssemblyStepRule
            {
                GenericName = "AssemblyCleanbotArm",
                Verb = "Add robot arm",
                FromNode = AssemblyNodes.CleanbotAssembly,
                Requirement = AssemblyRequirementKind.Item,
                ItemAssetName = AssemblyNames.RobotArm,
                Count = 1,
                Seconds = 2f,
                Outcome = AssemblyOutcomeKind.BecomeThing,
                ResultAssetName = AssemblyNames.Cleanbot,
                Priority = 36,
            },
        };
    }
}
