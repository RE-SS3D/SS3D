using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Construction
{
    /// <summary>The tools and materials of construction.md §2, and cable (electricity.md §3).</summary>
    public enum ConstructionInput : byte
    {
        Welder = 0,
        Crowbar = 1,
        SteelSheet = 2,
        GlassSheet = 3,
        FloorTile = 4,
        WoodPlank = 5,
        SteelRod = 6,
        Cable = 7,
        Wrench = 8,
    }

    public static class ConstructionInputs
    {
        /// <summary>Whether <paramref name="input"/> is spent by count (a material) rather than kept (a tool).</summary>
        public static bool IsMaterial(ConstructionInput input) => input is not (ConstructionInput.Welder or ConstructionInput.Crowbar or ConstructionInput.Wrench);

        /// <summary>Whether <paramref name="step"/> in the unified assembly graph takes <paramref name="input"/>.</summary>
        public static bool MatchesStep(ConstructionInput input, AssemblyStepRule step)
        {
            if (step == null)
            {
                return false;
            }

            return input switch
            {
                ConstructionInput.Welder => step.Requirement == AssemblyRequirementKind.Tool && step.Tool == AssemblyToolKind.Welder,
                ConstructionInput.Crowbar => step.Requirement == AssemblyRequirementKind.Tool && step.Tool == AssemblyToolKind.Crowbar,
                ConstructionInput.Wrench => step.Requirement == AssemblyRequirementKind.Tool && step.Tool == AssemblyToolKind.Wrench,
                ConstructionInput.SteelSheet => step.Requirement == AssemblyRequirementKind.Item && step.ItemAssetName == AssemblyNames.SteelSheet,
                ConstructionInput.GlassSheet => step.Requirement == AssemblyRequirementKind.Item && step.ItemAssetName == AssemblyNames.GlassSheet,
                ConstructionInput.FloorTile => step.Requirement == AssemblyRequirementKind.FloorTile,
                ConstructionInput.WoodPlank => step.Requirement == AssemblyRequirementKind.Item && step.ItemAssetName == AssemblyNames.WoodPlank,
                ConstructionInput.SteelRod => step.Requirement == AssemblyRequirementKind.Item && step.ItemAssetName == AssemblyNames.SteelRod,
                ConstructionInput.Cable => step.Requirement == AssemblyRequirementKind.Item && step.ItemAssetName == AssemblyNames.ElectricalCable,
                _ => false,
            };
        }

        /// <summary>The <see cref="ConstructionInput"/> corresponding to a construction <paramref name="step"/>.</summary>
        public static ConstructionInput InputOf(AssemblyStepRule step)
        {
            if (step == null)
            {
                return ConstructionInput.Welder;
            }

            return step.Requirement switch
            {
                AssemblyRequirementKind.Tool when step.Tool == AssemblyToolKind.Crowbar => ConstructionInput.Crowbar,
                AssemblyRequirementKind.Tool when step.Tool == AssemblyToolKind.Wrench => ConstructionInput.Wrench,
                AssemblyRequirementKind.Item when step.ItemAssetName == AssemblyNames.GlassSheet => ConstructionInput.GlassSheet,
                AssemblyRequirementKind.Item when step.ItemAssetName == AssemblyNames.WoodPlank => ConstructionInput.WoodPlank,
                AssemblyRequirementKind.Item when step.ItemAssetName == AssemblyNames.SteelRod => ConstructionInput.SteelRod,
                AssemblyRequirementKind.Item when step.ItemAssetName == AssemblyNames.ElectricalCable => ConstructionInput.Cable,
                AssemblyRequirementKind.Item => ConstructionInput.SteelSheet,
                AssemblyRequirementKind.FloorTile => ConstructionInput.FloorTile,
                _ => ConstructionInput.Welder,
            };
        }

        /// <summary>The construction input this held item provides, from its <see cref="ConstructionTool"/> or <see cref="ConstructionMaterial"/>.</summary>
        public static bool TryGet(Item item, out ConstructionInput input)
        {
            input = default;
            if (item == null)
            {
                return false;
            }

            if (item.TryGetComponent(out ConstructionTool tool))
            {
                input = tool.Input;
                return true;
            }

            if (item.TryGetComponent(out ConstructionMaterial material))
            {
                input = material.Input;
                return true;
            }

            return false;
        }

        public static string Label(ConstructionInput input) =>
            input switch
            {
                ConstructionInput.Welder => "welder",
                ConstructionInput.Crowbar => "crowbar",
                ConstructionInput.Wrench => "wrench",
                ConstructionInput.SteelSheet => "steel sheets",
                ConstructionInput.GlassSheet => "glass sheets",
                ConstructionInput.FloorTile => "floor tiles",
                ConstructionInput.WoodPlank => "wood planks",
                ConstructionInput.SteelRod => "steel rods",
                ConstructionInput.Cable => "cable",
                _ => input.ToString(),
            };
    }
}
