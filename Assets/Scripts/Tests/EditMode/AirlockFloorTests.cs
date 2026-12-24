using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Rules for the two half tiles under an airlock (RE-SS3D/SS3D#1299): which floors a half may copy,
    /// which half faces which side, and the world-aligned visual. The live place/clear path is
    /// <c>AirlockFloorScenarios</c>.
    /// </summary>
    public class AirlockFloorTests
    {
        private const string Floors = "Assets/Content/WorldObjects/Structures/Floors/Tiles/";

        private GameObject _instance;

        [TearDown]
        public void TearDown()
        {
            if (_instance != null)
                Object.DestroyImmediate(_instance);
        }

        [TestCase("Wood/TileWood.prefab", "TileWood")]
        [TestCase("Steel/TileGrey.prefab", "TileGrey")]
        [TestCase("Reinforced/TileReinforced.prefab", "TileReinforced")]
        [TestCase("TilePlating.prefab", "TilePlating")]
        [TestCase("Grimy/TileCarpetGrimy.prefab", "TileCarpetGrimy")]
        public void TexturedFloor_LendsItsMaterialToTheHalfTile(string floorPrefab, string materialName)
        {
            AirlockHalfLook look = AirlockFloorSides.GetHalfLook(Load(Floors + floorPrefab), Visual().AtlasMaterials);

            Assert.IsFalse(look.IsOpen);
            Assert.AreEqual(materialName, look.Material.name);
            Assert.IsNull(look.FlatUv, "A textured floor keeps the half mesh's own UVs");
        }

        [TestCase("Dirt/TileDirt1.prefab")]
        [TestCase("Grass/TileGrass.prefab")]
        public void AtlasFloorWithoutASwatch_LeavesTheHalfOpen(string floorPrefab)
        {
            Assert.IsTrue(AirlockFloorSides.GetHalfLook(Load(Floors + floorPrefab), Visual().AtlasMaterials).IsOpen);
        }

        /// <summary>Every carpet, so a new colour can't ship without its swatch or with another carpet's (RE-SS3D/SS3D#1896).</summary>
        [Test]
        public void Carpets_LendTheirBorderColourToTheHalfTile()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { Floors + "Carpet" });
            Assert.IsNotEmpty(guids);
            foreach (string guid in guids)
            {
                GameObject carpet = Load(AssetDatabase.GUIDToAssetPath(guid));
                AirlockHalfLook look = AirlockFloorSides.GetHalfLook(carpet, Visual().AtlasMaterials);

                Assert.IsFalse(look.IsOpen, carpet.name);
                Assert.AreSame(carpet.GetComponent<MeshRenderer>().sharedMaterial, look.Material, carpet.name);
                Assert.IsTrue(look.FlatUv.HasValue, carpet.name);

                // The outermost ring of the carpet's top-facing base is its border.
                Texture atlas = look.Material.mainTexture;
                Mesh mesh = carpet.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] vertices = mesh.vertices;
                Vector2[] uvs = mesh.uv;
                int borderVertices = 0;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (Mathf.Max(Mathf.Abs(vertices[i].x), Mathf.Abs(vertices[i].z)) < 0.499f)
                        continue;

                    borderVertices++;
                    Assert.AreEqual(Texel(uvs[i], atlas), Texel(look.FlatUv.Value, atlas), $"{carpet.name}: the swatch is the border's palette square");
                }

                Assert.Greater(borderVertices, 0, carpet.name);
            }
        }

        [Test]
        public void FlatHalfMesh_IsOneColour_AndLeavesTheTexturedOneAlone()
        {
            var tile = new SerializedObject(Visual()).FindProperty("northSouthTile").objectReferenceValue as MeshRenderer;
            Mesh source = tile.GetComponent<MeshFilter>().sharedMesh;
            Vector2 uv = new(0.25f, 0.75f);

            Mesh flat = AirlockFloorSides.GetHalfMesh(source, 0, uv);
            Mesh textured = AirlockFloorSides.GetHalfMesh(source, 0);

            Assert.AreNotSame(flat, textured);
            Assert.AreEqual(textured.vertexCount, flat.vertexCount);
            Assert.That(flat.uv, Has.Length.EqualTo(flat.vertexCount).And.All.EqualTo(uv));
            Assert.That(textured.uv, Has.Some.Not.EqualTo(uv));
            Assert.AreSame(flat, AirlockFloorSides.GetHalfMesh(source, 0, uv), "Shared by every door beside the same carpet");
        }

        [TestCase(Direction.North, true)]
        [TestCase(Direction.South, true)]
        [TestCase(Direction.East, false)]
        [TestCase(Direction.West, false)]
        public void DoorAxis_PicksTheMeshWhoseHalvesLieFrontAndBack(Direction door, bool northSouth)
        {
            Assert.AreEqual(northSouth, AirlockFloorSides.UsesNorthSouthMesh(door));
        }

        [TestCase(Direction.North, 0)]
        [TestCase(Direction.East, 0)]
        [TestCase(Direction.South, 1)]
        [TestCase(Direction.West, 1)]
        public void Submesh_TowardEachSide(Direction side, int submesh)
        {
            Assert.AreEqual(submesh, AirlockFloorSides.SubmeshToward(side));
        }

        [Test]
        public void HalfMeshes_LieOnTheSideTheirSubmeshNames()
        {
            AirlockFloorVisual visual = Visual();
            var northSouth = new SerializedObject(visual).FindProperty("northSouthTile").objectReferenceValue as MeshRenderer;
            var eastWest = new SerializedObject(visual).FindProperty("eastWestTile").objectReferenceValue as MeshRenderer;
            Mesh ns = northSouth.GetComponent<MeshFilter>().sharedMesh;
            Mesh ew = eastWest.GetComponent<MeshFilter>().sharedMesh;

            Assert.Greater(AirlockFloorSides.GetHalfMesh(ns, 0).bounds.center.z, 0f, "NS submesh 0 is the north half");
            Assert.Less(AirlockFloorSides.GetHalfMesh(ns, 1).bounds.center.z, 0f, "NS submesh 1 is the south half");
            Assert.Greater(AirlockFloorSides.GetHalfMesh(ew, 0).bounds.center.x, 0f, "EW submesh 0 is the east half");
            Assert.Less(AirlockFloorSides.GetHalfMesh(ew, 1).bounds.center.x, 0f, "EW submesh 1 is the west half");
        }

        [Test]
        public void Visual_StaysWorldAligned_AndShowsOnlyTheDressedHalves()
        {
            var door = new GameObject("Door");
            _instance = door;
            door.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            GameObject floor = Object.Instantiate(Load(Floors + "AirlockTile.prefab"), door.transform);
            AirlockFloorVisual visual = floor.GetComponent<AirlockFloorVisual>();
            Material wood = AssetDatabase.LoadAssetAtPath<Material>(Floors + "Wood/TileWood.mat");

            visual.Apply(northSouth: false, new AirlockHalfLook(wood), default);

            Assert.Less(Quaternion.Angle(Quaternion.identity, floor.transform.rotation), 0.01f, "Wood grain does not turn with the door");
            Assert.IsTrue(floor.transform.Find("AirlockTrackEW").gameObject.activeSelf, "The track runs along the door");
            Assert.IsFalse(floor.transform.Find("AirlockTrackNS").gameObject.activeSelf);
            Assert.IsTrue(visual.GetHalf(0).gameObject.activeSelf);
            Assert.AreSame(wood, visual.GetHalf(0).sharedMaterial);
            Assert.IsFalse(visual.GetHalf(1).gameObject.activeSelf, "A half with nothing to copy stays open");
        }

        private static Vector2Int Texel(Vector2 uv, Texture atlas) =>
            new(Mathf.FloorToInt(uv.x * atlas.width), Mathf.FloorToInt(uv.y * atlas.height));

        private static AirlockFloorVisual Visual() =>
            Load(Floors + "AirlockTile.prefab").GetComponent<AirlockFloorVisual>();

        private static GameObject Load(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            return prefab;
        }
    }
}
