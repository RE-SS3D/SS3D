using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Phase 2 pieces of the procedural animator that run without Play Mode: hand axes, pose blending, held items.</summary>
    public class ProceduralCombatTests
    {
        private const string KeyPosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string WeaponsPath = "Assets/Content/WorldObjects/Items/Weapons/";

        private GameObject _human;

        [TearDown]
        public void TearDown()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
            }
        }

        private ProceduralRig CreateRig()
        {
            // Instantiated in Edit Mode, so no component wakes; the bones hold the model's rest pose.
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            Assert.IsTrue(ProceduralRig.TryCreate(_human.transform, out ProceduralRig rig, out string error), error);
            return rig;
        }

        /// <summary>The pistol's stance is a pistol held out; a gun aimed with one hand from the hip is its own hold, whatever its kind.</summary>
        [Test]
        public void CombatState_AGunFromTheHipIsNotThePistolStance()
        {
            ProceduralCombatState pistol = new() { Mode = HumanoidCombatMode.Ranged, PistolHold = true };
            Assert.IsTrue(pistol.PistolStance);
            Assert.IsFalse(pistol.HipHold);

            ProceduralCombatState hip = new() { Mode = HumanoidCombatMode.Ranged, OneHanded = true };
            Assert.IsTrue(hip.HipHold);
            Assert.IsFalse(hip.PistolStance);

            ProceduralCombatState pistolOneHanded = new() { Mode = HumanoidCombatMode.Ranged, PistolHold = true, OneHanded = true };
            Assert.IsFalse(pistolOneHanded.PistolStance, "a hip hold takes the pistol's too (the game sets OneHanded only for a gun that is not a pistol)");
            Assert.IsTrue(pistolOneHanded.HipHold);

            ProceduralCombatState pistolOffHandBusy = new() { Mode = HumanoidCombatMode.Ranged, PistolHold = true, OffHandBusy = true };
            Assert.IsTrue(pistolOffHandBusy.PistolOneHanded, "a pistol with the other hand busy is aimed with one hand, outside the two-handed stance");
            Assert.IsFalse(pistol.PistolOneHanded, "the other hand is free to cup it");
            Assert.IsFalse(hip.PistolOneHanded, "a gun from the hip is its own hold");
            Assert.IsFalse(new ProceduralCombatState { Mode = HumanoidCombatMode.Melee, PistolHold = true, OffHandBusy = true }.PistolOneHanded);

            ProceduralCombatState melee = new() { Mode = HumanoidCombatMode.Melee, OneHanded = true };
            Assert.IsFalse(melee.HipHold, "only a ranged weapon is held from the hip");
            Assert.IsFalse(new ProceduralCombatState().HipHold);
        }

        /// <summary>
        /// A gun in one hand takes its own one-handed grip and hand pose, whether it is held from the hip or is a pistol held out with
        /// the other hand busy; a pistol with the other hand free, and a gun in two hands, take the two-handed aim's.
        /// </summary>
        [Test]
        public void CombatState_GunInOneHand_IsTheHipHoldAndThePistolWithABusyHandAlike()
        {
            Assert.IsTrue(new ProceduralCombatState { Mode = HumanoidCombatMode.Ranged, OneHanded = true }.GunInOneHand, "any gun from the hip");
            Assert.IsTrue(new ProceduralCombatState { Mode = HumanoidCombatMode.Ranged, PistolHold = true, OffHandBusy = true }.GunInOneHand,
                "a pistol held out with the other hand busy");
            Assert.IsFalse(new ProceduralCombatState { Mode = HumanoidCombatMode.Ranged, PistolHold = true }.GunInOneHand, "the other hand cups it");
            Assert.IsFalse(new ProceduralCombatState { Mode = HumanoidCombatMode.Ranged }.GunInOneHand, "a gun in two hands");
            Assert.IsFalse(new ProceduralCombatState { Mode = HumanoidCombatMode.Melee, PistolHold = true, OffHandBusy = true, OneHanded = true }.GunInOneHand,
                "only a ranged weapon is held in one hand");
        }

        /// <summary>A second gun is aimed alongside the first only in a one-handed hold (a pistol held out, or any gun from the hip).</summary>
        [Test]
        public void CombatState_ASecondGunNeedsAOneHandedHold()
        {
            GameObject muzzle = new("Second muzzle");
            try
            {
                ProceduralCombatState pistol = new() { Mode = HumanoidCombatMode.Ranged, PistolHold = true, OffHandMuzzle = muzzle.transform };
                Assert.IsTrue(pistol.DualWield, "two pistols held out");

                ProceduralCombatState hip = new() { Mode = HumanoidCombatMode.Ranged, OneHanded = true, OffHandMuzzle = muzzle.transform };
                Assert.IsTrue(hip.DualWield, "two guns from the hip");

                ProceduralCombatState rifle = new() { Mode = HumanoidCombatMode.Ranged, OffHandMuzzle = muzzle.transform };
                Assert.IsFalse(rifle.DualWield, "a rifle in two hands has no hand left for a second gun");

                ProceduralCombatState alone = new() { Mode = HumanoidCombatMode.Ranged, PistolHold = true };
                Assert.IsFalse(alone.DualWield, "no second muzzle");

                ProceduralCombatState melee = new() { Mode = HumanoidCombatMode.Melee, PistolHold = true, OffHandMuzzle = muzzle.transform };
                Assert.IsFalse(melee.DualWield, "only a ranged weapon is aimed");
            }
            finally
            {
                Object.DestroyImmediate(muzzle);
            }
        }

        [Test]
        public void HandAxes_TurnToward_PointsTheFingersAndPalm()
        {
            GameObject hand = new("Hand");
            try
            {
                HandAxes axes = new(Vector3.forward, Vector3.down);
                hand.transform.rotation = Quaternion.Euler(20f, 70f, -35f);

                hand.transform.rotation = axes.TurnToward(hand.transform, Vector3.right, Vector3.up) * hand.transform.rotation;

                Assert.That(Vector3.Angle(hand.transform.rotation * axes.Finger, Vector3.right), Is.LessThan(0.5f));
                Assert.That(Vector3.Angle(hand.transform.rotation * axes.Palm, Vector3.up), Is.LessThan(0.5f));
            }
            finally
            {
                Object.DestroyImmediate(hand);
            }
        }

        [Test]
        public void HumanRig_FindsTheItemDisplaysAndHandAxes()
        {
            ProceduralRig rig = CreateRig();

            Assert.IsNotNull(rig.HoldLeft, "No hold.l on the Human.");
            Assert.IsNotNull(rig.HoldRight, "No hold.r on the Human.");
            foreach ((TwoBoneChain arm, HandAxes axes, string side) in new[] { (rig.ArmLeft, rig.HandAxesLeft, "left"), (rig.ArmRight, rig.HandAxesRight, "right") })
            {
                Assert.IsTrue(axes.IsValid, $"No {side} hand axes.");
                Vector3 forearm = (arm.End.position - arm.Lower.position).normalized;
                Vector3 finger = arm.End.rotation * axes.Finger;
                // The fingers carry on from the forearm in the rest pose, and the palms of a T-pose face down.
                Assert.That(Vector3.Dot(finger, forearm), Is.GreaterThan(0.8f), $"The {side} finger axis does not follow the forearm.");
                Assert.That(Vector3.Dot(arm.End.rotation * axes.Palm, Vector3.down), Is.GreaterThan(0.5f), $"The {side} palm does not face down in the rest pose.");
            }
        }

        [Test]
        public void ApplyPoseBlend_PutsTheHipsBetweenTheTwoPoses()
        {
            ProceduralRig rig = CreateRig();
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            Assert.IsTrue(library.TryGet("Idle", out HumanoidKeyPose idle));
            Assert.IsTrue(library.TryGet("Rifle", out HumanoidKeyPose rifle));

            rig.ApplyPoseBlend(idle, rifle, 0.5f);

            Vector3 expected = Vector3.Lerp(idle.HipsPosition, rifle.HipsPosition, 0.5f);
            Assert.That(Vector3.Distance(rig.ToRootSpace(rig.Hips.position), expected), Is.LessThan(0.001f));
        }

        [Test]
        public void ApplyPoseMix_AveragesThePosesByWeight()
        {
            ProceduralRig rig = CreateRig();
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            Assert.IsTrue(library.TryGet("Idle", out HumanoidKeyPose idle));
            Assert.IsTrue(library.TryGet("Rifle", out HumanoidKeyPose rifle));
            rig.ApplyPose(idle);
            Quaternion idleChest = rig.Chest.localRotation;
            rig.ApplyPose(rifle);
            Quaternion rifleChest = rig.Chest.localRotation;

            rig.ApplyPoseMix(new[] { idle, rifle }, new[] { 0f, 2f }, out Vector3 onlyRifle, out _);
            Assert.That(Vector3.Distance(onlyRifle, rifle.HipsPosition), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(rig.Chest.localRotation, rifleChest), Is.LessThan(0.05f), "A zero weight takes no part.");

            rig.ApplyPoseMix(new[] { idle, rifle }, new[] { 1f, 1f }, out Vector3 half, out _);
            Assert.That(Vector3.Distance(half, Vector3.Lerp(idle.HipsPosition, rifle.HipsPosition, 0.5f)), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(rig.ToRootSpace(rig.Hips.position), half), Is.LessThan(0.0001f));
            float toIdle = Quaternion.Angle(rig.Chest.localRotation, idleChest);
            float toRifle = Quaternion.Angle(rig.Chest.localRotation, rifleChest);
            Assert.That(Mathf.Abs(toIdle - toRifle), Is.LessThan(0.1f), "Equal weights land halfway.");
            Assert.That(toIdle + toRifle, Is.EqualTo(Quaternion.Angle(idleChest, rifleChest)).Within(0.1f));
        }

        [Test]
        public void BlendArmToward_MovesOnlyThatArm()
        {
            ProceduralRig rig = CreateRig();
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            Assert.IsTrue(library.TryGet("Idle", out HumanoidKeyPose idle));
            Assert.IsTrue(library.TryGet("Rifle", out HumanoidKeyPose rifle));
            rig.ApplyPose(idle);
            Quaternion idleLeft = rig.ArmLeft.Lower.localRotation;
            rig.ApplyPose(rifle);
            Quaternion rifleRight = rig.ArmRight.Lower.localRotation;
            Quaternion rifleChest = rig.Chest.localRotation;

            rig.BlendArmToward(idle, true, 1f);

            Assert.That(Quaternion.Angle(rig.ArmLeft.Lower.localRotation, idleLeft), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(rig.ArmRight.Lower.localRotation, rifleRight), Is.LessThan(0.05f), "The other arm stays.");
            Assert.That(Quaternion.Angle(rig.Chest.localRotation, rifleChest), Is.LessThan(0.05f), "The torso stays.");
        }

        [TestCase("hand_l", "hand_r")]
        [TestCase("c_index2_r", "c_index2_l")]
        [TestCase("hold.l", "hold.r")]
        [TestCase("chest", "chest")]
        public void MirrorName_SwapsTheSide(string name, string expected)
        {
            Assert.AreEqual(expected, ProceduralRig.MirrorName(name));
        }

        [Test]
        public void Mirror_PutsEachHandWhereTheOtherWasReflected()
        {
            ProceduralRig rig = CreateRig();
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            Assert.IsTrue(library.TryGet("Rifle", out HumanoidKeyPose rifle));
            rig.ApplyPose(rifle);
            Vector3 right = rig.ToRootSpace(rig.ArmRight.End.position);
            Quaternion rightRotation = rig.ToRootSpace(rig.ArmRight.End.rotation);
            Vector3 leftFoot = rig.ToRootSpace(rig.LegLeft.End.position);

            HumanoidKeyPose mirrored = rig.Mirror(rifle, "Rifle (left hand)");
            rig.ApplyPose(mirrored);

            Assert.That(Vector3.Distance(rig.ToRootSpace(rig.ArmLeft.End.position), ProceduralRig.Reflect(right)), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(rig.ToRootSpace(rig.LegRight.End.position), ProceduralRig.Reflect(leftFoot)), Is.LessThan(0.001f));
            // The left hand's bone turned as the right one's reflection, up to the fixed difference of the two sides' axes.
            Vector3 rightFinger = rightRotation * rig.HandAxesRight.Finger;
            Vector3 leftFinger = rig.ToRootSpace(rig.ArmLeft.End.rotation) * rig.HandAxesLeft.Finger;
            Assert.That(Vector3.Angle(leftFinger, ProceduralRig.Reflect(rightFinger)), Is.LessThan(1f));
        }

        [Test]
        public void Mirror_Twice_GivesThePoseBack()
        {
            ProceduralRig rig = CreateRig();
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            Assert.IsTrue(library.TryGet("Rifle", out HumanoidKeyPose rifle));
            rig.ApplyPose(rifle);
            Vector3 hand = rig.ToRootSpace(rig.ArmRight.End.position);
            Quaternion chest = rig.Chest.localRotation;

            rig.ApplyPose(rig.Mirror(rig.Mirror(rifle, "once"), "twice"));

            Assert.That(Vector3.Distance(rig.ToRootSpace(rig.ArmRight.End.position), hand), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(rig.Chest.localRotation, chest), Is.LessThan(0.1f));
        }

        [Test]
        public void MirroredGrip_HoldsTheItemWhereTheMirrorWouldBe()
        {
            ProceduralRig rig = CreateRig();
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            Assert.IsTrue(library.TryGet("Rifle", out HumanoidKeyPose rifle));
            Vector3 inHand = new(0.03f, 0.09f, -0.02f);
            Quaternion inHandRotation = Quaternion.Euler(-80f, 20f, 15f);
            Vector3 handOnItem = new(-0.04f, 0.02f, 0.21f);
            Quaternion handOnItemRotation = Quaternion.Euler(10f, -60f, 95f);

            rig.ApplyPose(rifle);
            Transform right = rig.ArmRight.End;
            Vector3 item = rig.ToRootSpace(right.TransformPoint(inHand / right.lossyScale.x));
            Quaternion itemRotation = rig.ToRootSpace(right.rotation * inHandRotation);
            Quaternion support = itemRotation * handOnItemRotation;

            rig.ApplyPose(rig.Mirror(rifle, "Rifle (left hand)"));
            Transform left = rig.ArmLeft.End;
            Vector3 mirroredInHand = inHand;
            Quaternion mirroredInHandRotation = inHandRotation;
            rig.MirrorInBone(left, ref mirroredInHand, ref mirroredInHandRotation);
            Vector3 mirroredHandOnItem = handOnItem;
            Quaternion mirroredHandOnItemRotation = handOnItemRotation;
            rig.MirrorHandOnItem(rig.ArmRight.End, ref mirroredHandOnItem, ref mirroredHandOnItemRotation);
            Vector3 mirroredItem = rig.ToRootSpace(left.TransformPoint(mirroredInHand / left.lossyScale.x));
            Quaternion mirroredItemRotation = rig.ToRootSpace(left.rotation * mirroredInHandRotation);

            Assert.That(Vector3.Distance(mirroredItem, ProceduralRig.Reflect(item)), Is.LessThan(0.001f), "The item sits at its reflection.");
            Assert.That(Quaternion.Angle(mirroredItemRotation, ProceduralRig.Reflect(itemRotation)), Is.LessThan(0.1f));
            // The support hand on the mirrored item is the reflection of the other hand's grip, in that hand's own axes.
            Quaternion mirroredSupport = mirroredItemRotation * mirroredHandOnItemRotation;
            Vector3 supportFinger = support * rig.HandAxesLeft.Finger;
            Vector3 mirroredSupportFinger = mirroredSupport * rig.HandAxesRight.Finger;
            Assert.That(Vector3.Angle(mirroredSupportFinger, ProceduralRig.Reflect(supportFinger)), Is.LessThan(1f));
        }

        [Test]
        public void KeyPoseCapture_TakesTheBonesNotTheHeldItem()
        {
            ProceduralRig rig = CreateRig();
            GameObject item = new("Held Copy");
            item.transform.SetParent(rig.HoldRight, false);
            _human.transform.SetPositionAndRotation(new Vector3(2f, 0.5f, -1f), Quaternion.Euler(0f, 70f, 0f));

            HumanoidKeyPose pose = HumanoidKeyPose.Capture("Captured", _human.transform, rig.Hips);

            Assert.That(pose.BoneNames, Does.Contain(HumanoidBoneNames.HoldRight));
            Assert.That(pose.BoneNames, Does.Not.Contain("Held Copy"), "What hangs from an item display is not a bone.");
            Assert.That(Vector3.Distance(pose.HipsPosition, rig.ToRootSpace(rig.Hips.position)), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(pose.HipsRotation, rig.ToRootSpace(rig.Hips.rotation)), Is.LessThan(0.05f));
        }

        [Test]
        public void KeyPoseAverage_IsTheMeanOfTheSamples()
        {
            string[] bones = { "hips", "spine" };
            HumanoidKeyPose a = new("A", new Vector3(0f, 0.8f, 0f), Quaternion.identity, bones, new[] { Quaternion.identity, Quaternion.Euler(0f, 0f, 0f) });
            // The second sample's spine as -q: the same rotation from the other side of the 4-sphere.
            Quaternion ninety = Quaternion.Euler(0f, 90f, 0f);
            HumanoidKeyPose b = new("B", new Vector3(0f, 0.6f, 0.2f), Quaternion.identity, bones, new[] { Quaternion.identity, new Quaternion(-ninety.x, -ninety.y, -ninety.z, -ninety.w) });

            HumanoidKeyPose mean = HumanoidKeyPose.Average("Mean", new[] { a, b });

            Assert.AreEqual("Mean", mean.Name);
            Assert.That(Vector3.Distance(mean.HipsPosition, new Vector3(0f, 0.7f, 0.1f)), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(mean.GetLocalRotation(1), Quaternion.Euler(0f, 45f, 0f)), Is.LessThan(0.05f));
        }

        [Test]
        public void KeyPoseLibrary_SetPoseReplacesByNameAndFindsTheMovingPose()
        {
            HumanoidKeyPoseLibrary library = ScriptableObject.CreateInstance<HumanoidKeyPoseLibrary>();
            try
            {
                string[] bones = { "hips" };
                Quaternion[] rotations = { Quaternion.identity };
                library.SetPose(new HumanoidKeyPose("Stance", Vector3.zero, Quaternion.identity, bones, rotations));
                library.SetPose(new HumanoidKeyPose("Stance", Vector3.up, Quaternion.identity, bones, rotations));
                Assert.AreEqual(1, library.Poses.Count, "A pose of the same name is replaced.");
                Assert.IsTrue(library.TryGet("Stance", out HumanoidKeyPose stance));
                Assert.AreEqual(Vector3.up, stance.HipsPosition);
                Assert.IsFalse(library.TryGetMoving(stance, out _));

                library.SetPose(new HumanoidKeyPose("Stance" + HumanoidKeyPoseLibrary.MovingSuffix, Vector3.zero, Quaternion.identity, bones, rotations));
                library.SetPose(new HumanoidKeyPose("Stance.MovingLeft", Vector3.zero, Quaternion.identity, bones, rotations));
                Assert.IsTrue(library.TryGetMoving(stance, out HumanoidKeyPose moving));
                Assert.AreEqual("Stance.Moving", moving.Name);
                Assert.IsTrue(library.TryGetMoving(stance, MoveDirection.Left, false, out HumanoidKeyPose left));
                Assert.AreEqual("Stance.MovingLeft", left.Name);
                Assert.IsFalse(library.TryGetMoving(stance, MoveDirection.Back, false, out _));
                Assert.IsFalse(library.TryGetMoving(stance, MoveDirection.Left, true, out _), "No running pose was added.");
            }
            finally
            {
                Object.DestroyImmediate(library);
            }
        }

        [Test]
        public void HumanKeyPoses_HoldTheCapturedArmedStances()
        {
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
            ProceduralBodySettings settings = new();
            // Captured from the Animator twin in the viewer (Capture the armed stances); re-capture there if the clips change.
            foreach (string stance in new[] { settings.MeleeWeaponPose, settings.RiflePose, settings.PistolPose })
            {
                Assert.IsTrue(library.TryGet(stance, out HumanoidKeyPose pose), $"No '{stance}' pose: capture the armed stances in the viewer.");
                Assert.That(pose.BoneNames, Does.Contain(HumanoidBoneNames.Chest));
                foreach (MoveDirection direction in System.Enum.GetValues(typeof(MoveDirection)))
                {
                    Assert.IsTrue(library.TryGetMoving(pose, direction, false, out _), $"No {direction} walking pose for '{stance}'.");
                    Assert.IsTrue(library.TryGetMoving(pose, direction, true, out _), $"No {direction} running pose for '{stance}'.");
                }
            }

            Assert.IsTrue(library.TryGet(settings.MeleePose, out _), "Unarmed melee keeps the baked guard pose.");
        }

        [Test]
        public void HandGrip_ItemInHandIsTheGripsInverse()
        {
            Vector3 itemPosition = new(0.3f, 1.1f, -0.4f);
            Quaternion itemRotation = Quaternion.Euler(-90f, 35f, 10f);
            Vector3 handPosition = new(0.25f, 1.2f, -0.2f);
            Quaternion handRotation = Quaternion.Euler(15f, -70f, 120f);
            Quaternion toItem = Quaternion.Inverse(itemRotation);
            HandGrip grip = HandGrip.FromHandInItem(toItem * (handPosition - itemPosition), toItem * handRotation);

            grip.ItemInHand(out Vector3 local, out Quaternion localRotation);

            // The item placed from the hand with that local pose lands back where it was.
            Assert.That(Vector3.Distance(handPosition + (handRotation * local), itemPosition), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(handRotation * localRotation, itemRotation), Is.LessThan(0.05f));
        }

        [Test]
        public void PoseIn_ExpressesAWorldPoseInAFramesSpace()
        {
            GameObject frame = new("Frame");
            try
            {
                frame.transform.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(10f, 80f, -20f));
                Vector3 position = new(1.2f, 1.7f, 3.4f);
                Quaternion rotation = Quaternion.Euler(-35f, 15f, 60f);

                HandGrip local = ViewerItemPositioning.PoseIn(frame.transform, position, rotation);

                Assert.That(Vector3.Distance(frame.transform.position + (frame.transform.rotation * local.Position), position), Is.LessThan(0.0001f));
                Assert.That(Quaternion.Angle(frame.transform.rotation * local.RotationQuaternion, rotation), Is.LessThan(0.05f));
            }
            finally
            {
                Object.DestroyImmediate(frame);
            }
        }

        [Test]
        public void HandGizmo_IsAPalmFingersAndThumbAroundTheWrist()
        {
            HandAxes axes = new(Vector3.forward, Vector3.down, Vector3.left);

            var points = ViewerHandGizmo.Segments(Vector3.zero, Quaternion.identity, axes);

            Assert.AreEqual(0, points.Count % 2, "Segments come in pairs.");
            Assert.That(points.Count / 2, Is.EqualTo(14), "Palm quad (4), four two-part fingers (8), thumb and palm line (2).");
            foreach (Vector3 point in points)
            {
                Assert.That(point.magnitude, Is.LessThan(0.2f), "The hand stays a hand's size round the wrist.");
            }
        }

        [Test]
        public void HeldItemPoseLibrary_FindsEntriesAndChecksTheGripBase()
        {
            HeldItemPoseLibrary library = ScriptableObject.CreateInstance<HeldItemPoseLibrary>();
            try
            {
                GameObject baton = AssetDatabase.LoadAssetAtPath<GameObject>(WeaponsPath + "StunBaton.prefab");
                library.Add(new HeldItemPose { Item = baton });

                Assert.IsTrue(library.TryGet(baton, out HeldItemPose pose));
                Assert.AreEqual(0, library.IndexOf(baton));
                Assert.IsNull(library.GripBase(false), "No grip base was captured yet.");
                Assert.Throws<System.ArgumentException>(() => library.SetGripBase(false, new Quaternion[3]));

                library.SetGripBase(false, new Quaternion[HeldItemPoseLibrary.GripBaseJoints]);
                Assert.IsNotNull(library.GripBase(false));
                Assert.IsNull(library.GripBase(true));
                Assert.AreEqual(25f, new FingerShape { Curl = 20f, Joint2 = 5f }.JointCurl(1));
            }
            finally
            {
                Object.DestroyImmediate(library);
            }
        }

        [TestCase("M4", ViewerItemKind.Rifle)]
        [TestCase("C20R", ViewerItemKind.Rifle)]
        [TestCase("SecurityPistol", ViewerItemKind.Pistol)]
        [TestCase("Taser", ViewerItemKind.Pistol)]
        [TestCase("StunBaton", ViewerItemKind.Melee)]
        public void HeldItem_KindFollowsTheGunsHoldStyle(string prefabName, ViewerItemKind expected)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WeaponsPath + prefabName + ".prefab");
            Assert.IsNotNull(prefab, prefabName);

            Assert.AreEqual(expected, ViewerHeldItem.KindOf(prefab));
        }

        [Test]
        public void HeldItem_IsAMeshOnlyCopyWithAMuzzle()
        {
            ProceduralRig rig = CreateRig();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WeaponsPath + "M4.prefab");

            GameObject held = ViewerHeldItem.Attach(prefab, rig.HoldRight, false, out Transform muzzle);

            Assert.AreEqual(rig.HoldRight, held.transform.parent);
            Assert.IsNotNull(muzzle, "No muzzle on the held gun.");
            Assert.IsTrue(muzzle.IsChildOf(held.transform));
            Assert.That(held.GetComponentsInChildren<MeshRenderer>(true).Length, Is.GreaterThan(0), "Nothing to see.");
            foreach (Component component in held.GetComponentsInChildren<Component>(true))
            {
                Assert.That(component is Transform || component is MeshFilter || component is MeshRenderer, Is.True,
                    $"The copy carries a {component.GetType().Name}; only transforms and meshes may come across.");
            }
        }
    }
}
