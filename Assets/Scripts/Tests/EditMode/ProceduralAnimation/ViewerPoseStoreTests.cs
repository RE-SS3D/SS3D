using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The viewer edits a copy of the held item poses and writes one item (or one hand pose) into the asset at a time
    /// (<see cref="ViewerPoseStore"/>), and the Item holds panel's rotation boxes keep the angles typed past 90°
    /// (<see cref="ViewerEulerReadout"/>).
    /// </summary>
    public class ViewerPoseStoreTests
    {
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _made.Clear();
        }

        [Test]
        public void WorkingCopy_EditsDoNotReachTheAsset()
        {
            HeldItemPoseLibrary asset = Library();
            GameObject item = Item("Gun");
            asset.Add(new HeldItemPose { Item = item, Primary = new HandGrip { Position = Vector3.one } });
            ViewerPoseStore store = new(asset);
            try
            {
                Assert.AreNotSame(asset, store.Working);
                Assert.IsTrue(store.Working.TryGet(item, out HeldItemPose working));
                working.Primary = new HandGrip { Position = Vector3.up };
                store.Working.SetGrip(item, HeldItemSituation.ThrowOver, new HandGrip { Position = Vector3.right });

                Assert.IsTrue(asset.TryGet(item, out HeldItemPose saved));
                Assert.AreEqual(Vector3.one, saved.Primary.Position);
                Assert.IsFalse(asset.TryGetGrip(item, HeldItemSituation.ThrowOver, out _));
            }
            finally
            {
                store.Dispose();
            }
        }

        [Test]
        public void ACapturedGrip_IsSavedByWhicheverSaveWritesItsItem()
        {
            HeldItemPoseLibrary asset = Library();
            GameObject gun = Item("Gun");
            GameObject other = Item("Other");
            ViewerPoseStore store = new(asset);
            try
            {
                store.MarkCaptured(gun);
                store.MarkCaptured(other);

                Assert.IsTrue(store.SaveItem(gun, out _));
                CollectionAssert.AreEqual(new[] { other }, store.Captured());

                Assert.IsTrue(store.SaveAll(out _));
                Assert.AreEqual(0, store.CapturedCount);
            }
            finally
            {
                store.Dispose();
            }
        }

        [Test]
        public void CopyItem_CopiesEveryHoldOfOneItemAndLeavesTheOthers()
        {
            HeldItemPoseLibrary from = Library();
            HeldItemPoseLibrary to = Library();
            GameObject gun = Item("Gun");
            GameObject other = Item("Other");

            from.Add(new HeldItemPose { Item = gun, Primary = new HandGrip { Position = Vector3.one }, HasSecondary = true });
            from.Add(new HeldItemPose { Item = other, Primary = new HandGrip { Position = Vector3.forward } });
            from.AddOneHanded(new HeldItemPose { Item = gun, Primary = new HandGrip { Position = Vector3.left } });
            from.SetGrip(gun, HeldItemSituation.ThrowOver, new HandGrip { Position = Vector3.right });
            from.SetGrip(gun, HeldItemSituation.Point, new HandGrip { Position = Vector3.down });
            from.SetDualWield(gun, true, new Vector3(0.1f, 0f, 0f));
            from.SetHandPose(gun, HeldItemSituation.Aim, false, Pose("c_index1_r", 30f));

            to.Add(new HeldItemPose { Item = gun, Primary = new HandGrip { Position = Vector3.zero } });
            to.Add(new HeldItemPose { Item = other, Primary = new HandGrip { Position = Vector3.back } });
            to.SetGrip(gun, HeldItemSituation.ThrowUnder, new HandGrip { Position = Vector3.up });

            ViewerPoseStore.CopyItem(from, to, gun);

            Assert.IsTrue(to.TryGet(gun, out HeldItemPose aim));
            Assert.AreEqual(Vector3.one, aim.Primary.Position);
            Assert.IsTrue(aim.HasSecondary);
            Assert.IsTrue(to.TryGetOneHanded(gun, out HeldItemPose oneHanded));
            Assert.AreEqual(Vector3.left, oneHanded.Primary.Position);
            Assert.IsTrue(to.TryGetGrip(gun, HeldItemSituation.ThrowOver, out HandGrip throwGrip));
            Assert.AreEqual(Vector3.right, throwGrip.Position);
            Assert.IsFalse(to.TryGetGrip(gun, HeldItemSituation.ThrowUnder, out _), "a grip the working copy dropped goes from the asset too");
            Assert.IsTrue(to.TryGetGrip(gun, HeldItemSituation.Point, out HandGrip pointGrip));
            Assert.AreEqual(Vector3.down, pointGrip.Position);
            Assert.IsTrue(to.TryGetDualWield(gun, out HeldItemDualWield dual) && dual.Custom);
            Assert.IsNotNull(to.GetHandPose(gun, HeldItemSituation.Aim, false));

            Assert.IsTrue(to.TryGet(other, out HeldItemPose untouched));
            Assert.AreEqual(Vector3.back, untouched.Primary.Position, "another item's pending edit stays unsaved");

            // The asset holds copies: a later edit of the working copy does not reach it.
            from.TryGet(gun, out HeldItemPose source);
            source.Primary = new HandGrip { Position = Vector3.zero };
            source.PrimaryFingers.Index.Curl = 50f;
            Assert.AreEqual(Vector3.one, aim.Primary.Position);
            Assert.AreEqual(0f, aim.PrimaryFingers.Index.Curl);
        }

        [Test]
        public void CopyHandPose_CopiesThatPoseAlone()
        {
            HeldItemPoseLibrary from = Library();
            HeldItemPoseLibrary to = Library();
            GameObject gun = Item("Gun");
            from.SetHandPose(gun, HeldItemSituation.Aim, false, Pose("c_index1_r", 30f));
            from.SetHandPose(gun, HeldItemSituation.Point, false, Pose("c_middle1_r", 40f));
            from.SetGrip(gun, HeldItemSituation.ThrowOver, new HandGrip { Position = Vector3.right });

            ViewerPoseStore.CopyHandPose(from, to, gun, HeldItemSituation.Aim, false);

            Assert.IsNotNull(to.GetHandPose(gun, HeldItemSituation.Aim, false));
            Assert.IsNull(to.GetHandPose(gun, HeldItemSituation.Point, false));
            Assert.IsFalse(to.TryGetGrip(gun, HeldItemSituation.ThrowOver, out _));

            from.RemoveHandPose(gun, HeldItemSituation.Aim, false);
            ViewerPoseStore.CopyHandPose(from, to, gun, HeldItemSituation.Aim, false);
            Assert.IsNull(to.GetHandPose(gun, HeldItemSituation.Aim, false), "a pose the working copy cleared is cleared in the asset");
        }

        [Test]
        public void EulerReadout_KeepsTheTypedAnglesPastNinety()
        {
            ViewerEulerReadout readout = new();
            Vector3 typed = new(120f, 0f, 0f);
            readout.Remember(typed);

            // Stored and read back as a grip is (as Euler angles), which Unity gives with X under 90.
            Quaternion stored = Quaternion.Euler(Quaternion.Euler(typed).eulerAngles);
            Assert.That(ViewerEulerReadout.Wrapped(stored).x, Is.EqualTo(60f).Within(0.01f));

            Vector3 shown = readout.Read(stored);
            Assert.That(shown.x, Is.EqualTo(120f).Within(1e-3f));
            Assert.That(shown.y, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(shown.z, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void EulerReadout_FollowsARotationChangedElsewhere()
        {
            ViewerEulerReadout readout = new();
            readout.Remember(new Vector3(120f, 0f, 0f));

            Vector3 shown = readout.Read(Quaternion.Euler(10f, 20f, 30f));
            Assert.That(shown.x, Is.EqualTo(10f).Within(0.01f));
            Assert.That(shown.y, Is.EqualTo(20f).Within(0.01f));
            Assert.That(shown.z, Is.EqualTo(30f).Within(0.01f));

            // Once another rotation was shown, the old typed angles are gone.
            Assert.That(readout.Read(Quaternion.Euler(120f, 0f, 0f)).x, Is.EqualTo(60f).Within(0.01f));
        }

        [Test]
        public void EulerReadout_MeasuresSmallTurns()
        {
            Quaternion a = Quaternion.Euler(10f, 20f, 30f);
            Quaternion b = a * Quaternion.AngleAxis(0.02f, Vector3.up);
            Assert.That(ViewerEulerReadout.Degrees(a, b), Is.EqualTo(0.02f).Within(0.002f));
            Assert.That(ViewerEulerReadout.Degrees(a, a), Is.EqualTo(0f).Within(1e-4f));
        }

        private static HoldGuide.Pose Pose(string bone, float degrees) => new()
        {
            Bones = new[] { bone },
            Rotations = new[] { Quaternion.AngleAxis(degrees, Vector3.left) },
        };

        private HeldItemPoseLibrary Library()
        {
            HeldItemPoseLibrary library = ScriptableObject.CreateInstance<HeldItemPoseLibrary>();
            _made.Add(library);
            return library;
        }

        private GameObject Item(string name)
        {
            GameObject item = new(name);
            _made.Add(item);
            return item;
        }
    }
}
