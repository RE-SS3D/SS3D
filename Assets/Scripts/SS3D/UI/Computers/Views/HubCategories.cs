using SS3D.Systems.Computers;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The Hub's categories, in its order, with the name and icon of each. /tg/'s names.</summary>
    internal static class HubCategories
    {
        public static readonly (ComputerAppCategory Category, string Name, string Icon)[] All =
        {
            (ComputerAppCategory.Syndicate, "Syndicate", "warning"),
            (ComputerAppCategory.DeviceTools, "Device tools", "device"),
            (ComputerAppCategory.Equipment, "Equipment", "card"),
            (ComputerAppCategory.Games, "Games", "puzzle"),
            (ComputerAppCategory.Records, "Security and records", "shield"),
            (ComputerAppCategory.Engineering, "Engineering", "power"),
            (ComputerAppCategory.Supply, "Supply", "crate"),
            (ComputerAppCategory.Science, "Science", "chip"),
        };

        public static string NameOf(ComputerAppCategory category)
        {
            foreach ((ComputerAppCategory candidate, string name, string _) in All)
            {
                if (candidate == category)
                {
                    return name;
                }
            }

            return "System";
        }
    }
}
