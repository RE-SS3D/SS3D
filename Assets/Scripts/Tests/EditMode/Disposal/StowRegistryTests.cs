using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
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
        public void Wake_InsideTheStow_LeavesTheBonesStill_UntilTheBodyIsOut()
        {
            RagdollMuscles muscles = RestingRagdoll(out Rigidbody bone);
            StowRegistry.Set(_body, new Holder());

            muscles.Wake();

            Assert.That(muscles.IsResting, Is.False);
            Assert.That(bone.isKinematic, Is.True, "the bone stays out of physics while stowed");

            StowRegistry.Clear(_body);

            Assert.That(bone.isKinematic, Is.False);
        }

        // On a bed the body can be touched, but physics doesn't move it off the mattress.
        [Test]
        public void HeldInTheOpen_HoldsTheBonesStill_WithTheirCollidersOn()
        {
            RestingRagdoll(out Rigidbody bone).Wake();
            BoxCollider torso = Child<BoxCollider>();

            StowRegistry.Set(_body, new Holder { InTheOpen = true });

            Assert.That(bone.isKinematic, Is.True);
            Assert.That(torso.enabled, Is.True);

            StowRegistry.Clear(_body);

            Assert.That(bone.isKinematic, Is.False);
            Assert.That(torso.enabled, Is.True);
        }

        // Someone who died where they lay resting was put back under physics and never came to rest again.
        [Test]
        public void CollapsingAgainWhileResting_KeepsTheRest_AndWakesOnce()
        {
            RagdollMuscles muscles = RestingRagdoll(out Rigidbody bone);

            BodyPhysics.Of(_body).SetSimulated(true);

            Assert.That(muscles.IsResting, Is.True);
            Assert.That(bone.isKinematic, Is.True);

            muscles.Wake();

            Assert.That(muscles.IsResting, Is.False);
            Assert.That(bone.isKinematic, Is.False);
        }

        [Test]
        public void LimbSeveredWhileStowed_StaysOff_WhenTheBodyIsOut()
        {
            BoxCollider arm = Child<BoxCollider>();
            BoxCollider torso = Child<BoxCollider>();
            StowRegistry.Set(_body, new Holder());

            BodyPhysics.Of(_body).Sever(arm);
            StowRegistry.Clear(_body);

            Assert.That(arm.enabled, Is.False);
            Assert.That(torso.enabled, Is.True);
        }

        [Test]
        public void BodyGibbedWhileStowed_StaysOff_WhenItIsOut()
        {
            RagdollMuscles muscles = RestingRagdoll(out Rigidbody bone);
            BoxCollider torso = Child<BoxCollider>();
            StowRegistry.Set(_body, new Holder());

            BodyPhysics.Of(_body).Gib();
            StowRegistry.Clear(_body);
            muscles.Wake();

            Assert.That(torso.enabled, Is.False);
            Assert.That(bone.isKinematic, Is.True);
        }

        [Test]
        public void Gib_LeavesTheItemsTheBodyCarries()
        {
            BoxCollider torso = Child<BoxCollider>();
            BoxCollider carried = Child<BoxCollider>();
            carried.gameObject.AddComponent<Item>();

            BodyPhysics.Of(_body).Gib();

            Assert.That(torso.enabled, Is.False);
            Assert.That(carried.enabled, Is.True);
        }

        // A lamp writes its light as its level changes, inside a disposal unit too.
        [Test]
        public void LampSwitchedWhileStowed_StaysDark_AndShinesAsItWasLeft()
        {
            Light on = Child<Light>();
            Light off = Child<Light>();
            BodyLight.Of(on).Switch(false);
            BodyLight.Of(off).Switch(true);
            StowRegistry.Set(_body, new Holder());

            BodyLight.Of(on).Switch(true);
            BodyLight.Of(off).Switch(false);

            Assert.That(on.enabled, Is.False, "dark in the stow, though switched on");

            StowRegistry.Clear(_body);

            Assert.That(on.enabled, Is.True);
            Assert.That(off.enabled, Is.False, "switched off in the stow, so it stays off");
        }

        // A held item's own light may have a switch that knows nothing of BodyLight.
        [Test]
        public void ForeignLight_IsPutBackAsItStoodWhenStowed()
        {
            Light light = Child<Light>();
            BodyLight.Of(light);
            light.enabled = false;

            StowRegistry.Set(_body, new Holder());
            StowRegistry.Clear(_body);

            Assert.That(light.enabled, Is.False);
        }

        private RagdollMuscles RestingRagdoll(out Rigidbody bone)
        {
            bone = Child<Rigidbody>();
            RagdollMuscles muscles = new();
            BodyPhysics physics = BodyPhysics.Of(_body);
            muscles.Build(physics, new[] { bone.transform }, null);
            physics.SetSimulated(true);
            Assert.That(bone.isKinematic, Is.False);
            for (int i = 0; i < 10 && !muscles.IsResting; i++)
            {
                muscles.Tick(1f, 0f);
            }

            Assert.That(muscles.IsResting, Is.True, "the body came to rest");
            return muscles;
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
