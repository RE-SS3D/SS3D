using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// An item's own carry bones over its hold style's pose (<see cref="HumanoidHoldPoses.FindOwnCarry"/>,
    /// <see cref="HumanoidHoldPoses.LayCarry"/>), and the arm of a hold other than carrying (the upper arm, forearm and wrist are
    /// turns on top of what the body does, <see cref="HoldGuide.ApplySituation"/> and <see cref="HoldGuide.TurnMemory"/>).
    /// </summary>
    public class HoldWristAndArmTests
    {
        private const float Tolerance = 1e-3f;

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

        private Transform Bone(string name, Transform parent, Vector3 localPosition)
        {
            GameObject go = new(name);
            _spawned.Add(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        private static HoldGuide.Pose PoseOf(string bone, Quaternion rotation, params (string, Quaternion)[] more)
        {
            HoldGuide.Pose pose = new() { Bones = new string[0], Rotations = new Quaternion[0] };
            pose.SetRotation(bone, rotation);
            foreach ((string name, Quaternion q) in more)
            {
                pose.SetRotation(name, q);
            }

            return pose;
        }

        [Test]
        public void AnItemsCarryBonesLieOverThePreset_TheBonesItDoesNotSetKeepThePreset()
        {
            Transform upper = Bone("upper_arm_r", null, Vector3.zero);
            Transform fore = Bone("forearm_r", upper, Vector3.right);
            Transform wrist = Bone(HoldGuide.WristBone, fore, Vector3.right);
            Dictionary<string, Transform> bones = new() { ["upper_arm_r"] = upper, ["forearm_r"] = fore, [HoldGuide.WristBone] = wrist };
            HoldGuide.Pose preset = PoseOf("upper_arm_r", Quaternion.Euler(10f, 0f, 0f), ("forearm_r", Quaternion.Euler(20f, 0f, 0f)), (HoldGuide.WristBone, Quaternion.Euler(0f, 30f, 0f)));
            HoldGuide.Pose own = PoseOf("forearm_r", Quaternion.Euler(0f, 0f, 55f));

            HumanoidHoldPoses.LayCarry(preset, HoldGuide.Resolve(preset, bones), own, HoldGuide.Resolve(own, bones), false, 1f);

            Assert.That(Quaternion.Angle(upper.localRotation, Quaternion.Euler(10f, 0f, 0f)), Is.LessThan(Tolerance), "not set by the item: the preset's");
            Assert.That(Quaternion.Angle(fore.localRotation, Quaternion.Euler(0f, 0f, 55f)), Is.LessThan(Tolerance), "set by the item: the item's, not a turn on the preset's");
            Assert.That(Quaternion.Angle(wrist.localRotation, Quaternion.Euler(0f, 30f, 0f)), Is.LessThan(Tolerance));
        }

        [Test]
        public void AnItemsCarryBonesTakeTheLeftArmMirrored()
        {
            Transform fore = Bone("forearm_r", null, Vector3.zero);
            Dictionary<string, Transform> bones = new() { ["forearm_r"] = fore };
            Quaternion right = Quaternion.Euler(20f, 40f, 60f);
            HoldGuide.Pose preset = PoseOf("forearm_r", Quaternion.Euler(5f, 0f, 0f));
            HoldGuide.Pose own = PoseOf("forearm_r", right);

            HumanoidHoldPoses.LayCarry(preset, HoldGuide.Resolve(preset, bones), own, HoldGuide.Resolve(own, bones), true, 1f);

            Assert.That(Quaternion.Angle(fore.localRotation, HoldGuide.MirrorRotation(right)), Is.LessThan(Tolerance));
        }

        [Test]
        public void AnItemWithoutCarryBonesKeepsThePreset()
        {
            Transform fore = Bone("forearm_r", null, Vector3.zero);
            Dictionary<string, Transform> bones = new() { ["forearm_r"] = fore };
            HoldGuide.Pose preset = PoseOf("forearm_r", Quaternion.Euler(20f, 0f, 0f));

            HumanoidHoldPoses.LayCarry(preset, HoldGuide.Resolve(preset, bones), null, null, false, 1f);

            Assert.That(Quaternion.Angle(fore.localRotation, Quaternion.Euler(20f, 0f, 0f)), Is.LessThan(Tolerance));
        }

        [Test]
        public void ASpawnedItemFindsItsPrefabsCarryBones_NotThoseOfAnotherHold()
        {
            HeldItemPoseLibrary library = ScriptableObject.CreateInstance<HeldItemPoseLibrary>();
            _assets.Add(library);
            GameObject prefab = new("SecurityPistol");
            _spawned.Add(prefab);
            prefab.AddComponent<Item>().Init("SecurityPistol", 1f, new List<Trait>());
            library.SetHandPose(prefab, HeldItemSituation.Aim, false, PoseOf("forearm_r", Quaternion.Euler(0f, 0f, 30f)));

            Assert.That(HumanoidHoldPoses.FindOwnCarry(library, "SecurityPistol(Clone)"), Is.Null, "an aimed pose is not a carry pose");
            Assert.That(HumanoidHoldPoses.FindOwnCarry(null, "SecurityPistol(Clone)"), Is.Null, "no library");

            library.SetHandPose(prefab, HeldItemSituation.Carry, false, PoseOf("forearm_r", Quaternion.Euler(0f, 0f, 55f)));
            HoldGuide.Pose own = HumanoidHoldPoses.FindOwnCarry(library, "SecurityPistol(Clone)");

            Assert.That(own, Is.Not.Null);
            Assert.That(own.Bones, Is.EqualTo(new[] { "forearm_r" }));
            Assert.That(Quaternion.Angle(own.Rotations[0], Quaternion.Euler(0f, 0f, 55f)), Is.LessThan(Tolerance));
            Assert.That(HumanoidHoldPoses.FindOwnCarry(library, "Stechkin(Clone)"), Is.Null, "another item's");
        }

        [Test]
        public void TheWristIsATurnOnTopOfTheBodys()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Quaternion body = Quaternion.Euler(10f, 20f, 30f);
            Quaternion turn = Quaternion.Euler(0f, 0f, 40f);
            wrist.localRotation = body;
            HoldGuide.Pose pose = PoseOf(HoldGuide.WristBone, turn);
            HoldGuide.ArmTurns memory = new();

            HoldGuide.ApplySituation(pose, new[] { wrist }, false, 1f, memory);

            Assert.That(Quaternion.Angle(wrist.localRotation, body * turn), Is.LessThan(Tolerance));
        }

        [Test]
        public void TheWristTurnIsScaledByTheWeight()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Quaternion turn = Quaternion.Euler(0f, 0f, 60f);
            HoldGuide.Pose pose = PoseOf(HoldGuide.WristBone, turn);
            HoldGuide.ArmTurns memory = new();

            HoldGuide.ApplySituation(pose, new[] { wrist }, false, 0.5f, memory);

            Assert.That(Quaternion.Angle(wrist.localRotation, Quaternion.Euler(0f, 0f, 30f)), Is.LessThan(Tolerance));
        }

        [Test]
        public void TheLeftWristTakesTheTurnMirrored()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Quaternion turn = Quaternion.Euler(20f, 30f, 40f);
            HoldGuide.Pose pose = PoseOf(HoldGuide.WristBone, turn);
            HoldGuide.ArmTurns memory = new();

            HoldGuide.ApplySituation(pose, new[] { wrist }, true, 1f, memory);

            Assert.That(Quaternion.Angle(wrist.localRotation, HoldGuide.MirrorRotation(turn)), Is.LessThan(Tolerance));
        }

        [Test]
        public void FingersAreSetNotTurned()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Transform finger = Bone("c_index1_r", wrist, Vector3.zero);
            finger.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Quaternion set = Quaternion.Euler(30f, 0f, 0f);
            HoldGuide.Pose pose = PoseOf(HoldGuide.WristBone, Quaternion.identity, ("c_index1_r", set));
            HoldGuide.ArmTurns memory = new();

            HoldGuide.ApplySituation(pose, new[] { wrist, finger }, false, 1f, memory);

            Assert.That(Quaternion.Angle(finger.localRotation, set), Is.LessThan(Tolerance));
        }

        [Test]
        public void TheArmCanBeLeftOutOrTurnedAlone()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Transform finger = Bone("c_index1_r", wrist, Vector3.zero);
            Quaternion turn = Quaternion.Euler(0f, 0f, 50f);
            Quaternion set = Quaternion.Euler(30f, 0f, 0f);
            HoldGuide.Pose pose = PoseOf(HoldGuide.WristBone, turn, ("c_index1_r", set));
            HoldGuide.ArmTurns memory = new();

            HoldGuide.ApplySituation(pose, new[] { wrist, finger }, false, 1f, memory, HoldGuide.SituationBones.Fingers);
            Assert.That(Quaternion.Angle(wrist.localRotation, Quaternion.identity), Is.LessThan(Tolerance), "the wrist was left out");
            Assert.That(Quaternion.Angle(finger.localRotation, set), Is.LessThan(Tolerance), "the finger was set");

            finger.localRotation = Quaternion.identity;
            HoldGuide.ApplySituation(pose, new[] { wrist, finger }, false, 1f, memory, HoldGuide.SituationBones.Arm);
            Assert.That(Quaternion.Angle(wrist.localRotation, turn), Is.LessThan(Tolerance), "the wrist was turned");
            Assert.That(Quaternion.Angle(finger.localRotation, Quaternion.identity), Is.LessThan(Tolerance), "the finger was left");
        }

        [Test]
        public void TheUpperArmAndForearmAreTurnsOnTopOfTheBodysToo()
        {
            Transform upper = Bone("upper_arm_r", null, Vector3.zero);
            Transform fore = Bone("forearm_r", upper, Vector3.right);
            Quaternion bodyUpper = Quaternion.Euler(10f, 20f, 30f);
            Quaternion bodyFore = Quaternion.Euler(40f, 0f, 5f);
            upper.localRotation = bodyUpper;
            fore.localRotation = bodyFore;
            Quaternion upperTurn = Quaternion.Euler(0f, 25f, 0f);
            Quaternion foreTurn = Quaternion.Euler(35f, 0f, 0f);
            HoldGuide.Pose pose = PoseOf("upper_arm_r", upperTurn, ("forearm_r", foreTurn));
            HoldGuide.ArmTurns memory = new();

            HoldGuide.ApplySituation(pose, new[] { upper, fore }, false, 1f, memory);

            Assert.That(Quaternion.Angle(upper.localRotation, bodyUpper * upperTurn), Is.LessThan(Tolerance), "a turn, not the pose");
            Assert.That(Quaternion.Angle(fore.localRotation, bodyFore * foreTurn), Is.LessThan(Tolerance));
        }

        [Test]
        public void EachArmBoneKeepsItsOwnTurnFromBuildingUp()
        {
            Transform upper = Bone("upper_arm_r", null, Vector3.zero);
            Transform fore = Bone("forearm_r", upper, Vector3.right);
            Quaternion bodyUpper = Quaternion.Euler(10f, 20f, 30f);
            Quaternion bodyFore = Quaternion.Euler(40f, 0f, 5f);
            upper.localRotation = bodyUpper;
            fore.localRotation = bodyFore;
            Quaternion upperTurn = Quaternion.Euler(0f, 25f, 0f);
            Quaternion foreTurn = Quaternion.Euler(35f, 0f, 0f);
            HoldGuide.ArmTurns memory = new();

            // Turned again, frame after frame, over bones nothing has posed again (a body that poses less often): the same turn,
            // not twice, for each bone from its own memory.
            for (int frame = 1; frame <= 3; frame++)
            {
                memory.Turn(0, upper, upperTurn, frame);
                memory.Turn(1, fore, foreTurn, frame);
            }

            Assert.That(Quaternion.Angle(upper.localRotation, bodyUpper * upperTurn), Is.LessThan(Tolerance));
            Assert.That(Quaternion.Angle(fore.localRotation, bodyFore * foreTurn), Is.LessThan(Tolerance));
        }

        [Test]
        public void TheArmTurnsAreOnlyTheArmBones()
        {
            Assert.That(HoldGuide.IsArmTurnBone("upper_arm_r"), Is.True);
            Assert.That(HoldGuide.IsArmTurnBone("forearm_r"), Is.True);
            Assert.That(HoldGuide.IsArmTurnBone(HoldGuide.WristBone), Is.True);
            Assert.That(HoldGuide.IsArmTurnBone("c_index1_r"), Is.False);
        }

        [Test]
        public void ATurnWrittenAgainOverAnUnposedBoneDoesNotBuildUp()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Quaternion body = Quaternion.Euler(5f, 10f, 15f);
            Quaternion turn = Quaternion.Euler(0f, 0f, 30f);
            wrist.localRotation = body;
            HoldGuide.TurnMemory memory = default;

            memory.Turn(wrist, turn, 1);
            memory.Turn(wrist, turn, 2);
            memory.Turn(wrist, turn, 3);

            Assert.That(Quaternion.Angle(wrist.localRotation, body * turn), Is.LessThan(Tolerance), "three frames, one turn");
        }

        [Test]
        public void ABoneThatWasPosedAgainStartsFromItsNewPose()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Quaternion turn = Quaternion.Euler(0f, 0f, 30f);
            wrist.localRotation = Quaternion.identity;
            HoldGuide.TurnMemory memory = default;
            memory.Turn(wrist, turn, 1);

            Quaternion fresh = Quaternion.Euler(40f, 0f, 0f);
            wrist.localRotation = fresh;
            memory.Turn(wrist, turn, 2);

            Assert.That(Quaternion.Angle(wrist.localRotation, fresh * turn), Is.LessThan(Tolerance));
        }

        [Test]
        public void TwoTurnsInOneFrameStack()
        {
            Transform wrist = Bone(HoldGuide.WristBone, null, Vector3.zero);
            Quaternion first = Quaternion.Euler(0f, 0f, 20f);
            Quaternion second = Quaternion.Euler(15f, 0f, 0f);
            HoldGuide.TurnMemory memory = default;

            memory.Turn(wrist, first, 7);
            memory.Turn(wrist, second, 7);

            Assert.That(Quaternion.Angle(wrist.localRotation, first * second), Is.LessThan(Tolerance));
        }

        // The arm hold the game gives an item ------------------------------------------------------------------------------------

        [Test]
        public void AnItemIsHeldAsAWeaponOnlyByAWeaponTrait_ElseAsAPlainItem()
        {
            Trait weapon = ScriptableObject.CreateInstance<Trait>();
            weapon.Name = "Weapon";
            Trait ranged = ScriptableObject.CreateInstance<Trait>();
            ranged.Name = "Ranged";
            try
            {
                Assert.That(SS3D.Systems.Entities.Humanoid.HumanoidBodyStateBridge.ArmHoldFor(new[] { weapon, ranged }), Is.EqualTo(ArmHoldPose.Weapon));
                Assert.That(SS3D.Systems.Entities.Humanoid.HumanoidBodyStateBridge.ArmHoldFor(new[] { ranged }), Is.EqualTo(ArmHoldPose.Item), "a stun baton without the trait is a plain item");
                Assert.That(SS3D.Systems.Entities.Humanoid.HumanoidBodyStateBridge.ArmHoldFor(new Trait[0]), Is.EqualTo(ArmHoldPose.Item));
                Assert.That(SS3D.Systems.Entities.Humanoid.HumanoidBodyStateBridge.ArmHoldFor(null), Is.EqualTo(ArmHoldPose.Item));
            }
            finally
            {
                Object.DestroyImmediate(weapon);
                Object.DestroyImmediate(ranged);
            }
        }
    }
}
