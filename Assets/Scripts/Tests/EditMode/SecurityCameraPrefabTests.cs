using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Security;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The security camera's prefab was written without Unity open: its meshes, wiring and tile must resolve (station-ai effort, Phase 2b).</summary>
    public class SecurityCameraPrefabTests
    {
        private const string Prefab = "Assets/Content/WorldObjects/Structures/WallMounts/SecurityCamera.prefab";

        [Test]
        public void EveryPartResolves()
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            Assert.IsNotNull(root);
            Assert.IsNotNull(root.GetComponent<BreakableDevice>());
            Assert.IsNotNull(root.GetComponent<BasicPowerConsumer>());
            Assert.IsNotNull(new SerializedObject(root.GetComponent<SimpleExaminable>()).FindProperty("key").objectReferenceValue);
            foreach (Component component in root.GetComponentsInChildren<Component>(true)) Assert.IsNotNull(component, "a script is missing");

            SerializedObject camera = new(root.GetComponent<SecurityCamera>());
            foreach (string field in new[] { "_powerConsumer", "_light", "_wire", "_cutWire" })
                Assert.IsNotNull(camera.FindProperty(field).objectReferenceValue, field);

            MeshFilter[] parts = root.GetComponentsInChildren<MeshFilter>(true);
            CollectionAssert.AreEquivalent(new[] { "SecurityCamera", "SecurityCameraHead", "SecurityCameraWire", "SecurityCameraWireCut" }, parts.Select(part => part.sharedMesh.name));
            foreach (MeshFilter part in parts)
            {
                Bounds bounds = part.GetComponent<MeshRenderer>().bounds;
                Assert.That(bounds.center.y, Is.InRange(2f, 2.4f), "high on the wall, in metres");
                if (part.name != "Head") Assert.That(bounds.min.z, Is.InRange(0.2f, 0.25f), "against the wall's face, looking into the room");
                else Assert.That(bounds.max.z, Is.GreaterThan(0.5f), "out in the room");
                Assert.AreEqual(part.sharedMesh.subMeshCount, part.GetComponent<MeshRenderer>().sharedMaterials.Length);
            }
        }

        [Test]
        public void OnALowWall_ItHangsBelowTheTop()
        {
            GameObject camera = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
            try
            {
                ClassicWallHeight height = camera.GetComponent<ClassicWallHeight>();
                height.SetOnShortWall(true);
                // EditMode skips it on plain MonoBehaviours; run it as Play would.
                typeof(ClassicWallHeight).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(height, null);
                foreach (MeshRenderer part in camera.GetComponentsInChildren<MeshRenderer>(true))
                    Assert.Less(part.bounds.max.y, StationBounds.LowWallTop, part.name);
                Physics.SyncTransforms();
                Assert.Less(camera.GetComponentInChildren<BoxCollider>().bounds.max.y, StationBounds.LowWallTop, "its collider comes down with it");
            }
            finally
            {
                typeof(ClassicWallHeight).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(camera.GetComponent<ClassicWallHeight>(), null);
                Object.DestroyImmediate(camera);
            }
        }

        [Test]
        public void ItsTileIsAWallMount()
        {
            TileObjectSo tile = Resources.Load<TileObjectSo>("Structures/WallMounts/SecurityCamera");
            Assert.AreEqual(TileLayer.WallMountHigh, tile.layer);
            Assert.IsNotNull(tile.PrefabAsset);
        }
    }
}
