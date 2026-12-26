using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Tile.TileMapCreator;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The APC's screen and lights: the prefab points each at its own slot on the model, and the screen's face fills a frame.</summary>
    public sealed class ApcIndicatorsTests
    {
        private const string ApcPath = "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab";
        private const string ModelPath = "Assets/Art/Models/Structures/WallMounts/APC.fbx";

        // The lamps' slots, and the name each has on the model (Tools/export_apc.py).
        private static readonly (string Field, string Slot)[] Slots =
        {
            ("_screenSlot", "Screen"),
            ("_lockSlot", "LockLight"),
            ("_equipmentSlot", "StatusLightEquipment"),
            ("_lightingSlot", "StatusLightLighting"),
            ("_environmentSlot", "StatusLightEnvironment"),
        };

        [Test]
        public void EveryLamp_HasItsOwnSlot_AndItsMaterials()
        {
            SerializedObject lamps = Lamps();
            Renderer body = (Renderer)lamps.FindProperty("_body").objectReferenceValue;
            Mesh mesh = body.GetComponent<MeshFilter>().sharedMesh;

            Assert.IsNotNull(mesh, "the prefab still finds the model's mesh");
            Assert.AreEqual(Slots.Length + 1, mesh.subMeshCount);
            Assert.AreEqual(mesh.subMeshCount, body.sharedMaterials.Length);
            int[] slots = Slots.Select(slot => lamps.FindProperty(slot.Field).intValue).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(1, Slots.Length), slots.OrderBy(slot => slot));
            foreach (string field in new[] { "_screenCharged", "_screenCharging", "_screenNotCharging", "_off", "_red", "_yellow", "_green", "_blue" })
            {
                Assert.IsNotNull(lamps.FindProperty(field).objectReferenceValue, field);
            }
        }

        [Test]
        public void TheScreensFace_FillsOneFrame_TheRightWayRound()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).GetComponentInChildren<MeshFilter>().sharedMesh;
            int[] corners = mesh.GetTriangles(Lamps().FindProperty("_screenSlot").intValue).Distinct().ToArray();
            Vector2[] uvs = corners.Select(corner => mesh.uv[corner]).ToArray();
            Vector3[] places = corners.Select(corner => mesh.vertices[corner]).ToArray();

            Assert.AreEqual(1f, uvs.Max(uv => uv.x) - uvs.Min(uv => uv.x), 0.001f);
            Assert.AreEqual(1f, uvs.Max(uv => uv.y) - uvs.Min(uv => uv.y), 0.001f);

            // Its left edge is on the left of whoever faces it, and its top edge is up.
            Vector3 facing = mesh.normals[corners[0]];
            Vector3 right = Vector3.Cross(Vector3.up, -facing);
            int left = System.Array.FindIndex(uvs, uv => uv.x < 0.5f);
            int rightmost = System.Array.FindIndex(uvs, uv => uv.x > 0.5f);
            Assert.Greater(Vector3.Dot(places[rightmost] - places[left], right), 0f);
            Assert.Greater(places[System.Array.FindIndex(uvs, uv => uv.y > 0.5f)].y, places[System.Array.FindIndex(uvs, uv => uv.y < 0.5f)].y);
        }

        [Test]
        public void TheLights_StandWhereTheirSlotsSay()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).GetComponentInChildren<MeshFilter>().sharedMesh;
            SerializedObject lamps = Lamps();
            Vector3 facing = mesh.normals[mesh.GetTriangles(lamps.FindProperty("_screenSlot").intValue)[0]];
            Vector3 toTheRight = Vector3.Cross(Vector3.up, -facing);
            Vector3 Middle(string field) => mesh.GetSubMesh(lamps.FindProperty(field).intValue).bounds.center;
            float Across(string field) => Vector3.Dot(Middle(field), toTheRight);

            Assert.Less(Across("_equipmentSlot"), Across("_lightingSlot"), "under the screen, left to right");
            Assert.Less(Across("_lightingSlot"), Across("_environmentSlot"));
            Assert.Less(Middle("_lightingSlot").y, Middle("_screenSlot").y);
            Assert.Greater(Across("_lockSlot"), Across("_screenSlot"), "beside the screen");
            Assert.Greater(Middle("_lockSlot").y, Middle("_lightingSlot").y);
        }

        [Test]
        public void ALightThatChangesWhileDimmed_ShowsOnceItIsBack()
        {
            GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Material before = new(Shader.Find("Sprites/Default"));
            Material after = new(Shader.Find("Sprites/Default"));
            try
            {
                Renderer body = piece.GetComponent<Renderer>();
                body.sharedMaterial = before;
                InMapEditor("DimRenderer", body);
                Assert.AreNotSame(before, body.sharedMaterial);

                List<Material> materials = new();
                TileLayerVisibilityService.GetMaterials(body, materials);
                Assert.AreSame(before, materials.Single());
                materials[0] = after;
                TileLayerVisibilityService.SetMaterials(body, materials);
                Assert.AreNotSame(after, body.sharedMaterial, "still dimmed");

                InMapEditor("RestoreRenderer", body);
                Assert.AreSame(after, body.sharedMaterial);
            }
            finally
            {
                Object.DestroyImmediate(piece);
                Object.DestroyImmediate(before);
                Object.DestroyImmediate(after);
            }
        }

        private static void InMapEditor(string method, Renderer body) => typeof(TileLayerVisibilityService)
            .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { body });

        private static SerializedObject Lamps() =>
            new(AssetDatabase.LoadAssetAtPath<GameObject>(ApcPath).GetComponent<ApcIndicators>());
    }
}
