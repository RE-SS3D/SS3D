using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EditorTests
{
    /// <summary>A door part at rest is drawn by a plain mesh, and only by that one.</summary>
    public sealed class RestingSkinTests
    {
        private const string Doors = "Assets/Content/WorldObjects/Structures/Doors/";

        private GameObject _door;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("nothing is drawn, so doors keep their one mesh");
        }

        [TearDown]
        public void TearDown()
        {
            if (_door != null)
                Object.DestroyImmediate(_door);
        }

        [TestCase("Airlock.prefab")]
        [TestCase("Firelock.prefab")]
        [TestCase("FirelockGlass.prefab")]
        public void AtRest_ThePlainMeshStandsWhereTheSkinDid(string prefab)
        {
            SkinnedMeshRenderer skin = SkinOf(prefab);
            RestingSkin resting = RestingSkin.For(skin);
            MeshRenderer still = skin.GetComponentInChildren<MeshRenderer>(true);
            Assert.That(Shown(skin), Is.True, "moving until told otherwise");
            Assert.That(Shown(still), Is.False);

            resting.Rest(TestPose);
            Assert.That(resting.IsResting, Is.True);
            Assert.That(Shown(skin), Is.False);
            Assert.That(Shown(still), Is.True);
            Assert.That(still.sharedMaterials, Is.EqualTo(skin.sharedMaterials));

            Mesh posed = new();
            skin.BakeMesh(posed, true);
            Vector3[] expected = posed.vertices;
            Object.DestroyImmediate(posed);
            Mesh mesh = still.GetComponent<MeshFilter>().sharedMesh;
            // Vertex by vertex: an airlock panel rests with its On shape raised, 5 mm off the bare mesh.
            Assert.That(mesh.vertices, Is.EqualTo(expected).Using<Vector3>((a, b) => (a - b).sqrMagnitude < 1e-8f ? 0 : 1));
            Assert.That(mesh.bounds.size.sqrMagnitude, Is.GreaterThan(0f), "or it is culled");

            resting.Move();
            Assert.That(Shown(skin), Is.True);
            Assert.That(Shown(still), Is.False);
        }

        [Test]
        public void OutOfSight_NeitherMeshShows_WhicheverIsInUse()
        {
            SkinnedMeshRenderer skin = SkinOf("Airlock.prefab");
            RestingSkin resting = RestingSkin.For(skin);
            Renderer still = skin.GetComponentInChildren<MeshRenderer>(true);
            RendererHiding.Set(skin, RendererHiding.Reason.OutOfSight, true);
            RendererHiding.Set(still, RendererHiding.Reason.OutOfSight, true);
            resting.Rest(TestPose);
            Assert.That(Shown(skin) || Shown(still), Is.False);
            resting.Move();
            Assert.That(Shown(skin) || Shown(still), Is.False);
        }

        [Test]
        public void OnePoseIsSharedByAKind_UntilItsLastDoorGoes()
        {
            SkinnedMeshRenderer first = SkinOf("Firelock.prefab");
            GameObject firstDoor = _door;
            RestingSkin.For(first).Rest(TestPose);
            Mesh copy = first.GetComponentInChildren<MeshFilter>(true).sharedMesh;
            SkinnedMeshRenderer second = SkinOf("Firelock.prefab");
            RestingSkin.For(second).Rest(TestPose);
            Assert.That(second.GetComponentInChildren<MeshFilter>(true).sharedMesh, Is.SameAs(copy));

            Object.DestroyImmediate(firstDoor);
            Assert.That(copy != null, Is.True, "the second still stands in it");
            Object.DestroyImmediate(_door);
            Assert.That(copy == null, Is.True, "nobody does");
        }

        // Not a pose the game uses, so a test's copy is never handed to a door in Play mode.
        private const int TestPose = -1;

        private static bool Shown(Renderer renderer) => renderer.enabled && !renderer.forceRenderingOff;

        private SkinnedMeshRenderer SkinOf(string prefab)
        {
            _door = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Doors + prefab));
            return _door.GetComponentInChildren<SkinnedMeshRenderer>(true);
        }
    }
}
