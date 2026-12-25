using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The grips and hand poses an item can have of its own in <see cref="HeldItemPoseLibrary"/>, apart from its combat grips: the
    /// throw grips from above and below the waist, the point grip, and the sparse hand poses per situation and hand.
    /// </summary>
    public class HeldItemPoseLibraryTests
    {
        private readonly List<GameObject> _spawned = new();
        private readonly List<Object> _assets = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            foreach (Object asset in _assets)
            {
                Object.DestroyImmediate(asset);
            }

            _spawned.Clear();
            _assets.Clear();
        }

        [Test]
        public void Library_ThrowGrips_SetReplaceFindByNameAndRemove()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject bottle = CreateItem("Bottle");
            GameObject other = CreateItem("Other");

            Assert.IsFalse(library.TryGetGrip(bottle, HeldItemSituation.ThrowOver, out _));

            library.SetGrip(bottle, HeldItemSituation.ThrowOver, new HandGrip { Position = Vector3.up });
            library.SetGrip(bottle, HeldItemSituation.ThrowOver, new HandGrip { Position = Vector3.right });

            Assert.AreEqual(1, library.ThrowGrips.Count, "setting it again replaces it");
            Assert.IsTrue(library.TryGetGrip(bottle, HeldItemSituation.ThrowOver, out HandGrip grip));
            Assert.AreEqual(Vector3.right, grip.Position);
            Assert.IsTrue(library.TryGetThrowGripByName("Bottle(Clone)", out _), "a spawned copy finds its prefab's grip");
            Assert.IsTrue(library.TryGetThrowGripByName("Bottle (Clone)", out _));
            Assert.IsFalse(library.TryGetThrowGripByName("Other", out _));
            Assert.IsFalse(library.TryGetGrip(other, HeldItemSituation.ThrowOver, out _));

            Assert.IsTrue(library.RemoveGrip(bottle, HeldItemSituation.ThrowOver));
            Assert.IsFalse(library.RemoveGrip(bottle, HeldItemSituation.ThrowOver));
            Assert.AreEqual(0, library.ThrowGrips.Count);
        }


        [Test]
        public void Library_ThrowUnderGrips_FallBackToTheThrowGripByName_AndTheirOwnWins()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem("Grenade");

            Assert.IsFalse(library.TryGetThrowGripByName("Grenade(Clone)", true, out _), "neither");

            library.SetGrip(prefab, HeldItemSituation.ThrowOver, new HandGrip { Position = Vector3.up });
            Assert.IsTrue(library.TryGetThrowGripByName("Grenade(Clone)", true, out HandGrip fallback));
            Assert.AreEqual(Vector3.up, fallback.Position, "from below with only a grip from above: that one");

            library.SetGrip(prefab, HeldItemSituation.ThrowUnder, new HandGrip { Position = Vector3.forward });
            Assert.IsTrue(library.TryGetThrowGripByName("Grenade(Clone)", true, out HandGrip under));
            Assert.AreEqual(Vector3.forward, under.Position);
            Assert.IsTrue(library.TryGetThrowGripByName("Grenade(Clone)", false, out HandGrip over));
            Assert.AreEqual(Vector3.up, over.Position, "from above is not changed by it");

            library.SetGrip(prefab, HeldItemSituation.ThrowUnder, new HandGrip { Position = Vector3.right });
            Assert.AreEqual(1, library.ThrowUnderGrips.Count, "set replaces");
            Assert.IsTrue(library.RemoveGrip(prefab, HeldItemSituation.ThrowUnder));
            Assert.IsFalse(library.RemoveGrip(prefab, HeldItemSituation.ThrowUnder));
        }


        [Test]
        public void Library_PointGrips_SetReplaceFindByNameAndRemove_ApartFromTheThrowGrips()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject bottle = CreateItem("Bottle");

            Assert.IsFalse(library.TryGetGrip(bottle, HeldItemSituation.Point, out _));

            library.SetGrip(bottle, HeldItemSituation.Point, new HandGrip { Position = Vector3.up });
            library.SetGrip(bottle, HeldItemSituation.Point, new HandGrip { Position = Vector3.right });

            Assert.AreEqual(1, library.PointGrips.Count, "setting it again replaces it");
            Assert.IsTrue(library.TryGetGrip(bottle, HeldItemSituation.Point, out HandGrip grip));
            Assert.AreEqual(Vector3.right, grip.Position);
            Assert.IsTrue(library.TryGetPointGripByName("Bottle(Clone)", out _), "a spawned copy finds its prefab's grip");
            Assert.IsFalse(library.TryGetPointGripByName("Other", out _));
            Assert.IsFalse(library.TryGetGrip(bottle, HeldItemSituation.ThrowOver, out _), "a point grip is not a throw grip");

            Assert.IsTrue(library.RemoveGrip(bottle, HeldItemSituation.Point));
            Assert.IsFalse(library.RemoveGrip(bottle, HeldItemSituation.Point));
            Assert.AreEqual(0, library.PointGrips.Count);
        }


        [Test]
        public void Library_HandPoses_SetReplaceFindByNameRemove_PerSituationAndHand()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem("C20R");

            Assert.IsNull(library.GetHandPoseByName("C20R(Clone)", HeldItemSituation.Aim, false));

            library.SetHandPose(prefab, HeldItemSituation.Aim, false, Fingers(("c_index1_r", 30f)));
            library.SetHandPose(prefab, HeldItemSituation.Aim, true, Fingers(("c_index1_r", 50f), ("c_index2_r", 10f)));
            library.SetHandPose(prefab, HeldItemSituation.ThrowUnder, false, Fingers(("c_thumb1_r", 20f)));
            library.SetHandPose(prefab, HeldItemSituation.Aim, false, Fingers(("c_index1_r", 35f)));

            Assert.AreEqual(3, library.HandPoses.Count, "set replaces what the situation and hand had");
            Assert.AreEqual(1, library.GetHandPoseByName("C20R(Clone)", HeldItemSituation.Aim, false).Bones.Length);
            Assert.AreEqual(2, library.GetHandPoseByName("C20R(Clone)", HeldItemSituation.Aim, true).Bones.Length);
            Assert.IsNull(library.GetHandPoseByName("C20R", HeldItemSituation.Point, false));

            HeldItemHandPose stored = library.GetHandPose(prefab, HeldItemSituation.Aim, false);
            Assert.AreSame(stored.AsPose(), stored.AsPose(), "the same pose object, so the game looks its bones up once");
            Assert.AreEqual(stored.Bones.Length, stored.AsPose().Bones.Length);

            Assert.IsTrue(library.RemoveHandPose(prefab, HeldItemSituation.Aim, true));
            Assert.IsFalse(library.RemoveHandPose(prefab, HeldItemSituation.Aim, true));
            Assert.AreEqual(2, library.HandPoses.Count);
        }


        private static HoldGuide.Pose Fingers(params (string Bone, float Degrees)[] bones)
        {
            HoldGuide.Pose pose = new() { Bones = new string[0], Rotations = new Quaternion[0] };
            foreach ((string bone, float degrees) in bones)
            {
                pose.SetRotation(bone, Quaternion.Euler(0f, 0f, degrees));
            }

            return pose;
        }

        private HeldItemPoseLibrary CreateLibrary()
        {
            HeldItemPoseLibrary library = ScriptableObject.CreateInstance<HeldItemPoseLibrary>();
            _assets.Add(library);
            return library;
        }

        private GameObject CreateItem(string name)
        {
            GameObject go = new(name);
            _spawned.Add(go);
            go.AddComponent<Item>().Init(name, 1f, new List<Trait>());
            return go;
        }
    }
}
