using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.TileMapCreator;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace EditorTests.Disposal
{
    /// <summary>The map editor's ghost must show a disposal piece as it will lie once placed.</summary>
    public class DisposalPipeGhostTests
    {
        private const string Folder = "Assets/Content/WorldObjects/Structures/Pipes/Disposals/";

        private readonly List<GameObject> _instantiated = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated.Where(go => go != null))
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [TestCase("DisposalPipes")]
        [TestCase("DisposalTrunk")]
        [TestCase("DisposalJunction")]
        [TestCase("DisposalJunctionFlipped")]
        [TestCase("DisposalYJunction")]
        [TestCase("DisposalSorting")]
        [TestCase("DisposalSortingFlipped")]
        [TestCase("DisposalRotator")]
        [TestCase("DisposalRotatorFlipped")]
        public void TheGhostLiesAsThePlacedPieceWill(string piece)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + piece + ".prefab");
            TileObjectSo asset = TileMapTestUtilities.CreateTileSo(TileLayer.Disposal, piece, prefab, "ghost-test-" + piece);
            asset.genericType = TileObjectGenericType.Disposal;

            foreach (Direction facing in TileHelper.CardinalDirections())
            {
                Vector3 cell = new(5, 0, 5);
                TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
                Assert.IsTrue(context.Map.PlaceTileObject(asset, cell, facing, true, false, false, out GameObject placed));
                _instantiated.Add(placed);

                GameObject ghost = Object.Instantiate(prefab);
                _instantiated.Add(ghost);
                // Recolouring a ghost outside Play Mode logs about the materials it leaks.
                LogAssert.ignoreFailingMessages = true;
                ConstructionHologram hologram = new(ghost, cell, facing);
                LogAssert.ignoreFailingMessages = false;
                ghost.transform.rotation = hologram.TargetWorldRotation;

                Assert.IsTrue(SameShape(placed, ghost),
                    $"{piece} facing {facing}: the ghost is not drawn where the placed piece is");
            }
        }

        // Compared by what is drawn, not by angle: a straight pipe turned half round is the same picture. Height is left
        // out, as each is measured from its own root (a placed trunk sits under the floor).
        private static bool SameShape(GameObject placed, GameObject ghost)
        {
            List<Vector3> laid = Drawn(placed);
            List<Vector3> shown = Drawn(ghost);
            return laid.Count == shown.Count
                && laid.All(point => shown.Any(other => (point - other).sqrMagnitude < 0.0001f));
        }

        private static List<Vector3> Drawn(GameObject root) => root.GetComponentsInChildren<MeshFilter>()
            .SelectMany(filter => filter.sharedMesh.vertices.Select(filter.transform.TransformPoint))
            .Select(point => point - root.transform.position)
            .ToList();
    }
}
