using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// The NPCs an admin can spawn by name (<c>spawnnpc carp</c>). One asset, <c>Assets/Resources/NpcCatalog.asset</c>,
    /// written by the NPC prefab recipe; each prefab must also be in FishNet's DefaultPrefabObjects.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/NPC/NPC Catalog", fileName = nameof(NpcCatalog))]
    public sealed class NpcCatalog : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("What an admin types: spawnnpc <id>.")]
            public string Id;

            public NpcActor Prefab;
        }

        [SerializeField]
        private List<Entry> _entries = new();

        private static NpcCatalog _instance;

        [NonSerialized]
        private List<(string Id, string Name)> _palette;

        public static NpcCatalog Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<NpcCatalog>(nameof(NpcCatalog));
                }

                return _instance;
            }
        }

        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>
        /// The map editor's Creatures palette: each id with its profile's name in title case ("space carp" → "Space Carp").
        /// </summary>
        public IReadOnlyList<(string Id, string Name)> PaletteCreatures
        {
            get
            {
                if (_palette == null)
                {
                    _palette = new List<(string Id, string Name)>(_entries.Count);
                    foreach (Entry entry in _entries)
                    {
                        string name = entry.Prefab != null && entry.Prefab.Profile != null ? entry.Prefab.Profile.DisplayName : null;
                        _palette.Add((entry.Id, string.IsNullOrWhiteSpace(name) ? entry.Id : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name)));
                    }
                }

                return _palette;
            }
        }

        public bool TryGet(string id, out NpcActor prefab)
        {
            foreach (Entry entry in _entries)
            {
                if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase) && entry.Prefab != null)
                {
                    prefab = entry.Prefab;
                    return true;
                }
            }

            prefab = null;
            return false;
        }

        /// <summary>Editor: the recipe sets the catalog's entries.</summary>
        public void SetEntries(IEnumerable<Entry> entries)
        {
            _entries = new List<Entry>(entries);
            _palette = null;
        }
    }
}
