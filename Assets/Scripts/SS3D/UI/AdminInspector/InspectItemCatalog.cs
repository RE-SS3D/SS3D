#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// The spawnable items a search row lists, from this client's own Items database. Only the picked id goes to the server,
    /// which checks it against its own (Documents/architecture/2026-12_admin-inspector.md, Phase 4).
    /// </summary>
    internal static class InspectItemCatalog
    {
        internal readonly struct Entry
        {
            public Entry(string id, string name)
            {
                Id = id;
                Name = name;
            }

            public string Id { get; }
            public string Name { get; }
        }

        private static List<Entry> _all;

        /// <summary>Every item in the database, by name; read once.</summary>
        public static IReadOnlyList<Entry> All => _all ??= Load();

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            _all = null;
            return 0;
        }

        /// <summary>
        /// Up to <paramref name="max"/> entries for <paramref name="query"/>, best first: a name that starts with it, then a
        /// word of the name that does, then a name or id that contains it. Empty for an empty query.
        /// </summary>
        public static List<Entry> Search(IReadOnlyList<Entry> entries, string query, int max)
        {
            List<(int Rank, Entry Entry)> hits = new();
            string q = (query ?? string.Empty).Trim();
            if (q.Length == 0)
            {
                return new List<Entry>();
            }

            foreach (Entry entry in entries)
            {
                int rank = Rank(entry, q);
                if (rank >= 0)
                {
                    hits.Add((rank, entry));
                }
            }

            hits.Sort((x, y) => x.Rank != y.Rank ? x.Rank.CompareTo(y.Rank) : string.Compare(x.Entry.Name, y.Entry.Name, StringComparison.OrdinalIgnoreCase));
            List<Entry> found = new();
            for (int i = 0; i < hits.Count && i < max; i++)
            {
                found.Add(hits[i].Entry);
            }

            return found;
        }

        private static int Rank(Entry entry, string query)
        {
            if (entry.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (entry.Name.IndexOf(" " + query, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 1;
            }

            if (entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 2;
            }

            return entry.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ? 3 : -1;
        }

        private static List<Entry> Load()
        {
            List<Entry> entries = new();
            AssetDatabase database = Assets.GetDatabase(AssetDatabases.Items);
            if (database == null || database.Assets == null)
            {
                return entries;
            }

            foreach (KeyValuePair<string, UnityEngine.Object> pair in database.Assets)
            {
                Item item = pair.Value switch
                {
                    Item direct => direct,
                    GameObject go => go.GetComponent<Item>(),
                    _ => null,
                };
                if (item != null)
                {
                    entries.Add(new Entry(pair.Key, string.IsNullOrEmpty(item.Name) ? item.gameObject.name : item.Name));
                }
            }

            entries.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase));
            return entries;
        }
    }
}
