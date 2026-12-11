using System;
using System.Collections.Generic;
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
        }
    }
}
