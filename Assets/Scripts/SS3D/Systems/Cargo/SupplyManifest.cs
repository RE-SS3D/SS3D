using System.Collections.Generic;
using System.Text;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Npc;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The manifest printed on a crate (cargo.md §5): its contents counted by item, in catalog order, e.g.
    /// "2× Medkit, 1× Health Scanner". The console shows the same line before you order.
    /// </summary>
    public static class SupplyManifest
    {
        public static string Describe(SupplyPack pack) => pack == null ? string.Empty
            : pack.Picks > 0 ? $"{pack.Picks} at random of: {string.Join(", ", Count(pack).ConvertAll(line => line.Key))}"
            : Describe(Count(pack));

        private static string Describe(List<KeyValuePair<string, int>> lines)
        {
            StringBuilder line = new();
            foreach (KeyValuePair<string, int> entry in lines)
            {
                if (line.Length > 0)
                {
                    line.Append(", ");
                }

                line.Append(entry.Value).Append("× ").Append(entry.Key);
            }

            return line.ToString();
        }

        /// <summary>All a pack brings, counted by readable name in catalog order: what a packing slip lists. Its creature comes last.</summary>
        public static List<KeyValuePair<string, int>> Count(SupplyPack pack) => Count(pack.Contents, pack.Creature);

        /// <summary>The same for <paramref name="contents"/> and the creature with this catalog id, if any.</summary>
        public static List<KeyValuePair<string, int>> Count(IReadOnlyList<ObjectAssetReference> contents, string creatureId)
        {
            List<KeyValuePair<string, int>> lines = Count(contents);
            if (!string.IsNullOrEmpty(creatureId))
            {
                NpcActor creature = null;
                NpcCatalog catalog = NpcCatalog.Instance;
                if (catalog != null)
                {
                    catalog.TryGet(creatureId, out creature);
                }

                lines.Add(new KeyValuePair<string, int>(creature != null ? creature.Profile.DisplayName : creatureId, 1));
            }

            return lines;
        }

        /// <summary>The contents counted by readable name, in catalog order.</summary>
        public static List<KeyValuePair<string, int>> Count(IReadOnlyList<ObjectAssetReference> contents)
        {
            List<KeyValuePair<string, int>> lines = new();
            if (contents == null)
            {
                return lines;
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

            foreach (string name in order)
            {
                lines.Add(new KeyValuePair<string, int>(name, counts[name]));
            }

            return lines;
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
