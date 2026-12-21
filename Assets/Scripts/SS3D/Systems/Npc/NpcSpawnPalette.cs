using SS3D.Systems.Tile.MapEditor;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Hands the NPC catalog's creatures and their icons to the map editor's Creatures palette
    /// (<see cref="MapEditorSpawnCatalog"/>), so a new creature reaches the palette through its catalog entry alone. Runs on load in players and in the editor, so
    /// EditMode tests see it too; the catalog itself is only read when the palette asks.
    /// </summary>
    public static class NpcSpawnPalette
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Register()
        {
            MapEditorSpawnCatalog.SetCreatureSource(Creatures);
            MapEditorSpawnCatalog.SetCreatureIconSource(id => NpcCatalog.Instance != null ? NpcCatalog.Instance.IconFor(id) : null);
        }

        private static IReadOnlyList<(string Id, string Name)> Creatures()
        {
            NpcCatalog catalog = NpcCatalog.Instance;
            return catalog != null ? catalog.PaletteCreatures : Array.Empty<(string Id, string Name)>();
        }
    }
}
