using System.Text;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Readable goods names for a vending machine, for items that only carry their prefab's name.
    /// </summary>
    public static class VendingProductNames
    {
        /// <summary>"SodaCanCola" → "Soda Can Cola", "SecurityIDCard" → "Security ID Card". Spaced names pass unchanged.</summary>
        public static string Spaced(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return string.Empty;
            }

            StringBuilder spaced = new(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                if (StartsWord(name, i))
                {
                    spaced.Append(' ');
                }

                spaced.Append(name[i]);
            }

            return spaced.ToString();
        }

        /// <summary>A capital after a small letter or digit, or the capital that ends a run of them ("IDCard" → "ID Card").</summary>
        private static bool StartsWord(string name, int index)
        {
            if (index == 0 || !char.IsUpper(name[index]))
            {
                return false;
            }

            char previous = name[index - 1];
            if (char.IsLower(previous) || char.IsDigit(previous))
            {
                return true;
            }

            return char.IsUpper(previous) && index + 1 < name.Length && char.IsLower(name[index + 1]);
        }
    }
}
