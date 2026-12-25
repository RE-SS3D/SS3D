using System.Collections.Generic;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// The looks a device can have (pda.md §3). Each is a style class in the window's sheets, <c>pda-theme--</c> and its id,
    /// that sets the colours, font and background; a new one is a line here and that block.
    /// </summary>
    public static class ComputerThemes
    {
        public const string Default = "nanotrasen";

        private static readonly ComputerTheme[] Themes =
        {
            new(Default, "Nanotrasen"),
            new("dark", "Dark"),
            new("retro", "Retro"),
            new("terminal", "Terminal"),
        };

        public static IReadOnlyList<ComputerTheme> All => Themes;

        public static bool TryGet(int index, out ComputerTheme theme)
        {
            bool found = index >= 0 && index < Themes.Length;
            theme = found ? Themes[index] : Themes[0];
            return found;
        }
    }

    public readonly struct ComputerTheme
    {
        public ComputerTheme(string id, string displayName)
        {
            Id = id;
            DisplayName = displayName;
        }

        public string Id { get; }

        public string DisplayName { get; }
    }
}
