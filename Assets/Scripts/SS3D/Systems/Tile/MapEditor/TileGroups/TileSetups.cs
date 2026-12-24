using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>Turns and joins the saved setup of tile objects whose setup names grid sides (<see cref="IGridSidedSetup"/>).</summary>
    internal static class TileSetups
    {
        public static SavedSetupEntry[] Turn(TileObjectSo tile, SavedSetupEntry[] setup, int quarters)
        {
            if (quarters == 0 || setup == null || setup.Length == 0)
                return setup;

            SavedSetupEntry[] turned = (SavedSetupEntry[])setup.Clone();
            foreach (IGridSidedSetup sided in SidedOn(tile))
            {
                int index = IndexOf(turned, sided.SetupKey);
                if (index >= 0)
                    turned[index].json = sided.TurnSetup(turned[index].json, quarters);
            }

            return turned;
        }

        /// <summary>The setup of <paramref name="tile"/> landing where an object with <paramref name="standing"/> already is.</summary>
        public static SavedSetupEntry[] Merge(TileObjectSo tile, SavedSetupEntry[] standing, SavedSetupEntry[] landing)
        {
            if (standing == null || standing.Length == 0)
                return landing;

            List<SavedSetupEntry> merged = new(landing ?? Array.Empty<SavedSetupEntry>());
            foreach (IGridSidedSetup sided in SidedOn(tile))
            {
                int there = IndexOf(standing, sided.SetupKey);
                int index = IndexOf(merged, sided.SetupKey);
                string json = sided.MergeSetup(there >= 0 ? standing[there].json : null, index >= 0 ? merged[index].json : null);
                if (index >= 0)
                    merged.RemoveAt(index);
                if (!string.IsNullOrEmpty(json))
                    merged.Add(new SavedSetupEntry(sided.SetupKey, json));
            }

            return merged.ToArray();
        }

        /// <summary>
        /// The side <paramref name="tile"/> faces after a turn. Some objects only take some sides: one that looks the same
        /// from behind (a door, a wall run) takes the opposite side then, and one that never turns stays as it was. An
        /// object with a footprint, or on a wall's face, has to follow the turn whatever its prefab lists.
        /// </summary>
        public static Direction Facing(TileObjectSo tile, Direction before, GridTurn turn)
        {
            Direction turned = turn.Facing(before);
            if (turned == before || tile.IsMultiTile || tile.layer is TileLayer.WallMountHigh or TileLayer.WallMountLow)
                return turned;

            GameObject prefab = PrefabOf(tile);
            if (prefab == null || !prefab.TryGetComponent(out ICustomGhostRotation rotation))
                return turned;

            Direction[] allowed = rotation.GetAllowedRotations();
            if (Array.IndexOf(allowed, before) < 0 || Array.IndexOf(allowed, turned) >= 0)
                return turned;

            Direction opposite = TileHelper.GetOpposite(turned);
            return Array.IndexOf(allowed, opposite) >= 0 ? opposite : before;
        }

        private static IGridSidedSetup[] SidedOn(TileObjectSo tile)
        {
            GameObject prefab = PrefabOf(tile);
            return prefab != null ? prefab.GetComponentsInChildren<IGridSidedSetup>(true) : Array.Empty<IGridSidedSetup>();
        }

        private static GameObject PrefabOf(TileObjectSo tile) =>
            tile != null && tile.PrefabAsset != null ? Assets.Get<GameObject>(tile.PrefabAsset) : null;

        private static int IndexOf(IReadOnlyList<SavedSetupEntry> setup, string key)
        {
            for (int i = 0; i < setup.Count; i++)
            {
                if (setup[i].key == key)
                    return i;
            }

            return -1;
        }
    }
}
