using System.Globalization;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the ordering console sends with an order as its one line of text: how many, then why.</summary>
    public static class CargoOrderText
    {
        public static string Write(int amount, string words) => amount.ToString(CultureInfo.InvariantCulture) + " " + words;

        /// <summary>One without a number is for one.</summary>
        public static (int Amount, string Words) Read(string text)
        {
            string[] parts = (text ?? string.Empty).Split(' ', 2);
            return int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount)
                ? (amount, parts.Length > 1 ? parts[1] : string.Empty)
                : (1, text ?? string.Empty);
        }
    }
}
