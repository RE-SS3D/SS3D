using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>What a gib leaves can be cleaned up as in /tg/: the mop takes the blood and meat, a trash bag the limbs and organs.</summary>
    public class GibCleanupTests
    {
        private const string Human = "Assets/Content/WorldObjects/Entities/Humanoids/Human/";

        // /tg/'s bodyparts and organs are WEIGHT_CLASS_SMALL, its head WEIGHT_CLASS_BULKY; the trash bag takes up to small.
        [Test]
        public void LimbsAndOrgans_AreSmall_AndAHeadIsBulky()
        {
            string[] paths = AssetDatabase.FindAssets("t:Prefab", new[] { Human + "HumanBodyParts", Human + "HumanOrgans" })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            Assert.IsNotEmpty(paths);
            foreach (string path in paths)
            {
                Item item = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Item>();
                if (item != null)
                {
                    Assert.AreEqual(path.EndsWith("/HumanHead.prefab") ? SizeClass.Bulky : SizeClass.Small, item.SizeClass, path);
                }
            }
        }

        [Test]
        public void MoppingATile_TakesWhatSticksToItsFloorAndTheWallsFacingIt()
        {
            Vector2Int tile = new(3, -2);
            Assert.IsTrue(BloodSplats.IsOver(tile, 0f, new Vector3(3.2f, 0f, -2.3f), Vector3.up), "On its floor");
            Assert.IsTrue(BloodSplats.IsOver(tile, 0f, new Vector3(3.7f, 1.5f, -2f), Vector3.left), "On the wall beside it, facing it");
            Assert.IsFalse(BloodSplats.IsOver(tile, 0f, new Vector3(3.7f, 1.5f, -2f), Vector3.right), "On that wall's far side");
            Assert.IsFalse(BloodSplats.IsOver(tile, 0f, new Vector3(4.1f, 0f, -2f), Vector3.up), "On the next tile's floor");
        }

        // A room's corner at 0,0: walls west and south, a doorway north, and to the east a wall standing out past open floor.
        [Test]
        public void MoppingATile_TakesTheWallsAndDoorwaysBesideIt_ButNotPastAnInsideCorner()
        {
            Dictionary<Vector2Int, TileObjectGenericType> turf = new()
            {
                [new Vector2Int(-1, 0)] = TileObjectGenericType.Wall,
                [new Vector2Int(0, -1)] = TileObjectGenericType.Wall,
                [new Vector2Int(-1, -1)] = TileObjectGenericType.Wall,
                [new Vector2Int(0, 1)] = TileObjectGenericType.Door,
                [new Vector2Int(1, 1)] = TileObjectGenericType.Wall,
            };

            IEnumerable<Vector2Int> edges = MopEdges.Around(new TileCoord(0, 0, 0), tile => turf.GetValueOrDefault(tile.Grid, TileObjectGenericType.Floor))
                .Select(tile => tile.Grid);

            CollectionAssert.AreEquivalent(new[] { new Vector2Int(-1, 0), new Vector2Int(0, -1), new Vector2Int(0, 1), new Vector2Int(1, 1) }, edges);
        }

        [Test]
        public void EveryTileRoundABurst_HasABitOfItsOwn()
        {
            Vector4 washed = Vector4.zero;
            int count = 0;
            for (int z = -GibSpatterWash.Reach; z <= GibSpatterWash.Reach; z++)
            {
                for (int x = -GibSpatterWash.Reach; x <= GibSpatterWash.Reach; x++)
                {
                    Vector4 with = GibSpatterWash.With(washed, new Vector2Int(x, z));
                    Assert.IsFalse(washed.Equals(with), $"Tile {x}, {z} is new");
                    Assert.IsTrue(with.Equals(GibSpatterWash.With(with, new Vector2Int(x, z))), "Washing it again changes nothing");
                    washed = with;
                    count++;
                }
            }

            Assert.AreEqual(81, count);
            Assert.IsTrue(washed.Equals(GibSpatterWash.With(washed, new Vector2Int(GibSpatterWash.Reach + 1, 0))), "Past its reach");
        }
    }
}
