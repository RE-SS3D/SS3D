using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Tile.Connections.DualGrid;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The solid dual-grid walls and glass walls collide as drawn: a root mesh collider the connector hands the frame's mesh
    /// (and its pane's) to, so what lands on a wall meets its visible face. A box on Ignore Raycast that only characters
    /// collide with keeps them a tile's half-width off the wall, as the old box did. Frames and grilles keep their box.
    /// </summary>
    public sealed class DualGridWallColliderTests
    {
        private const string Walls = "Assets/Content/WorldObjects/Structures/Walls/";

        [TestCase("DualGridSteelWall")]
        [TestCase("DualGridSteelWallReinforced")]
        [TestCase("DualGridSteelWindow")]
        [TestCase("DualGridSteelWindowReinforced")]
        [TestCase("DualGridGlassPanelWindow")]
        [TestCase("DualGridGlassPanelGrille")]
        [TestCase("DualGridShuttleWall")]
        [TestCase("DualGridShuttleWindow")]
        [TestCase("DualGridShuttleWindowGrille")]
        public void Wall_HasAMeshColliderOnItsRoot_AndACharacterOnlyBuffer(string name)
        {
            GameObject wall = AssetDatabase.LoadAssetAtPath<GameObject>(Walls + name + ".prefab");

            Assert.IsNotNull(wall);
            Assert.IsNotNull(wall.GetComponent<DualGridWallConnector>(), "the connector gives the collider its mesh");
            MeshCollider surface = wall.GetComponent<MeshCollider>();
            Assert.IsNotNull(surface, "root mesh collider");
            Assert.IsFalse(surface.convex, "a wall is concave: L, T and corner shapes");
            Assert.IsFalse(surface.isTrigger);
            Assert.IsNull(wall.GetComponent<BoxCollider>(), "no box left on the root");

            Transform buffer = wall.transform.Find("CharacterBuffer");
            Assert.IsNotNull(buffer, "the box that keeps characters off the wall");
            Assert.AreEqual(LayerMask.NameToLayer("Ignore Raycast"), buffer.gameObject.layer, "rays and traces skip it");
            BoxCollider box = buffer.GetComponent<BoxCollider>();
            Assert.IsFalse(box.isTrigger);
            Assert.AreEqual(1f, box.size.x, 1e-4f);
            Assert.AreEqual(1f, box.size.z, 1e-4f);
            int characters = 1 << LayerMask.NameToLayer("Characters");
            Assert.AreEqual(~characters, (int)box.excludeLayers.value, "collides with characters and nothing else");
        }

        [TestCase("DualGridSteelWall")]
        [TestCase("DualGridSteelWallReinforced")]
        [TestCase("DualGridSteelWindow")]
        [TestCase("DualGridSteelWindowReinforced")]
        [TestCase("DualGridGlassPanelWindow")]
        [TestCase("DualGridGlassPanelGrille")]
        [TestCase("DualGridShuttleWall")]
        [TestCase("DualGridShuttleWindow")]
        [TestCase("DualGridShuttleWindowGrille")]
        [TestCase("DualGridSteelWindowFrame")]
        [TestCase("DualGridSteelWindowFrameReinforced")]
        [TestCase("DualGridGrille")]
        public void WallTop_ReachesStationBoundsLowWallTop(string name)
        {
            GameObject wall = AssetDatabase.LoadAssetAtPath<GameObject>(Walls + name + ".prefab");
            BoxCollider box = wall.GetComponent<BoxCollider>();
            if (box == null) box = wall.transform.Find("CharacterBuffer").GetComponent<BoxCollider>();

            float top = wall.transform.localScale.y * (box.center.y + box.size.y * 0.5f);
            Assert.That(top, Is.GreaterThanOrEqualTo(StationBounds.LowWallTop),
                "debris is kept under StationBounds.LowWallTop; a lower wall lets it over the top, a lower constant lets it hover");
        }

        [TestCase("DualGridSteelWindowFrame")]
        [TestCase("DualGridSteelWindowFrameReinforced")]
        [TestCase("DualGridGrille")]
        public void FrameAndGrille_KeepTheirBox(string name)
        {
            GameObject wall = AssetDatabase.LoadAssetAtPath<GameObject>(Walls + name + ".prefab");

            Assert.IsNotNull(wall);
            Assert.IsNotNull(wall.GetComponent<BoxCollider>());
            Assert.IsNull(wall.GetComponent<MeshCollider>());
        }
    }
}
