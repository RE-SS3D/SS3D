using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// <see cref="FootGroundProbe"/>: a foot's ground is the floor and what is within a step of it. A table, a chair seat or a
    /// low machine beside the body is not ground, or the feet climb onto it.
    /// </summary>
    public class FootGroundProbeTests
    {
        private const float StepUp = 0.3f;

        private GameObject _floor;
        private GameObject _prop;

        [SetUp]
        public void SetUp()
        {
            _floor = Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_floor);
            Object.DestroyImmediate(_prop);
        }

        private static GameObject Box(string name, Vector3 center, Vector3 size)
        {
            GameObject box = new(name) { hideFlags = HideFlags.DontSave };
            BoxCollider collider = box.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
            Physics.SyncTransforms();
            return box;
        }

        private static bool Probe(float x, float floorHeight, out Vector3 ground)
        {
            return FootGroundProbe.Probe(new Vector3(x, floorHeight, 0f), floorHeight, StepUp, Physics.DefaultRaycastLayers, out ground, out _);
        }

        [TestCase(0.75f, TestName = "Table top")]
        [TestCase(0.45f, TestName = "Chair seat")]
        [TestCase(0.35f, TestName = "Low machine")]
        public void AFootSpotOverAProp_StaysOnTheFloor(float propHeight)
        {
            _prop = Box("Prop", new Vector3(2f, propHeight * 0.5f, 0f), new Vector3(1f, propHeight, 1f));

            Assert.That(Probe(2f, 0f, out Vector3 ground), Is.True);
            Assert.That(ground.y, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ARaisedKerbWithinAStep_IsGround()
        {
            _prop = Box("Kerb", new Vector3(2f, 0.1f, 0f), new Vector3(1f, 0.2f, 1f));

            Assert.That(Probe(2f, 0f, out Vector3 ground), Is.True);
            Assert.That(ground.y, Is.EqualTo(0.2f).Within(1e-4f));
        }

        [Test]
        public void BodyStandingOnARaisedFloor_FindsThatFloor()
        {
            _prop = Box("Deck", new Vector3(0f, 0.25f, 0f), new Vector3(20f, 0.5f, 20f));

            Assert.That(Probe(1f, 0.5f, out Vector3 ground), Is.True);
            Assert.That(ground.y, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void ADropBelowTheBody_IsStillFound()
        {
            Object.DestroyImmediate(_floor);
            _floor = Box("LowFloor", new Vector3(0f, -0.9f, 0f), new Vector3(20f, 1f, 20f));

            Assert.That(Probe(0f, 0f, out Vector3 ground), Is.True);
            Assert.That(ground.y, Is.EqualTo(-0.4f).Within(1e-4f));
        }

        [Test]
        public void NothingUnder_ReturnsFalseWithThePointAsItWas()
        {
            Object.DestroyImmediate(_floor);
            _floor = null;
            Vector3 point = new(5f, 0.2f, 1f);

            bool found = FootGroundProbe.Probe(point, 0f, StepUp, Physics.DefaultRaycastLayers, out Vector3 ground, out Vector3 normal);

            Assert.That(found, Is.False);
            Assert.That(ground, Is.EqualTo(point));
            Assert.That(normal, Is.EqualTo(Vector3.up));
        }
    }
}
