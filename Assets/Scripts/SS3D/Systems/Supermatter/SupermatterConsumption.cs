using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// What the crystal gains from what touches it (electricity.md §2, /tg/ <c>components/supermatter_crystal.dm</c>
    /// <c>dust_mob</c> and <c>consume</c>): a body is 800 matter, an item 70 per /tg/ weight class. Matter becomes power
    /// through <see cref="SupermatterModel.AddMatter"/>.
    /// </summary>
    public static class SupermatterConsumption
    {
        /// <summary>/tg/: <c>external_power_trickle += 800</c> for a dusted mob.</summary>
        public const float BodyMatter = 800f;

        /// <summary>/tg/: <c>external_power_trickle += 70 * w_class</c> for a consumed item.</summary>
        public const float MatterPerWeightClass = 70f;

        /// <summary>/tg/ <c>w_class</c> (1 tiny to 5 huge) for an SS3D size class.</summary>
        public static int WeightClass(SizeClass size) => (int)size + 1;

        public static float ItemMatter(SizeClass size) => MatterPerWeightClass * WeightClass(size);
    }
}
