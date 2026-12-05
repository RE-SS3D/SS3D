using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.DualGrid;
using UnityEditor;
using UnityEngine;

namespace AssetAudit
{
    /// <summary>
    /// <see cref="ExperimentalWallRules"/> tells the two wall sets apart by name; these keep the names true to the prefabs,
    /// so a new classic wall can't slip onto experimental maps (or a dual-grid wall onto classic ones) unnoticed.
    /// </summary>
    public class ExperimentalWallRulesTests
    {
        [Test]
        public void ClassicWallSet_IsExactlyTheTilesDrawnByTheClassicConnector()
        {
            string[] classic = TilesWithPrefabComponent<WallAdjacencyConnector>().OrderBy(name => name).ToArray();
            CollectionAssert.AreEquivalent(classic, ExperimentalWallRules.ClassicWalls,
                "Update ExperimentalWallRules.ClassicWalls to the tiles whose prefab carries WallAdjacencyConnector");
        }

        [Test]
        public void DualGridNamedTiles_AreExactlyTheTilesDrawnByTheDualGridConnector()
        {
            // The grille is a dual-grid piece too, drawn by its own connector (GlassPanelRules).
            string[] dualGrid = TilesWithPrefabComponent<DualGridWallConnector>()
                .Concat(TilesWithPrefabComponent<DualGridGrilleConnector>()).ToArray();
            string[] named = AllTiles().Select(tile => tile.Tile.name).Where(ExperimentalWallRules.IsDualGridWall).ToArray();
            Assert.IsNotEmpty(dualGrid, "No dual-grid wall tiles found; run SS3D → Construction → Run Content Prefab Recipes");
            CollectionAssert.AreEquivalent(dualGrid, named,
                $"Dual-grid wall and grille tile assets must be named with the {ExperimentalWallRules.DualGridPrefix} prefix, and only they");
        }

        private static IEnumerable<string> TilesWithPrefabComponent<T>() where T : Component =>
            AllTiles().Where(tile => tile.Prefab != null && tile.Prefab.GetComponent<T>() != null).Select(tile => tile.Tile.name);

        private static IEnumerable<(TileObjectSo Tile, GameObject Prefab)> AllTiles()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo"))
            {
                TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                if (tile == null)
                    continue;

                string prefabPath = tile.PrefabAsset != null ? AssetDatabase.GUIDToAssetPath(tile.PrefabAsset.Id) : null;
                GameObject prefab = string.IsNullOrEmpty(prefabPath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                yield return (tile, prefab);
            }
        }
    }
}
