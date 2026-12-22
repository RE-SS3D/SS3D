using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace EditorTests.Disposal
{
    /// <summary>What a stowed body loses and gets back (<see cref="StowRegistry"/>).</summary>
    public class StowRegistryTests
    {
        private sealed class Holder : IBodyStow
        {
            public bool InPipe => false;

            public bool InTheOpen { get; set; }

            public bool Stasis { get; set; }

            public bool UnderCover { get; set; }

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

        // A stasis bed's patient stays in sight and in reach, so they can be treated with the cover open.
        [Test]
        public void HeldInTheOpen_StaysDrawnAndTouchable_AndIsInStasisOnlyWhileTheHolderSays()
        {
            MeshRenderer renderer = Child<MeshRenderer>();
            BoxCollider collider = Child<BoxCollider>();
            Light light = Child<Light>();
            Holder bed = new() { InTheOpen = true };

            StowRegistry.Set(_body, bed);
            StowRegistry.Refresh(_body);

            Assert.That(StowRegistry.IsStowed(_body), Is.True);
            Assert.That(RendererHiding.IsHidden(renderer, RendererHiding.Reason.Stowed), Is.False);
            Assert.That(collider.enabled, Is.True);
            Assert.That(light.enabled, Is.True);
            Assert.That(StowRegistry.IsInStasis(_body), Is.False);

            Assert.That(StowRegistry.IsUnderCover(_body), Is.False, "on an open bed the hands are free");
            bed.UnderCover = true;
            Assert.That(StowRegistry.IsUnderCover(_body), Is.True);
            bed.Stasis = true;
            Assert.That(StowRegistry.IsInStasis(_body), Is.True);

            StowRegistry.Clear(_body);
            Assert.That(StowRegistry.IsInStasis(_body), Is.False);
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

        // A resting body's bones are kinematic; woken inside the stow, with their colliders off, they fell through the floor.
        [Test]
        public void Wake_LeavesAStowedRestingBodyStill_AndWorksOnceItIsOut()
        {
            Rigidbody bone = Child<Rigidbody>();
            RagdollMuscles muscles = new();
            muscles.Build(_body, new[] { bone.transform }, null);
            for (int i = 0; i < 10 && !muscles.IsResting; i++)
            {
                muscles.Tick(1f, 0f);
            }

            Assert.That(muscles.IsResting, Is.True, "the body came to rest");
            StowRegistry.Set(_body, new Holder());

            Assert.That(muscles.Wake(), Is.False);
            Assert.That(bone.isKinematic, Is.True, "the bone stays out of physics while stowed");

            StowRegistry.Clear(_body);

            Assert.That(muscles.Wake(), Is.True);
            Assert.That(bone.isKinematic, Is.False);
        }

        // A held item is not under the body, so the stow's light switch-off misses it; its mesh is hidden, so the light goes dark.
        [Test]
        public void HeldLight_ShinesNothing_WhileItsHolderIsStowed()
        {
            MeshRenderer lightBody = Child<MeshRenderer>();
            Assert.That(HandheldLightVisuals.IsOutOfView(null, lightBody), Is.False);

            StowRegistry.Set(_body, new Holder());

            Assert.That(HandheldLightVisuals.IsOutOfView(null, lightBody), Is.True);

            StowRegistry.Clear(_body);

            Assert.That(HandheldLightVisuals.IsOutOfView(null, lightBody), Is.False);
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
