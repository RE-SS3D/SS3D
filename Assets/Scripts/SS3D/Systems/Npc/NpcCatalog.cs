#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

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

            [Tooltip("Other looks of the same creature (a brown rat beside the grey): each spawn picks one of Prefab and these at random.")]
            public NpcActor[] Variants;

            [Tooltip("Its row's glyph in the map editor's Creatures library. None: the tab's piranha.")]
            public VectorImage Icon;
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

        /// <summary>
        /// The prefab to spawn for <paramref name="id"/>: one of its looks at random (server only; no need to be
        /// repeatable), so a rat is grey or brown each time (/tg/ mouse <c>body_color</c>).
        /// </summary>
        public bool TryGet(string id, out NpcActor prefab)
        {
            foreach (Entry entry in _entries)
            {
                if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase) && entry.Prefab != null)
                {
                    int variants = entry.Variants?.Length ?? 0;
                    int pick = variants == 0 ? 0 : UnityEngine.Random.Range(0, variants + 1);
                    prefab = pick == 0 || entry.Variants[pick - 1] == null ? entry.Prefab : entry.Variants[pick - 1];
                    return true;
                }
            }

            prefab = null;
            return false;
        }

        /// <summary>The map editor glyph of <paramref name="id"/>'s entry; null when it has none or there's no such entry.</summary>
        public VectorImage IconFor(string id)
        {
            foreach (Entry entry in _entries)
            {
                if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Icon;
                }
            }

            return null;
        }

        /// <summary>Editor: the recipe sets the catalog's entries.</summary>
        public void SetEntries(IEnumerable<Entry> entries)
        {
            _entries = new List<Entry>(entries);
            _palette = null;
        }
    }
}
