using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Declarative radial category paths for assembly recipes. Uses only the shared
    /// <see cref="RadialCategorySegment"/> metadata contract so <c>SS3D.Systems.Assembly</c>
    /// stays completely decoupled from the radial UI.
    /// <para>
    /// Root level exposes a single "Build" petal with the Construct icon; subsequent levels expose
    /// domain categories, furniture sub-groups (Seating, Lockers, Wardrobes, Utility), and leaf
    /// items with their rendered 3D item preview icons and names. Single-option categories collapse
    /// automatically in <c>RadialMenuTreeBuilder</c>.
    /// </para>
    /// </summary>
    public static class AssemblyRadialCategories
    {
        public static readonly RadialCategorySegment Build =
            new("assembly.build", "Build", InteractionIcons.Construct, 0);

        public static readonly RadialCategorySegment Structures =
            new("assembly.structures", "Structures", InteractionIcons.Reinforce, 10);

        public static readonly RadialCategorySegment Furniture =
            new("assembly.furniture", "Furniture", InteractionIcons.Sit, 20);

        public static readonly RadialCategorySegment Seating =
            new("assembly.furniture.seating", "Seating", InteractionIcons.Sit, 10);

        public static readonly RadialCategorySegment OfficeChairs =
            new("assembly.furniture.seating.office_chairs", "Office chairs", InteractionIcons.Sit, 10);

        public static readonly RadialCategorySegment Lockers =
            new("assembly.furniture.lockers", "Lockers", InteractionIcons.ContainerStore, 20);

        public static readonly RadialCategorySegment Wardrobes =
            new("assembly.furniture.lockers.wardrobes", "Wardrobes", InteractionIcons.ContainerStore, 20);

        public static readonly RadialCategorySegment WardrobesClassic =
            new("assembly.furniture.lockers.wardrobes.classic", "Classic", InteractionIcons.ContainerStore, 10);

        public static readonly RadialCategorySegment WardrobesBright =
            new("assembly.furniture.lockers.wardrobes.bright", "Bright", InteractionIcons.ContainerStore, 20);

        public static readonly RadialCategorySegment UtilityLockers =
            new("assembly.furniture.lockers.utility", "Utility", InteractionIcons.ContainerStore, 30);

        public static readonly RadialCategorySegment UtilityHazard =
            new("assembly.furniture.lockers.utility.hazard", "Hazard", InteractionIcons.ContainerStore, 10);

        public static readonly RadialCategorySegment UtilityGeneral =
            new("assembly.furniture.lockers.utility.general", "General", InteractionIcons.ContainerStore, 20);

        public static readonly RadialCategorySegment Machines =
            new("assembly.machines", "Machines", InteractionIcons.Configure, 30);

        public static readonly RadialCategorySegment Materials =
            new("assembly.materials", "Materials", InteractionIcons.Crafting, 40);

        public static readonly IReadOnlyList<RadialCategorySegment> BuildStructures = new[] { Build, Structures };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurniture = new[] { Build, Furniture };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureSeating = new[] { Build, Furniture, Seating };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureOfficeChairs = new[] { Build, Furniture, Seating, OfficeChairs };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureLockers = new[] { Build, Furniture, Lockers };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureWardrobesClassic = new[] { Build, Furniture, Lockers, Wardrobes, WardrobesClassic };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureWardrobesBright = new[] { Build, Furniture, Lockers, Wardrobes, WardrobesBright };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureUtilityHazard = new[] { Build, Furniture, Lockers, UtilityLockers, UtilityHazard };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureUtilityGeneral = new[] { Build, Furniture, Lockers, UtilityLockers, UtilityGeneral };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildMachines = new[] { Build, Machines };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildMaterials = new[] { Build, Materials };
    }
}
