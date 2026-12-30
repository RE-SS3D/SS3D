using System.Collections.Generic;
using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Nothing is put down on top of a wall or a door frame (<see cref="DropRules.IsOnWall"/>).</summary>
    public sealed class DropOnWallTests
    {
        private const float Top = 2f;
        private static readonly Vector3 At = new(300f, 0f, 300f);

        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        [TestCase(TileLayer.Turf, TileObjectGenericType.Wall, true)]
        [TestCase(TileLayer.Turf, TileObjectGenericType.Door, true)]
        [TestCase(TileLayer.GlassPane, TileObjectGenericType.None, true)]
        [TestCase(TileLayer.Firelock, TileObjectGenericType.None, true)]
        [TestCase(TileLayer.FurnitureBase, TileObjectGenericType.None, false)]
        public void OnlyWhatClosesATileRefuses(TileLayer layer, TileObjectGenericType type, bool refused)
        {
            Place(layer, type);

            Assert.AreEqual(refused, DropRules.IsOnWall(At + (Vector3.up * Top), 0f));
        }

        [Test]
        public void TheTrimOverTheNextTile_IsStillTheWall()
        {
            Place(TileLayer.Turf, TileObjectGenericType.Wall);

            Assert.IsTrue(DropRules.IsOnWall(At + new Vector3(0.57f, Top, 0f), 0f));
        }

        [Test]
        public void TheFloor_IsNeverAWall()
        {
            Place(TileLayer.Turf, TileObjectGenericType.Door);

            Assert.IsFalse(DropRules.IsOnWall(At, 0f), "the floor in an open doorway");
            Assert.IsFalse(DropRules.IsOnWall(At + (Vector3.right * 2f), 0f));
        }

        [TestCase(TileLayer.Turf, TileObjectGenericType.Wall, true)]
        [TestCase(TileLayer.GlassPane, TileObjectGenericType.None, true)]
        [TestCase(TileLayer.FurnitureBase, TileObjectGenericType.None, false)]
        public void ADropAimedOntoAWall_LandsAtItsFoot_OnThisSide(TileLayer layer, TileObjectGenericType type, bool atItsFoot)
        {
            Place(layer, type);
            Transform body = new GameObject("Body").transform;
            _made.Add(body.gameObject);
            Vector3 feet = At + (Vector3.left * 1.2f);
            body.SetPositionAndRotation(feet, Quaternion.LookRotation(Vector3.right));

            Vector3 landing = DropRules.Landing(feet, At + new Vector3(-0.3f, Top, 0f), body, out Vector3 _);

            Assert.AreEqual(atItsFoot, landing.y < 0.1f, $"lands at {landing - At}");
            Assert.AreEqual(atItsFoot, landing.x < At.x - 0.59f, $"lands at {landing - At}");
        }

        /// <summary>A 2 m block, wider than its tile as a wall's trim is.</summary>
        private void Place(TileLayer layer, TileObjectGenericType type)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(layer, "DropOnWall");
            so.genericType = type;
            PlacedTileObject placed = PlacedTileObject.Create(At, new Vector2Int(300, 300), Direction.North, so);
            placed.gameObject.SetActive(true); // the shared test prefab is inactive
            _made.Add(placed.gameObject);
            BoxCollider block = new GameObject("Block").AddComponent<BoxCollider>();
            block.transform.SetParent(placed.transform, false);
            block.center = Vector3.up;
            block.size = new Vector3(1.18f, Top, 1.18f);
            Physics.SyncTransforms();
        }
    }
}
