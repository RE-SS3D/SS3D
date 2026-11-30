using System.Collections.Generic;
using System.Text;
using SS3D.Data.AssetDatabases;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The manifest printed on a crate (cargo.md §5): its contents counted by item, in catalog order, e.g.
    /// "2× Medkit, 1× Health Scanner". The console shows the same line before you order.
    /// </summary>
    public static class SupplyManifest
    {
        public static string Describe(SupplyPack pack) => pack == null ? string.Empty : Describe(pack.Contents);

        public static string Describe(IReadOnlyList<ObjectAssetReference> contents)
        {
            if (contents == null || contents.Count == 0)
            {
                return string.Empty;
            }

            List<string> order = new();
            Dictionary<string, int> counts = new();
            foreach (ObjectAssetReference reference in contents)
            {
                if (reference == null)
                {
                    continue;
                }

                string name = Readable(reference.name);
                if (!counts.TryGetValue(name, out int count))
                {
                    order.Add(name);
                }

                counts[name] = count + 1;
            }

            StringBuilder line = new();
            foreach (string name in order)
            {
                if (line.Length > 0)
                {
                    line.Append(", ");
                }

                line.Append(counts[name]).Append("× ").Append(name);
            }

            return line.ToString();
        }

        /// <summary>An asset name as words: "HealthScanner" → "Health Scanner", "M4Magazine" → "M4 Magazine".</summary>
        public static string Readable(string assetName)
        {
            if (string.IsNullOrEmpty(assetName))
            {
                return string.Empty;
            }

            StringBuilder words = new(assetName.Length + 4);
            for (int i = 0; i < assetName.Length; i++)
            {
                char c = assetName[i];
                if (c == '_')
                {
                    words.Append(' ');
                    continue;
                }

                if (i > 0 && char.IsUpper(c))
                {
                    char previous = assetName[i - 1];
                    bool nextLower = i + 1 < assetName.Length && char.IsLower(assetName[i + 1]);
                    if (char.IsLower(previous) || (char.IsLetterOrDigit(previous) && nextLower) || char.IsDigit(previous))
                    {
                        words.Append(' ');
                    }
                }

                words.Append(c);
            }

            return words.ToString();
        }
    }
}
