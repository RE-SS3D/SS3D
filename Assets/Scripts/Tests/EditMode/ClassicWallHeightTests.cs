using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>
    /// Classic walls only change what is drawn: every collider keeps RE:SS3D's full height whatever a player picks, so
    /// the space over a wall is the same for everyone (a host included).
    /// </summary>
    public class ClassicWallHeightTests
    {
        private const string Walls = "Assets/Content/WorldObjects/Structures/Walls/";
        private const string Lights = "Assets/Content/WorldObjects/Structures/WallMounts/Lights/";

        [SetUp]
        [TearDown]
        public void TurnOff() => ClassicWallHeight.SetEnabled(false);

        [TestCase(Walls + "SteelWall.prefab")]
        [TestCase(Walls + "SteelWindow.prefab")]
        [TestCase(Walls + "SteelGirderPlated.prefab")]
        [TestCase(Walls + "SteelWallCap.prefab")]
        public void SquashChangesMeshesNotColliders(string path)
        {
            GameObject wall = Spawn(path);
            try
            {
                float colliderTop = ColliderTop(wall);
                float drawnTop = DrawnTop(wall);
                Assert.That(drawnTop, Is.EqualTo(ClassicWallHeight.TallWallHeight).Within(0.01f), "drawn tall to begin with");

                ClassicWallHeight.SetEnabled(true);
                Assert.That(ColliderTop(wall), Is.EqualTo(colliderTop).Within(0.0001f), "colliders keep their height");
                Assert.That(DrawnTop(wall), Is.EqualTo(ClassicWallHeight.TallWallHeight * ClassicWallHeight.Squash).Within(0.01f),
                    "drawn at classic height");
                Assert.That(wall.transform.localScale, Is.EqualTo(Vector3.one), "the wall itself is never scaled");

                ClassicWallHeight.SetEnabled(false);
                Assert.That(DrawnTop(wall), Is.EqualTo(drawnTop).Within(0.0001f), "back to tall");
            }
            finally
            {
                Despawn(wall);
            }
        }

        [TestCase(Lights + "LightTubeFixture.prefab")]
        [TestCase(Lights + "LightBulbFixture.prefab")]
        public void TheSettingMovesVisualsNotColliders(string path)
        {
            GameObject fixture = Spawn(path);
            try
            {
                Collider reach = fixture.GetComponentInChildren<Collider>(true);
                Vector3 reachCentre = reach.bounds.center;
                Renderer mesh = fixture.GetComponentInChildren<MeshRenderer>(true);
                Vector3 meshHome = mesh.transform.position;

                // Where the root goes is the prefab's to say, so the expected move is read from it.
                SerializedObject height = new(fixture.GetComponent<ClassicWallHeight>());
                Transform root = (Transform)height.FindProperty("_root").objectReferenceValue;
                Vector3 move = root.parent.TransformVector(height.FindProperty("_shortWallLocalPosition").vector3Value - root.localPosition);

                ClassicWallHeight.SetEnabled(true);
                Physics.SyncTransforms();
                Assert.That(Vector3.Distance(reach.bounds.center, reachCentre), Is.LessThan(0.001f), "colliders stay where gameplay has them");
                Assert.That(Vector3.Distance(mesh.transform.position, meshHome + move), Is.LessThan(0.001f), "drawn where the prefab says");
                Assert.That(Vector3.Distance(ClassicWallHeight.VisualOffsetOf(mesh), move), Is.LessThan(0.001f), "gameplay can undo the move");

                ClassicWallHeight.SetEnabled(false);
                Assert.That(Vector3.Distance(mesh.transform.position, meshHome), Is.LessThan(0.001f));
            }
            finally
            {
                Despawn(fixture);
            }
        }

        // EditMode skips OnEnable/OnDisable on plain MonoBehaviours; run them as Play would.
        private static GameObject Spawn(string path)
        {
            GameObject go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            Call(go, "OnEnable");
            return go;
        }

        private static void Despawn(GameObject go)
        {
            Call(go, "OnDisable");
            Object.DestroyImmediate(go);
        }

        private static void Call(GameObject go, string method)
        {
            MethodInfo info = typeof(ClassicWallHeight).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (ClassicWallHeight height in go.GetComponentsInChildren<ClassicWallHeight>(true))
            {
                info.Invoke(height, null);
            }
        }

        private static float ColliderTop(GameObject root)
        {
            Physics.SyncTransforms();
            float top = float.MinValue;
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                top = Mathf.Max(top, c.bounds.max.y);
            }

            return top;
        }

        private static float DrawnTop(GameObject root)
        {
            float top = float.MinValue;
            foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh != null)
                {
                    top = Mathf.Max(top, f.transform.TransformPoint(f.sharedMesh.bounds.max).y);
                }
            }

            return top;
        }
    }
}
