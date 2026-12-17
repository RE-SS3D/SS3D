using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace EditorTests.Disposal
{
    /// <summary>What a stowed body loses and gets back (<see cref="StowRegistry"/>).</summary>
    public class StowRegistryTests
    {
        private sealed class Holder : IBodyStow
        {
            public bool InPipe => false;

            public Vector3 Position => Vector3.zero;

            public void OwnerInput(bool moving, bool runHeld, float deltaTime)
            {
            }
        }

        private GameObject _body;

        [SetUp]
        public void SetUp() => _body = new GameObject("Body");

        [TearDown]
        public void TearDown()
        {
            StowRegistry.Clear(_body);
            Object.DestroyImmediate(_body);
        }

        [Test]
        public void Stowing_HidesRendererColliderAndLight_AndLeavingRestoresThem()
        {
            MeshRenderer renderer = Child<MeshRenderer>();
            BoxCollider collider = Child<BoxCollider>();
            BoxCollider off = Child<BoxCollider>();
            off.enabled = false;
            Light light = Child<Light>();

            StowRegistry.Set(_body, new Holder());

            Assert.That(StowRegistry.IsStowed(_body), Is.True);
            Assert.That(RendererHiding.IsHidden(renderer, RendererHiding.Reason.Stowed), Is.True);
            Assert.That(collider.enabled, Is.False);
            Assert.That(light.enabled, Is.False);

            StowRegistry.Clear(_body);

            Assert.That(StowRegistry.IsStowed(_body), Is.False);
            Assert.That(RendererHiding.IsHidden(renderer, RendererHiding.Reason.Stowed), Is.False);
            Assert.That(collider.enabled, Is.True);
            Assert.That(off.enabled, Is.False, "What was off before stays off.");
            Assert.That(light.enabled, Is.True);
        }

        [Test]
        public void Refresh_HidesWhatComesToAStowedBodyLater()
        {
            StowRegistry.Set(_body, new Holder());
            MeshRenderer late = Child<MeshRenderer>();

            StowRegistry.Refresh(_body);

            Assert.That(RendererHiding.IsHidden(late, RendererHiding.Reason.Stowed), Is.True);

            StowRegistry.Clear(_body);

            Assert.That(RendererHiding.IsHidden(late, RendererHiding.Reason.Stowed), Is.False);
        }

        private T Child<T>()
            where T : Component
        {
            GameObject child = new(typeof(T).Name);
            child.transform.SetParent(_body.transform);
            return child.AddComponent<T>();
        }
    }
}
