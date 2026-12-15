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
    /// Root level exposes a single "Build" petal with the Construct icon; the next level exposes
    /// domain categories (Structures, Furniture, Machines, Materials) with appropriate icons,
    /// subcategories (such as Office chairs), and leaf items with their rendered item icons.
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

        public static readonly RadialCategorySegment OfficeChairs =
            new("assembly.furniture.office_chairs", "Office chairs", InteractionIcons.Sit, 50);

        public static readonly RadialCategorySegment Machines =
            new("assembly.machines", "Machines", InteractionIcons.Configure, 30);

        public static readonly RadialCategorySegment Materials =
            new("assembly.materials", "Materials", InteractionIcons.Crafting, 40);

        public static readonly IReadOnlyList<RadialCategorySegment> BuildStructures = new[] { Build, Structures };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurniture = new[] { Build, Furniture };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildFurnitureOfficeChairs = new[] { Build, Furniture, OfficeChairs };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildMachines = new[] { Build, Machines };
        public static readonly IReadOnlyList<RadialCategorySegment> BuildMaterials = new[] { Build, Materials };
    }
}
