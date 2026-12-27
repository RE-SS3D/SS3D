using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.FloorVisuals;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The holes vents and scrubbers cut in the floor (<see cref="FloorCutout"/>).</summary>
    public sealed class FloorCutoutTests
    {
        private const string Atmospherics = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/";

        private readonly List<Object> _owned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object owned in _owned)
            {
                if (owned != null)
                    Object.DestroyImmediate(owned);
            }

            _owned.Clear();
        }

        [Test]
        public void TheHole_TakesItsOwnAreaOutOfTheFloor_AndNothingElse()
        {
            Mesh cut = Own(FloorCutMeshes.Cut(Own(Quad(1f)), Square(0.25f), Matrix4x4.identity));

            Assert.AreEqual(0.75f, Area(cut), 0.0001f);
            Assert.AreEqual(Vector3.one.x, cut.bounds.size.x, 0.0001f);
            Vector3[] corners = cut.vertices;
            int[] triangles = cut.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 middle = (corners[triangles[i]] + corners[triangles[i + 1]] + corners[triangles[i + 2]]) / 3f;
                Assert.IsFalse(Mathf.Abs(middle.x) < 0.2499f && Mathf.Abs(middle.z) < 0.2499f, $"a piece of floor in the hole at {middle}");
            }
        }

        [Test]
        public void TheFloorsTexture_StaysWhereItWas()
        {
            Mesh cut = Own(FloorCutMeshes.Cut(Own(Quad(1f)), Square(0.25f), Matrix4x4.identity));
            Vector3[] corners = cut.vertices;
            Vector2[] uvs = cut.uv;
            for (int i = 0; i < corners.Length; i++)
            {
                Assert.AreEqual(corners[i].x + 0.5f, uvs[i].x, 0.0001f);
                Assert.AreEqual(corners[i].z + 0.5f, uvs[i].y, 0.0001f);
            }
        }

        [Test]
        public void AFloorTheHoleMisses_IsLeftWhole()
        {
            Mesh cut = Own(FloorCutMeshes.Cut(Own(Quad(1f)), Square(0.25f), Matrix4x4.Translate(new Vector3(2f, 0f, 0f))));

            Assert.AreEqual(1f, Area(cut), 0.0001f);
            Assert.AreEqual(4, cut.vertexCount);
        }

        [TestCase("Vent/Vent.prefab")]
        [TestCase("Scrubber/Scrubber.prefab")]
        [TestCase("Scrubber/ScrubberIntake.prefab")]
        public void ADevice_CutsTheFloorUnderIt_AndGivesItBack(string path)
        {
            GameObject device = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Atmospherics + path)));
            GameObject floor = Own(new GameObject("Floor"));
            MeshFilter filter = floor.AddComponent<MeshFilter>();
            Mesh whole = Own(Quad(1f));
            filter.sharedMesh = whole;
            FloorCutout cutout = device.GetComponent<FloorCutout>();
            Assert.IsNotNull(cutout, path);

            cutout.CutPart(filter);
            Mesh cut = filter.sharedMesh;
            Assert.AreNotEqual(whole, cut);
            Assert.Less(Area(cut), 0.8f);

            cutout.CutPart(filter);
            Assert.AreEqual(cut, filter.sharedMesh, "a floor that is cut already keeps its hole");

            floor.GetComponent<CutFloor>().Restore(cutout);
            Assert.AreEqual(whole, filter.sharedMesh);
        }

        [Test]
        public void EveryFloor_CanBeCutInABuild()
        {
            HashSet<string> names = AssetDatabase.FindAssets("t:TileObjectSo")
                .Select(guid => AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(tile => tile != null && tile.genericType == TileObjectGenericType.Floor && tile.PrefabAsset != null)
                .Select(tile => tile.NameString).ToHashSet();
            SortedSet<string> unreadable = new();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Structures" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!names.Contains(Path.GetFileNameWithoutExtension(path)))
                    continue;

                foreach (MeshFilter filter in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh != null && !filter.sharedMesh.isReadable)
                        unreadable.Add(AssetDatabase.GetAssetPath(filter.sharedMesh));
                }
            }

            Assert.IsNotEmpty(names);
            Assert.IsEmpty(unreadable, "floor models that need Read/Write on for a vent to sink into them:\n" + string.Join("\n", unreadable));
        }

        private T Own<T>(T owned)
            where T : Object
        {
            _owned.Add(owned);
            return owned;
        }

        private static Vector2[] Square(float half) => new Vector2[] { new(-half, -half), new(half, -half), new(half, half), new(-half, half) };

        private static Mesh Quad(float size)
        {
            float half = size / 2f;
            Mesh mesh = new()
            {
                vertices = new Vector3[] { new(-half, 0f, -half), new(-half, 0f, half), new(half, 0f, half), new(half, 0f, -half) },
                uv = new Vector2[] { new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float Area(Mesh mesh)
        {
            Vector3[] corners = mesh.vertices;
            int[] triangles = mesh.triangles;
            float area = 0f;
            for (int i = 0; i < triangles.Length; i += 3)
                area += Vector3.Cross(corners[triangles[i + 1]] - corners[triangles[i]], corners[triangles[i + 2]] - corners[triangles[i]]).y / 2f;

            return area;
        }
    }
}
