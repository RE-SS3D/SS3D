using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Combat.Interactions;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A pistol's slide and magazine (<see cref="FirearmParts"/>): the slide kicks back with a shot, stays back on the last round and
    /// is released by the rack; a reload takes the magazine out and brings it back. The motion is plain state
    /// (<see cref="SlideMotion"/>, <see cref="ReloadMotion"/>), stepped here without a scene; the security pistol prefab is checked
    /// for the parts it names.
    /// </summary>
    public class FirearmPartsTests
    {
        private const float Frame = 1f / 60f;

        private static SlideMotion Run(SlideMotion slide, float seconds)
        {
            for (float t = 0f; t < seconds; t += Frame)
            {
                slide.Advance(Frame);
            }

            return slide;
        }

        [Test]
        public void ASlideAtRest_StaysForward()
        {
            SlideMotion slide = Run(default, 1f);

            Assert.AreEqual(0f, slide.Share);
            Assert.IsFalse(slide.Locked);
        }

        [Test]
        public void AShot_KicksTheSlideBack_ThenItComesForwardAgain()
        {
            SlideMotion slide = default;
            slide.Kick(false, 0.6f);

            // The furthest it goes, not where it is after a few frames: it starts forward the frame it gets there.
            float furthest = 0f;
            for (float t = 0f; t < 0.05f; t += Frame)
            {
                slide.Advance(Frame);
                furthest = Mathf.Max(furthest, slide.Share);
            }

            Assert.That(furthest, Is.EqualTo(0.6f).Within(0.05f), "back by the kick share within a few frames");

            slide = Run(slide, 0.25f);
            Assert.AreEqual(0f, slide.Share, 0.001f, "and forward again before the next shot is allowed (0.25 s cooldown)");
            Assert.IsFalse(slide.Locked);
        }

        [Test]
        public void TheLastRound_LocksTheSlideBack()
        {
            SlideMotion slide = default;
            slide.Kick(true, 0.6f);

            slide = Run(slide, 1f);

            Assert.AreEqual(1f, slide.Share, 0.001f, "all the way back, not just the kick");
            Assert.IsTrue(slide.Locked, "and it stays there");
        }

        [Test]
        public void ALockedSlide_GoesForwardOnRelease()
        {
            SlideMotion slide = default;
            slide.Kick(true, 0.6f);
            slide = Run(slide, 0.2f);

            slide.Release();
            slide = Run(slide, 0.1f);

            Assert.AreEqual(0f, slide.Share, 0.001f);
            Assert.IsFalse(slide.Locked);
        }

        [Test]
        public void AHandPullingTheSlide_HoldsItAtTheShare_ThenReleaseSnapsItForward()
        {
            SlideMotion slide = default;

            slide.Pull(0.3f);
            slide = Run(slide, 0.2f);
            Assert.AreEqual(0.3f, slide.Share, 0.001f, "the hand holds it where it is, nothing returns it");
            slide.Pull(0.9f);
            slide.Advance(Frame);
            Assert.AreEqual(0.9f, slide.Share, 0.001f, "and a bigger pull takes it further");
            Assert.IsFalse(slide.Locked);

            slide.Release();
            slide = Run(slide, 0.1f);
            Assert.AreEqual(0f, slide.Share, 0.001f);
        }

        [Test]
        public void AHandPullingALockedSlide_NeverEasesItForward()
        {
            SlideMotion slide = default;
            slide.Lock();

            slide.Pull(0.4f);
            slide = Run(slide, 0.1f);

            Assert.AreEqual(1f, slide.Share, 0.001f);
            Assert.IsTrue(slide.Locked, "only a release unlocks it");
        }

        [Test]
        public void AGunEmptyWhenFirstSeen_StartsWithTheSlideBack()
        {
            SlideMotion slide = default;
            slide.Lock();

            Assert.AreEqual(1f, slide.Share);
            Assert.IsTrue(slide.Locked);
        }

        [Test]
        public void TheReloadsMoments_FollowEachOther()
        {
            Assert.That(ReloadMotion.OutStartShare, Is.LessThan(ReloadMotion.OutShare));
            Assert.That(ReloadMotion.OutShare, Is.LessThan(ReloadMotion.InStartShare));
            Assert.That(ReloadMotion.InStartShare, Is.LessThan(ReloadMotion.SeatedShare));
            Assert.That(ReloadMotion.SeatedShare, Is.LessThan(ReloadMotion.PullStartShare), "the slide is pulled after the magazine is in");
            Assert.That(ReloadMotion.PullStartShare, Is.LessThan(ReloadMotion.RackShare));
            Assert.That(ReloadMotion.RackShare, Is.LessThan(1f));
        }

        [Test]
        public void TheMagazine_LeavesTheGrip_IsAway_ThenSeatsAgain()
        {
            Assert.AreEqual(0f, ReloadMotion.MagazineOut(0f), "seated at the start");
            Assert.AreEqual(0f, ReloadMotion.MagazineOut(ReloadMotion.OutStartShare), "and until a hand is on it");
            Assert.AreEqual(0f, ReloadMotion.MagazineOut(-1f), "and while there is no reload");
            Assert.That(ReloadMotion.MagazineOut((ReloadMotion.OutStartShare + ReloadMotion.OutShare) * 0.5f), Is.InRange(0.2f, 0.8f), "on its way out");
            Assert.AreEqual(1f, ReloadMotion.MagazineOut(ReloadMotion.OutShare), 0.001f);
            Assert.AreEqual(1f, ReloadMotion.MagazineOut((ReloadMotion.OutShare + ReloadMotion.InStartShare) * 0.5f), "clear of the gun while the new one is brought");
            Assert.That(ReloadMotion.MagazineOut((ReloadMotion.InStartShare + ReloadMotion.SeatedShare) * 0.5f), Is.InRange(0.2f, 0.8f), "on its way in");
            Assert.AreEqual(0f, ReloadMotion.MagazineOut(ReloadMotion.SeatedShare), 0.001f, "seated when the mag-in sound plays");
            Assert.AreEqual(0f, ReloadMotion.MagazineOut(1f));
        }

        [Test]
        public void TheSlidePull_StartsAtRest_ReachesItsShareWhenLetGo_AndNeverGoesForward()
        {
            Assert.AreEqual(0f, ReloadMotion.SlidePull(ReloadMotion.PullStartShare), 0.001f);
            Assert.AreEqual(ReloadMotion.PullShare, ReloadMotion.SlidePull(ReloadMotion.RackShare), 0.001f);

            float last = 0f;
            for (float progress = ReloadMotion.PullStartShare; progress <= ReloadMotion.RackShare; progress += 0.005f)
            {
                float pull = ReloadMotion.SlidePull(progress);
                Assert.That(pull, Is.GreaterThanOrEqualTo(last - 0.0001f));
                last = pull;
            }
        }

        [Test]
        public void TheMagazine_IsOutOfSight_OnlyBetweenTheOldOneGoingAndTheNewOneArriving()
        {
            Assert.IsFalse(ReloadMotion.MagazineAway(ReloadMotion.OutShare * 0.5f));
            Assert.IsTrue(ReloadMotion.MagazineAway((ReloadMotion.OutShare + ReloadMotion.InStartShare) * 0.5f));
            Assert.IsFalse(ReloadMotion.MagazineAway(ReloadMotion.SeatedShare));
        }

        [Test]
        public void AGunNobodyTracks_ShowsItsOwnRounds()
        {
            GameObject gun = new("gun") { hideFlags = HideFlags.DontSave };
            try
            {
                RangedWeaponItemExtension weapon = gun.AddComponent<RangedWeaponItemExtension>();

                Assert.AreEqual(weapon.MagazineSize, weapon.DisplayedRounds, "a fresh gun is full");

                weapon.ClientSetRounds(3);
                Assert.AreEqual(3, weapon.DisplayedRounds);
            }
            finally
            {
                Object.DestroyImmediate(gun);
            }
        }

        [TestCase("SecurityPistol")]
        [TestCase("Stechkin")]
        public void APistol_NamesItsSlideAndMagazine_AndRestsTheSlideOnTheBody(string pistol)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Weapons/" + pistol + ".prefab");
            Assert.IsNotNull(prefab);

            FirearmParts parts = prefab.GetComponent<FirearmParts>();
            Assert.IsNotNull(parts, "the prefab carries the parts motion");

            SerializedObject serialized = new(parts);
            Transform slide = serialized.FindProperty("_slide").objectReferenceValue as Transform;
            Assert.IsNotNull(slide);
            Assert.AreEqual("mesh_slider", slide.name);
            Assert.AreEqual(Vector3.zero, slide.localPosition, "at rest the slide sits where the model puts it, the shots move it back");
            Assert.That(serialized.FindProperty("_slideTravel").vector3Value.z, Is.LessThan(0f), "back is the way the barrel does not point");

            RangedWeaponItemExtension weapon = prefab.GetComponent<RangedWeaponItemExtension>();
            Assert.IsNotNull(weapon.Magazine);
            Assert.AreEqual("root_magazine", weapon.Magazine.name);
            Assert.IsFalse(weapon.MagazineGoesToHand, "a pistol's magazine stays on the gun");
        }

        [Test]
        public void ARifle_KeepsItsMagazineForTheLeftHand()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Weapons/M4.prefab");
            Assert.IsNotNull(prefab);

            RangedWeaponItemExtension weapon = prefab.GetComponent<RangedWeaponItemExtension>();
            Assert.IsNotNull(weapon.Magazine, "the M4 has a magazine to carry");
            Assert.IsTrue(weapon.MagazineGoesToHand, "the reload clip hands it to the left hand");
            Assert.IsNull(prefab.GetComponent<FirearmParts>(), "so the pistol's motion is not on it");
        }

        [Test]
        public void ARiflesMagazine_HidesThroughRendererHiding_AndShowingItLeavesAStoredGunHidden()
        {
            GameObject magazine = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Renderer part = magazine.GetComponent<Renderer>();
            Renderer[] parts = { part };
            try
            {
                MagazineDrop.SetPartsShown(parts, false);
                Assert.IsTrue(part.enabled, "Renderer.enabled is left alone");
                Assert.IsTrue(RendererHiding.IsHidden(part, RendererHiding.Reason.PartAway));
                Assert.IsTrue(part.forceRenderingOff);

                // The gun goes into a bag before the new magazine shows.
                RendererHiding.Set(part, RendererHiding.Reason.Stored, true);
                MagazineDrop.SetPartsShown(parts, true);
                Assert.IsFalse(RendererHiding.IsHidden(part, RendererHiding.Reason.PartAway));
                Assert.IsTrue(part.forceRenderingOff, "the bag still hides it");
            }
            finally
            {
                RendererHiding.Set(part, RendererHiding.Reason.Stored, false);
                RendererHiding.Set(part, RendererHiding.Reason.PartAway, false);
                Object.DestroyImmediate(magazine);
            }
        }
    }
}
